#!/usr/bin/env bash
source /usr/local/lib/tt-bogen/common.sh
require_root
[[ ${1:-} == --apply && ${2:-} =~ ^[0-9]{8}T[0-9]{6}Z-[a-f0-9]{8}$ ]] || die 'Aufruf: rollback-code.sh --apply RELEASE_ID'
lock_operations
load_environment
target=/var/www/tt-bogen/releases/$2
[[ -f $target/TT_Website.dll ]] || die 'Release fehlt.'
# Refuses newer/older schemas; never silently downgrades a database.
run_app "$target" --check-schema
old=$(readlink -f /var/www/tt-bogen/current)
[[ $old == /var/www/tt-bogen/releases/* ]] || die 'Aktives Release ungueltig.'
systemctl stop tt-bogen.service
systemctl is-active --quiet tt-bogen.service && die 'Dienst laeuft noch.'
snapshot "$old"
ln -s "$target" /var/www/tt-bogen/.code-rollback-$$
mv -Tf /var/www/tt-bogen/.code-rollback-$$ /var/www/tt-bogen/current
systemctl reset-failed tt-bogen.service || true
systemctl start tt-bogen.service
if ! wait_ready; then
    systemctl stop tt-bogen.service
    ln -s "$old" /var/www/tt-bogen/.code-recover-$$
    mv -Tf /var/www/tt-bogen/.code-recover-$$ /var/www/tt-bogen/current
    systemctl start tt-bogen.service
    die 'Rollback-Ziel startet nicht; vorheriges Release wieder ausgewaehlt. Logs pruefen.'
fi
echo 'Code-Rollback fertig. Datenbank und Uploads nicht zurueckgesetzt.'
