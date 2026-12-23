"""Simule la perte complète du serveur : repart d'une sauvegarde, sur une base et une API neuves.

1. Sur le serveur, juste après la sauvegarde :  Test-PerteDisque.py empreintes > reference.json
2. Sur une autre machine avec Docker :          Test-PerteDisque.py restaurer sauvegarde.dump reference.json [comptes.json]
La sauvegarde est d'abord déchiffrée avec Open-Backup.sh. Rien n'est lu sur l'ancien serveur pendant la
restauration. Les conteneurs d'essai n'ont aucun port publié et sont supprimés à la fin, avec leur volume.
"""
import json, pathlib, secrets, subprocess, sys, time

racine = pathlib.Path(__file__).resolve().parents[1]
tables = ('roles', 'users', 'vols', 'bagages', 'historique_statuts')
def docker(*a, entree=None, env=None):
    r = subprocess.run(['docker', *a], input=entree, capture_output=True, env=env)
    if r.returncode: raise RuntimeError(f"docker {a[0]} : {r.stderr.decode(errors='replace').strip()[-400:]}")
    return r.stdout.decode().strip()
def requete(table): return f"SELECT count(*) || ':' || coalesce(md5(string_agg(row_to_json(t)::text, '' ORDER BY row_to_json(t)::text)), '') FROM {table} t;"
def empreintes(*prefixe): return {t: docker('exec', *prefixe, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-At', '-v', 'ON_ERROR_STOP=1', '-c', requete(t)) for t in tables}

if sys.argv[1:2] == ['empreintes']:
    print(json.dumps(empreintes('k3d-bagage-server-0', 'kubectl', '-n', 'bagage', 'exec', 'db-0', '--'), indent=2)); sys.exit()
if sys.argv[1:2] != ['restaurer'] or len(sys.argv) < 4: sys.exit(__doc__)

dump = pathlib.Path(sys.argv[2]).read_bytes(); reference = json.loads(pathlib.Path(sys.argv[3]).read_text(encoding='utf-8-sig'))
nom = 'bagage-reprise-' + secrets.token_hex(3); db, api = nom + '-db', nom + '-api'
proprietaire, application = secrets.token_hex(24), secrets.token_hex(24)
import os
env = {**os.environ, 'POSTGRES_PASSWORD': proprietaire, 'BAGAGE_APP_PASSWORD': application,
       'ConnectionStrings__Bagage': f'Host={db};Database=bagage;Username=bagage_app;Password={application}', 'Jwt__Key': secrets.token_hex(32)}
echecs = 0
def verifier(texte, ok):
    global echecs
    echecs += not ok; print(('OK' if ok else 'ECHEC') + ' - ' + texte, flush=True)
def attendre(test, secondes=90):
    for _ in range(secondes):
        try:
            if test(): return True
        except RuntimeError: pass
        time.sleep(1)
    return False
def http(methode, route, corps=None):
    # Appel fait depuis le conteneur PostgreSQL neuf : aucun port n'est ouvert sur la machine.
    demande = f'{methode} {route} HTTP/1.0\r\nHost: api\r\nContent-Type: application/json\r\nContent-Length: {len(corps or b"")}\r\n\r\n'.encode() + (corps or b'')
    reponse = docker('exec', '-i', db, 'bash', '-c', f'exec 3<>/dev/tcp/{api}/8080; cat >&3; cat <&3', entree=demande)
    return int(reponse.split()[1]), reponse.partition('\r\n\r\n')[2] or reponse.partition('\n\n')[2]
depart = time.monotonic()
try:
    docker('network', 'create', nom)
    docker('run', '-d', '--name', db, '--network', nom, '-e', 'POSTGRES_DB=bagage', '-e', 'POSTGRES_USER=bagage_owner', '-e', 'POSTGRES_PASSWORD', '-e', 'BAGAGE_APP_PASSWORD', 'postgres:16', env=env)
    # La première instance de l'image s'arrête après l'initialisation : attendre l'écoute réseau définitive.
    pret = attendre(lambda: docker('exec', db, 'pg_isready', '-h', '127.0.0.1', '-U', 'bagage_owner', '-d', 'bagage'))
    verifier('Base neuve démarrée', pret)
    vide = docker('exec', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-Atc', "SELECT count(*) FROM pg_tables WHERE schemaname='public'")
    verifier('Aucune table avant la restauration', vide == '0')
    docker('exec', '-i', db, 'sh', entree=(racine / 'database/docker-init.sh').read_bytes().replace(b'\r\n', b'\n'))
    docker('exec', '-i', db, 'pg_restore', '-U', 'bagage_owner', '-d', 'bagage', '--exit-on-error', entree=dump)
    docker('exec', '-i', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-v', 'ON_ERROR_STOP=1', entree=(racine / 'database/002_runtime_permissions.sql').read_bytes())
    obtenu = empreintes(db)
    for t in tables: verifier(f"{t} : {obtenu[t].split(':')[0]} ligne(s), empreinte identique", obtenu[t] == reference[t])
    docker('run', '-d', '--name', api, '--network', nom, '-e', 'ConnectionStrings__Bagage', '-e', 'Jwt__Key', '-e', 'ASPNETCORE_ENVIRONMENT=Production', '-e', 'ASPNETCORE_HTTP_PORTS=8080', 'fullstack-bagage-api:phase04', env=env)
    verifier('API neuve reliée à la base restaurée', attendre(lambda: http('GET', '/health/ready')[0] == 200))
    code = docker('exec', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-Atc', 'SELECT "TrackingId" FROM bagages LIMIT 1')
    verifier("Suivi d'un bagage enregistré avant la perte", http('GET', '/api/track/' + code)[0] == 200)
    if len(sys.argv) > 4:
        compte = json.loads(pathlib.Path(sys.argv[4]).read_text(encoding='utf-8-sig'))['superviseur']
        verifier('Connexion avec un compte créé avant la perte', http('POST', '/api/auth/login', json.dumps(compte).encode())[0] == 200)
    print(f'Durée de la reprise des données et de l’API : {time.monotonic() - depart:.0f} s')
finally:
    for c in (api, db): subprocess.run(['docker', 'rm', '-f', '-v', c], capture_output=True)
    subprocess.run(['docker', 'network', 'rm', nom], capture_output=True)
sys.exit(1 if echecs else 0)
