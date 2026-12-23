#!/bin/bash
# Transmet la vraie adresse des visiteurs, en IPv4 et en IPv6, du répartiteur k3d jusqu'au site public.
# Le conteneur n'est ni recréé ni arrêté. À relancer si k3d recrée le répartiteur : en attendant,
# le site fonctionne, mais tous les visiteurs ont la même adresse.
#   sudo bash scripts/Configurer-Repartiteur.sh            installe
#   sudo bash scripts/Configurer-Repartiteur.sh --retour   remet le réglage d'origine de k3d
set -euo pipefail
cd "$(dirname "$0")/.."
lb=${BAGAGE_REPARTITEUR:-k3d-bagage-serverlb}; reseau=bagage-ipv6
modele=/etc/confd/templates/nginx.tmpl; origine=/etc/confd/nginx-origine.tmpl
# confd teste la configuration avant de recharger nginx ; une erreur laisse l'ancienne en place.
appliquer(){ docker exec "$lb" confd -onetime -backend file -file /etc/confd/values.yaml -log-level error; docker exec "$lb" nginx -t -q; }
relie(){ docker inspect "$lb" --format '{{json .NetworkSettings.Networks}}' | grep -q "\"$reseau\""; }
# Après un démarrage, nginx n'est prêt qu'au bout de quelques secondes.
for _ in {1..30}; do docker exec "$lb" sh -c 'kill -0 "$(cat /var/run/nginx.pid)"' 2>/dev/null && break; sleep 1; done
if test "${1:-}" = --retour; then
  if docker exec "$lb" test -s "$origine"; then docker exec "$lb" cp "$origine" "$modele"; appliquer; fi
  if relie; then docker network disconnect "$reseau" "$lb"; fi
  if docker network inspect "$reseau" >/dev/null 2>&1; then docker network rm "$reseau" >/dev/null; fi
  echo "Réglage d'origine remis."; exit 0
fi
docker exec "$lb" test -s "$origine" || docker exec "$lb" cp "$modele" "$origine"
docker cp infra/network/repartiteur-nginx.tmpl "$lb:$modele" >/dev/null
appliquer
# Le réseau k3d n'a que l'IPv4. Sans réseau IPv6, Docker relaie ces visiteurs sous sa propre adresse.
docker network inspect "$reseau" >/dev/null 2>&1 || docker network create --ipv4=false --ipv6 "$reseau" >/dev/null
relie || docker network connect "$reseau" "$lb"
docker exec "$lb" grep -q 'proxy_protocol on;' /etc/nginx/nginx.conf
echo "Répartiteur configuré : la vraie adresse des visiteurs est transmise."
