# Phase 12 — Contrôle de sécurité

Date : 23 décembre 2026. Serveur : `vps-4143f12d.vps.ovh.ca`.

**Nature du contrôle.** Contrôle interne mené avec un regard extérieur, assisté par un outil d'IA. Ce n'est **pas un audit indépendant** : l'outil a aussi participé au projet. Il ne remplace pas un audit par un tiers.

## Objectif

Examiner le projet comme le ferait une personne qui ne le connaît pas, corriger les défauts simples et signaler le reste.

## Méthode

1. Relecture du code et attaques contre une copie d'essai jetable, jamais contre le serveur.
2. Contrôle du serveur depuis Internet, sans compte et sans passer par le VPN, avec peu de requêtes.
3. Contrôle de l'intérieur du serveur, en lecture seule.
4. Analyse des images avec Trivy, sur le PC.
5. Correction, installation avec sauvegarde, puis nouveaux contrôles.

Aucun déni de service, aucune force brute SSH, aucun essai contre l'autre site du serveur.

## Fichiers

- `scripts/Test-Attaques.py` et `scripts/attaques_api.py` : attaques contre une copie d'essai dans Docker.
- `scripts/Controle-Exterieur.py` : le serveur vu d'Internet.
- `scripts/Controle-Interieur.sh` : le serveur vu de l'intérieur, sans rien modifier.
- API, configurations Nginx, Dockerfiles, recette : corrections ci-dessous.

## Commandes

```powershell
python scripts/Test-Attaques.py
python scripts/Controle-Exterieur.py vps-4143f12d.vps.ovh.ca   # déclenche l'alerte « hors VPN »
```

```bash
sudo bash /opt/fullstack-bagage/scripts/Controle-Interieur.sh
```

## Résultats

| Contrôle | Premier passage | Dernier passage |
|---|---:|---:|
| Attaques contre la copie d'essai | 34 OK, 11 échecs | 45 OK, 0 échec |
| Tests automatiques de l'API | — | 54 OK, 0 échec |
| Contrôle extérieur | 28 OK, 4 échecs | 32 OK, 0 échec |
| Contrôle intérieur | 17 OK, 0 échec | 17 OK, 0 échec |
| Infrastructure (`Inspect-Ovh.py`) | 28 OK, 0 échec | — |
| Recette métier par le VPN | 49 OK, 0 échec | — |
| VPN actif / rétabli | 11 / 6 OK, 0 échec | — |
| VPN coupé | 1 OK, 1 échec, arrêt | à refaire, voir plus bas |
| Supervision | 7 OK, 0 échec | — |

**Ports TCP.** Les 65 535 ports ont été demandés en IPv4 et en IPv6 depuis le PC. La capture faite sur le serveur montre que 62 550 demandes sont arrivées en IPv4 et 62 554 en IPv6 ; le serveur n'a répondu que sur 22 et 443. Environ 3 000 demandes par famille se sont perdues en route. Pour ces ports, la preuve vient du serveur : sa liste des ports ouverts ne contient que 22 et 443 en TCP, et 52820 en UDP. WireGuard ne répond pas à un message invalide.

Captures : [34](../captures/ovh-2026-12/34-attaques-copie-essai.png), [35](../captures/ovh-2026-12/35-controle-exterieur.png), [36](../captures/ovh-2026-12/36-controle-interieur.png). Preuve : [phase-12-controle-securite.txt](../preuves/phase-12-controle-securite.txt).

## Constats

