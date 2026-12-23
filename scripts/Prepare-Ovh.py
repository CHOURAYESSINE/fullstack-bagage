"""Configuration OVH séparée du laboratoire ; secrets créés seulement sur le serveur."""
import json, os, secrets
from pathlib import Path
hote, ip = os.environ['BAGAGE_HOTE'], os.environ['BAGAGE_IP']
root = Path(__file__).resolve().parents[1]
out = root / 'work/phase-05'
out.mkdir(parents=True, exist_ok=True)
credential = out / 'credentials.json'
if not credential.exists():
    credential.write_text(json.dumps({k: secrets.token_hex(32) for k in ('owner','app','jwt','password')} | {'login': 'admin.ovh'}))
s = json.loads(credential.read_text())
(out/'login').mkdir(exist_ok=True)
(out/'login/admin.json').write_text(json.dumps({'login':s['login'],'password':'Aa1!'+s['password']}))
(out/'db.env').write_text(f'POSTGRES_DB=bagage\nPOSTGRES_USER=bagage_owner\nPOSTGRES_PASSWORD={s["owner"]}\nBAGAGE_APP_PASSWORD={s["app"]}\n')
(out/'api.env').write_text(f'ConnectionStrings__Bagage=Host=db;Database=bagage;Username=bagage_app;Password={s["app"]}\nJwt__Key={s["jwt"]}\n')
(out/'migration.env').write_text(f'ConnectionStrings__Bagage=Host=db;Database=bagage;Username=bagage_owner;Password={s["owner"]}\nJwt__Key={s["jwt"]}\nBootstrap__Login={s["login"]}\nBootstrap__Password=Aa1!{s["password"]}\n')
config = json.loads((root/'infra/kubernetes/00-config.json').read_text(encoding='utf-8-sig'))
for item in config['items']:
    if item['metadata']['name'] == 'public-nginx':
        item['data']['default.conf'] = item['data']['default.conf'].replace('localhost:15443', hote).replace('server_name localhost 127.0.0.1;', f'server_name {hote};').replace('172.20.0.0/16', os.environ.get('BAGAGE_RESEAU') or '172.20.0.0/16')
    # Adresse publique imprimée dans le QR code des reçus.
    if item['metadata']['name'] == 'agents-nginx':
        item['data']['segment.json'] = item['data']['segment.json'].replace('localhost:15443', hote)
    # Ubuntu 26.04 : AppArmor n'autorise le programme wg à lire que /etc/wireguard.
    # Une interface laissée par un essai interrompu dans le même pod est d'abord retirée.
    if item['metadata']['name'] == 'vpn-init':
        item['data']['setup.sh'] = item['data']['setup.sh'].replace('/wireguard/server.conf', '/etc/wireguard/server.conf').replace('ip link add wg0', 'ip link delete wg0 2>/dev/null || true\nip link add wg0', 1)
applications = json.loads((root/'infra/kubernetes/30-applications.json').read_text(encoding='utf-8-sig'))
for item in applications['items']:
    if item['kind'] == 'Deployment' and item['metadata']['name'] == 'agents':
        for c in item['spec']['template']['spec']['initContainers']:
            for m in c['volumeMounts']:
                if m['mountPath'] == '/wireguard': m['mountPath'] = '/etc/wireguard'
(out/'30-applications.json').write_text(json.dumps(applications))
(out/'00-config.json').write_text(json.dumps(config))
init = (root/'infra/network/init-secrets.sh').read_text().replace('Endpoint = 127.0.0.1:21820', f'Endpoint = {ip}:52820').replace('Endpoint = 172.26.41.2:51820', f'Endpoint = {ip}:52820')
(out/'init-secrets.sh').write_text(init)
