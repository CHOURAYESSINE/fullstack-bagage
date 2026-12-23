# Phase 8 — Réaffectation des bagages et validation finale

Date : 22 décembre 2026. Cette phase ferme les limites laissées par la [phase 7](07-corrections-finales.md) et rejoue les validations Docker, VPN et Kubernetes avec la version finale.

## Ce qui change

| Sujet | Changement |
|---|---|
| Vol annulé | Le superviseur déplace en une fois les bagages non partis vers un vol ouvert du même trajet. Un bagage chargé repasse à « Trié ». Tous les bagages changent de vol, ou aucun. |
| Traçabilité | Le changement de vol est inscrit dans l'historique avec l'agent et les deux numéros de vol. Le suivi public ne montre ni ce motif ni le vol. |
| Annulation pendant un chargement | Les deux opérations verrouillent le vol : un vol annulé ne peut plus avoir un bagage qui part au même instant. |
| Interfaces Angular | 21 tests unitaires : `npm test` dans `front`. Ils sont ajoutés à GitHub Actions. |
| Tunnel WireGuard | MTU de 1380 au lieu de 1420. Le réseau des pods est limité à 1450 octets : dans l'environnement d'essai, le chargement de l'interface agents se bloquait. |
| Mise à jour d'un cluster existant | `Start-Phase04.ps1` et `Deploy-Ovh.sh` appliquent les droits SQL à jour et redémarrent les applications. Avant, un cluster déjà installé gardait les anciennes interfaces. |
| Migration dans Kubernetes | Nouvelle tentative automatique si la base refuse la première connexion. |

Route ajoutée : `POST /api/vols/{id}/reaffectation`, réservée au superviseur, corps `{ "volCible": "…" }`. Aucune migration de base n'est nécessaire.

## Commandes sur Windows

Docker Desktop démarré, dans PowerShell 7 :

```powershell
./scripts/Initialize-Docker.ps1      # base, migration, API
./scripts/Start-Phase02.ps1          # interfaces : http://127.0.0.1:14200 et http://127.0.0.1:14201
./scripts/Test-Phase02.ps1
./scripts/Test-Automatiques.ps1

./scripts/Start-Phase03.ps1          # VPN et HTTPS ; ferme les anciens ports 14200 et 14201
./scripts/Test-Phase03.ps1

./scripts/Start-Phase04.ps1          # Kubernetes (k3d)
./scripts/Test-Phase04.ps1
```

Pour revenir ensuite aux adresses simples de la phase 2 : `docker compose --profile validation -f docker-compose.yml -f docker-compose.secure.yml stop`, puis `./scripts/Start-Phase02.ps1`.

## Résultats observés le 22 décembre 2026

Les scripts PowerShell du projet ont été exécutés avec les images construites par ses Dockerfiles, dans un environnement Linux séparé du poste Windows.

| Essai | Contrôles réussis |
|---|---:|
| Tests automatiques de l'API | 49 |
| Tests unitaires Angular | 21 |
| Docker Compose (`Test-Phase02.ps1`) | 33 |
| VPN et séparation réseau (`Test-Phase03.ps1`) | 40 |
| Kubernetes (`Test-Phase04.ps1`) | 52 |
| Recette métier dans Kubernetes | 49 |
| Sauvegarde et restauration dans Kubernetes | 10 |
| Durcissement des pods et des droits | 26 |
| Parcours dans Chromium, à travers le VPN | 39 |

Ces rejeux ne s'ajoutent pas aux 455 contrôles d'octobre. Détails : [scripts](../preuves/phase-08-scripts.txt), [navigateur](../preuves/phase-08-navigateur.txt), [exploitation](../preuves/phase-08-exploitation.txt).

Vérifié aussi :

- mise à jour d'un cluster installé avec la version d'octobre et contenant un vol et un bagage : données conservées, nouvelle version servie ;
- limitation par client dans Kubernetes : un client bloqué après 60 suivis, un autre client toujours servi ;
- sauvegarde chiffrée copiée par SSH vers un autre conteneur, serveur inconnu refusé, copie déchiffrée puis restaurée avec des données identiques ;
- supervision avec une vraie panne : API arrêtée, alerte reçue, puis message de rétablissement.

## Captures réelles

Prises pendant ces essais, avec des données fictives. Les captures 3 à 6 montrent un terminal dans lequel les commandes s'exécutent.

1. [Réaffectation des bagages](../captures/phase-08/01-reaffectation-bagages.png)
2. [Changement de vol dans l'historique](../captures/phase-08/02-historique-changement-vol.png)
3. [Ressources Kubernetes](../captures/phase-08/03-kubernetes-ressources.png)
4. [Accès avec et sans VPN](../captures/phase-08/04-vpn-kubernetes.png)
5. [Sauvegarde, copie et supervision](../captures/phase-08/05-sauvegarde-supervision.png)
6. [Tests automatiques](../captures/phase-08/06-tests-automatiques.png)

## Différences entre l'environnement d'essai et le poste Windows

- Le noyau Linux utilisé n'a pas le module WireGuard : le tunnel utilisait `wireguard-go`, l'implémentation officielle en espace utilisateur. L'image des outils réseau y était basée sur Ubuntu, pas sur Alpine. Dans Kubernetes, le conteneur WireGuard restait actif avec des droits élevés, alors que le manifest du projet le termine après l'initialisation.
- k3s v1.35.5 était lancé directement par Docker, sans k3d. Le contrôle des ports publiés par k3d n'a donc pas été exécuté.

## Exécution sous Windows

Le 23 décembre 2026, cette version a été exécutée sur le poste Windows 11 avec Docker Desktop et PowerShell 7.6.9, dans l'ordre des commandes ci-dessus, puis avec les scripts de contrôle final. Le cluster k3d existant a été conservé.

| Script | OK | Échec |
|---|---:|---:|
| `Test-Phase02.ps1` | 33 | 0 |
| `Test-Automatiques.ps1` | 49 | 0 |
| `Test-Phase03.ps1` | 40 | 0 |
| `Test-Phase04.ps1` | 52 | 0 |
| `Test-FinalInfrastructure.ps1` | 27 | 0 |
| `Test-FinalBusiness.ps1` | 49 | 0 |
| `Test-BackupRestore.ps1` | 10 | 0 |
| Tests unitaires Angular (`npm test` dans un conteneur Node 24) | 21 | 0 |

Le premier démarrage de la phase 3 a échoué : Windows avait réservé les ports UDP 51764 à 51863, dont 51820. Le VPN de la phase 3 est maintenant publié sur `127.0.0.1:21820` ; 51820 reste le port interne. Preuve : [exécution Windows](../preuves/phase-08-windows.txt), [fichiers détaillés](../preuves/phase-08-windows/). Les preuves d'octobre sont conservées à leur place.

## Non vérifié

- Sous Windows : parcours automatisé dans le navigateur de cette version, exécuté seulement dans l'environnement Linux.
- Serveur OVH, qui n'est plus en ligne : `Deploy-Ovh.sh` n'a eu qu'un contrôle de syntaxe.
- GitHub Actions, qui démarre au premier envoi du code.
- Haute disponibilité, tests de charge et perte complète du disque.
