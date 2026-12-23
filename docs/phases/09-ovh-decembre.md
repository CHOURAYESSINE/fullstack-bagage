# Phase 9 — Nouveau serveur OVH

Date : 23 décembre 2026.

## Objectif

Installer la version finale sur `vps-4143f12d.vps.ovh.ca`, refaire les essais depuis Internet et reprendre les captures. Le serveur hébergeait déjà un autre site : il est sauvegardé et mis en pause, sans suppression.

## Fichiers

- `scripts/Deploy-Vps.sh` : `Deploy-Ovh.sh` avec l'adresse du serveur en paramètre et un contrôle de la présence des images dans le cluster.
- `scripts/Prepare-Ovh.py`, `Renew-Ovh-Tls.sh`, `Monitor-Ovh.sh` : adresse en paramètre.
- `scripts/Test-Ovh-Internet.py` : un port est déclaré sans service si aucune réponse applicative n'arrive, avec le port 443 comme témoin.
- `scripts/Inspect-Ovh.py` : tous les contrôles sont exécutés, même après un échec.
- `scripts/Test-Ovh-Ports-Ipv6.py` : ports du serveur vus en IPv6.
- Un script gardé hors du dépôt arrête les minuteries et ce projet, puis relance le site mis en pause.
- `scripts/Configure-Ovh-Maintenance.sh` : pare-feu, sauvegarde quotidienne, supervision et SSH par clé.

## Commandes sur le serveur

```bash
sudo certbot certonly --standalone --non-interactive --agree-tos --register-unsafely-without-email -d vps-4143f12d.vps.ovh.ca
cd /opt/fullstack-bagage
sudo env BAGAGE_HOTE=vps-4143f12d.vps.ovh.ca BAGAGE_IP=15.235.254.86 bash scripts/Deploy-Vps.sh
```

## Résultats du premier passage, 02:08

| Essai | OK | Échec |
|---|---:|---:|
| Recette métier par le VPN | 49 | 0 |
| Accès par VPN / sans VPN / rétabli | 11 / 16 / 6 | 0 |
| Sauvegarde et restauration | 10 | 0 |
| Persistance après remplacement du pod de base | 2 | 0 |
| Supervision | 7 | 0 |
| Ports en IPv6, sans VPN | 9 | 0 |
| Infrastructure | 23 | 3 |
| **Total** | **133** | **3** |

Les trois échecs étaient des réglages non appliqués sur ce serveur : connexion SSH par mot de passe encore possible, sauvegarde quotidienne non programmée, pare-feu `ufw` inactif. `Inspect-Ovh.py` exécute maintenant tous ses contrôles et se termine en erreur s'il reste un échec. Une sauvegarde chiffrée a été copiée sur le PC, déchiffrée et lue.

Preuve : [phase-08-ovh.txt](../preuves/phase-08-ovh.txt). Captures : [ovh-2026-12](../captures/ovh-2026-12/README.md).

## Correction des trois échecs, 02:20 à 02:22

| Échec | Correction |
|---|---|
| Pare-feu `ufw` inactif | Entrées refusées sauf 22, 80 et 443 en TCP et 52820 en UDP, en IPv4 et IPv6 |
| Mot de passe SSH accepté | `/etc/ssh/sshd_config.d/00-bagage.conf`, lu avant `50-cloud-init.conf` ; root interdit |
| Sauvegarde non programmée | Sauvegarde chiffrée chaque jour à 02:15 UTC, supervision toutes les cinq minutes |

Pour le pare-feu et SSH, un retour arrière automatique était programmé à dix minutes. Il a été annulé après une nouvelle connexion par clé réussie.

```bash
sudo install -d -m 700 /etc/bagage
sudo install -m 644 /opt/fullstack-bagage/outils/sauvegarde.crt /etc/bagage/sauvegarde.crt
sudo bash /opt/fullstack-bagage/scripts/Configure-Ovh-Maintenance.sh
sudo python3 /opt/fullstack-bagage/scripts/Inspect-Ovh.py
```

| Essai refait après correction | OK | Échec |
|---|---:|---:|
| Infrastructure | 26 | 0 |
| Accès par VPN / sans VPN / rétabli | 11 / 16 / 6 | 0 |
| Ports en IPv6, sans VPN | 9 | 0 |
| Supervision | 7 | 0 |

La recette métier, la persistance et la restauration n'ont pas été refaites après ces réglages. La nouvelle sauvegarde a été déchiffrée sur le PC. Capture : [21](../captures/ovh-2026-12/21-infrastructure-apres-corrections.png).

## Problèmes rencontrés

- Ubuntu 26.04 limite `wg` avec AppArmor à `/etc/wireguard`. La configuration du pod y est maintenant montée ; la protection du serveur reste active.
- k3d a annoncé l'import de l'image publique alors qu'il avait échoué. Le script contrôle l'image et l'importe directement si elle manque.
- La connexion Internet du PC accepte les connexions TCP à la place des serveurs, même vers une adresse inexistante. Le premier essai sans VPN a donc échoué à tort ; l'essai vérifie désormais une vraie réponse, et `tcpdump` sur le serveur confirme les refus.

## Limites

État à la fin de la phase 9. Les alertes et le redémarrage du serveur ont ensuite été traités en [phase 10](10-alertes-charge-reprise.md).

- La mise à jour du certificat dans l'application est installée, mais pas encore essayée par un vrai renouvellement. Le certificat expire le 22 mars 2027.
- Une seule clé SSH est autorisée : sa perte oblige à passer par la console OVH.
- Les sauvegardes quotidiennes restent sur le serveur ; aucune copie automatique ailleurs, aucune adresse d'alerte configurée.
- Les ports publiés par Docker en IPv4 ne passent pas par les règles `ufw` : seuls 443/tcp et 52820/udp sont publiés.
- Script de reprise contrôlé pour la syntaxe et la présence des conteneurs, mais pas exécuté.
- Redémarrage du serveur et tunnel WireGuard Windows non testés sur ce serveur.

## Prochaine étape

Importer le nouveau profil VPN sur le PC de soutenance, puis relancer l'autre site après la soutenance.