| N° | Gravité | Constat | Preuve | État |
|---:|---|---|---|---|
| 1 | Moyenne | Neuf saisies hostiles (caractère nul, poids minuscule) provoquaient une erreur 500 | Test-Attaques | Corrigé : refus en 400 |
| 2 | Moyenne | Un mot de passe courant comme « Password1234 » était accepté | Test-Attaques | Corrigé : mots courants et identifiant refusés |
| 3 | Moyenne | Nginx 1.30.6 : failles connues dans les deux images web. Les critiques concernent HTTP/2, HTTP/3 et la messagerie, non activés ici ; d'autres peuvent bloquer le service | Trivy | Corrigé : Nginx 1.30.9, aucune faille connue |
| 4 | Moyenne | .NET 8 n'est [plus maintenu depuis le 10 novembre 2026](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/) | Trivy, version | Ouvert : imposé par le cahier des charges. Passer à .NET 10 après la soutenance |
| 5 | Moyenne | Réglage du point d'entrée public | Contrôle extérieur | Ouvert : détail remis à l'auteur, non publié avant correction |
| 6 | Faible | Correctifs Debian manquants dans l'image de l'API : 18 de gravité haute | Trivy | Corrigé : aucun correctif disponible en attente |
| 7 | Faible | Un identifiant pouvait imiter un autre avec une lettre d'un autre alphabet | Test-Attaques | Corrigé : lettres latines seulement |
| 8 | Faible | Création de compte absente du journal | Relecture | Corrigé |
| 9 | Faible | Huit chiffrements TLS 1.2 anciens ou peu courants acceptés | Contrôle extérieur | Corrigé : 3 suites modernes |
| 10 | Faible | Deux en-têtes de protection absents | Contrôle extérieur | Corrigé |
| 11 | Faible | Un envoi massif pouvait remplir le journal des accès refusés | Relecture | Corrigé : débit limité et taille maximale de 20 Mo |
| 12 | Faible | Code de suivi mal saisi écrit dans le journal | Relecture | Corrigé |
| 13 | Faible | La recette laissait ses comptes actifs | Contrôle intérieur | Corrigé pour les prochaines ; cinq anciens comptes à désactiver |
| 14 | Faible | k3s a des versions correctives plus récentes ; son API n'est pas ouverte sur Internet | Trivy, version | Ouvert : mise à jour après la soutenance |
| 15 | Information | PostgreSQL : dernière image publiée. Des failles connues restent dans des outils de l'image ; base non exposée | Trivy | À suivre |
| 16 | Information | Deux conteneurs k3d privilégiés | Contrôle intérieur | Nécessaires à k3d |
| 17 | Information | 5 066 essais SSH étrangers en 24 heures, tous refusés | Contrôle intérieur | Connexion par clé seulement |
| 18 | Information | 79 mises à jour ordinaires en attente, dont le noyau ; aucune de sécurité | Contrôle intérieur | À faire avec un redémarrage prévu |

Aucun constat de gravité élevée. L'image de l'API garde une faille classée critique dans `zlib`, que Debian ne corrigera pas dans cette version.

## Installation

Sauvegarde chiffrée, copie des fichiers et des réglages, anciennes images gardées sous l'étiquette `avant-phase12`. Base, pare-feu et SSH non modifiés. Remplacement en 24 secondes ; la supervision a envoyé son alerte pendant ce temps, puis le rétablissement.

## Problèmes rencontrés

- **Première limite de débit trop large.** Installée à 11:28 UTC, elle pouvait toucher des passagers. Remplacée quelques minutes plus tard par une limite sur les seules routes internes refusées.
- **Essai « VPN coupé » faussé.** Le tunnel WireGuard de Windows était actif sur le PC : le conteneur d'essai est passé par lui, ce que montre le compteur de ce pair. Depuis le serveur, hors VPN, l'adresse privée ne répond pas.
- **Balayage des ports.** Deux premiers passages trop rapides : moins de 30 % des demandes arrivaient au serveur, ce qu'a montré la capture faite sur le serveur. Le troisième, plus lent, en fait arriver 95 %.
- **`Test-Automatiques.ps1`** demande PowerShell 7, absent du PC ce jour-là. Les mêmes étapes ont été lancées à la main.
- **En-tête géant** : une fois, le serveur a fermé la connexion sans réponse. Le contrôle accepte maintenant ce cas.

## Ce qui n'a pas été contrôlé

- Résistance à un déni de service et force brute SSH.
- L'autre site du serveur, en pause.
- Les comptes OVH, GitHub et ntfy, le téléphone et la sécurité générale du PC.
- L'essai complet « VPN coupé », à refaire avec le tunnel Windows désactivé.
- Les failles inconnues des outils utilisés.

## Prochaine étape

Décider des constats ouverts : 4, 5, 13, 14 et 18.
