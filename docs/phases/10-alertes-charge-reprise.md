# Phase 10 — Alertes, charge et reprise

Date : 23 décembre 2026. Serveur : `vps-4143f12d.vps.ovh.ca`.

## Objectif

Enregistrer les tentatives d'accès aux routes internes hors VPN et envoyer une alerte, puis tester les limites restantes : charge, perte du disque, redémarrage.

## Fichiers

- `infra/kubernetes/00-config.json` : le proxy public refuse (404) et journalise les routes internes, sans jeton ni identifiant.
- `scripts/Surveiller-Acces.py` : chaque minute, copie dans un journal privé et une alerte par heure au plus.
- `scripts/Monitor-Ovh.sh` : alerte quand l'état du service change.
- `scripts/Configure-Ovh-Maintenance.sh` : minuterie `bagage-acces`, journal en accès root, effacé après 30 jours.
- `scripts/Test-Charge.py`, `scripts/Test-PerteDisque.py`, `scripts/Inspect-Ovh.py` : essais.

L'alerte passe par ntfy, un service externe gratuit. Il reçoit le type d'alerte et un nombre, ou le nom du contrôle en échec ; jamais d'adresse IP, de compte ni de jeton. L'adresse du sujet est secrète : qui la connaît peut lire et envoyer des messages. Elle reste dans `/etc/bagage/maintenance.env` et dans `work`.

## Commandes

```bash
# Serveur : seule la configuration public-nginx a été appliquée
sudo docker exec k3d-bagage-server-0 kubectl -n bagage rollout restart deployment/public
sudo systemctl enable --now bagage-acces.timer
sudo python3 /opt/fullstack-bagage/scripts/Test-PerteDisque.py empreintes
sudo python3 /opt/fullstack-bagage/scripts/Inspect-Ovh.py
```

```powershell
# PC : essais des captures 22, 23, 24 et 26 ; ces scripts lisent des accès privés et restent dans work
python work/vps-2026-12/alerte.py
python work/vps-2026-12/charge.py
python work/vps-2026-12/reprise.py
python work/vps-2026-12/redemarrage.py
```

## Résultats

| Essai | OK | Échec |
|---|---:|---:|
| Alerte hors VPN (second passage) | 11 | 0 |
| Perte simulée du serveur | 14 | 0 |
| Infrastructure, avant et après redémarrage | 28 et 28 | 0 |
| État du serveur après redémarrage | 7 | 0 |
| VPN après redémarrage : actif / coupé / rétabli | 11 / 16 / 6 | 0 |

**Alerte de panne.** Avec l'API arrêtée, deux contrôles échouent et l'alerte arrive ; après la remise en route, le message de rétablissement arrive aussi.

**Charge**, lectures par le VPN depuis le PC, 15 secondes par palier :

| Utilisateurs simultanés | Requêtes | Échecs | Requêtes/s | Médiane | 95 % sous |
|---:|---:|---:|---:|---:|---:|
| 5 | 321 | 0 | 21 | 220 ms | 305 ms |
| 20 | 1274 | 0 | 84 | 224 ms | 277 ms |
| 50 | 2465 | 0 | 161 | 282 ms | 439 ms |

Processeur du serveur (2 cœurs) : 66 % au maximum, 37 % en moyenne. Les durées comprennent le trajet entre le PC et Singapour.

**Perte du disque.** La sauvegarde chiffrée, copiée sur le PC puis déchiffrée, a été restaurée dans une base neuve. Les cinq tables ont la même empreinte que sur le serveur. Données et API sont revenues en 10 secondes, sans compter la copie ni la location d'un nouveau serveur.

**Redémarrage.** Lancé une seule fois, à 01:55:36 UTC. Sans intervention, SSH répond après 32 s, le site public et l'interface interne après 61 s, le suivi avec la base après 63 s. Les données sont identiques. Le serveur a démarré sur le noyau 7.0.0-48, installé par une mise à jour qui attendait un redémarrage.

Preuve : [phase-10-alertes-charge-reprise.txt](../preuves/phase-10-alertes-charge-reprise.txt). Captures 22 à 26 : [ovh-2026-12](../captures/ovh-2026-12/README.md).

## Problèmes rencontrés

Le premier passage du test d'alerte a donné 8 OK et 3 échecs.

- Un échec venait du test : il lisait les bagages avec l'administrateur, qui n'en a pas le droit.
- Les deux autres venaient de ntfy, qui refusait les messages : quota quotidien atteint. Ce quota est compté par adresse, et le bloc IPv6 du serveur est partagé avec d'autres clients d'OVH. L'envoi se fait maintenant en IPv4. Les tentatives gardées en attente sont parties au passage suivant.

Le délai d'une heure a été remis à zéro à la main avant le second passage.

## Limites

- Un seul serveur : pas de haute disponibilité. Un redémarrage coupe le service environ une minute.
- La supervision du serveur s'arrête avec lui. Depuis la phase 11, le PC prévient aussi, quand il est allumé.
- Si le pod public redémarre, les tentatives de la dernière minute peuvent manquer au journal.
- ntfy est un service externe, sans garantie, limité à 250 messages par jour.
- Charge mesurée ici en lecture seule. L'écriture est mesurée en phase 11, sur le PC.
- Perte du disque simulée sur le PC. L'installation complète sur un autre serveur n'a pas été chronométrée.
- Copie automatique, renouvellement simulé et WireGuard Windows : voir la [phase 11](11-automatisation.md). Le vrai renouvellement n'a pas encore eu lieu.

## Prochaine étape

[Phase 11](11-automatisation.md).
