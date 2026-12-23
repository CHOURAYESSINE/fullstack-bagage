# Avancement du projet — 2 octobre 2026

**Phase 5 : hébergement OVH et WireGuard Internet direct validés pour la soutenance.** Le site public était disponible sur https://vps-8e16b3fe.vps.ovh.net, qui n'est plus en ligne (voir la phase 9). Les phases 0 à 4 sont réalisées ; la phase 5 ajoute 174 contrôles réussis sur le VPS distant, soit **455 contrôles/observations au total et 38 captures réelles**. Recette métier, ports sensibles, restauration et redémarrage réel sont vérifiés. Le trajet direct du routeur domestique reste un diagnostic historique distinct ; le VPS n'en dépend pas.

| Ordre | Phase / étape | Niveau atteint |
|---|---|---|
| 1 | 0 — Cadrage | Cahier des charges et décisions réalisés |
| 2 | 1 — Fondations | API, PostgreSQL, JWT/RBAC, historique et Docker validés |
| 3 | 2 — Interfaces | Angular public/agents et intégration validés |
| 4 | 3 — Sécurité réseau | VPN, segmentation et TLS Compose validés |
| 5 | 4 — Kubernetes | Déploiement, policies, scan Docker et persistance validés, suite rejouée |
| 6 | 4b — Clients réels | Windows natif et VMware validés ; mêmes JWT après coupure/rétablissement |
| 7 | 4c — Métier final | Quatre rôles, cycle complet, anomalies et sécurité de connexion validés |
| 8 | 4c — Restauration | Sauvegarde privée restaurée dans une base séparée, cinq tables et droits vérifiés |
| 9 | 4c — Durcissement | Pods prêts/non-root, restrictions, services privés et droits DB vérifiés |
| 10 | 4c — Internet public | Suivi et refus des routes privées validés via URL temporaire, tunnel arrêté |
| 11 | 4c — Preuves et rapport | Guides, captures originales, bilan et dossier partageable finalisés |
| 12 | 4d — Nouvelle VM Ubuntu | ISO vérifiée, installation autonome, sous-réseau NAT distinct, 32 nouveaux contrôles réussis et trois captures réelles |
| 13 | 4e — Seconde VM et ports partagés | Quatre ports locaux fermés au réseau ; 12 contrôles VPN local supplémentaires réussis |
| 14 | 4e — Internet direct domestique | Deux sorties distinctes ; scans échoués et aucun UDP direct reçu ; diagnostics conservés |
| 15 | 4f — Internet via relais UDP | 23 nouveaux contrôles réussis : handshake, accès privé, JWT, coupure, pair inconnu et exposition du site public |
| 16 | 5 — Hébergement OVH | HTTPS reconnu, VPN direct, recette métier, scans, sauvegarde/restauration et redémarrage validés |
| 17 | Soutenance | Accès Windows prêt, trois comptes fictifs, guides et captures ; conserver le VPS pendant la présentation |

La phase 4 et ses compléments totalisent **281 contrôles et observations réussis** : 108 initiaux, 102 de recette finale, 32 sur la première VM dédiée, 16 de ports/VPN local et 23 Internet via relais. Les diagnostics échoués et les rejeux ne sont pas comptés comme nouveaux succès. Ce total ne mesure ni une couverture de code ni un niveau de sécurité absolu.

**Phase 7 — 22 décembre 2026.** Les limites restantes de l'application sont corrigées et testées hors du poste : 46 tests automatiques, 31 contrôles dans le navigateur et la recette de 49 contrôles rejouée. Voir [la phase 7](phases/07-corrections-finales.md). Le VPS OVH n'est plus en ligne.

**Phase 8 — 22 décembre 2026.** Réaffectation des bagages d'un vol annulé, tests unitaires Angular, et validations Docker, VPN et Kubernetes rejouées avec la version finale dans un environnement Linux. L'exécution sous Windows est faite le 23 décembre. Voir [la phase 8](phases/08-validation-finale.md).

**Phase 9 — Nouveau serveur OVH.** La version finale est installée le 23 décembre 2026 sur `vps-4143f12d.vps.ovh.ca` : 133 contrôles réussis et 3 échecs de réglage du serveur, corrigés ensuite (infrastructure : 26 sur 26), avec 22 captures réelles. Ce serveur remplace celui de la phase 5, qui n'est plus en ligne. Voir [la phase 9](phases/09-ovh-decembre.md).

**Phase 10 — Alertes, charge et reprise.** Le 23 décembre 2026 : les tentatives d'accès hors VPN sont enregistrées et signalées, 50 utilisateurs simultanés en lecture sans échec, données restaurées à l'identique après une perte simulée, service revenu seul en 63 secondes après un redémarrage. Voir [la phase 10](phases/10-alertes-charge-reprise.md).

