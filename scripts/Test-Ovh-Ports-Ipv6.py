"""Ports du serveur vus en IPv6, sans VPN, depuis le poste qui lance le script. Aucun secret utilisé.
   python scripts/Test-Ovh-Ports-Ipv6.py ADRESSE_IPV6"""
import socket,ssl,sys
from concurrent.futures import ThreadPoolExecutor
ip=sys.argv[1]; PORTS=(5432,8080,8443,5005,6443,16443,31443,31820)
SONDES={'tls':None,'http':b'GET / HTTP/1.0\r\n\r\n','postgres':b'\x00\x00\x00\x08\x04\xd2\x16\x2f'}
def repond(port,sonde):
    try:
        with socket.create_connection((ip,port),timeout=4) as s:
            s.settimeout(4)
            if sonde=='tls':
                with ssl._create_unverified_context().wrap_socket(s):return True
            s.sendall(SONDES[sonde]);return bool(s.recv(1))
    except ssl.SSLError as error:return 'EOF' not in str(error).upper()
    except OSError:return False
def service(port):return any(repond(port,s) for s in SONDES)
with ThreadPoolExecutor(9) as pool:r=dict(zip((443,)+PORTS,pool.map(service,(443,)+PORTS)))
resultats=[('Temoin IPv6 : service detecte sur le port 443',r[443])]+[(f'IPv6 : aucun service sur le port TCP {p}',not r[p]) for p in PORTS]
for nom,ok in resultats:print(('OK' if ok else 'ECHEC')+' - '+nom)
sys.exit(0 if all(ok for _,ok in resultats) else 1)
