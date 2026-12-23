"""Sonde externe pour l'adresse du VPS appartenant au projet ; aucune clé/JWT imprimée."""
import datetime,json,os,pathlib,socket,ssl,subprocess,sys,time,urllib.request,urllib.error
from concurrent.futures import ThreadPoolExecutor
mode=sys.argv[1]; checks=[]
hote=os.environ['BAGAGE_HOTE']; ip=os.environ['BAGAGE_IP']; public='https://'+hote; private='https://10.77.0.1:8443'
ctx=ssl.create_default_context();ctx.load_verify_locations('/tls/ca.crt')
def check(name,ok):
    checks.append({'test':name,'resultat':'OK' if ok else 'ECHEC'})
    print(('OK' if ok else 'ECHEC')+' - '+name,flush=True)
    if not ok:raise RuntimeError(name)
def req(base,route,token=None,body=None):
    r=urllib.request.Request(base+route,data=json.dumps(body).encode() if body else None,headers={'Content-Type':'application/json',**({'Authorization':'Bearer '+token} if token else {})})
    try:
        with urllib.request.urlopen(r,context=ctx,timeout=5) as response:return response.status,response.read()
    except urllib.error.HTTPError as error:return error.code,error.read()
# Certains réseaux (mobile, proxy transparent) acceptent la connexion TCP à la place du serveur.
# Une connexion acceptée ne prouve donc rien : seule une réponse du service compte.
SONDES={'tls':None,'http':b'GET / HTTP/1.0\r\n\r\n','postgres':b'\x00\x00\x00\x08\x04\xd2\x16\x2f'}
def repond(host,port,sonde):
    try:
        with socket.create_connection((host,port),timeout=4) as s:
            s.settimeout(4)
            if sonde=='tls':
                with ssl._create_unverified_context().wrap_socket(s):return True
            s.sendall(SONDES[sonde]);return bool(s.recv(1))
    except ssl.SSLError as error:return 'EOF' not in str(error).upper()
    except OSError:return False
def closed(host,port):
    with ThreadPoolExecutor(3) as pool:return not any(pool.map(lambda sonde:repond(host,port,sonde),SONDES))
try:
    check('Site public HTTPS avec certificat reconnu',req(public,'/')[0]==200)
    if mode=='vpn':
        cred=json.loads(pathlib.Path('/login/admin.json').read_text())
        status,body=req(private,'/api/auth/login',body=cred)
        check('Connexion administrateur via WireGuard Internet direct',status==200)
        token=json.loads(body)['accessToken'];pathlib.Path('/exchange/jwt').write_text(token)
        check('API privee avec JWT autorise',req(private,'/api/users',token)[0]==200)
        check('Faux JWT refuse dans le VPN',req(private,'/api/users','invalide')[0]==401)
        check('Sans JWT refuse dans le VPN',req(private,'/api/users')[0]==401)
        handshake=int(subprocess.check_output(['wg','show','wg0','latest-handshakes']).decode().split()[1])
        check('Handshake WireGuard recent',handshake>0 and time.time()-handshake<180)
        check('Endpoint WireGuard direct OVH',subprocess.check_output(['wg','show','wg0','endpoints']).decode().split()[1]==ip+':52820')
    else:
        token=pathlib.Path('/exchange/jwt').read_text()
        if mode=='unknown':
            check('Pair WireGuard inconnu : API privee inaccessible',closed('10.77.0.1',8443))
            handshake=int(subprocess.check_output(['wg','show','wg0','latest-handshakes']).decode().split()[1])
            check('Pair WireGuard inconnu : aucun handshake',handshake==0)
        if mode=='off':check('API privee inaccessible hors VPN avec le meme JWT',closed('10.77.0.1',8443))
        if mode=='restored':check('Meme JWT accepte apres retablissement du VPN',req(private,'/api/users',token)[0]==200)
    for route in ('users','bagages','vols','auth/login'):
        check('Route publique privee refusee '+route,req(public,'/api/'+route,token)[0]==404)
    if mode=='off':
        # Témoin : la même sonde doit reconnaître un port réellement ouvert.
        check('Temoin : service detecte sur le port 443',not closed(ip,443))
        ports=(5432,8080,8443,5005,6443,16443,31443,31820)
        with ThreadPoolExecutor(8) as pool:fermes=list(pool.map(lambda port:closed(ip,port),ports))
        for port,ferme in zip(ports,fermes):check('Aucun service sur le port TCP '+str(port),ferme)
        status,body=req(public,'/swagger/index.html')
        check('Swagger non publie',status==404 or (status==200 and b'app-root' in body and b'swagger-ui' not in body))
finally:
    pathlib.Path('/evidence/ovh-internet-'+mode+'.json').write_text(json.dumps({'dateUtc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'perimetre':'VPS OVH distant reel ; client Docker sur PC Windows','checks':checks},indent=2))
