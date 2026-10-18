#!/usr/bin/env bash
source /usr/local/lib/tt-bogen/common.sh
require_root
lock_operations
load_environment
release=$(readlink -f /var/www/tt-bogen/current)
[[ $release == /var/www/tt-bogen/releases/* && -f $release/TT_Website.dll ]] || die 'Aktives Release fehlt.'
active=false
systemctl is-active --quiet tt-bogen.service && active=true
restart() {
    local result=$?
    trap - EXIT
    if $active; then
        systemctl start tt-bogen.service || result=1
        wait_ready || result=1
    fi
    exit "$result"
}
trap restart EXIT
systemctl stop tt-bogen.service
systemctl is-active --quiet tt-bogen.service && die 'Dienst konnte nicht gestoppt werden.'
snapshot "$release"
echo 'Sicherung fertig. Datenbankschluessel ist absichtlich NICHT enthalten. Keine alten Backups geloescht.'
