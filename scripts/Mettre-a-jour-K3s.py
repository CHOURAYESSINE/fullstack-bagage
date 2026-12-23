#!/usr/bin/env python3
"""Met à jour k3s dans le cluster k3d sans recréer le cluster : k3d n'a pas de commande pour cela.

Le conteneur du nœud est remplacé par un conteneur identique avec la nouvelle image. Ses volumes, donc la base,
les secrets et les images des pods, sont gardés. En cas d'échec, les données et l'ancien conteneur sont remis.
Le site et le VPN sont coupés pendant l'opération. Faire d'abord une sauvegarde chiffrée (Backup-Ovh.sh).

    sudo python3 scripts/Mettre-a-jour-K3s.py v1.35.12-k3s1
"""
import http.client, json, os, pathlib, re, socket, subprocess, sys, time

if len(sys.argv) != 2 or not re.fullmatch(r'v1\.\d+\.\d+-k3s\d+', sys.argv[1]): sys.exit(__doc__)
image = 'rancher/k3s:' + sys.argv[1]
noeud = os.environ.get('BAGAGE_NOEUD', 'k3d-bagage-server-0'); repartiteur = os.environ.get('BAGAGE_REPARTITEUR', 'k3d-bagage-serverlb')
ancien = noeud + '-ancien'; donnees = '/var/lib/rancher/k3s'
os.umask(0o077)
copie = pathlib.Path(__file__).resolve().parents[1] / 'work' / f'k3s-avant-{time.strftime("%Y%m%dT%H%M%SZ", time.gmtime())}.tar'

def docker(*a, **k): return subprocess.run(['docker', *a], check=True, stdout=k.pop('stdout', subprocess.PIPE), **k).stdout
def lire(nom): return json.loads(docker('inspect', '--type', 'container', nom))[0]
def existe(nom): return subprocess.run(['docker', 'inspect', '--type', 'container', nom], capture_output=True).returncode == 0
def creer(nom, corps):
    """L'API de Docker accepte la configuration complète, que « docker run » ne sait pas reprendre."""
    c = http.client.HTTPConnection('docker'); c.sock = socket.socket(socket.AF_UNIX); c.sock.connect('/var/run/docker.sock')
    c.request('POST', '/containers/create?name=' + nom, json.dumps(corps), {'Content-Type': 'application/json'})
    r = c.getresponse(); texte = r.read().decode()
    if r.status != 201: raise RuntimeError(f'création refusée : {texte}')
def kubectl(*a): return subprocess.run(['docker', 'exec', noeud, 'kubectl', *a], capture_output=True, text=True)
def attendre(test, secondes, quoi):
    fin = time.monotonic() + secondes
    while time.monotonic() < fin:
        if test(): return
        time.sleep(2)
    raise RuntimeError('délai dépassé : ' + quoi)
def noeud_pret():
    r = kubectl('get', 'nodes', '-o', 'json')
    if r.returncode: return False
    n = json.loads(r.stdout)['items']
    return len(n) == 1 and n[0]['status']['nodeInfo']['kubeletVersion'].replace('+', '-') == attendue and \
        any(c['type'] == 'Ready' and c['status'] == 'True' for c in n[0]['status']['conditions'])
def pods_prets():
    """Compare aussi la génération : juste après le démarrage, l'état enregistré date d'avant l'arrêt."""
    r = kubectl('get', 'pods', '-A', '-o', 'json')
    if r.returncode: return False
    pods = [p for p in json.loads(r.stdout)['items'] if p['status'].get('phase') != 'Succeeded' and p['metadata'].get('ownerReferences', [{}])[0].get('kind') != 'Job']
    return bool(pods) and all(any(c['type'] == 'Ready' and c['status'] == 'True' for c in p['status'].get('conditions', [])) and
        all(s.get('state', {}).get('running', {}).get('startedAt', '') >= debut for s in p['status'].get('containerStatuses', [{}])) for p in pods)
def recharger_repartiteur():
    # nginx garde l'ancienne adresse du nœud tant qu'il n'est pas rechargé.
    if existe(repartiteur): docker('exec', repartiteur, 'nginx', '-s', 'reload', stderr=subprocess.DEVNULL)

