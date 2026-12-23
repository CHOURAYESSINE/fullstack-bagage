#!/bin/bash
# À exécuter sur le poste de l'administrateur, jamais sur le serveur.
# Crée la clé privée (protégée par une phrase secrète demandée au clavier) et le certificat public.
set -euo pipefail
umask 077
dossier=${1:-work/sauvegarde}
mkdir -p "$dossier"
if test -e "$dossier/sauvegarde.key"; then echo 'Une clé existe déjà : rien n’est remplacé.' >&2; exit 1; fi
openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -subj '/CN=Sauvegarde Bagage' \
  -keyout "$dossier/sauvegarde.key" -out "$dossier/sauvegarde.crt" ${BAGAGE_PASSOUT:+-passout "$BAGAGE_PASSOUT"}
echo "Copier seulement $dossier/sauvegarde.crt sur le serveur, dans /etc/bagage/."
echo "Garder $dossier/sauvegarde.key et sa phrase secrète en deux lieux sûrs : sans elles, aucune restauration."
