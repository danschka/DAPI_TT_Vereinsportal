#!/usr/bin/env bash
set -Eeuo pipefail
[[ ${1:-} == --apply ]] || { echo 'Vorbereitung: Nach Freigabe sudo bash install.sh --apply ausfuehren. Installiert Dienstbenutzer, Verzeichnisse und Vorlagen; startet die Website nicht.'; exit 0; }
[[ $EUID == 0 ]] || { echo 'sudo erforderlich.' >&2; exit 1; }
umask 077
here=$(cd -- "$(dirname -- "$0")" && pwd)
for command in dotnet nginx curl flock tar runuser; do command -v "$command" >/dev/null || { echo "Fehlt: $command" >&2; exit 1; }; done
id tt-bogen >/dev/null 2>&1 || useradd --system --user-group --home-dir /var/lib/tt-bogen --shell /usr/sbin/nologin tt-bogen
[[ $(id -u tt-bogen) != 0 && $(id -gn tt-bogen) == tt-bogen ]] || { echo 'Ungeeignetes bestehendes Dienstkonto.' >&2; exit 1; }
case $(getent passwd tt-bogen | cut -d: -f7) in /usr/sbin/nologin|/bin/false) ;; *) echo 'Dienstkonto darf kein interaktives Login haben.' >&2; exit 1;; esac
install -d -o root -g tt-bogen -m 0750 /etc/tt-bogen
install -d -o tt-bogen -g tt-bogen -m 0700 /var/lib/tt-bogen /var/lib/tt-bogen/uploads /var/lib/tt-bogen/data-protection
install -d -o root -g root -m 0755 /var/www/tt-bogen /var/www/tt-bogen/releases /usr/local/lib/tt-bogen /var/lib/letsencrypt
install -d -o root -g tt-bogen -m 0750 /var/backups/tt-bogen
previous=/var/backups/tt-bogen-system/$(date -u +%Y%m%dT%H%M%SZ)-$$
install -d -o root -g root -m 0700 "$previous"
for file in common.sh activate.sh backup.sh restore.sh import-data.sh rollback-code.sh; do install -o root -g root -m 0755 "$here/$file" "/usr/local/lib/tt-bogen/$file"; done
for file in tt-bogen.service tt-bogen-backup.service tt-bogen-backup.timer; do
    [[ ! -e /etc/systemd/system/$file ]] || cp -a "/etc/systemd/system/$file" "$previous/"
    install -o root -g root -m 0644 "$here/$file" "/etc/systemd/system/$file"
done
[[ -e /etc/tt-bogen/environment ]] || install -o root -g tt-bogen -m 0640 "$here/environment.example" /etc/tt-bogen/environment
# Existing secrets and keys are never replaced, and no database key is generated.
if [[ ! -e /etc/nginx/sites-available/tt-bogen ]]; then
    install -m 0644 "$here/../nginx/tt-bogen-preview.conf" /etc/nginx/sites-available/tt-bogen
fi
install -m 0644 "$here/../nginx/tt-bogen-https.conf" /etc/tt-bogen/nginx-https.template
systemctl daemon-reload
echo 'Vorbereitet. Noch keine Nginx-Aktivierung und kein Website-Start. Siehe DEPLOYMENT.md.'
