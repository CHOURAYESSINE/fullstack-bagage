"""Mesure la tenue de l'API avec plusieurs utilisateurs simultanés, à travers le VPN.

Usage : Test-Charge.py comptes.json [adresse] [--ecritures]
  comptes.json : {"superviseur": {"login": "...", "password": "..."}}, jamais affiché.
Lectures par défaut. --ecritures enregistre aussi des bagages fictifs : à réserver à une base d'essai
(voir Test-Charge-Ecritures.py). Une adresse en http:// n'est utile que dans un réseau Docker isolé.
Code de sortie 0 si aucune requête n'échoue. Les durées dépendent du réseau et du serveur.
"""
import http.client, itertools, json, os, pathlib, ssl, sys, threading, time
from urllib.parse import urlsplit

options = [a for a in sys.argv[1:] if a.startswith('--')]; arguments = [a for a in sys.argv[1:] if not a.startswith('--')]
compte = json.loads(pathlib.Path(arguments[0]).read_text(encoding='utf-8-sig'))['superviseur']
base = urlsplit(arguments[1] if len(arguments) > 1 else 'https://10.77.0.1:8443')
paliers = [int(n) for n in os.environ.get('CHARGE_PALIERS', '5,20,50').split(',')]
duree = float(os.environ.get('CHARGE_DUREE', '15'))
tls = ssl.create_default_context(cafile=os.environ.get('CHARGE_CA', '/tls/ca.crt')) if base.scheme == 'https' else None

def connexion():
    if base.scheme == 'http': return http.client.HTTPConnection(base.hostname, base.port or 80, timeout=20)
    return http.client.HTTPSConnection(base.hostname, base.port or 443, context=tls, timeout=20)
def appel(c, methode, route, jeton=None, corps=None):
    entetes = {'Content-Type': 'application/json', **({'Authorization': 'Bearer ' + jeton} if jeton else {})}
    c.request(methode, route, json.dumps(corps) if corps else None, entetes)
    reponse = c.getresponse(); return reponse.status, reponse.read()

c = connexion()
statut, texte = appel(c, 'POST', '/api/auth/login', corps=compte)
if statut != 200: sys.exit(f'Connexion impossible : {statut}')
jeton = json.loads(texte)['accessToken']
def liste(route):
    statut, texte = appel(c, 'GET', route, jeton)
    if statut != 200: sys.exit(f'{route} : {statut}')
    donnees = json.loads(texte); return donnees if isinstance(donnees, list) else donnees.get('items', [])
bagages = liste('/api/bagages'); vols = liste('/api/vols?ouverts=true')
routes = [('GET', r, None) for r in ('/api/bagages', '/api/vols', '/api/bagages/compteurs')]
if bagages: routes.append(('GET', f"/api/bagages/{bagages[0]['id']}/historique", None))
if '--ecritures' in options:
    if not vols: sys.exit('Aucun vol ouvert pour les écritures.')
    routes.append(('POST', '/api/bagages', {'volId': vols[0]['id'], 'nomPassager': 'Essai de charge', 'poidsKg': 10}))

echecs, crees = 0, []
print('Utilisateurs | Requêtes | Échecs | Requêtes/s | Médiane | 95 % sous')
for n in paliers:
    mesures, erreurs, fin = [], [], time.monotonic() + duree
    def utilisateur(rang):
        client = connexion()
        for methode, route, corps in itertools.islice(itertools.cycle(routes), rang % len(routes), None):
            debut = time.monotonic()
            if debut >= fin: break
            try: statut, _ = appel(client, methode, route, jeton, corps)
            except (OSError, http.client.HTTPException) as erreur: statut = type(erreur).__name__; client.close()
            if statut == 201: crees.append(1)
            if statut in (200, 201): mesures.append(time.monotonic() - debut)
            else: erreurs.append(statut)
        client.close()
    fils = [threading.Thread(target=utilisateur, args=(i,)) for i in range(n)]
    depart = time.monotonic()
    for f in fils: f.start()
    for f in fils: f.join()
    ecoule = time.monotonic() - depart; mesures.sort(); echecs += len(erreurs)
    if not mesures: print(f'{n:12} | aucune réponse valide'); continue
    centile = lambda p: mesures[min(len(mesures) - 1, int(len(mesures) * p))] * 1000
    print(f'{n:12} | {len(mesures) + len(erreurs):8} | {len(erreurs):6} | {len(mesures) / ecoule:10.0f} | {centile(.5):4.0f} ms | {centile(.95):5.0f} ms', flush=True)
    if erreurs: print('  erreurs : ' + ', '.join(sorted({str(e) for e in erreurs})))
if '--ecritures' in options: print(f'Bagages enregistrés (réponses 201) : {len(crees)}')
print('OK - Aucune requête en échec' if not echecs else f'ECHEC - {echecs} requête(s) en échec')
sys.exit(1 if echecs else 0)
