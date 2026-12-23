# Phase 13 — Mises à jour avant la soutenance

Date : 23 décembre 2026. Serveur : `vps-4143f12d.vps.ovh.ca`. Heures en UTC, sauf mention contraire.

## Objectif

Corriger les trois constats laissés ouverts par la [phase 12](12-controle-securite.md) : .NET 8 plus maintenu, k3s en retard et 79 paquets du système en attente. Le tout avec un seul redémarrage et sans perdre de données.

Le sujet demande .NET sans imposer de version. .NET 10 est maintenu jusqu'en novembre 2028 ; .NET 8 ne reçoit plus de correctifs depuis le 10 novembre 2026.

## Versions

| Élément | Avant | Après |
|---|---|---|
| .NET, dans l'API | 8.0 | 10.0.16 |
| Entity Framework Core / Npgsql | 8.0.31 / 8.0.11 | 10.0.16 / 10.0.4 |
| k3s | v1.35.5+k3s1 | v1.35.12+k3s1 |
| Noyau Linux | 7.0.0-48 | 7.0.0-56 |
| Ubuntu | 26.04 | 26.04.1 |
| Paquets en attente | 79 | 0 |
| Docker | 29.1.3 | 29.1.3, aucune mise à jour proposée par Ubuntu |

79 paquets mis à jour et 8 nouveaux, liés au noyau. Aucun paquet supprimé ou retenu.

## Fichiers

- `back/Bagage.Api`, `back/Bagage.Tests`, `.config/dotnet-tools.json` : passage à .NET 10.
- `back/Bagage.Api/Dockerfile`, `.github/workflows/ci.yml` : images et tests en .NET 10.
- `scripts/Mettre-a-jour-K3s.py` : nouveau. k3d n'a pas de commande pour mettre à jour un cluster. Le script remplace le conteneur du nœud, garde ses volumes et remet l'ancien en cas d'échec.
- `scripts/Deploy-Ovh.sh`, `Deploy-Vps.sh`, `Start-Phase04.ps1` : nouvelle version de k3s pour une installation neuve.

Adaptations du code : réglage des proxys connus (`KnownIPNetworks`), Kerberos désactivé dans Npgsql car il n'est pas utilisé, et version corrigée de `Microsoft.Bcl.Cryptography`.

## Commandes

Sur le PC :

```powershell
docker build --pull -t fullstack-bagage-api:phase04 -f back/Bagage.Api/Dockerfile .
python scripts/Test-Attaques.py
```

Sur le serveur, avec `sudo`, après une sauvegarde chiffrée :

```bash
systemctl start bagage-backup.service
k3d image import fullstack-bagage-api:phase04 -c bagage
kubectl -n bagage delete job migrate                       # par docker exec k3d-bagage-server-0
kubectl apply -f - < infra/kubernetes/20-migrate.json
kubectl -n bagage rollout restart deployment/api
python3 scripts/Mettre-a-jour-K3s.py v1.35.12-k3s1
DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=a apt-get upgrade -y --with-new-pkgs \
  -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold
systemctl reboot
```

Les étapes longues ont été lancées avec `systemd-run` : une coupure de SSH ne les arrête pas.

## Coupures mesurées

| Étape | Coupure |
|---|---|
| Remplacement de l'API | environ 9 s pour le suivi |
| Mise à jour de k3s | environ 67 s pour le site et l'API |
| Redémarrage | site 52 s, suivi 57 s, interface interne par le VPN 56 s |

Après le redémarrage lancé à 13:20:31, SSH répond au bout de 30 s, le site de 60 s, le suivi de 61 s et l'interface interne de 62 s. Mesures : toutes les 1 à 2 secondes, depuis le serveur pour les deux premières lignes, depuis le PC pour la troisième.

## Résultats

| Contrôle | Résultat |
|---|---:|
| Tests automatiques de l'API, .NET 10 | 54 OK, 0 échec |
| Attaques contre la copie d'essai | 45 OK, 0 échec |
| Infrastructure (`Inspect-Ovh.py`) | 29 OK, 0 échec |
| Contrôle intérieur | 17 OK, 0 échec |
| Contrôle extérieur | 32 OK, 0 échec |
| Recette métier par le VPN | 52 OK, 0 échec |
| VPN actif / coupé / rétabli | 11 / 16 / 6 OK, 0 échec |
| Supervision | 7 OK, 0 échec |
| Reprise après redémarrage | 7 OK, 0 échec |

Ces contrôles ont réussi au premier passage.

- **Données.** Les empreintes des cinq tables sont identiques avant les travaux, après .NET 10, après k3s et après le redémarrage. La recette, lancée ensuite, ajoute des données fictives et désactive ses propres comptes.
- **Adresse des visiteurs.** Toujours transmise, vérifiée en IPv4 et en IPv6. Le répartiteur n'a pas été recréé.
- **Autre site du serveur.** Conteneurs toujours arrêtés, images et volumes intacts.
- **Trivy.** Nouvelle image de l'API : 0 faille critique, 0 haute, 39 moyennes et 5 faibles ; 0 avec un correctif disponible. L'image précédente avait 1 critique et 11 hautes, sans correctif (phase 12).

