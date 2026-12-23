"""Contrôle du site public vu d'Internet, sans VPN ni compte. À lancer seulement contre son propre serveur.

   python scripts/Controle-Exterieur.py HOTE
Requêtes peu nombreuses et sans modification ; une seule rafale courte de 200 requêtes à la fin.
Les essais sur /api/users déclenchent l'alerte « accès hors VPN » du serveur."""
import datetime,http.client,re,socket,ssl,sys,time
from concurrent.futures import ThreadPoolExecutor
sys.stdout.reconfigure(encoding='utf-8')
hote=sys.argv[1]; CODE='0'*48; echecs=0; total=0
def verifier(nom,ok,detail=''):
    global echecs,total
    total+=1; echecs+=not ok; print(('OK' if ok else 'ECHEC')+' - '+nom+(f' : {detail}' if detail else ''),flush=True)
def brut(requete,attente=5):
    """Envoie les octets tels quels : aucune bibliothèque ne corrige l'adresse demandée."""
    with socket.create_connection((hote,443),8) as s, ssl.create_default_context().wrap_socket(s,server_hostname=hote) as t:
        t.settimeout(attente); t.sendall(requete); r=b''
        try:
            while len(r)<200000 and (b:=t.recv(65536)): r+=b
        except (TimeoutError,OSError): pass
    return r
def demande(chemin,methode='GET',entetes='',corps=''):
    r=brut(f'{methode} {chemin} HTTP/1.1\r\nHost: {hote}\r\n{entetes}Connection: close\r\n\r\n{corps}'.encode('latin-1'))
    tete,_,c=r.partition(b'\r\n\r\n'); return int(tete.split()[1]) if tete.startswith(b'HTTP/') else 0,tete.decode('latin-1'),c
def tous(f,l):
    with ThreadPoolExecutor(6) as p: return list(p.map(f,l))
# Chiffrement
def tls(mini,maxi,suites=None):
    c=ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT); c.check_hostname=False; c.verify_mode=ssl.CERT_NONE
    c.set_ciphers((suites or 'ALL')+':@SECLEVEL=0'); c.minimum_version,c.maximum_version=mini,maxi
    try:
        with socket.create_connection((hote,443),8) as s, c.wrap_socket(s,server_hostname=hote) as t: return True,t.cipher()[0]
    except ssl.SSLError as e: return False,(e.reason or str(e))
    except OSError as e: return False,type(e).__name__
V=ssl.TLSVersion
import warnings; warnings.simplefilter('ignore')
for nom,v,voulu in (('TLS 1.0',V.TLSv1,False),('TLS 1.1',V.TLSv1_1,False),('TLS 1.2',V.TLSv1_2,True),('TLS 1.3',V.TLSv1_3,True)):
    ok,d=tls(v,v); local=d in ('NO_PROTOCOLS_AVAILABLE','NO_CIPHERS_AVAILABLE')
    verifier(f'{nom} {"accepté" if voulu else "refusé"}',ok==voulu and not local,d)
noms=[c['name'] for c in (lambda c:(c.set_ciphers('ALL:@SECLEVEL=0'),c.get_ciphers())[1])(ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)) if not c['name'].startswith('TLS_')]
acceptees=[n for n,(ok,_) in zip(noms,tous(lambda n:tls(V.TLSv1_2,V.TLSv1_2,n),noms)) if ok]
faibles=[n for n in acceptees if not (n.startswith('ECDHE') and ('GCM' in n or 'CHACHA20' in n))]
verifier(f'Suites TLS 1.2 : {len(acceptees)} acceptées sur {len(noms)}, toutes modernes',bool(acceptees) and not faibles,', '.join(faibles))
with socket.create_connection((hote,443),8) as s, ssl.create_default_context().wrap_socket(s,server_hostname=hote) as t: cert=t.getpeercert()
reste=(ssl.cert_time_to_seconds(cert['notAfter'])-time.time())/86400
verifier('Certificat reconnu, au bon nom, valable plus de 14 jours',reste>14,f"{dict(x[0] for x in cert['issuer'])['organizationName']}, {reste:.0f} jours")
# En-têtes
_,tete,page=demande('/'); T=tete.lower()
for e in ('strict-transport-security: max-age=31536000','x-content-type-options: nosniff','x-frame-options: deny','referrer-policy: no-referrer','permissions-policy:','cross-origin-opener-policy: same-origin','content-security-policy:'):
    verifier('En-tête '+e.split(':')[0],'\n'+e in T)
verifier('Version du serveur non affichée',not re.search(r'nginx/\d|x-powered-by|kestrel',T))
# Méthodes
for m in ('POST','PUT','DELETE','PATCH','TRACE','CONNECT'):
    r=tous(lambda c:demande(c,m,'Content-Length: 0\r\n')[0],('/',f'/api/track/{CODE}')); verifier(f'Méthode {m} refusée',all(400<=x<500 for x in r),r)
