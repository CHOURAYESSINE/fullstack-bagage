#!/bin/bash
# Sauvegarde PostgreSQL chiffrée. Le serveur ne possède que le certificat public :
# la clé privée reste hors du serveur (voir New-BackupKey.sh), un vol du VPS ne donne pas les données.
set -euo pipefail
umask 077
racine=${BAGAGE_RACINE:-/opt/fullstack-bagage}
certificat=${BAGAGE_SAUVEGARDE_CERT:-/etc/bagage/sauvegarde.crt}
base="$racine/work/phase-05/backups"
if ! test -s "$certificat"; then
  echo "Certificat de sauvegarde absent : $certificat. Aucune sauvegarde en clair n'est produite." >&2
  exit 1
fi
mkdir -p "$base"
exporter() {
  if test -n "${BAGAGE_PG_DUMP:-}"; then $BAGAGE_PG_DUMP
  else docker exec k3d-bagage-server-0 kubectl -n bagage exec db-0 -- pg_dump -U bagage_owner -d bagage -Fc; fi
}
file="$base/bagage-$(date -u +%Y%m%dT%H%M%SZ).dump.cms"
trap 'rm -f "$file.tmp"' EXIT
exporter | openssl cms -encrypt -binary -stream -aes-256-gcm -outform DER -recip "$certificat" -out "$file.tmp"
test -s "$file.tmp"
mv "$file.tmp" "$file"
(cd "$base" && sha256sum "$(basename "$file")" > "$(basename "$file").sha256")
# Conserve les sept sauvegardes les plus récentes, dans ce seul dossier.
python3 - "$base" <<'PY'
import pathlib,sys
base=pathlib.Path(sys.argv[1]).resolve()
files=[f for f in base.glob('bagage-*.dump*') if f.name.endswith(('.dump','.dump.cms'))]
for file in sorted(files, reverse=True)[7:]:
    if file.parent.resolve()!=base: raise RuntimeError('Unexpected backup directory')
    file.unlink()
    file.with_name(file.name+'.sha256').unlink(missing_ok=True)
PY
echo 'Sauvegarde PostgreSQL chiffrée créée et empreinte enregistrée.'
