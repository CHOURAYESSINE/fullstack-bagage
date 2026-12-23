#!/bin/bash
# Déchiffre une sauvegarde sur le poste de l'administrateur, avant pg_restore.
# Usage : Open-Backup.sh fichier.dump.cms sauvegarde.key sauvegarde.crt sortie.dump
set -euo pipefail
umask 077
test $# -eq 4 || { echo 'Usage : Open-Backup.sh fichier.dump.cms sauvegarde.key sauvegarde.crt sortie.dump' >&2; exit 2; }
if test -f "$1.sha256"; then (cd "$(dirname "$1")" && sha256sum --quiet -c "$(basename "$1").sha256"); fi
trap 'rm -f "$4.tmp"' EXIT
openssl cms -decrypt -binary -inform DER -in "$1" -inkey "$2" -recip "$3" -out "$4.tmp" ${BAGAGE_PASSIN:+-passin "$BAGAGE_PASSIN"}
mv "$4.tmp" "$4"
echo "Sauvegarde déchiffrée : $4. La supprimer après la restauration."
