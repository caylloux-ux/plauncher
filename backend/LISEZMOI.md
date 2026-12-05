# PLauncher Online — backend (lot 1)

Non compilé/déployé par moi : testé uniquement en local (`npm test`, Node 22, SQLite à la place de D1).

## Déploiement (une fois)
```
npm i -g wrangler && wrangler login
wrangler d1 create plauncher            # copie l'id dans wrangler.toml
wrangler d1 execute plauncher --remote --file=migrations/0001_init.sql
wrangler secret put PEPPER              # longue chaîne aléatoire
wrangler secret put ADMIN_USERS         # {"TonPseudo":"SECRET_TOTP_BASE32"}  (ajoute ce secret dans ton appli d'authentification)
wrangler deploy
```
Crée d'abord ton compte normal avec le même pseudo que dans ADMIN_USERS, puis `POST /v1/admin/login` avec le code à 6 chiffres.

## Ce qui est fait et testé (49 + 35 tests)
Comptes (pseudo unique, mot de passe PBKDF2, multi-appareils, récupération par code, suppression), privé par défaut / public, abonnements et demandes, amis (abonnement mutuel), blocage, profils (compteurs), flux paginé avec visibilité vérifiée en SQL, likes, commentaires, limite 1 post/5 min côté serveur, modération Plume des posts, admin protégé (liste serveur + TOTP à usage unique + session 30 min + 403 uniforme), épingler, décider (supprimer / autoriser / bannir avec confirmation), bannissement (sessions révoquées, compte vidé, pseudo réservé), réautorisation, suppression de compte, journal d'audit, rapports, stats, nettoyage planifié, API de compatibilité au format de l'ancien relais.

## Pas encore fait
WebSocket / Durable Object (messages temps réel, présence, fermeture des connexions d'un banni), messages privés et groupes côté serveur, analyse des images, tout le client C# (panneau Online, écran de compte, onglets développeur), manifeste de mise à jour signé.

## Limites à connaître
- Ancien client : il n'accepte que des URL `script.google.com` (ligne ~7817). Il ne peut donc pas être pointé vers ce Worker ; la compatibilité passe par un envoi double du nouveau client (ancien relais + Worker). L'endpoint `/` du Worker reproduit le contrat pour cela.
- Plume est un moteur de règles contextuelles (FR/EN/ES/DE), pas un modèle d'IA. Mes tests (cas A à E et faux positifs) sont ceux que j'ai écrits : à confronter à de vrais messages avant toute confiance.
- Aucun bannissement automatique. Un EXE ne peut pas bloquer irrémédiablement : le refus est côté serveur.