# Une réponse de l'API (JSON, 401) prouverait que la route interne est atteinte.
def atteint(r): return r[0] in (0,401,403,500,502) or 'application/json' in r[1] or 'www-authenticate' in r[1].lower() or (r[0]==200 and b'app-root' not in r[2])
routes=['/api/users','/api/vols','/api/bagages','/api/auth/login','/health/ready','/swagger/index.html']
deguises=['//api//users','/./api/users','/API/users','/Api/Users','/%61pi/users','/api%2fusers','/api%2Fusers','/%2e%2e/api/users','/x/../api/users','/x/%2e%2e/api/users','/x/..%2fapi/users',
    '/api/track/../users','/api/track/%2e%2e/users',f'/api/track/{CODE}/../../users',f'/api/track/{CODE}%2f..%2f..%2fusers',f'/api/track/{CODE}/..;/users',f'/api/track/{CODE}%3f/../users','/api;/users','/api/users/','/api/users%20','/api/users%00','/api\\users','/api/users#','/api/users?x=/api/track/']
for nom,l in (('Routes internes',routes),('Chemins déguisés vers les routes internes',deguises)):
    r=tous(demande,l); mauvais=[c for c,x in zip(l,r) if atteint(x)]; verifier(f'{nom} : {len(l)} adresses, aucune n’atteint l’API',not mauvais,mauvais or '')
r=demande('/',entetes='X-Original-URL: /api/users\r\nX-Rewrite-URL: /api/users\r\nX-Forwarded-Host: exemple.invalid\r\n')
verifier('En-têtes de réécriture ignorés',r[0]==200 and b'app-root' in r[2] and b'exemple.invalid' not in r[2])
fichiers=['/.git/config','/.git/HEAD','/.env','/tls/public.key','/public.key','/privkey.pem','/default.conf','/nginx.conf','/nginx_status','/server-status','/backup.sql','/bagage.dump','/package.json','/main.js.map','/%2e%2e/%2e%2e/etc/passwd','/..%2f..%2f..%2fetc/passwd','/assets/../../etc/passwd','/.well-known/']
r=tous(demande,fichiers); mauvais=[c for c,x in zip(fichiers,r) if x[0]==0 or (x[0]==200 and b'app-root' not in x[2]) or re.search(rb'root:x:|BEGIN .*KEY|\[core\]|"dependencies"',x[2])]
verifier(f'Fichiers sensibles : {len(fichiers)} adresses, aucun contenu',not mauvais,mauvais or '')
# Requêtes ambiguës : deux longueurs contradictoires doivent être refusées, sans seconde réponse.
cache=f'GET /api/users HTTP/1.1\r\nHost: {hote}\r\n\r\n'
for nom,h,c in (('Content-Length et Transfer-Encoding',f'Content-Length: {len(cache)+5}\r\nTransfer-Encoding: chunked\r\n','0\r\n\r\n'+cache),('deux Content-Length','Content-Length: 0\r\nContent-Length: 44\r\n',cache),('Transfer-Encoding inconnu','Transfer-Encoding: xchunked\r\n','0\r\n\r\n'+cache),('espace avant les deux-points',f'Content-Length : {len(cache)}\r\n',cache)):
    r=brut(f'POST /api/track/{CODE} HTTP/1.1\r\nHost: {hote}\r\n{h}\r\n{c}'.encode(),4); codes=[int(x) for x in re.findall(rb'HTTP/1\.1 (\d{3})',r)]
    verifier(f'Requête ambiguë refusée ({nom})',len(codes)==1 and codes[0] in (400,403,405,501),codes)
# Erreurs. 0 : le serveur a fermé la connexion sans réponse, ce qui ne révèle rien.
erreurs=[demande('/api/track/xyz'),demande('/api/track/'+CODE),demande('/%'),demande('/',entetes='X: '+'a'*40000+'\r\n'),demande('/api/track/'+CODE,'GET','Content-Length: 5000\r\n','x'*5000)]
verifier('Erreurs sans détail technique',all((e[0]==0 or 400<=e[0]<500) and not re.search(rb'Exception|   at |Npgsql|stack|nginx/\d|Bagage\.',e[2]) for e in erreurs),[e[0] for e in erreurs])
# WireGuard ne répond pas à un message invalide.
with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as u:
    u.settimeout(3); muet=True
    for m in (b'\x00'*32,b'\x01\x00\x00\x00'+b'\x00'*144): u.sendto(m,(socket.gethostbyname(hote),52820))
    try: u.recvfrom(100); muet=False
    except OSError: pass
verifier('WireGuard muet pour un inconnu (UDP 52820)',muet)
# Une seule rafale vers une adresse interne refusée : 200 requêtes sur 20 connexions, puis le site doit répondre aussitôt.
def dix(_):
    c=http.client.HTTPSConnection(hote,timeout=15); r=[]
    for _ in range(10):
        try: c.request('GET','/api/rafale'); x=c.getresponse(); x.read(); r.append(x.status)
        except (OSError,http.client.HTTPException): r.append(0); c.close()
    return r
d=time.time()
with ThreadPoolExecutor(20) as p: r=sum(p.map(dix,range(20)),[])
verifier('Débit des routes internes limité : rafale de 200 requêtes',r.count(429)>0 and r.count(404)+r.count(429)==200,f'{r.count(404)} refus 404, {r.count(429)} refus 429 en {time.time()-d:.1f} s')
verifier('Site public disponible juste après la rafale',demande('/')[0]==200)
print(f"Bilan du {datetime.datetime.now():%d/%m/%Y %H:%M} : {total-echecs} OK, {echecs} ECHEC")
sys.exit(1 if echecs else 0)