Captures : [37](../captures/ovh-2026-12/37-net10-tests.png), [38](../captures/ovh-2026-12/38-mise-a-jour-k3s.png), [39](../captures/ovh-2026-12/39-systeme-apres-redemarrage.png). Les captures 15, 25, 35 et 36 ont été refaites. Preuve : [phase-13-mises-a-jour.txt](../preuves/phase-13-mises-a-jour.txt).

## Enchaînement complet rejoué sur le PC avec .NET 10

Le 23 décembre 2026, de 13:51 à 14:03 UTC, tous les essais du PC ont été relancés avec l'API en .NET 10.0.16, version lue dans le conteneur Docker et dans le pod Kubernetes.

| Essai | Résultat |
|---|---:|
| Tests automatiques de l'API | 54 OK, 0 échec |
| Tests des interfaces Angular | 21 OK, 0 échec |
| API sous Docker : rôles, statuts, historique, suivi | 39 OK, 0 échec |
| Conteneurs, persistance, verrouillage et débit | 14 / 2 / 9 OK, 0 échec |
| Interfaces sous Docker Compose | 33 OK, 0 échec |
| VPN et séparation réseau sous Docker | 40 OK, 0 échec |
| Kubernetes : déploiement, VPN et politiques réseau | 52 OK, 0 échec |
| Recette métier dans Kubernetes | 52 OK, 0 échec |
| Sauvegarde et restauration | 10 OK, 0 échec |
| Durcissement des pods et droits de la base | 27 OK, 0 échec |

Aucun de ces essais n'a échoué au premier passage. Commandes, dans PowerShell 7, depuis la racine du projet :

```powershell
./scripts/Initialize-Docker.ps1
./scripts/Test-Docker.ps1
./scripts/Test-Phase01.ps1 -Environment Docker -BaseUrl http://127.0.0.1:18080
./scripts/Test-DockerPersistence.ps1
# Attendre une minute : la limite de connexion s'applique aussi aux essais.
./scripts/Test-Security.ps1 -Environment Docker -BaseUrl http://127.0.0.1:18080
./scripts/Start-Phase02.ps1
./scripts/Test-Phase02.ps1
./scripts/Start-Phase03.ps1
./scripts/Test-Phase03.ps1
./scripts/Start-Phase04.ps1
./scripts/Test-Phase04.ps1
./scripts/Test-FinalBusiness.ps1
./scripts/Test-BackupRestore.ps1
./scripts/Test-FinalInfrastructure.ps1
```

Ces scripts réécrivent les fichiers de `docs/preuves` des phases 1 à 4. Les originaux ont été remis en place ; les nouveaux résultats sont dans la preuve de la phase 13.

**Le démarrage sans Docker ne fonctionne pas sur ce PC.** Il a seulement le SDK .NET 9, qui ne compile pas .NET 10 (erreur `NETSDK1045`), et Windows réserve le port 5080. Docker contient son propre SDK 10 : c'est la méthode à utiliser. Les tests de l'API ont donc été lancés dans un conteneur `dotnet/sdk:10.0`.

Captures faites sur le PC, dans [captures/phase-13](../captures/INDEX.md) : Swagger, base connectée, accès refusé, suivi public, Docker Desktop, API en conteneur, réseau des conteneurs et tests des interfaces.

## Captures refaites avec .NET 10

Le 23 décembre 2026, à partir de 14:17 UTC, les essais dont les captures dataient d'avant .NET 10 ont été relancés, avec les mêmes scripts et sans redémarrer le serveur.

| Capture | Essai | OK | Échec |
|---|---|---:|---:|
| 18 | Persistance après remplacement du pod de la base | 2 | 0 |
| 19 | Sauvegarde et restauration dans une base séparée | 10 | 0 |
| 20 | Supervision | 7 | 0 |
| 24 | Perte simulée du serveur, reprise en 10 s | 14 | 0 |
| 28 | Copie automatique | 6 | 0 |
| 29 | Alerte envoyée par le PC, site arrêté 37 s | 9 | 0 |
| 31 | Renouvellement simulé, 104 requêtes et 0 échec pendant l'essai | 6 | 0 |
| 34 | Attaques contre la copie d'essai | 45 | 0 |

Aucun des essais de ce tableau n'a échoué au premier passage. La ligne « ECHEC » visible sur la capture 28 est l'erreur provoquée exprès avec un faux serveur.

Charge en écriture (capture 30), sur une base jetable du PC, 15 secondes par palier :

| Utilisateurs simultanés | Requêtes | Échecs | Requêtes/s | Médiane | 95 % sous |
|---:|---:|---:|---:|---:|---:|
| 5 | 10214 | 0 | 681 | 7 ms | 12 ms |
| 20 | 19087 | 0 | 1272 | 14 ms | 28 ms |
| 50 | 19524 | 0 | 1299 | 35 ms | 72 ms |

