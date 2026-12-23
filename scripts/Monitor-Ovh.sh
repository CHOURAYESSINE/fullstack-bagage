#!/bin/bash
# Supervision simple : site public, pods, sauvegardes, certificat et disque.
# Une alerte est envoyée quand l'état change, en IPv4 : le quota de ntfy est compté par adresse. ALERTE_URL (facultatif) reçoit un texte en POST.
# Le message ne contient ni donnée de passager, ni compte, ni secret.
set -uo pipefail
racine=${BAGAGE_RACINE:-/opt/fullstack-bagage}
if test -r "$racine/work/phase-05/serveur.env"; then . "$racine/work/phase-05/serveur.env"; fi
site=${BAGAGE_SITE:-https://${BAGAGE_HOTE:?adresse du serveur inconnue}}
sauvegardes="$racine/work/phase-05/backups"
etat="$racine/work/phase-05/supervision.etat"
problemes=()
verifier() { if "${@:2}" >/dev/null 2>&1; then echo "OK - $1"; else echo "ECHEC - $1"; problemes+=("$1"); fi; }
kube() { docker exec k3d-bagage-server-0 kubectl -n bagage "$@"; }
site_public() { curl -fsS --max-time 10 "$site/"; }
# 404 pour un code fictif : la réponse traverse le proxy, l'API et PostgreSQL.
suivi_public() { test "$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$site/api/track/$(printf '0%.0s' {1..48})")" = 404; }
deploiements() { for d in api public agents; do test "$(kube get deployment "$d" -o 'jsonpath={.status.readyReplicas}')" -ge 1 || return 1; done; }
base_prete() { kube exec db-0 -- pg_isready -U bagage_owner -d bagage; }
recente() { test -n "$(find "$sauvegardes" -maxdepth 1 -name 'bagage-*.dump.cms' -size +0 -mmin -1560)"; }
hors_site() { test -n "$(find "$sauvegardes" -maxdepth 1 -name '.derniere-copie-hors-site' -mmin -1560)"; }
certificat() {
  local hote=${site#https://} port
  hote=${hote%%/*}; port=${hote##*:}; [[ "$hote" == *:* ]] || port=443
  timeout 10 openssl s_client -connect "${hote%%:*}:$port" -servername "${hote%%:*}" </dev/null 2>/dev/null | openssl x509 -noout -checkend 1209600
}
disque() { test "$(df --output=pcent "$racine" | tail -1 | tr -dc 0-9)" -lt 85; }
verifier 'Site public accessible en HTTPS' site_public
verifier 'Suivi public relié à la base' suivi_public
verifier 'API et interfaces prêtes dans Kubernetes' deploiements
verifier 'PostgreSQL prêt' base_prete
verifier 'Sauvegarde chiffrée de moins de 26 heures' recente
if test -n "${SAUVEGARDE_DISTANTE:-}"; then verifier 'Copie hors site de moins de 26 heures' hors_site; fi
verifier 'Certificat TLS valable plus de 14 jours' certificat
verifier 'Disque utilisé à moins de 85 %' disque
message='Bagage : tout est rétabli.'
if ((${#problemes[@]})); then message=$(printf 'Bagage : %s contrôle(s) en échec\n' "${#problemes[@]}"; printf -- '- %s\n' "${problemes[@]}"); fi
precedent=$(cat "$etat" 2>/dev/null || echo 'Bagage : tout est rétabli.')
if test "$message" != "$precedent"; then
  # L'état n'est mémorisé qu'après un envoi réussi : une alerte non partie est renvoyée au passage suivant.
  if test -z "${ALERTE_URL:-}" || curl -4 -fsS --max-time 10 -H 'Content-Type: text/plain; charset=utf-8' --data-binary "$message" "$ALERTE_URL" >/dev/null; then
    printf '%s\n' "$message" > "$etat"
    echo "Changement d'état signalé."
  else echo "ECHEC - Envoi de l'alerte" ; fi
fi
((${#problemes[@]} == 0))
