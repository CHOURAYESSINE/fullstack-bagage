"""Enregistre les tentatives d'accès aux routes internes hors VPN et envoie une alerte.

Le site public refuse ces requêtes (404) et les écrit dans la sortie du pod. Ce script, lancé chaque
minute, les copie dans un journal privé du serveur, puis envoie au plus une alerte par heure.
L'alerte contient seulement un nombre, jamais d'adresse IP, de jeton ou de compte.
"""
import collections, datetime, json, os, pathlib, re, socket, subprocess, sys, urllib.request

racine = pathlib.Path(os.environ.get('BAGAGE_RACINE', '/opt/fullstack-bagage'))
journal = pathlib.Path(os.environ.get('BAGAGE_JOURNAL_ACCES', '/var/log/bagage/acces-hors-vpn.log'))
fichier_etat = racine / 'work/phase-05/acces-hors-vpn.etat'
delai = int(os.environ.get('ALERTE_ACCES_DELAI', '3600'))
url = os.environ.get('ALERTE_URL', '')
ligne = re.compile(r'^(\S+Z) HORS-VPN ip=(\S+) methode=(\S+) route=(\S+) jeton=(oui|non)$')
utc = datetime.timezone.utc

def instant(texte):
    # Kubernetes donne des nanosecondes, avec un nombre de chiffres variable.
    date, _, fraction = texte.rstrip('Z').partition('.')
    return date, fraction.ljust(9, '0')

def lire_pod(depuis):
    commande = ['docker', 'exec', 'k3d-bagage-server-0', 'kubectl', '-n', 'bagage', 'logs', 'deployment/public', '-c', 'public', '--timestamps', '--since-time=' + depuis]
    return subprocess.run(commande, check=True, capture_output=True, text=True, timeout=60).stdout.splitlines()

def envoyer(message):
    # Envoi en IPv4 : ntfy compte les messages par adresse, et le bloc IPv6 est partagé avec d'autres clients de l'hébergeur.
    resoudre = socket.getaddrinfo
    socket.getaddrinfo = lambda hote, port, famille=0, *reste, **options: resoudre(hote, port, socket.AF_INET, *reste, **options)
    demande = urllib.request.Request(url, data=message.encode(), headers={'Content-Type': 'text/plain; charset=utf-8'})
    with urllib.request.urlopen(demande, timeout=10): pass

def main():
    os.umask(0o077)
    maintenant = datetime.datetime.now(utc)
    try: etat = json.loads(fichier_etat.read_text())
    except FileNotFoundError: etat = {}
    etat.setdefault('dernier', (maintenant - datetime.timedelta(minutes=5)).strftime('%Y-%m-%dT%H:%M:%SZ'))
    etat.setdefault('attente', {}); etat.setdefault('jetons', 0); etat.setdefault('alerte', 0)

    nouvelles = [m for m in map(ligne.match, lire_pod(etat['dernier'])) if m and instant(m[1]) > instant(etat['dernier'])]
    if nouvelles:
        journal.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
        with journal.open('a') as sortie: sortie.writelines(m[0] + '\n' for m in nouvelles)
        etat['dernier'] = nouvelles[-1][1]
        # Une route inconnue vient souvent d'un robot : elle est enregistrée, sans alerte.
        connues = [m for m in nouvelles if m[4] != 'autre']
        etat['attente'] = dict(collections.Counter(etat['attente']) + collections.Counter(m[4] for m in connues))
        etat['jetons'] += sum(m[5] == 'oui' for m in connues)
        fichier_etat.write_text(json.dumps(etat))
        print(f'{len(nouvelles)} tentative(s) hors VPN enregistrée(s).')

    total = sum(etat['attente'].values())
    if not total or maintenant.timestamp() - etat['alerte'] < delai: return 0
    # Le destinataire est un service externe : le message ne donne que le type d'alerte et un nombre.
    message = f"Bagage : {total} tentative(s) d'accès interne hors VPN, toutes refusées. Détail dans le journal du serveur."
    details = ', '.join(f'{route} : {n}' for route, n in sorted(etat['attente'].items())) + f" ; avec un jeton : {etat['jetons']}"
    if not url:
        print(f'ALERTE (aucun destinataire configuré) - {message} [{details}]')
    else:
        # En cas d'échec, le total reste en attente et l'envoi est retenté au passage suivant.
        try: envoyer(message)
        except OSError as erreur:
            print("ECHEC - Envoi de l'alerte : " + f"{type(erreur).__name__} {getattr(erreur, 'code', '')}".strip(), file=sys.stderr); return 1
        print(f'Alerte envoyée - {message} [{details}]')
    etat.update(attente={}, jetons=0, alerte=maintenant.timestamp())
    fichier_etat.write_text(json.dumps(etat))
    return 0

if __name__ == '__main__': sys.exit(main())