9768 bagages enregistrés, tous retrouvés, avec des codes différents et un seul événement initial chacun.

La capture 26 réaffiche le journal du redémarrage de 13:20:31 UTC. Les captures 01, 03, 14 et 32 ont aussi été refaites.

### Essais avec connexion

Les captures 02, 04 à 13, 16, 17, 22, 23 et 33 demandent une connexion avec les comptes de démonstration. L'auteur a lancé lui-même le script, le 23 décembre entre 14:31 et 15:22 UTC.

| Capture | Essai | OK | Échec |
|---|---|---:|---:|
| 33 | WireGuard natif sur Windows : activé, coupé, rétabli | 9 | 0 |
| 22 | Tentatives hors VPN et alerte reçue | 11 | 0 |
| 16 | VPN actif | 11 | 0 |
| 17 | VPN coupé : refus et ports sans service | 16 | 0 |
| 16 | VPN rétabli, même jeton | 6 | 0 |

La capture 16 montre seulement les deux premières lignes de l'essai VPN coupé ; la 17 le montre en entier.

Charge en lecture par le VPN (capture 23) :

| Utilisateurs simultanés | Requêtes | Échecs | Requêtes/s | Médiane | 95 % sous |
|---:|---:|---:|---:|---:|---:|
| 5 | 265 | 0 | 18 | 252 ms | 518 ms |
| 20 | 1042 | 0 | 67 | 260 ms | 467 ms |
| 50 | 1774 | 0 | 112 | 384 ms | 1040 ms |

Processeur du serveur occupé à 54 % au plus, 32 % en moyenne. Mémoire libre et cache : au moins 2940 Mo.

Écrans 02 et 04 à 13 : enregistrement, tri, suivi public, correction motivée, création puis désactivation du compte `soutenance.accueil`, vol DM501 annulé et 3 bagages réaffectés au vol DM505. Données fictives.

Deux incidents, dus au script et non à l'application :

- **Fenêtre de capture introuvable.** Le script tournait dans un PowerShell 32 bits, qui ne trouve pas `conhost.exe`. Les 9 contrôles WireGuard étaient déjà réussis et enregistrés. Le script se relance maintenant en 64 bits ; la capture 33 réaffiche le journal de l'essai de 14:31 UTC.
- **Création de compte échouée une fois.** Le compte `soutenance.comptoir` existait déjà, depuis les premières captures. L'essai a été repris avec un nouvel identifiant, `soutenance.accueil`.

Contrôle final à 15:35 UTC : infrastructure 29 OK et 0 échec, supervision 7 OK et 0 échec. Le compte `soutenance.accueil` est désactivé et le tunnel Windows est éteint.

La 21, bilan d'une étape passée, et la 27, prise au téléphone, datent encore d'avant .NET 10.

## Problèmes rencontrés

- **Envoi de l'image interrompu.** La liaison entre le PC et le serveur s'est coupée plusieurs fois. L'image a été renvoyée en morceaux, avec contrôle d'empreinte. Rien n'avait changé sur le serveur.
- **GRUB sans disque enregistré.** Le serveur démarre en mode BIOS, mais le paquet `grub-pc` ne connaissait pas son disque : sa mise à jour automatique risquait d'échouer. Le disque de démarrage a été enregistré avant la mise à jour, après une copie du secteur d'amorçage. Installation de GRUB sans erreur.
- **Pods relancés au démarrage.** Après la mise à jour de k3s, le pod public a redémarré deux fois et le pod agents une fois ; après le redémarrage du serveur, le pod public une fois. Tous sont ensuite restés prêts. La cause n'a pas été recherchée.

## Retour arrière

- Image précédente de l'API : étiquette `avant-phase13`, sur le PC, le serveur et le nœud.
- Scripts et réglages remplacés, secteur d'amorçage : `work/avant-phase13-20261223` sur le serveur, lisible par root seulement.
- Noyau précédent toujours installé, à choisir dans le menu GRUB. Image k3s précédente gardée.
- Sauvegardes chiffrées faites avant et après les travaux, copiées sur le PC.

La copie en clair créée par la mise à jour de k3s a été supprimée après les contrôles. Revenir à l'ancien k3s demanderait donc une nouvelle installation et la restauration d'une sauvegarde.

## Limites

- Un seul serveur : chaque mise à jour de k3s ou du noyau coupe le site environ une minute.
- Les mises à jour de sécurité d'Ubuntu sont automatiques. Celles de k3s, de .NET, de Nginx et de PostgreSQL restent manuelles.
- PostgreSQL et Docker n'ont pas changé. Le constat 15 de la phase 12 reste à suivre.
- Le cluster local du PC est resté en k3s v1.35.5 : sa mise à jour demande une copie complète, et il restait environ 6 Go libres sur le disque.
- Le SDK .NET 10 n'est pas installé sur le PC.

## Prochaine étape

Préparer la soutenance. Ensuite, vérifier chaque mois les versions de .NET, k3s, Nginx et PostgreSQL.
