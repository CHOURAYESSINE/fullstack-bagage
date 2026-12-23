#!/bin/bash
# Contrôle de sécurité du serveur, en lecture seule. À lancer avec sudo sur le serveur.
# N'affiche ni secret, ni adresse IP, ni nom de compte de l'application.
# OK : conforme. ECHEC : à corriger. INFO : à connaître ou à décider.
set -uo pipefail
racine=${BAGAGE_RACINE:-/opt/fullstack-bagage}; prive=$racine/work/phase-05; echecs=0; total=0
controle(){ total=$((total+1)); if "${@:2}" >/dev/null 2>&1; then echo "OK - $1"; else echo "ECHEC - $1"; echecs=$((echecs+1)); fi; }
info(){ echo "INFO - $*"; }
egal(){ test "$1" = "$2"; }
kube(){ docker exec k3d-bagage-server-0 kubectl "$@" </dev/null 2>/dev/null; }
sql(){ kube -n bagage exec db-0 -- psql -U bagage_owner -d bagage -Atc "$1"; }
# Système
controle 'Aucune mise à jour de sécurité en attente' egal "$(apt list --upgradable 2>/dev/null | grep -c -- -security)" 0
controle 'Mises à jour de sécurité automatiques actives' systemctl is-active unattended-upgrades
controle 'Aucun redémarrage en attente' test ! -e /var/run/reboot-required
controle 'Ports ouverts sur Internet : 22 et 443 en TCP, 52820 en UDP seulement' egal \
  "$(ss -H -tuln | awk '$5!~/^(127\.|\[::1\])/ && $5!~/:68$/{n=split($5,a,":");print $1"/"a[n]}' | sort -u | xargs)" 'tcp/22 tcp/443 udp/52820'
controle 'Pare-feu actif, entrées refusées par défaut' bash -c 'ufw status verbose | grep -q "Status: active" && ufw status verbose | grep -q "deny (incoming)"'
# Accès
s=$(sshd -T)
controle 'SSH : mot de passe et root interdits' bash -c 'grep -qx "passwordauthentication no" <<<"$1" && grep -qx "kbdinteractiveauthentication no" <<<"$1" && grep -qx "permitrootlogin no" <<<"$1"' _ "$s"
controle 'Un seul compte root, une seule clé SSH autorisée' egal "$(awk -F: '$3==0' /etc/passwd | wc -l) $(cat /root/.ssh/authorized_keys /home/*/.ssh/authorized_keys 2>/dev/null | grep -cE '^[^#]*(ssh-|ecdsa-|sk-)')" '1 1'
controle 'SSH : aucun échange de clés ni chiffrement ancien' bash -c '! grep -E "^(ciphers|kexalgorithms)" <<<"$1" | grep -qE "cbc|3des|arcfour|sha1|group1-|group14-"' _ "$s"
info "SSH, 24 dernières heures : $(journalctl -u ssh --since -24h -o cat --no-pager | grep -cE 'Failed password|Invalid user') essais étrangers refusés, $(journalctl -u ssh --since -24h -o cat --no-pager | grep -c 'Accepted password') connexion(s) par mot de passe avant son interdiction"
# Fichiers
controle 'Secrets, clés et sauvegardes lisibles par root seulement' egal "$(stat -c %a "$racine/work" "$prive" /etc/bagage /var/log/bagage /etc/letsencrypt/archive | sort -u | xargs) $(find "$prive" /etc/bagage -type f ! -name '*.crt' -perm /077 | wc -l) $(find /etc/letsencrypt/archive -name 'privkey*' -perm /077 | wc -l)" '700 0 0'
controle 'Accès administrateur Kubernetes lisible par root seulement' egal "$(stat -c '%a %U' /root/.kube/config)" '600 root'
controle 'Aucun fichier système modifiable par tous' egal "$(find /etc /opt /usr/local -xdev -type f -perm -0002 | wc -l)" 0
# Conteneurs et Kubernetes
controle 'Socket Docker monté dans aucun conteneur' egal "$(docker ps -q | xargs docker inspect --format '{{range .Mounts}}{{.Source}} {{end}}' | grep -c docker.sock)" 0
info "Conteneurs Docker privilégiés : $(docker ps -q | xargs docker inspect --format '{{.HostConfig.Privileged}}' | grep -c true) (nœud et répartiteur k3d, nécessaires à k3d)"
controle 'Pods : aucun privilège, sans root, lecture seule, sans jeton Kubernetes' bash -c 'python3 -c "
import json,sys
for p in json.load(sys.stdin)[\"items\"]:
    s=p[\"spec\"];assert s.get(\"automountServiceAccountToken\") is False and not s.get(\"hostNetwork\")
    for c in s[\"containers\"]:
        x=c[\"securityContext\"];assert x[\"runAsNonRoot\"] and x[\"readOnlyRootFilesystem\"] and not x.get(\"privileged\") and x[\"allowPrivilegeEscalation\"] is False and x[\"capabilities\"][\"drop\"]==[\"ALL\"] and c[\"resources\"][\"limits\"]
" <<<"$1"' _ "$(kube -n bagage get pods -o json)"
controle 'Réseau des pods fermé par défaut' kube -n bagage get networkpolicy deny-by-default
controle 'Secrets Kubernetes chiffrés sur le disque' bash -c 'docker exec k3d-bagage-server-0 k3s secrets-encrypt status </dev/null 2>/dev/null | grep -q "Status: Enabled"'
controle "Aucun droit Kubernetes donné à l'application" egal "$(kube -n bagage get rolebindings -o name | wc -l) $(kube get clusterrolebindings -o json | python3 -c 'import json,sys;print(sum(s.get("namespace")=="bagage" for b in json.load(sys.stdin)["items"] for s in b.get("subjects") or []))')" '0 0'
controle "Compte SQL de l'application sans privilège" egal "$(sql "select rolsuper or rolcreaterole or rolcreatedb or rolbypassrls from pg_roles where rolname='bagage_app'")" f
info "Versions : Docker $(docker version -f '{{.Server.Version}}'), k3s $(docker exec k3d-bagage-server-0 k3s --version | awk 'NR==1{print $3}'), PostgreSQL $(sql 'show server_version' | cut -d' ' -f1), $(kube -n bagage exec deploy/public -- nginx -v 2>&1 | grep -o 'nginx/.*' || docker run --rm --entrypoint nginx fullstack-bagage-public -v 2>&1 | grep -o 'nginx/.*')"
# WireGuard : pairs autorisés et dernier contact
for p in $(docker top k3d-bagage-server-0 -eo pid,comm | awk '/nginx/{print $1}'); do grep -q wg0 "/proc/$p/net/dev" && break; done
docker run --rm --pid=host --net=none --privileged --entrypoint nsenter fullstack-bagage-network-tools -t "$p" -n wg show wg0 dump </dev/null 2>/dev/null \
  | awk 'NR>1{print "INFO - VPN : pair",$4,"autorisé, dernier contact",($5==0?"jamais":strftime("%d/%m/%Y %H:%M UTC",$5,1))}'
# Comptes de l'application : nombres seulement
sql "select 'INFO - Comptes '||\"Role\"||' : '||count(*) filter (where \"Actif\")||' actifs, '||count(*) filter (where not \"Actif\")||' désactivés' from users group by \"Role\" order by 1"
info "Comptes de recette encore actifs : $(sql "select count(*) from users where \"Actif\" and \"Login\" like 'recette.%'")"
echo "Bilan du $(date -u '+%d/%m/%Y %H:%M') UTC : $((total-echecs)) OK, $echecs ECHEC"
((echecs==0))
