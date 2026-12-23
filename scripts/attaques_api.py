"""Requêtes hostiles envoyées à l'API d'essai par Test-Attaques.py. Ne pas lancer contre un vrai service."""
import json,sys,urllib.request,urllib.error,base64,hmac,hashlib,time,itertools,os,threading,http.client,datetime,statistics
D0=json.load(sys.stdin); B=D0['api']; K=D0['cle'].encode(); n=itertools.count(1)
def q(m,p,b=None,t=None,raw=None,ip=None,h={}):
    i=next(n); d=raw if raw is not None else (json.dumps(b).encode() if b is not None else None)
    H={'Content-Type':'application/json','X-Forwarded-For':ip or f'198.18.{i//250}.{i%250+1}',**h}
    if t:H['Authorization']='Bearer '+t
    try:
        r=urllib.request.urlopen(urllib.request.Request(B+p,d,H,method=m),timeout=20); s,x=r.status,r.read()
    except urllib.error.HTTPError as e: s,x=e.code,e.read()
    except urllib.error.URLError: s,x=413,b'connexion fermee'
    try:x=json.loads(x)
    except Exception:x=x.decode(errors='replace')
    return s,x
X='.'+os.urandom(3).hex(); L0=lambda r:r.lower()+X
bad=[]
def ck(t,ok,info=''):
    print(('OK - ' if ok else 'ECHEC - ')+t,info if not ok else ''); 
    if not ok: bad.append(t)
P='Attaque-Test-1234'
login=lambda l,p=P:q('POST','/api/auth/login',{'login':l,'password':p})[1]['accessToken']
adm=login('admin',D0['admin']); T={}; U={}
for r in('AgentEnregistrement','AgentTri','Superviseur','Administrateur'):
    s,x=q('POST','/api/users',{'login':L0(r),'password':P,'role':r},adm); U[r]=x['id']; T[r]=login(L0(r))
S=T['Superviseur']; dep=(datetime.datetime.now(datetime.timezone.utc)+datetime.timedelta(days=3)).isoformat()
vol=q('POST','/api/vols',{'numero':'AT100','origine':'SFA','destination':'CDG','departPrevu':dep},S)[1]
bag=q('POST','/api/bagages',{'volId':vol['id'],'nomPassager':'Test Un','poidsKg':10},T['AgentEnregistrement'])[1]
# matrice des rôles
E,R,V,A='AgentEnregistrement','AgentTri','Superviseur','Administrateur'
z='00000000-0000-0000-0000-000000000000'
M=[('GET','/api/users',None,{A}),('POST','/api/users',{},{A}),('PATCH',f'/api/users/{z}',{'actif':False},{A}),('PUT',f'/api/users/{z}/mot-de-passe',{'password':P},{A}),
('POST','/api/vols',{},{V}),('GET','/api/vols',None,{E,R,V,A}),('PUT',f'/api/vols/{z}',{},{V}),('PATCH',f'/api/vols/{z}/annulation',{'annule':True},{V}),('POST',f'/api/vols/{z}/reaffectation',{'volCible':vol['id']},{V}),
('POST','/api/bagages',{},{E,V}),('GET','/api/bagages',None,{R,V}),('GET','/api/bagages/compteurs',None,{R,V}),('GET',f"/api/bagages/code/{bag['trackingId']}",None,{E,R,V}),('PATCH',f'/api/bagages/{z}/statut',{'statut':'trie'},{R,V}),('GET',f"/api/bagages/{bag['id']}/historique",None,{E,R,V})]
w=[]
for m,p,b,ok in M:
    if q(m,p,b)[0]!=401:w.append((m,p,'anonyme'))
    for r in T:
        s=q(m,p,b,T[r])[0]
        if (s==403)==(r in ok):w.append((m,p,r,s))
ck(f'Matrice : {len(M)} routes x 5 profils = {len(M)*5}',not w,w)
# JWT
b64=lambda x:base64.urlsafe_b64encode(x).rstrip(b'=').decode()
hd,pl,_=S.split('.'); D=json.loads(base64.urlsafe_b64decode(pl+'=='))
def mk(c,alg='HS256',k=K,dig=hashlib.sha256):
    a=b64(json.dumps({'alg':alg,'typ':'JWT'}).encode())+'.'+b64(json.dumps(c).encode()); return a+'.'+('' if alg=='none' else b64(hmac.new(k,a.encode(),dig).digest()))
