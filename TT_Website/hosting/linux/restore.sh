#!/usr/bin/env bash
source /usr/local/lib/tt-bogen/common.sh
require_root
[[ ${1:-} == --apply && $# -ge 2 ]] || die 'Aufruf nach Freigabe: restore.sh --apply BACKUP [--release RELEASE_ID]'
lock_operations
load_environment
archive=$(readlink -f -- "$2")
[[ -f $archive ]] || die 'Backup fehlt.'
tar -tzf "$archive" | awk '/(^\/|(^|\/)\.\.($|\/))/ { bad=1 } !/^(data(\/|$)|configuration(\/|$)|release.txt$)/ { bad=1 } END { exit bad }' || die 'Ungueltiges Backuparchiv.'
tar -tvzf "$archive" | awk 'substr($0,1,1) != "-" && substr($0,1,1) != "d" { bad=1 } END { exit bad }' || die 'Links im Backup nicht erlaubt.'
work=/var/backups/tt-bogen/.restore-$(date -u +%Y%m%dT%H%M%SZ)-$$
install -d -o root -g tt-bogen -m 0750 "$work"
tar -xzf "$archive" --no-same-owner --no-same-permissions -C "$work"
release=$(cat "$work/release.txt")
if [[ ${3:-} == --release ]]; then
    [[ ${4:-} =~ ^[0-9]{8}T[0-9]{6}Z-[a-f0-9]{8}$ ]] || die 'Ungueltige Release-ID.'
    release=/var/www/tt-bogen/releases/$4
fi
[[ $release == /var/www/tt-bogen/releases/* && -f $release/TT_Website.dll ]] || die 'Kompatibles Release fehlt; zuerst bereitstellen oder --release angeben.'
chown -R tt-bogen:tt-bogen "$work/data"
[[ -s $work/data/tt_website.encrypted.db && -d $work/data/uploads && -d $work/data/data-protection ]] || die 'Backup ist unvollstaendig.'
ConnectionStrings__DefaultConnection="Data Source=$work/data/tt_website.encrypted.db" run_app "$release" --check-database
ConnectionStrings__DefaultConnection="Data Source=$work/data/tt_website.encrypted.db" run_app "$release" --check-schema
systemctl stop tt-bogen.service
systemctl is-active --quiet tt-bogen.service && die 'Dienst laeuft noch.'
old=''
[[ ! -L /var/www/tt-bogen/current ]] || old=$(readlink -f /var/www/tt-bogen/current)
if [[ -f /var/lib/tt-bogen/tt_website.encrypted.db && -n $old && -f $old/TT_Website.dll ]]; then snapshot "$old"; fi
# Displaced files remain available; no existing uploads/backups are deleted.
history=/var/lib/tt-bogen/restore-history/$(date -u +%Y%m%dT%H%M%SZ)-$$
install -d -o tt-bogen -g tt-bogen -m 0700 "$history"
for name in tt_website.encrypted.db tt_website.encrypted.db-wal tt_website.encrypted.db-shm uploads data-protection; do
    [[ ! -e /var/lib/tt-bogen/$name ]] || mv -- "/var/lib/tt-bogen/$name" "$history/"
done
cp -a "$work/data/." /var/lib/tt-bogen/
chown -R tt-bogen:tt-bogen /var/lib/tt-bogen/uploads /var/lib/tt-bogen/data-protection
chown tt-bogen:tt-bogen /var/lib/tt-bogen/tt_website.encrypted.db
chmod 0600 /var/lib/tt-bogen/tt_website.encrypted.db
cp -a /etc/tt-bogen/environment /etc/tt-bogen/secrets.json "$history/"
install -o root -g tt-bogen -m 0640 "$work/configuration/environment" /etc/tt-bogen/environment
install -o root -g tt-bogen -m 0640 "$work/configuration/secrets.json" /etc/tt-bogen/secrets.json
# database.key is deliberately neither restored nor overwritten.
ln -s "$release" /var/www/tt-bogen/.restore-current-$$
mv -Tf /var/www/tt-bogen/.restore-current-$$ /var/www/tt-bogen/current
systemctl reset-failed tt-bogen.service || true
systemctl start tt-bogen.service
wait_ready || die "Wiederherstellung nicht bereit. Dienst/Logs pruefen; verdrängte Daten: $history"
[[ $work == /var/backups/tt-bogen/.restore-* ]] || die 'Ungueltiger temporaerer Pfad.'
rm -rf -- "$work"
echo "Wiederhergestellt. Vorherige Daten liegen unveraendert unter $history. Datenbankschluessel wurde nicht veraendert."
