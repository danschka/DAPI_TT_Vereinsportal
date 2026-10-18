#!/usr/bin/env bash
source /usr/local/lib/tt-bogen/common.sh
require_root
[[ ${1:-} == --apply && $# == 2 ]] || die 'Nach Freigabe: import-data.sh --apply PRIVATES_STAGE_VERZEICHNIS'
lock_operations
stage=$(readlink -f -- "$2")
[[ -d $stage && -s $stage/database.key && -s $stage/tt_website.encrypted.db && -s $stage/secrets.json && -f $stage/uploads.tar.gz ]] || die 'Ersttransfer ist unvollstaendig.'
[[ ! -e /var/lib/tt-bogen/tt_website.encrypted.db && ! -e /var/lib/tt-bogen/tt_website.encrypted.db-wal ]] || die 'Vorhandene Datenbank wird niemals ueberschrieben.'
[[ ! -e /etc/tt-bogen/database.key && ! -e /etc/tt-bogen/secrets.json ]] || die 'Vorhandener Schluessel/Konfiguration wird niemals ueberschrieben.'
[[ -z $(find /var/lib/tt-bogen/uploads -mindepth 1 -print -quit) ]] || die 'Vorhandene Uploads werden nicht ersetzt.'
systemctl is-active --quiet tt-bogen.service && die 'Dienst muss vor dem Erstimport gestoppt sein.'
tar -tzf "$stage/uploads.tar.gz" | awk '/(^\/|(^|\/)\.\.($|\/))/ { bad=1 } END { exit bad }' || die 'Ungueltiges Uploadarchiv.'
tar -tvzf "$stage/uploads.tar.gz" | awk 'substr($0,1,1) != "-" && substr($0,1,1) != "d" { bad=1 } END { exit bad }' || die 'Links im Uploadarchiv sind nicht erlaubt.'
install -o root -g tt-bogen -m 0640 "$stage/database.key" /etc/tt-bogen/database.key
install -o root -g tt-bogen -m 0640 "$stage/secrets.json" /etc/tt-bogen/secrets.json
install -o tt-bogen -g tt-bogen -m 0600 "$stage/tt_website.encrypted.db" /var/lib/tt-bogen/tt_website.encrypted.db
tar -xzf "$stage/uploads.tar.gz" --no-same-owner --no-same-permissions -C /var/lib/tt-bogen/uploads
chown -R tt-bogen:tt-bogen /var/lib/tt-bogen/uploads
find /var/lib/tt-bogen/uploads -type d -exec chmod 0700 {} +
find /var/lib/tt-bogen/uploads -type f -exec chmod 0600 {} +
echo 'Erstimport fertig. Schluessel unveraendert uebernommen. Vor dem Start mit dem Linux-Release --check-database ausfuehren.'
