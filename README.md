# Gestion sécurisée des bagages aéroportuaires

Projet de démonstration : application de gestion des bagages et sécurisation de son infrastructure.

## Version finale — 23 décembre 2026

- **Application :** API .NET 10, deux interfaces Angular 22 (passagers et agents) et base PostgreSQL 16.
- **Rôles :** agent d'enregistrement, agent de tri, superviseur et administrateur. Le passager suit son bagage sans compte, par code ou QR code.
- **Infrastructure :** Kubernetes (k3s) sur un serveur OVH. Le suivi public est en HTTPS ; l'interface des agents n'est accessible que par le VPN WireGuard. PostgreSQL n'est pas exposé sur Internet.
- **Exploitation :** sauvegardes chiffrées, supervision, alertes et tests automatiques sur GitHub Actions.
- **Limites :** un seul serveur, donc pas de haute disponibilité. La sécurité a fait l'objet d'un contrôle interne, pas d'un audit indépendant.

Pour commencer : [rapport technique](docs/RAPPORT-PROJET.md) · [avancement](docs/AVANCEMENT.md) · [captures réelles](docs/captures/ovh-2026-12/README.md) · [dernière phase](docs/phases/13-mises-a-jour.md).

Exécuter les commandes depuis la racine du projet.

## Phases de décembre 2026

**Phase 12 — Contrôle de sécurité.** Le 23 décembre 2026 : contrôle interne avec un regard extérieur, assisté par un outil d'IA, pas un audit indépendant. 45 attaques et contrôles réussis sur une copie d'essai (11 échecs avant correction), 32 contrôles depuis Internet et 17 dans le serveur. Aucun constat de gravité élevée. Chaque visiteur a maintenant sa propre limite de débit. Voir [la phase 12](docs/phases/12-controle-securite.md).

**Phase 13 — Mises à jour.** Le 23 décembre 2026 : API en .NET 10, k3s v1.35.12, 79 paquets et noyau à jour, avec un seul redémarrage. Données inchangées et tous les contrôles rejoués sans échec. Voir [la phase 13](docs/phases/13-mises-a-jour.md).

**Phase 11 — Automatisation.** Le 23 décembre 2026 : sauvegardes copiées chaque jour sur le PC, alerte envoyée par le PC si le site ne répond plus, 9728 bagages enregistrés sans erreur sur une base d'essai du PC, renouvellement du certificat simulé sans coupure, VPN natif Windows validé. Voir [la phase 11](docs/phases/11-automatisation.md).

**Phase 10 — Alertes, charge et reprise.** Le 23 décembre 2026 : les tentatives d'accès hors VPN sont enregistrées et signalées, 50 utilisateurs simultanés en lecture sans échec, données restaurées à l'identique après une perte simulée, service revenu seul en 63 secondes après un redémarrage. Voir [la phase 10](docs/phases/10-alertes-charge-reprise.md).

**Phase 9 — Nouveau serveur OVH.** La version finale est installée le 23 décembre 2026 sur `vps-4143f12d.vps.ovh.ca` : 133 contrôles réussis et 3 échecs de réglage du serveur, corrigés ensuite (infrastructure : 26 sur 26), avec 22 captures réelles. Ce serveur remplace celui de la phase 5, qui n'est plus en ligne. Voir [la phase 9](docs/phases/09-ovh-decembre.md).

**Phase 7 — Correction des limites.** Gestion complète des comptes et des vols, recherche, reçu avec QR code, limitation par client, sauvegardes chiffrées, supervision et tests automatiques. Résultats : [guide de la phase 7](docs/phases/07-corrections-finales.md). La [phase 8](docs/phases/08-validation-finale.md) ajoute la réaffectation des bagages d'un vol annulé, les tests Angular et les validations Docker, VPN et Kubernetes de cette version.

## État au 2 octobre 2026 (historique)

Le serveur OVH décrit dans cette section n'est plus en ligne ; la phase 9 décrit le serveur actuel.

**Phase 5 — Hébergement OVH validé pour la soutenance.** WireGuard Internet direct, recette métier, ports sensibles, restauration et reprise après redémarrage vérifiés. **174 contrôles OVH réussis**, en plus des 281 du laboratoire, et **38 captures réelles** au total. Voir [le guide OVH et les accès privés](docs/phases/05-ovh-soutenance.md) et [l’avancement](docs/AVANCEMENT.md).

La phase 1 est validée en natif et sous Docker : 39 tests fonctionnels, 9 tests de sécurité, 14 contrôles Docker et 2 contrôles de persistance réussis. Les preuves et captures réelles sont conservées dans `docs/`.
La phase 2 Angular est également validée : 33 contrôles d'intégration et 21 vérifications dans le navigateur. La phase 3 est validée dans le laboratoire Docker : WireGuard, firewall et TLS, avec 40 contrôles réussis et trois captures réelles. La phase 4 Kubernetes est validée en laboratoire k3s avec 59 contrôles réussis. Le rapport technique est disponible dans docs/RAPPORT-PROJET.md.

