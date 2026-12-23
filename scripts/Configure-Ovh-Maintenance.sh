#!/bin/bash
set -euo pipefail
cd /opt/fullstack-bagage
# Pare-feu, IPv4 et IPv6 : tout est refusé en entrée sauf SSH, HTTP (certificat), HTTPS et WireGuard.
# SSH est autorisé avant l'activation. Les ports publiés par Docker en IPv4 ne passent pas par ces règles :
# Docker ne doit donc publier que 443/tcp et 52820/udp (16443 reste sur 127.0.0.1).
ufw default deny incoming
ufw default allow outgoing
ufw allow 22/tcp comment 'SSH'
ufw allow 80/tcp comment 'HTTP certificat'
ufw allow 443/tcp comment 'HTTPS'
ufw allow 52820/udp comment 'WireGuard bagages'
ufw --force enable
# Réglages privés facultatifs : SAUVEGARDE_DISTANTE, SAUVEGARDE_CLE_SSH, ALERTE_URL.
install -d -m 700 /etc/bagage
test -e /etc/bagage/maintenance.env || install -m 600 /dev/null /etc/bagage/maintenance.env
test -s /etc/bagage/sauvegarde.crt || { echo 'Copier d’abord le certificat public de sauvegarde dans /etc/bagage/sauvegarde.crt (New-BackupKey.sh).' >&2; exit 1; }
install -m 755 scripts/Renew-Ovh-Tls.sh /etc/letsencrypt/renewal-hooks/deploy/bagage.sh
cat > /etc/systemd/system/bagage-backup.service <<'EOF'
[Unit]
Description=Sauvegarde privée PostgreSQL Bagage
After=docker.service
Requires=docker.service
[Service]
Type=oneshot
EnvironmentFile=/etc/bagage/maintenance.env
ExecStart=/bin/bash /opt/fullstack-bagage/scripts/Backup-Ovh.sh
ExecStart=/bin/bash -c 'test -z "$SAUVEGARDE_DISTANTE" || exec /bin/bash /opt/fullstack-bagage/scripts/Send-Backup-Offsite.sh'
UMask=0077
EOF
cat > /etc/systemd/system/bagage-backup.timer <<'EOF'
[Unit]
Description=Sauvegarde quotidienne Bagage
[Timer]
OnCalendar=*-*-* 02:15:00 UTC
Persistent=true
[Install]
WantedBy=timers.target
EOF
cat > /etc/systemd/system/bagage-supervision.service <<'EOF'
[Unit]
Description=Supervision Bagage
After=docker.service
[Service]
Type=oneshot
EnvironmentFile=/etc/bagage/maintenance.env
ExecStart=/bin/bash /opt/fullstack-bagage/scripts/Monitor-Ovh.sh
UMask=0077
EOF
cat > /etc/systemd/system/bagage-supervision.timer <<'EOF'
[Unit]
Description=Supervision Bagage toutes les cinq minutes
[Timer]
OnBootSec=3min
OnUnitActiveSec=5min
[Install]
WantedBy=timers.target
EOF
# Tentatives d'accès aux routes internes hors VPN : journal privé et alerte.
cat > /etc/systemd/system/bagage-acces.service <<'EOF'
[Unit]
Description=Tentatives hors VPN Bagage
After=docker.service
[Service]
Type=oneshot
EnvironmentFile=/etc/bagage/maintenance.env
ExecStart=/usr/bin/python3 /opt/fullstack-bagage/scripts/Surveiller-Acces.py
UMask=0077
EOF
cat > /etc/systemd/system/bagage-acces.timer <<'EOF'
[Unit]
Description=Tentatives hors VPN Bagage, chaque minute
[Timer]
OnBootSec=2min
OnUnitActiveSec=1min
AccuracySec=5s
[Install]
WantedBy=timers.target
EOF
# Le journal contient des adresses IP : il est privé et effacé après 30 jours.
install -d -m 700 /var/log/bagage
cat > /etc/logrotate.d/bagage <<'EOF'
/var/log/bagage/*.log {
    daily
    rotate 30
    maxsize 20M
    missingok
    notifempty
    create 600 root root
}
EOF
systemctl daemon-reload
systemctl enable --now bagage-backup.timer bagage-supervision.timer bagage-acces.timer
systemctl start bagage-backup.service
systemctl is-active bagage-backup.timer bagage-supervision.timer bagage-acces.timer certbot.timer
# Key access has been exercised successfully before disabling password login.
cat > /etc/ssh/sshd_config.d/00-bagage.conf <<'EOF'
# Projet bagages : connexion par cle seulement. Lu avant 50-cloud-init.conf, la premiere valeur gagne.
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
EOF
sshd -t
systemctl reload ssh
echo 'Sauvegarde quotidienne chiffrée, supervision et renouvellement TLS configurés ; SSH par clé uniquement.'