avant = lire(noeud); image_avant = avant['Config']['Image']
if image_avant == image: sys.exit(f'{noeud} utilise déjà {image}.')
if existe(ancien): sys.exit(f"{ancien} existe déjà : vérifier l'essai précédent avant de continuer.")
if not avant['State']['Running']: sys.exit(f'{noeud} est arrêté.')
docker('pull', '-q', image) if subprocess.run(['docker', 'image', 'inspect', image], capture_output=True).returncode else None

corps = {**avant['Config'], 'Image': image, 'HostConfig': avant['HostConfig'],
         'NetworkingConfig': {'EndpointsConfig': {n: {'Aliases': v.get('Aliases'), 'Links': v.get('Links')} for n, v in avant['NetworkSettings']['Networks'].items()}}}
deja = {b.split(':')[1] for b in avant['HostConfig'].get('Binds') or []} | {m['Target'] for m in avant['HostConfig'].get('Mounts') or []}
corps['HostConfig']['Binds'] = (avant['HostConfig'].get('Binds') or []) + [f"{m['Name']}:{m['Destination']}" for m in avant['Mounts'] if m['Type'] == 'volume' and m['Destination'] not in deja]
corps['Labels'] = {k: v for k, v in corps['Labels'].items() if not k.startswith('org.opencontainers.')}

print(f'{noeud} : {image_avant} vers {image}', flush=True)
attendue, debut = sys.argv[1], time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()); chrono = time.monotonic()
docker('stop', '-t', '60', noeud)
try:
    copie.parent.mkdir(exist_ok=True)
    with copie.open('wb') as f: docker('run', '--rm', '--network', 'none', '--volumes-from', noeud + ':ro', '--entrypoint', 'tar', image, 'cf', '-', '-C', donnees, 'server', 'storage', stdout=f)
except BaseException:
    docker('start', noeud); recharger_repartiteur(); raise
docker('rename', noeud, ancien)
try:
    creer(noeud, corps)
    # Identité du nœud, accès administrateur et scripts de démarrage ajoutés par k3d hors des volumes.
    modifies = [l[2:] for l in docker('diff', ancien).decode().splitlines()]
    for chemin in ['/etc/rancher'] + [m for m in modifies if re.fullmatch(r'/bin/k3d[\w.-]*', m)]:
        flux = subprocess.Popen(['docker', 'cp', '-a', f'{ancien}:{chemin}', '-'], stdout=subprocess.PIPE)
        docker('cp', '-a', '-', f'{noeud}:{os.path.dirname(chemin)}', stdin=flux.stdout)
        if flux.wait(): raise RuntimeError('copie impossible : ' + chemin)
    docker('start', noeud)
    attendre(noeud_pret, 180, 'nœud Kubernetes')
    recharger_repartiteur()
    attendre(pods_prets, 300, 'pods')
except BaseException as erreur:
    print(f"ECHEC - {erreur} ; retour à l'ancienne version.", flush=True)
    if existe(noeud): subprocess.run(['docker', 'logs', '--tail', '15', noeud]); docker('rm', '-f', noeud)
    docker('rename', ancien, noeud)
    remettre = f'rm -rf {donnees}/server {donnees}/storage && tar xf - -C {donnees}'
    with copie.open('rb') as f: docker('run', '--rm', '-i', '--network', 'none', '--volumes-from', noeud, '--entrypoint', 'sh', image, '-c', remettre, stdin=f)
    docker('start', noeud); attendue, debut = image_avant.split(':')[1], time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())
    attendre(noeud_pret, 180, 'ancien nœud'); recharger_repartiteur(); attendre(pods_prets, 300, 'anciens pods')
    print('Ancienne version remise, données de départ comprises.'); sys.exit(1)
docker('rm', ancien)  # sans -v : les volumes servent au nouveau conteneur
print(f'OK - k3s {attendue}, tous les pods prêts, en {time.monotonic() - chrono:.0f} s.')
print(f'Copie des données, en clair : {copie}. La supprimer après les contrôles.')
