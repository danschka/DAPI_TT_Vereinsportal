#!/usr/bin/env bash
set -Eeuo pipefail
shopt -s inherit_errexit
umask 077
ulimit -c 0
die() { printf '%s\n' "$*" >&2; exit 1; }
require_root() { [[ $EUID == 0 ]] || die 'Mit sudo ausfuehren.'; }
load_environment() {
    [[ -f /etc/tt-bogen/environment ]] || die 'Serverkonfiguration fehlt.'
    set -a
    # Trusted, root-owned shell-compatible file installed with mode 0640.
    source /etc/tt-bogen/environment
    set +a
    export ASPNETCORE_ENVIRONMENT=Production
    [[ ${DatabaseSecurity__KeyFile:-} == /etc/tt-bogen/database.key && -z ${DatabaseSecurity__Key:-} ]] || die 'Vorhandenen Schluessel ausschliesslich ueber /etc/tt-bogen/database.key konfigurieren.'
    [[ ${ConnectionStrings__DefaultConnection:-} == 'Data Source=/var/lib/tt-bogen/tt_website.encrypted.db' ]] || die 'Datenbankpfad passt nicht zur vorbereiteten Sicherungsstruktur.'
    [[ ${Storage__UploadsPath:-} == /var/lib/tt-bogen/uploads && ${DataProtection__KeysPath:-} == /var/lib/tt-bogen/data-protection ]] || die 'Persistente Pfade passen nicht zur vorbereiteten Sicherungsstruktur.'
}
run_app() { runuser --preserve-environment -u tt-bogen -- /usr/bin/dotnet "$1/TT_Website.dll" "${@:2}"; }
lock_operations() {
    exec 9>/run/lock/tt-bogen.lock
    flock -n 9 || die 'Eine andere Sicherung oder Bereitstellung laeuft bereits.'
}
wait_ready() {
    local attempt
    for attempt in {1..45}; do
        if curl --fail --silent --max-time 2 http://127.0.0.1:5000/health/ready >/dev/null; then return 0; fi
        sleep 1
    done
    return 1
}

# Caller holds the operations lock and has stopped the application.
snapshot() {
    local release=$1 stamp work destination
    stamp=$(date -u +%Y%m%dT%H%M%SZ)-$$
    work=/var/backups/tt-bogen/.work-$stamp
    destination=/var/backups/tt-bogen/backup-$stamp.tar.gz
    [[ ! -e $work && ! -e $destination ]] || die 'Sicherungsziel existiert bereits.'
    install -d -o root -g tt-bogen -m 0750 "$work"
    install -d -o tt-bogen -g tt-bogen -m 0700 "$work/data"
    run_app "$release" --backup-database "$work/data/tt_website.encrypted.db" >/dev/null
    cp -a /var/lib/tt-bogen/uploads "$work/data/uploads"
    cp -a /var/lib/tt-bogen/data-protection "$work/data/data-protection"
    install -d -m 0700 "$work/configuration"
    cp -a /etc/tt-bogen/environment /etc/tt-bogen/secrets.json "$work/configuration/"
    printf '%s\n' "$release" >"$work/release.txt"
    tar -czf "$destination.incomplete" -C "$work" data configuration release.txt
    chmod 0600 "$destination.incomplete"
    mv -n "$destination.incomplete" "$destination"
    (cd /var/backups/tt-bogen && sha256sum "$(basename "$destination")" >"$(basename "$destination").sha256")
    [[ $work == /var/backups/tt-bogen/.work-* ]] || die 'Ungueltiger temporaerer Pfad.'
    rm -rf -- "$work"
    printf '%s\n' "$destination"
}