Commencer par [le guide de phase 1](docs/phases/01-fondations.md) et [la validation Docker](docs/phases/01b-validation-docker.md). Docker écoute sur http://127.0.0.1:18080 ; Swagger est désactivé en Production.

## Démonstration Kubernetes — phase 4

Démarrage : `./scripts/Start-Phase04.ps1`. Validation : `./scripts/Test-Phase04.ps1`.
Public : https://localhost:15443 ; WireGuard : UDP 52820 sur loopback.
[Guide Kubernetes](docs/phases/04-kubernetes-rapport.md) · [Rapport technique](docs/RAPPORT-PROJET.md).
Le VPN Windows natif, les clients VMware et le suivi public HTTPS sont validés. PostgreSQL Windows 5432 et training_pfe 80/8080/5005 sont restreints à localhost. Le diagnostic direct domestique échoué est conservé ; la solution par relais UDP a ensuite passé 23 contrôles Internet. Voir [le complément 4f](docs/phases/04f-internet-relais.md).

## Démonstration Compose — phase 3 sécurisée

Exécuter `./scripts/Start-Phase03.ps1`, puis `./scripts/Test-Phase03.ps1`.
Public : https://localhost:14443 ; agents via WireGuard : https://10.77.0.1:8443.
L’autorité TLS locale n’est pas installée dans le magasin Windows. Le client HTTPS Windows la fournit explicitement. WireGuard Windows est installé, testé et arrêté après validation.
Voir [le guide réseau et les captures réelles](docs/phases/03-reseau-vpn-tls.md).

Les instructions HTTP ci-dessous sont historiques : leurs ports sont fermés en mode sécurisé. Ne pas lancer les anciens scripts pour valider la phase 3.

## Interfaces Angular — phase 2 (historique)

Dans PowerShell, depuis ce dossier : `./scripts/Start-Phase02.ps1`.

- Passagers : http://127.0.0.1:14200
- Agents : http://127.0.0.1:14201
- Validation : `./scripts/Test-Phase02.ps1`
- [Guide, résultats et neuf captures réelles](docs/phases/02-frontend.md)

Les comptes de démonstration sont générés par le test ; leurs identifiants sont
dans le fichier privé `work/phase-02-demo-secrets.json`. Ne pas le partager.
Le compte administrateur initial reste disponible avec les identifiants de `.env`.

## Démarrage Docker HTTP historique — phase 1

Démarrer Docker Desktop, puis exécuter `./scripts/Initialize-Docker.ps1`.
Diagnostic : http://127.0.0.1:18080/health/ready. Les commandes de test sont dans le guide 01b.

## Démarrage natif historique

Le port 5080 est actuellement réservé par Windows ; privilégier Docker sur 18080 sur ce poste.
Cette méthode demande aussi le SDK .NET 10. Il n'est pas installé sur ce poste ; Docker n'en a pas besoin.

Dans **PowerShell 7**, depuis ce dossier :

```powershell
dotnet tool restore
./scripts/Initialize-Local.ps1
./scripts/Start-Local.ps1 -Documentation
```

Laisser cette fenêtre ouverte. Swagger : http://127.0.0.1:5080/swagger/index.html

Dans une deuxième fenêtre PowerShell 7 :

```powershell
./scripts/Test-Phase01.ps1
```

La base dédiée utilise PostgreSQL 16 installé dans `C:\Program Files\PostgreSQL\16\bin`.
Elle écoute uniquement sur `127.0.0.1:55432`. L'API écoute sur `127.0.0.1:5080`.
Les secrets aléatoires sont dans `work/local-secrets.json`, ignorés par Git.
Ne pas les joindre au rapport. Le script d'initialisation ne réinitialise pas
une base existante et ne remplace pas les comptes existants.

Arrêter les services sans supprimer les données : `./scripts/Stop-Local.ps1`.

## Dossiers

| Dossier | Contenu |
|---|---|
| `back/Bagage.Api` | API .NET 10, modèles, authentification, migrations |
| `back/Bagage.Tests` | Tests automatiques de l'API sur une vraie base PostgreSQL |
| `database` | Schéma SQL et droits du compte applicatif |
| `front` | Deux applications Angular : public et agents, Dockerfiles et proxys |
| `scripts` | Initialisation, démarrage et tests reproductibles |
| `docs/phases` | Guides de réalisation |
| `docs/captures` | Images de véritables appels dans Swagger |
| `docs/preuves` | Résultats textuels de tests et de vérification |
| `work` | Base locale, journaux et secrets privés, non versionnés |

[Cahier des charges](docs/CAHIER-DES-CHARGES.md) ·
[Plan et décisions](docs/PLAN.md) ·
[Registre des captures](docs/captures/INDEX.md)




