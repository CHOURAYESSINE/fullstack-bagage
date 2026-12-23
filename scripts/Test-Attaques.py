"""Attaques contre l'API, sur une base neuve et jetable dans Docker. Jamais sur le serveur.

Droits de chaque rôle, jetons falsifiés, données hostiles, force brute, concurrence. Les requêtes sont dans
attaques_api.py. Aucun port n'est ouvert ; les conteneurs et leurs volumes sont supprimés à la fin.
"""
import json, os, pathlib, secrets, subprocess, sys, time

racine = pathlib.Path(__file__).resolve().parents[1]; sys.stdout.reconfigure(encoding='utf-8')
nom = 'bagage-attaques-' + secrets.token_hex(3); db, api, client = nom + '-db', nom + '-api', nom + '-client'
proprietaire, application, passe = secrets.token_hex(24), secrets.token_hex(24), 'Aa1!' + secrets.token_hex(16)
env = {**os.environ, 'POSTGRES_PASSWORD': proprietaire, 'BAGAGE_APP_PASSWORD': application, 'Jwt__Key': secrets.token_hex(32),
       'Bootstrap__Login': 'admin', 'Bootstrap__Password': passe}
liaison = 'ConnectionStrings__Bagage'; echecs = 0
def chaine(role, mdp): return {**env, liaison: f'Host={db};Database=bagage;Username={role};Password={mdp}'}
def docker(*a, entree=None, env=env):
    r = subprocess.run(['docker', *a], input=entree, capture_output=True, env=env)
    if r.returncode: raise RuntimeError(f"docker {a[0]} : {r.stderr.decode(errors='replace').strip()[-400:]}")
    return r.stdout.decode().strip()
def verifier(texte, ok):
    global echecs
    echecs += not ok; print(('OK' if ok else 'ECHEC') + ' - ' + texte, flush=True)
def attendre(test):
    for _ in range(90):
        try: test(); return
        except RuntimeError: time.sleep(1)
    raise RuntimeError('service non prêt après 90 secondes')
def sql(requete): return docker('exec', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-Atc', requete)
try:
    docker('network', 'create', '--internal', nom)
    docker('run', '-d', '--name', db, '--network', nom, '-e', 'POSTGRES_DB=bagage', '-e', 'POSTGRES_USER=bagage_owner', '-e', 'POSTGRES_PASSWORD', '-e', 'BAGAGE_APP_PASSWORD', 'postgres:16')
    attendre(lambda: docker('exec', db, 'pg_isready', '-h', '127.0.0.1', '-U', 'bagage_owner', '-d', 'bagage'))
    docker('exec', '-i', db, 'sh', entree=(racine / 'database/docker-init.sh').read_bytes().replace(b'\r\n', b'\n'))
    reglages = ('--network', nom, '-e', liaison, '-e', 'Jwt__Key', '-e', 'ASPNETCORE_ENVIRONMENT=Production', '-e', 'ASPNETCORE_HTTP_PORTS=8080', '-e', 'Proxies__Connus=10.0.0.0/8,172.16.0.0/12,192.168.0.0/16')
    image = 'fullstack-bagage-api:phase04'
    docker('run', '--rm', *reglages, image, '--migrate', env=chaine('bagage_owner', proprietaire))
    docker('exec', '-i', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-v', 'ON_ERROR_STOP=1', entree=(racine / 'database/002_runtime_permissions.sql').read_bytes())
    docker('run', '--rm', *reglages, '-e', 'Bootstrap__Login', '-e', 'Bootstrap__Password', image, '--bootstrap-admin', env=chaine('bagage_owner', proprietaire))
    docker('run', '-d', '--name', api, *reglages, image, env=chaine('bagage_app', application))
    docker('run', '-d', '--name', client, '--network', nom, '-v', f"{racine / 'scripts'}:/scripts:ro", '--entrypoint', 'sleep', 'fullstack-bagage-network-tools', '900')
    attendre(lambda: docker('exec', client, 'python3', '-c', f"import urllib.request;urllib.request.urlopen('http://{api}:8080/health/ready',timeout=3)"))
    donnees = json.dumps({'api': f'http://{api}:8080', 'cle': env['Jwt__Key'], 'admin': passe}).encode()
    r = subprocess.run(['docker', 'exec', '-i', client, 'python3', '/scripts/attaques_api.py'], input=donnees, capture_output=True)
    print(r.stdout.decode().strip(), r.stderr.decode().strip()[-600:], flush=True)
    echecs += r.returncode != 0
    r = subprocess.run(['docker', 'exec', db, 'psql', '-U', 'bagage_app', '-d', 'bagage', '-c', 'DELETE FROM historique_statuts'], capture_output=True)
    verifier("Compte SQL de l'application : historique impossible à effacer", b'permission denied' in r.stderr)
    traces = subprocess.run(['docker', 'logs', api], capture_output=True)
    verifier("Création de compte écrite dans le journal, sans mot de passe", b'Compte' in traces.stdout + traces.stderr and b'Attaque-Test' not in traces.stdout + traces.stderr)
finally:
    for c in (client, api, db): subprocess.run(['docker', 'rm', '-f', '-v', c], capture_output=True)
    subprocess.run(['docker', 'network', 'rm', nom], capture_output=True)
reste = subprocess.run(['docker', 'ps', '-aq', '--filter', 'name=' + nom], capture_output=True, text=True).stdout.strip()
verifier("Conteneurs d'essai supprimés", not reste)
sys.exit(1 if echecs else 0)
