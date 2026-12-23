#!/bin/bash
set -euo pipefail
base=/opt/fullstack-bagage
umask 077
file=$(find "$base/work/phase-05/backups" -maxdepth 1 -type f -name 'bagage-*.dump.cms' | sort | tail -n 1)
test -n "$file"
cp "$file" "$base/client-export/backup-latest.dump.cms"
chown ubuntu:ubuntu "$base/client-export/backup-latest.dump.cms"
chmod 600 "$base/client-export/backup-latest.dump.cms"
sha256sum "$base/client-export/backup-latest.dump.cms" | cut -d ' ' -f 1
