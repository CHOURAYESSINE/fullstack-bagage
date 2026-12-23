"""Charge en écriture sur une base neuve et jetable, dans Docker sur cette machine. Jamais sur le serveur.

Crée un réseau isolé, une base, une API, un superviseur et un vol fictifs, lance Test-Charge.py --ecritures,
puis vérifie l'intégrité en base. Aucun port n'est ouvert ; les conteneurs et leurs volumes sont supprimés à la fin.
L'API est appelée directement, sans VPN, ni HTTPS, ni Nginx : les chiffres ne concernent que cette machine.
Paliers et durée : CHARGE_PALIERS (5,20,50) et CHARGE_DUREE (15 secondes).
"""
import datetime, json, os, pathlib, secrets, subprocess, sys, time

racine = pathlib.Path(__file__).resolve().parents[1]; sys.stdout.reconfigure(encoding='utf-8')
nom = 'bagage-charge-' + secrets.token_hex(3); db, api, client = nom + '-db', nom + '-api', nom + '-client'
proprietaire, application, passe = secrets.token_hex(24), secrets.token_hex(24), 'Aa1!' + secrets.token_hex(16)
env = {**os.environ, 'POSTGRES_PASSWORD': proprietaire, 'BAGAGE_APP_PASSWORD': application, 'Jwt__Key': secrets.token_hex(32),
       'Bootstrap__Login': 'admin.charge', 'Bootstrap__Password': passe}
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
# Préparation des données par l'API, depuis le conteneur client. Les identifiants passent par l'entrée standard.
preparation = '''import json,sys,urllib.request as u
d=json.load(sys.stdin);b="http://%s:8080"
def r(p,c,j=None):return json.load(u.urlopen(u.Request(b+p,data=json.dumps(c).encode(),headers={"Content-Type":"application/json",**({"Authorization":"Bearer "+j} if j else {})}),timeout=20))
a=r("/api/auth/login",d["admin"])["accessToken"];r("/api/users",{**d["superviseur"],"role":"Superviseur"},a)
s=r("/api/auth/login",d["superviseur"])["accessToken"];v=r("/api/vols",d["vol"],s)
r("/api/bagages",{"volId":v["id"],"nomPassager":"Bagage initial","poidsKg":10},s)
json.dump({"superviseur":d["superviseur"]},open("/tmp/compte.json","w"))''' % api
try:
    docker('network', 'create', '--internal', nom)
    docker('run', '-d', '--name', db, '--network', nom, '-e', 'POSTGRES_DB=bagage', '-e', 'POSTGRES_USER=bagage_owner', '-e', 'POSTGRES_PASSWORD', '-e', 'BAGAGE_APP_PASSWORD', 'postgres:16')
    attendre(lambda: docker('exec', db, 'pg_isready', '-h', '127.0.0.1', '-U', 'bagage_owner', '-d', 'bagage'))
    docker('exec', '-i', db, 'sh', entree=(racine / 'database/docker-init.sh').read_bytes().replace(b'\r\n', b'\n'))
    reglages = ('--network', nom, '-e', liaison, '-e', 'Jwt__Key', '-e', 'ASPNETCORE_ENVIRONMENT=Production', '-e', 'ASPNETCORE_HTTP_PORTS=8080')
    image = 'fullstack-bagage-api:phase04'
    docker('run', '--rm', *reglages, image, '--migrate', env=chaine('bagage_owner', proprietaire))
    docker('exec', '-i', db, 'psql', '-U', 'bagage_owner', '-d', 'bagage', '-v', 'ON_ERROR_STOP=1', entree=(racine / 'database/002_runtime_permissions.sql').read_bytes())
    docker('run', '--rm', *reglages, '-e', 'Bootstrap__Login', '-e', 'Bootstrap__Password', image, '--bootstrap-admin', env=chaine('bagage_owner', proprietaire))
    docker('run', '-d', '--name', api, *reglages, image, env=chaine('bagage_app', application))
    docker('run', '-d', '--name', client, '--network', nom, '-v', f"{racine / 'scripts'}:/scripts:ro", '-e', 'CHARGE_PALIERS=' + os.environ.get('CHARGE_PALIERS', '5,20,50'), '-e', 'CHARGE_DUREE=' + os.environ.get('CHARGE_DUREE', '15'), '--entrypoint', 'sleep', 'fullstack-bagage-network-tools', '900')
    attendre(lambda: docker('exec', client, 'python3', '-c', f"import urllib.request;urllib.request.urlopen('http://{api}:8080/health/ready',timeout=3)"))
    depart = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(days=1)).isoformat()
    donnees = {'admin': {'login': 'admin.charge', 'password': passe}, 'superviseur': {'login': 'superviseur.charge', 'password': passe + 'b'},
               'vol': {'numero': 'TU900', 'origine': 'TUN', 'destination': 'CDG', 'departPrevu': depart}}
    docker('exec', '-i', client, 'python3', '-c', preparation, entree=json.dumps(donnees).encode())
    verifier('Base neuve et isolée, un vol et un bagage fictifs', sql('SELECT count(*) FROM bagages') == '1')
    r = subprocess.run(['docker', 'exec', client, 'python3', '/scripts/Test-Charge.py', '/tmp/compte.json', f'http://{api}:8080', '--ecritures'], capture_output=True, text=True, encoding='utf-8')
    print(r.stdout.strip() or r.stderr.strip()[-400:], flush=True)
    verifier('Aucune erreur pendant la charge', r.returncode == 0)
    crees = int(next((l.rsplit(':', 1)[1] for l in r.stdout.splitlines() if l.startswith('Bagages enregistrés')), '-1'))
    ajoutes = int(sql('SELECT count(*) FROM bagages')) - 1
    verifier(f'Bagages ajoutés en base : {ajoutes}, réponses 201 : {crees}', ajoutes == crees > 0)
    uniques = int(sql('SELECT count(DISTINCT "TrackingId") FROM bagages'))
    verifier(f'Codes de suivi tous différents : {uniques} pour {ajoutes + 1} bagages', uniques == ajoutes + 1)
    anormaux = sql('SELECT count(*) FROM (SELECT b."Id" FROM bagages b LEFT JOIN historique_statuts h ON h."BagageId"=b."Id" GROUP BY b."Id" HAVING count(h."Id")<>1 OR min(h."NouveauStatut")<>\'enregistre\' OR count(h."AncienStatut")<>0) x')
    verifier(f'Bagages sans exactement un événement initial : {anormaux}', anormaux == '0')
finally:
    for c in (client, api, db): subprocess.run(['docker', 'rm', '-f', '-v', c], capture_output=True)
    subprocess.run(['docker', 'network', 'rm', nom], capture_output=True)
reste = subprocess.run(['docker', 'ps', '-aq', '--filter', 'name=' + nom], capture_output=True, text=True).stdout.strip()
verifier("Conteneurs d'essai supprimés", not reste)
sys.exit(1 if echecs else 0)
