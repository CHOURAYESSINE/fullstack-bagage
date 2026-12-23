# Phase 7 — Correction des limites

Date : 22 décembre 2026. Cette phase traite les limites notées à la fin des phases précédentes.

## Objectif

Compléter la gestion des comptes et des vols, corriger la limitation de débit et le verrouillage, chiffrer les sauvegardes, et ajouter des tests automatiques.

## Ce qui change

| Sujet | Avant | Maintenant |
|---|---|---|
| Comptes | Création et liste | Désactivation, réactivation, changement de rôle, réinitialisation du mot de passe, recherche et pages. Les sessions ouvertes sont fermées à chaque changement. Un administrateur actif reste toujours. |
| Mot de passe | Fixé par l'administrateur | Chaque agent change le sien dans « Mon compte ». |
| Vols | Création et liste | Modification, annulation, rétablissement, recherche et pages. |
| Enregistrement | Accepté sur tout vol | Refusé si le vol est annulé ou si son heure de départ est passée. |
| Nom du passager | Jamais affiché | Affiché et recherché par le superviseur seulement. Absent pour les autres rôles, le reçu et le suivi public. |
| Bagages | Filtres vol et statut | Recherche par code de suivi ou numéro de vol, total et pages. |
| Historique | Identifiant technique de l'agent | Identifiant de connexion de l'agent. |
| Reçu | Code affiché | Reçu imprimable avec QR code. Le code passe dans le fragment de l'adresse, qui n'est pas envoyé au serveur web. |
| Limitation de débit | Partagée derrière le proxy | Par client. `X-Forwarded-For` n'est lu que s'il vient d'un proxy déclaré dans `Proxies__Connus`. |
| Verrouillage | Par compte : un tiers pouvait bloquer un collègue | Par couple compte + adresse du client. |
| Réponse à un compte inconnu | Plus rapide, donc reconnaissable | Même calcul de hachage pour tous. |
| HTTPS | Sans HSTS | HSTS sur les sites HTTPS, sauf sur `localhost`. |
| Sauvegarde OVH | En clair, copie manuelle | Chiffrée par certificat (AES-256-GCM), copie hors site par script. |
| Supervision | Aucune | Script de contrôle toutes les cinq minutes, alerte au changement d'état. |
| Tests | Scripts de recette | 46 tests automatiques et vérification GitHub Actions. |

## Fichiers

- API : `Endpoints.cs`, `Program.cs`, `Domain.cs`, `BagageDb.cs`, `LoginGuard.cs`, `ClientAddress.cs`, migration `ComptesVolsConnexion`.
- Base : `database/003_comptes_vols_connexion.sql` (export de la migration), `database/002_runtime_permissions.sql`.
- Interfaces : `flights.ts`, `users.ts`, `register.ts` (remplacent `forms.ts`), `bags.ts`, `shell.ts`, `public-app.ts`.
- Tests : `back/Bagage.Tests`, `.github/workflows/ci.yml`, `scripts/Test-Automatiques.ps1`.
- Exploitation : `Backup-Ovh.sh`, `Send-Backup-Offsite.sh`, `New-BackupKey.sh`, `Open-Backup.sh`, `Monitor-Ovh.sh`, `Configure-Ovh-Maintenance.sh`.

## Commandes

Sur le poste Windows, Docker Desktop démarré, dans PowerShell 7 :

```powershell
./scripts/Initialize-Docker.ps1     # migration, droits et nouvelle API ; les données sont conservées
./scripts/Start-Phase02.ps1         # interfaces : http://127.0.0.1:14200 et http://127.0.0.1:14201
./scripts/Test-Automatiques.ps1     # tests sur une base Docker jetable
```

La migration supprime deux colonnes de `users` (compteur d'échecs et date de verrouillage), remplacées par la table `tentatives_connexion`. Les agents doivent se reconnecter après la mise à jour. Faire une sauvegarde avant de l'appliquer à des données à conserver.

## Résultats observés le 22 décembre 2026

Essais exécutés dans un conteneur Linux séparé, avec PostgreSQL 16, l'API publiée en Release et les configurations Nginx du projet :

- 46 tests automatiques réussis : [résultat](../preuves/phase-07-tests.txt) ;
- 31 contrôles réussis dans Chromium, sans erreur JavaScript ni CSP : [résultat](../preuves/phase-07-navigateur.txt) ;
- recette métier d'octobre rejouée sans modification, 49 contrôles réussis : [résultat](../preuves/phase-07-recette.txt) ;
- migration appliquée sur une base à l'ancien schéma contenant déjà un compte, un vol et un bagage ;
- sauvegarde chiffrée, copiée dans un autre dossier, déchiffrée et restaurée avec des données identiques ; un fichier altéré est refusé ; sans certificat, aucune sauvegarde n'est écrite ;
- supervision essayée avec une commande `docker` simulée : pannes signalées, rétablissement signalé, alerte non partie renvoyée ensuite ;
- audit des paquets npm et NuGet : aucune vulnérabilité connue à cette date.

Captures réelles : [comptes](../captures/phase-07/01-gestion-comptes.png), [vols](../captures/phase-07/02-gestion-vols.png), [reçu](../captures/phase-07/03-recu-qr.png), [recherche et historique](../captures/phase-07/04-recherche-nom-historique.png).

## Suite

Les points restés ouverts à la fin de cette phase (images Docker, VPN, Kubernetes, copie SSH, tests Angular, bagages d'un vol annulé) sont traités dans la [phase 8](08-validation-finale.md).