**Phase 11 — Automatisation.** Le 23 décembre 2026 : sauvegardes copiées chaque jour sur le PC, alerte envoyée par le PC si le site ne répond plus, 9728 bagages enregistrés sans erreur sur une base d'essai du PC, renouvellement du certificat simulé sans coupure, VPN natif Windows validé. Voir [la phase 11](phases/11-automatisation.md).

**Phase 12 — Contrôle de sécurité.** Le 23 décembre 2026 : contrôle interne avec un regard extérieur, assisté par un outil d'IA, pas un audit indépendant. 45 attaques et contrôles réussis sur une copie d'essai (11 échecs avant correction), 32 contrôles depuis Internet et 17 dans le serveur. Aucun constat de gravité élevée. Chaque visiteur a maintenant sa propre limite de débit. Voir [la phase 12](phases/12-controle-securite.md).

**Phase 13 — Mises à jour.** Le 23 décembre 2026 : API en .NET 10, car .NET 8 n'est plus maintenu, k3s v1.35.12, 79 paquets et noyau à jour, avec un seul redémarrage. Données inchangées et tous les contrôles rejoués sans échec. Voir [la phase 13](phases/13-mises-a-jour.md).

## Exigences du cahier des charges

| Exigence | Réalisation / validation |
|---|---|
| Tracking sans compte ni donnée personnelle | Interfaces, HTTP, VMware et Internet public |
| Quatre rôles, administration dédiée | API, UI, recette Kubernetes avec refus des actions interdites |
| Cycle, perte, anomalies, traçabilité | 49 contrôles métier finaux et deux observations des journaux |
| Mots de passe hashés, JWT vérifié | API et suites sécurité ; paquets audités |
| Interface agents et API privée hors VPN | Refus réseau Docker/Kubernetes, Windows et VMware ; contrôle Angular complémentaire |
| PostgreSQL privé et compte limité | ClusterIP, policies, privilèges et absence de publication par ce projet |
| Conteneurs et Kubernetes | Compose, Deployments, StatefulSet, Jobs, Secrets et ConfigMaps |
| Persistance et sauvegarde | Remplacement du pod et restauration logique indépendante |
| Rapport et captures réelles | Guides par phase, 38 captures PNG/JPEG originales dans docs/captures |

## Ce qui reste réellement non validé

1. Trajet direct domestique : les scans WAN ont accepté une connexion sur 8080 ou 80 selon la sonde, répondant non identifié ; aucun UDP direct reçu. WireGuard Internet fonctionne maintenant via relais UDP public. Le contrôle des points d’entrée alloués au projet est réussi ; aucun scan global de l’infrastructure partagée des fournisseurs n’est revendiqué.
2. Les ports connus du poste partagé (80, 5432, 8080, 5005) sont maintenant limités à localhost ; leur fermeture depuis la VM sur l’adresse LAN est validée. Cela ne constitue pas un scan exhaustif de tous les ports et interfaces du poste, ni la fermeture du port 8080 observé sur l’adresse publique.
3. Niveau production : haute disponibilité, reprise après perte du nœud, transfert de sauvegardes hors site automatique, supervision/alertes continues et audit indépendant. Une sauvegarde quotidienne privée OVH et une copie manuelle vérifiée sur le PC sont maintenant disponibles.

Mise à jour du 23 décembre : alertes, charge et reprise après perte du disque sont testées en phase 10. La copie automatique hors du serveur est faite en phase 11, vers le PC. La haute disponibilité et l'audit indépendant restent à faire.

Ces limites ne sont pas annoncées comme des tests réussis. Le projet de stage de démonstration peut être présenté avec ce périmètre explicite.

## Lire et reproduire

- [Phase 5 — Hébergement OVH, validation et guide de soutenance](phases/05-ovh-soutenance.md). Serveur distant déployé et testé ; 174 contrôles réussis, sans compter les rejeux.

- [Guide final avec commandes dans l'ordre](phases/04c-recette-finale.md)
- [Nouvelle VM depuis votre ISO et tests exécutés](phases/04d-vm-externe.md)
- [Seconde VM, ports partagés et diagnostic Internet mobile](phases/04e-mobile-ports.md)
- [Solution WireGuard Internet via relais UDP et tests réussis](phases/04f-internet-relais.md)
- [Rapport technique](RAPPORT-PROJET.md)
- [Windows et VMware](phases/04b-windows-vm.md)
- [Bilan final JSON](preuves/recette-bilan.json)

Travailler uniquement dans `C:\Users\User\Desktop\fullstack-bagage`. Ne pas lancer les anciens environnements HTTP pour la démonstration sécurisée. Ne jamais joindre work, .env, kubeconfig, archive de sauvegarde ou profils privés au rapport.
