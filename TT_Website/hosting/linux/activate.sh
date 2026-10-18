#!/usr/bin/env bash
source /usr/local/lib/tt-bogen/common.sh
require_root
[[ $# -ge 2 ]] || die 'Aufruf: activate.sh APP_TAR RELEASE_ID [--allow-migrations]'
archive=$(readlink -f -- "$1")
release_id=$2
[[ $release_id =~ ^[0-9]{8}T[0-9]{6}Z-[a-f0-9]{8}$ ]] || die 'Ungueltige Release-ID.'
[[ -f $archive ]] || die 'Release-Archiv fehlt.'
lock_operations
load_environment
destination=/var/www/tt-bogen/releases/$release_id
[[ ! -e $destination ]] || die 'Release existiert bereits.'
[[ -s /etc/tt-bogen/database.key && -s /etc/tt-bogen/secrets.json && -s /var/lib/tt-bogen/tt_website.encrypted.db ]] || die 'Erst Daten und geschuetzte Konfiguration importieren.'
# No absolute paths, traversal, links, data, credentials or uploads in a release.
tar -tzf "$archive" | awk '/(^\/|(^|\/)\.\.($|\/)|(^|\/)\.secrets\/|(^|\/)uploads\/|appsettings\.(Authentication|Development)|\.(db|key|pem|pfx|p12)($|-))/ { bad=1 } END { exit bad }' || die 'Unsicherer Archivinhalt.'
tar -tvzf "$archive" | awk 'substr($0,1,1) != "-" && substr($0,1,1) != "d" { bad=1 } END { exit bad }' || die 'Links oder spezielle Dateien im Archiv.'
install -d -m 0755 "$destination"
tar -xzf "$archive" --no-same-owner --no-same-permissions -C "$destination"
chown -R root:root "$destination"
find "$destination" -type d -exec chmod 0755 {} +
find "$destination" -type f -exec chmod 0644 {} +
[[ -f $destination/TT_Website.dll && -f $destination/libe_sqlcipher.so ]] || die 'Linux-Publish oder SQLCipher-Bibliothek fehlt.'
run_app "$destination" --check-database
old=''
if [[ -L /var/www/tt-bogen/current ]]; then
    old=$(readlink -f /var/www/tt-bogen/current)
elif [[ -e /var/www/tt-bogen/current ]]; then
    die 'current muss ein symbolischer Link sein.'
fi
[[ -z $old || $old == /var/www/tt-bogen/releases/* ]] || die 'Ungueltiger current-Link.'
stopped=false
migration_attempted=false
completed=false
finish() {
    local result=$?
    trap - EXIT
    if ! $completed && $stopped; then
        systemctl stop tt-bogen.service || true
        if [[ -n $old && -d $old ]]; then
            ln -s "$old" /var/www/tt-bogen/.rollback-$$
            mv -Tf /var/www/tt-bogen/.rollback-$$ /var/www/tt-bogen/current
            if ! $migration_attempted; then
                systemctl reset-failed tt-bogen.service || true
                systemctl start tt-bogen.service || true
                wait_ready || true
                echo 'Vorheriges Release wieder aktiviert.' >&2
            fi
        fi
        if $migration_attempted; then
            echo 'Migration wurde versucht. Dienst bleibt zum Datenschutz gestoppt; Schema-/Backup-Wiederherstellung manuell pruefen. Kein automatisches Datenbank-Rollback.' >&2
        fi
    fi
    exit "$result"
}
trap finish EXIT
systemctl stop tt-bogen.service
stopped=true
systemctl is-active --quiet tt-bogen.service && die 'Dienst laeuft noch.'
# Also backs up the imported data before the very first migration/start.
backup_release=$destination
[[ -n $old && -f $old/TT_Website.dll ]] && backup_release=$old
snapshot "$backup_release"
echo 'Konsistente Sicherung abgeschlossen.'
if ! run_app "$destination" --check-schema; then
    [[ ${3:-} == --allow-migrations ]] || die 'Migration erforderlich; Deployment ohne --allow-migrations abgebrochen.'
    migration_attempted=true
    install -d -o tt-bogen -g tt-bogen -m 0700 /var/lib/tt-bogen/migration-backups
    run_app "$destination" --migrate-database --backup-directory /var/lib/tt-bogen/migration-backups
fi
ln -s "$destination" "/var/www/tt-bogen/.current-$release_id"
mv -Tf "/var/www/tt-bogen/.current-$release_id" /var/www/tt-bogen/current
systemctl reset-failed tt-bogen.service || true
systemctl start tt-bogen.service
wait_ready || die 'Neue Version ist nicht bereit.'
systemctl enable tt-bogen.service
completed=true
echo "Release $release_id aktiv. Nginx/DNS wurden nicht veraendert."
