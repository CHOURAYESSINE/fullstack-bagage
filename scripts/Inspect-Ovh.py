import datetime,json,pathlib,subprocess,sys
checks=[]
def run(*args):return subprocess.check_output(args,text=True).strip()
def kube(*args):return run('docker','exec','k3d-bagage-server-0','kubectl',*args)
def check(name,test):
    # Tous les controles sont executes ; une erreur pendant un controle compte comme un echec.
    try:ok=bool(test())
    except Exception as error:ok=False;print('  erreur : '+type(error).__name__,flush=True)
    checks.append({'test':name,'resultat':'OK' if ok else 'ECHEC'})
    print(('OK' if ok else 'ECHEC')+' - '+name,flush=True)
def kjson(*args):return json.loads(kube('-n','bagage','get',*args,'-o','json'))
def pod(app):return next(p for p in kjson('pods')['items'] if p['metadata']['labels'].get('app')==app)
def conteneurs(app,cle):return all(c['securityContext'].get(cle) for c in pod(app)['spec']['containers'])
for app in ('api','public','agents','db'):
    check(app+' : pod pret',lambda:any(c['type']=='Ready' and c['status']=='True' for c in pod(app)['status']['conditions']))
    check(app+' : conteneurs applicatifs non-root',lambda:conteneurs(app,'runAsNonRoot'))
    check(app+' : systeme de fichiers applicatif en lecture seule',lambda:conteneurs(app,'readOnlyRootFilesystem'))
    check(app+' : aucun jeton de service account monte',lambda:pod(app)['spec'].get('automountServiceAccountToken') is False)
for name in ('api','db','agents'):
    check(name+' : service ClusterIP prive',lambda:kjson('service',name)['spec']['type']=='ClusterIP')
def refus():
    spec=kjson('networkpolicy','deny-by-default')['spec']
    return set(spec['policyTypes'])=={'Ingress','Egress'} and not spec.get('ingress') and not spec.get('egress')
check('Policy refuse par defaut ingress et egress presente',refus)
def ssh_cle():
    ssh=run('sshd','-T')
    return 'passwordauthentication no' in ssh and 'permitrootlogin no' in ssh and 'kbdinteractiveauthentication no' in ssh
def adresse_reelle():
    reseaux=json.loads(run('docker','inspect','k3d-bagage-serverlb','--format','{{json .NetworkSettings.Networks}}'))
    return 'bagage-ipv6' in reseaux and 'proxy_protocol on;' in run('docker','exec','k3d-bagage-serverlb','cat','/etc/nginx/nginx.conf')
check('Repartiteur : vraie adresse des visiteurs transmise',adresse_reelle)
check('SSH par cle uniquement et root interdit',ssh_cle)
for timer in ('bagage-backup.timer','bagage-supervision.timer','bagage-acces.timer','certbot.timer'):check(timer+' actif',lambda:run('systemctl','is-active',timer)=='active')
check('Sauvegarde chiffree presente',lambda:any(p.stat().st_size>0 for p in pathlib.Path('/opt/fullstack-bagage/work/phase-05/backups').glob('*.dump.cms')))
check('Pare-feu UFW actif',lambda:'Status: active' in run('ufw','status'))
sql="SELECT NOT has_database_privilege('bagage_app','bagage','CREATE') AND NOT has_table_privilege('bagage_app','historique_statuts','UPDATE') AND NOT has_table_privilege('bagage_app','historique_statuts','DELETE') AND has_table_privilege('bagage_app','historique_statuts','INSERT');"
check('Droits DB : historique ajout seul, sans CREATE',lambda:kube('-n','bagage','exec','db-0','--','psql','-U','bagage_owner','-d','bagage','-tAc',sql)=='t')
echecs=sum(c['resultat']=='ECHEC' for c in checks)
print(f'Bilan : {len(checks)-echecs} OK, {echecs} ECHEC')
pathlib.Path('/opt/fullstack-bagage/ovh-infrastructure.json').write_text(json.dumps({'dateUtc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'checks':checks},indent=2))
sys.exit(1 if echecs else 0)
