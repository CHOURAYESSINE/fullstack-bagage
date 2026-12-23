# Phase 11 — Automatisation et derniers essais

Date : 23 décembre 2026. Serveur : `vps-4143f12d.vps.ovh.ca`. PC : Windows 11.

## Objectif

Réduire les limites de la phase 10 sans matériel supplémentaire : copie automatique des sauvegardes, alerte si le serveur s'arrête complètement, charge en écriture, renouvellement du certificat et VPN natif sous Windows.

## Fichiers

- `scripts/Copier-Sauvegardes.ps1` : copie la dernière sauvegarde chiffrée, vérifie son empreinte SHA-256 et garde les 14 dernières. Ne déchiffre rien.
- `scripts/Surveiller-Depuis-PC.ps1` : vérifie le site ; alerte ntfy après deux échecs de suite, puis message de rétablissement.
- `scripts/Installer-Taches-PC.ps1` : installe ou retire les deux tâches planifiées.
- `scripts/Test-Charge-Ecritures.py` : charge en écriture sur une base jetable.
- `.github/workflows/ci.yml` : tests automatiques sur GitHub, à chaque envoi.
- `infra/kubernetes/render.py` : remplacement progressif du proxy public.

## Commandes

```powershell
# Tâches du PC, sans droits administrateur
powershell -ExecutionPolicy Bypass -File scripts\Installer-Taches-PC.ps1
powershell -ExecutionPolicy Bypass -File scripts\Installer-Taches-PC.ps1 -Supprimer

python scripts/Test-Charge-Ecritures.py
```

```bash
# Serveur : simulation avec le serveur d'essai de Let's Encrypt
sudo certbot renew --dry-run --run-deploy-hooks
```

Les copies et les journaux sont dans `work/sauvegardes-pc` et `work/surveillance-pc`, ignorés par Git. Pour lire une copie : `scripts/Open-Backup.sh`, puis supprimer la version déchiffrée.

**Si l'autre site du serveur est remis en marche, bagages s'arrête.** Lancer d'abord `Installer-Taches-PC.ps1 -Supprimer`, sinon le PC enverra une fausse alerte.

## Résultats

| Essai | OK | Échec |
|---|---:|---:|
| Copie automatique (second passage) | 6 | 0 |
| Alerte envoyée par le PC | 9 | 0 |
| Renouvellement simulé (troisième passage) | 6 | 0 |
| WireGuard natif sous Windows | 9 | 0 |

**Copie automatique.** Chaque jour à 09:00, ou dès que possible si le PC était éteint. La vraie tâche planifiée a copié une nouvelle sauvegarde ; un second passage ne crée pas de doublon ; avec un faux serveur, elle échoue sans toucher aux copies.

**Alerte depuis le PC.** Toutes les cinq minutes. Site arrêté 37 secondes : une seule alerte, puis le rétablissement. Les passages ont été déclenchés à la main, sans attendre cinq minutes. Si le PC n'a pas Internet, rien n'est conclu. Pendant l'essai de la capture 29, la supervision du serveur a aussi envoyé son alerte.

**Charge en écriture**, 15 secondes par palier, lectures et enregistrements mélangés :

| Utilisateurs simultanés | Requêtes | Échecs | Requêtes/s | Médiane | 95 % sous |
|---:|---:|---:|---:|---:|---:|
| 5 | 10147 | 0 | 676 | 7 ms | 12 ms |
| 20 | 18376 | 0 | 1224 | 15 ms | 29 ms |
| 50 | 20104 | 0 | 1338 | 34 ms | 67 ms |

9728 bagages enregistrés, tous retrouvés en base, avec des codes de suivi différents et exactement un événement initial chacun. **Ces chiffres concernent le PC, pas le serveur** : l'API est appelée directement dans Docker, sans VPN, HTTPS ni Nginx.

**Certificat.** La simulation réussit et le crochet recharge le certificat dans Kubernetes. Le vrai certificat n'a pas changé ; il est valable jusqu'au 22 mars 2027. Site en ligne pendant tout l'essai : 126 requêtes, 0 échec.

**WireGuard sous Windows.** Avec l'application officielle et un pair réservé au PC : interface agents, connexion et lecture protégée fonctionnent. Tunnel coupé, le même jeton encore valable n'obtient aucune réponse ; tunnel rétabli, il est accepté.

**Tests sur GitHub.** Branche `claude/project-thread-po929d`, sans changer `main`. Les trois tâches réussissent au premier envoi : API, interfaces et infrastructure. GitHub signale trois avertissements sur la version de Node.js utilisée par ses propres actions, sans effet sur les tests. [Première exécution](https://github.com/CHOURAYESSINE/fullstack-bagage/actions/runs/51228284783).

**Tâches du PC.** Retrait et réinstallation testés ; elles restent installées.

Preuve : [phase-11-automatisation.txt](../preuves/phase-11-automatisation.txt). Captures 28 à 33 : [ovh-2026-12](../captures/ovh-2026-12/README.md).

## Problèmes rencontrés

- Copie, premier passage : 3 OK et 3 échecs. La sauvegarde quotidienne du serveur est partie pendant l'essai, qui a donc trouvé un fichier de plus que prévu. L'essai a été relancé sans modification.
- Certificat, premier passage : le crochet coupait le site quelques secondes (11 requêtes perdues sur 26), car l'ancien pod s'arrêtait avant le démarrage du nouveau. Le remplacement est maintenant progressif. Il restait 1 échec sur 23 ; une attente de cinq secondes avant l'arrêt de l'ancien pod l'a supprimé sur le serveur. Au laboratoire local, 1 requête sur 1417 a encore échoué.

## Limites

- Les deux tâches ne tournent que si le PC est allumé et la session Windows ouverte.
- La copie utilise la clé SSH d'administration du PC.
- La charge en écriture n'a pas été mesurée sur le serveur, pour ne pas remplir sa base.
- Le vrai renouvellement aura lieu vers le 20 février 2027. Il demande le port 80 : il échouera si l'autre site l'occupe à ce moment.
- Un seul serveur : pas de haute disponibilité. Pas d'audit de sécurité indépendant.

## Prochaine étape

Après la soutenance, retirer les deux tâches du PC, puis relancer l'autre site.
