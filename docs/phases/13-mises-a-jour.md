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

Captures : [37](../captures/ovh-2026-12/37-net10-tests.png), [38](../captures/ovh-2026-12/38-mise-a-jour-k3s.png), [39](../captures/ovh-2026-12/39-systeme-apres-redemarrage.png). Les captures 15, 25, 35 et 36 ont été refaites. Swagger avec .NET 10, dans un environnement de test : [phase-13/01](../captures/phase-13/01-swagger-net10.png). Preuve : [phase-13-mises-a-jour.txt](../preuves/phase-13-mises-a-jour.txt).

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
- Le cluster local du PC est resté en k3s v1.35.5.

## Prochaine étape

Préparer la soutenance. Ensuite, vérifier chaque mois les versions de .NET, k3s, Nginx et PostgreSQL.