J={'none':mk(D,'none'),'mauvaise cle':mk(D,k=b'x'*40),'role modifie':mk({**D,'role':A}),'expire':mk({**D,'exp':int(time.time())-60}),'emetteur':mk({**D,'iss':'x'}),'audience':mk({**D,'aud':'x'}),'HS512':mk(D,'HS512',dig=hashlib.sha512),'version':mk({**D,'ver':'99'}),'sans exp':mk({k:v for k,v in D.items() if k!='exp'})}
ck('Contrôle : jeton recréé valide',q('GET','/api/vols',t=mk(D))[0]==200)
r={k:q('GET','/api/vols',t=v)[0] for k,v in J.items()}; ck(f'JWT falsifiés ({len(J)})',all(v==401 for v in r.values()),r)
# entrées hostiles
L=[("SQL login",'POST','/api/auth/login',{'login':"admin' OR 1=1--",'password':'x'},None),('NUL login','POST','/api/auth/login',{'login':'a\0b','password':'x'},None),('type login','POST','/api/auth/login',{'login':{'a':1},'password':[]},None),
('NUL compte','POST','/api/users',{'login':'a\0b','password':P,'role':R},adm),('SQL recherche','GET',"/api/bagages?recherche=%27%3BDROP%20TABLE%20users--",None,S),('NUL recherche','GET','/api/bagages?recherche=a%00b',None,S),('NUL recherche vols','GET','/api/vols?recherche=a%00b',None,S),('NUL recherche comptes','GET','/api/users?recherche=a%00b',None,adm),
('NUL passager','POST','/api/bagages',{'volId':vol['id'],'nomPassager':'a\0b','poidsKg':3},S),('poids minuscule','POST','/api/bagages',{'volId':vol['id'],'nomPassager':'P','poidsKg':0.0001},S),('poids enorme','POST','/api/bagages',{'volId':vol['id'],'nomPassager':'P','poidsKg':1e30},S),('poids NaN','POST','/api/bagages',None,S),
('motif NUL','PATCH',f"/api/bagages/{bag['id']}/statut",{'statut':'livre','motif':'a\0b'},S),('statut objet','PATCH',f"/api/bagages/{bag['id']}/statut",{'statut':None},S),
('NUL vol','POST','/api/vols',{'numero':'A\0','origine':'SFA','destination':'CDG','departPrevu':dep},S),('date max','POST','/api/vols',{'numero':'MX1','origine':'SFA','destination':'CDG','departPrevu':'9999-12-31T23:59:59-14:00'},S),('unicode seul','POST','/api/bagages',None,S),('corps vide','POST','/api/vols',None,S),('null','POST','/api/vols',None,S),('page','GET','/api/bagages?page=2147483648',None,S),('page neg','GET','/api/bagages?page=-1',None,S),('role null','PATCH',f'/api/users/{U[R]}',{'role':''},adm),('mdp null','PUT','/api/auth/mot-de-passe',{},S)]
RAW={'poids NaN':b'{"volId":"%s","nomPassager":"P","poidsKg":NaN}'%vol['id'].encode(),'unicode seul':b'{"volId":"%s","nomPassager":"\\ud800","poidsKg":2}'%vol['id'].encode(),'null':b'null'}
for t,m,p,b,k in L:
    s,x=q(m,p,b,k,raw=RAW.get(t)); ck(f'Entrée « {t} » : {s}',s<500 and not (t=='poids minuscule' and s==201), str(x)[:160])
s,x=q('POST','/api/vols',raw=b'{"numero":"'+b'A'*31000000,t=S); ck(f'Corps de 31 Mo : {s}',s in(400,413),s)
# suivi public
s,x=q('GET','/api/track/'+bag['trackingId']); ck('Suivi : champs publics seulement',set(x)=={'trackingId','statut','historique'} and all(set(h)=={'statut','horodatage'} for h in x['historique']),x)
ck('Suivi : 60 par minute',[q('GET','/api/track/'+'A'*48,ip='198.19.1.1')[0] for _ in range(62)].count(429)==2)
# force brute
r=[q('POST','/api/auth/login',{'login':L0(E),'password':'x'},ip='198.19.2.2')[0] for _ in range(6)]; s=q('POST','/api/auth/login',{'login':L0(E),'password':P},ip='198.19.2.2')[0]
ck('Verrouillage après 5 échecs',s==401,s); ck('Autre poste non bloqué',q('POST','/api/auth/login',{'login':L0(E),'password':P},ip='198.19.2.3')[0]==200)
# force brute répartie : 60 adresses
def one(i,o): o.append(q('POST','/api/auth/login',{'login':L0(R),'password':'faux%d'%i},ip=f'198.19.3.{i}')[0])
o=[];th=[threading.Thread(target=one,args=(i,o)) for i in range(1,61)];[t.start() for t in th];[t.join() for t in th]
print('   Force brute répartie : ',{c:o.count(c) for c in set(o)},'puis bon mot de passe :',q('POST','/api/auth/login',{'login':L0(R),'password':P})[0])
def tm(l):
    v=[]
    for _ in range(12): a=time.perf_counter(); q('POST','/api/auth/login',{'login':l,'password':'faux'}); v.append(time.perf_counter()-a)
    return statistics.median(v)*1000
a,b=tm(L0(V)),tm('inconnu-xyz'); ck(f'Temps compte connu {a:.0f} ms / inconnu {b:.0f} ms',abs(a-b)<a*.25)
# concurrence
o=[];th=[threading.Thread(target=lambda:o.append(q('PATCH',f"/api/bagages/{bag['id']}/statut",{'statut':'trie'},T[R])[0])) for _ in range(20)];[t.start() for t in th];[t.join() for t in th]
h=q('GET',f"/api/bagages/{bag['id']}/historique",t=S)[1]; ck('20 changements simultanés : un seul gagnant',o.count(200)==1 and len(h)==2,(o,len(h)))
q('PATCH',f'/api/users/{U[R]}',{'actif':False},adm); ck('Compte désactivé : jeton refusé aussitôt',q('GET','/api/vols',t=T[R])[0]==401)
for p in('/swagger','/swagger/v1/swagger.json','/openapi','/metrics','/api/../health/ready','/.env'): 
    s=q('GET',p)[0]; ck(f'Adresse {p} : {s}',s==404 or p.endswith('/ready'))
ck('Mot de passe courant refusé (Password1234)',q('POST','/api/users',{'login':'faible'+X,'password':'Password1234','role':R},adm)[0]==400)
s=q('POST','/api/users',{'login':'homog\u0430'+X,'password':P,'role':R},adm)[0];ck('Identifiant avec une lettre cyrillique imitant le a : refusé',s==400)
sys.exit(1 if bad else 0)
