#!/bin/bash
# Copie la dernière sauvegarde chiffrée hors du serveur.
# SAUVEGARDE_DISTANTE : « utilisateur@serveur:/dossier » (SSH par clé) ou un dossier monté.
set -euo pipefail
racine=${BAGAGE_RACINE:-/opt/fullstack-bagage}
base="$racine/work/phase-05/backups"
if test -z "${SAUVEGARDE_DISTANTE:-}"; then
  echo 'SAUVEGARDE_DISTANTE non configurée : aucune copie hors site.' >&2
  exit 1
fi
file=$(find "$base" -maxdepth 1 -type f -name 'bagage-*.dump.cms' | sort | tail -n 1)
test -n "$file"
(cd "$base" && sha256sum --quiet -c "$(basename "$file").sha256")
options=(-t --chmod=F600)
if [[ "$SAUVEGARDE_DISTANTE" == *:* ]]; then
  options+=(-e "ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -i ${SAUVEGARDE_CLE_SSH:-/etc/bagage/sauvegarde_ssh}")
fi
rsync "${options[@]}" -- "$file" "$file.sha256" "$SAUVEGARDE_DISTANTE/"
date -u +%s > "$base/.derniere-copie-hors-site"
echo 'Sauvegarde chiffrée copiée hors du serveur.'
