package com.plauncher.mobile

import android.content.Context

// FR / EN. The app is written in French; English is applied when a text is displayed.
object Lang {
    var en = false
    private var sp: android.content.SharedPreferences? = null

    fun init(c: Context) {
        sp = c.getSharedPreferences("pl", Context.MODE_PRIVATE)
        val v = sp?.getString("lang", "") ?: ""
        en = if (v.isEmpty()) java.util.Locale.getDefault().language == "en" else v == "en"
    }
    fun chosen(): Boolean = (sp?.getString("lang", "") ?: "").isNotEmpty()
    fun set(e: Boolean) {
        en = e
        sp?.edit()?.putString("lang", if (e) "en" else "fr")?.apply()
        cache.clear()
    }

    private val cache = HashMap<String, String>()

    fun t(s: String): String {
        if (!en || s.isEmpty() || s.length > 3000) return s
        cache[s]?.let { return it }
        val r = conv(s)
        if (cache.size > 2000) cache.clear()
        cache[s] = r
        return r
    }

    private fun conv(s: String): String {
        val e = exact(s)
        if (e != null) return e
        if (s.contains("\n")) {
            return s.split("\n").joinToString("\n") { line -> if (line.isEmpty()) line else conv(line) }
        }
        for (sep in arrayOf("  ·  ", " · ")) {
            if (s.contains(sep)) {
                val parts = s.split(sep)
                val out = parts.map { exact(it) ?: it }
                if (out != parts) return out.joinToString(sep)
            }
        }
        return s
    }

    private fun exact(s: String): String? {
        map[s]?.let { return it }
        for (r in rules) {
            val m = r.first.matchEntire(s) ?: continue
            var o = r.second
            for (i in 1 until m.groupValues.size) {
                val g = m.groupValues[i]
                o = o.replace("$" + i, map[g] ?: g)
            }
            return o
        }
        return null
    }

    private val rules: List<Pair<Regex, String>> = listOf(
        Regex("(\\d+) / (\\d+) jeux · tri : (.*)") to "$1 / $2 games · sort: $3",
        Regex("Tri : (.*)") to "Sort: $1",
        Regex("(\\d+ h \\d+ min|\\d+ min) de jeu au total") to "$1 played in total",
        Regex("(\\d+ h \\d+ min|\\d+ min) de jeu") to "$1 played",
        Regex("(\\d+) jeux · (.+) cette semaine · série (\\d+) j · succès (.+)") to "$1 games · $2 this week · streak $3 d · achievements $4",
        Regex("(\\d+) jeux") to "$1 games",
        Regex("(\\d+) jeu") to "$1 game",
        Regex("(\\d+) lancements") to "$1 launches",
        Regex("(.*) · RAM (.*) Mo · CPU (.*) %") to "$1 · RAM $2 MB · CPU $3 %",
        Regex("(\\d+) / (\\d+) succès débloqués") to "$1 / $2 achievements unlocked",
        Regex("Synchronisé via internet à (.*)") to "Synced via internet at $1",
        Regex("Synchronisé à (.*)") to "Synced at $1",
        Regex("Lié à (.*)") to "Linked to $1",
        Regex("(.*) ou (.*) : (\\d+)") to "$1 or $2 : $3",
        Regex("Mise à jour prête \\(build (\\d+)\\) : toucher pour installer") to "Update ready (build $1): tap to install",
        Regex("Mise à jour disponible \\(build (\\d+)\\) : toucher pour télécharger") to "Update available (build $1): tap to download",
        Regex("PLauncher Android (.*) \\(build (\\d+)\\) · protocole 1") to "PLauncher Android $1 (build $2) · protocol 1",
        Regex("Quitter « (.*) » \\?") to "Leave “$1”?",
        Regex("Groupe (\\d+)") to "Group $1",
        Regex("Code copié : (.*)") to "Code copied: $1",
        Regex("Stats : (.*)") to "Stats: $1",
        Regex(" ?· envoi…") to " · sending…",
        Regex("Messages \\((\\d+)\\)") to "Messages ($1)",
        Regex("Photo (\\d+)/(\\d+)") to "Photo $1/$2",
        Regex("Lien : (.*)") to "Link: $1",
        Regex("J'aime  (\\d+)") to "Like  $1",
        Regex("Commentaires  (\\d+)") to "Comments  $1",
        Regex("(\\d+) pts") to "$1 pts",
        Regex("Demande envoyée pour « (.*) » : en attente de validation\\.") to "Request sent for “$1”: waiting for approval.",
        Regex("Compte validé : (.*)") to "Account approved: $1",
        Regex("Toi : (.*)") to "You: $1",
        Regex("(\\d+) abonnés  ·  (\\d+) abonnements  ·  (\\d+) posts") to "$1 followers  ·  $2 following  ·  $3 posts",
        Regex("Points : (.*)") to "Points: $1",
        Regex("Speedrun  ·  (.*)") to "Speedrun  ·  $1",
        Regex("(\\d+) points") to "$1 points",
        Regex("Ouvrir  (\\d+)") to "Open  $1",
        Regex("Rareté : (.*)") to "Rarity: $1",
        Regex("Déjà possédé : (\\d+) points rendus\\.") to "Already owned: $1 points refunded.",
        Regex("erreur (\\d+)") to "error $1",
        Regex("Erreur : (.*)") to "Error: $1",
        Regex("(.*)  ·  épinglé") to "$1  ·  pinned",
        Regex("Récupération…") to "Recovering…"
    )

    private val map: Map<String, String> = hashMapOf(
        "Téléphone" to "Phone", "Accueil" to "Home", "Synchronisation…" to "Syncing…", "Bibliothèque" to "Library",
        "PC non joignable en local : demande via internet (jusqu'à 3 min)…" to "PC not reachable locally: asking via internet (up to 3 min)…",
        "PC injoignable (même Wi-Fi ? PLauncher ouvert sur le PC ?)" to "PC unreachable (same Wi-Fi? PLauncher open on the PC?)",
        "PC injoignable : modification gardée, envoyée plus tard" to "PC unreachable: change kept, will be sent later",
        "Aucun PC lié" to "No PC linked",
        "Sur le PC : Réglages > Lier un téléphone. Puis scanne le QR code ici pour recevoir ta bibliothèque, tes icônes, tes succès et ton fond." to "On the PC: Settings > Link a phone. Then scan the QR code here to receive your library, icons, achievements and background.",
        "Lier mon PC" to "Link my PC", "Récemment joués" to "Recently played", "Les plus joués" to "Most played",
        "La bibliothèque du PC est vide." to "The PC library is empty.", "Rechercher un jeu" to "Search a game",
        "Récents" to "Recent", "Plus joués" to "Most played", "A–Z" to "A–Z", "★ Favoris" to "★ Favorites",
        "Plateforme non définie" to "Platform not set", "Léger" to "Light", "Trop élevé" to "Too high",
        "★ Favori" to "★ Favorite", "☆ Mettre en favori" to "☆ Add to favorites",
        "Mets PLauncher à jour sur le PC pour modifier" to "Update PLauncher on the PC to edit",
        "Modification impossible : lie ton PC, ou mets PLauncher à jour sur le PC." to "Can't edit: link your PC, or update PLauncher on the PC.",
        "+ Tag" to "+ Tag", "Ex : finir l'histoire, niveau 50…" to "E.g. finish the story, level 50…",
        "Écris d'abord un objectif" to "Write a goal first", "Une note sur ce jeu…" to "A note about this game…",
        "Les modifications sont envoyées au PC automatiquement." to "Changes are sent to the PC automatically.",
        "Nouveau tag" to "New tag", "Ajouter un tag" to "Add a tag", "Ajouter" to "Add", "Annuler" to "Cancel",
        "8 tags maximum" to "8 tags maximum",
        "Succès indisponibles : mets PLauncher à jour sur le PC." to "Achievements unavailable: update PLauncher on the PC.",
        "Réglages" to "Settings", "Lien avec le PC" to "Link with the PC",
        "Lié au PC (par internet uniquement)" to "Linked to the PC (internet only)",
        "Pas encore synchronisé" to "Not synced yet",
        "Synchroniser maintenant" to "Sync now",
        "Sur le PC : Réglages > Lier un téléphone. Puis scanne le QR code ici." to "On the PC: Settings > Link a phone. Then scan the QR code here.",
        "Scanner le QR code du PC" to "Scan the PC's QR code", "Délier ce PC" to "Unlink this PC",
        "Image de fond" to "Background image",
        "Comme sur le PC : l'image choisie ici est aussi envoyée au PC, et celle du PC arrive ici à la synchronisation." to "Like on the PC: the image chosen here is also sent to the PC, and the PC's image arrives here when syncing.",
        "Choisir une image" to "Choose an image", "Retirer l'image de fond" to "Remove background image",
        "Pseudo dans les messages" to "Name in messages", "Pseudo" to "Username", "Enregistrer le pseudo" to "Save name",
        "Pseudo enregistré" to "Name saved", "Application" to "App", "Langue" to "Language",
        "Rechercher une mise à jour" to "Check for updates", "Recherche…" to "Checking…",
        "Scanne le QR code de PLauncher (PC)" to "Scan PLauncher's QR code (PC)",
        "Aucune application de galerie trouvée" to "No gallery app found", "Image illisible" to "Unreadable image",
        "Fond appliqué" to "Background applied", "Fond appliqué sur le téléphone et le PC" to "Background applied on phone and PC",
        "Fond appliqué ici, envoyé au PC à la prochaine synchro" to "Background applied here, sent to the PC at next sync",
        "PC lié" to "PC linked", "QR code non reconnu" to "QR code not recognized",
        "Téléchargement…" to "Downloading…", "Téléchargement impossible" to "Download failed",
        "Aucun groupe. Rejoins-en un avec un code, ou crée-le." to "No group. Join one with a code, or create one.",
        "L'historique local de ce groupe sera effacé sur ce téléphone." to "This group's local history will be erased on this phone.",
        "Quitter" to "Leave", "Rejoindre un groupe" to "Join a group", "Code invalide" to "Invalid code",
        "Déjà dans ce groupe" to "Already in this group", "Nouveau groupe" to "New group", "Groupe créé" to "Group created",
        "Envoie-le à tes amis." to "Send it to your friends.", "Appui long sur un groupe pour le quitter." to "Long-press a group to leave it.",
        "Code copié" to "Code copied", "Carte de stats" to "Stats card",
        "Hors ligne : nouvel essai bientôt" to "Offline: retrying soon",
        // Online
        "Serveur injoignable. Vérifie ta connexion." to "Server unreachable. Check your connection.",
        "Pas assez de points." to "Not enough points.", "Publie au moins un post pour débloquer ça." to "Publish at least one post to unlock this.",
        "Tu possèdes déjà cet objet." to "You already own this item.", "Trop de requêtes, patiente un peu." to "Too many requests, please wait a bit.",
        "Pseudo ou mot de passe incorrect." to "Incorrect username or password.", "Ce compte est banni de l'Online." to "This account is banned from Online.",
        "Ce pseudo est déjà utilisé." to "This username is already taken.", "Ce pseudo est réservé." to "This username is reserved.",
        "Pseudo invalide (3 à 20 caractères : lettres, chiffres, . _ -)." to "Invalid username (3 to 20 characters: letters, digits, . _ -).",
        "Mot de passe trop court (8 caractères minimum)." to "Password too short (8 characters minimum).",
        "Un seul compte est autorisé sur cet appareil." to "Only one account is allowed on this device.",
        "Une publication toutes les 5 minutes." to "One post every 5 minutes.", "Session expirée : reconnecte-toi." to "Session expired: log in again.",
        "Tu ne peux pas écrire à cette personne." to "You can't write to this person.", "Message refusé." to "Message refused.",
        "Image trop lourde." to "Image too large.", "3 photos par jour maximum." to "3 photos per day maximum.",
        "Une photo par heure maximum." to "One photo per hour maximum.", "Une seule photo de profil par jour." to "Only one profile photo per day.",
        "Pseudo speedrun.com invalide." to "Invalid speedrun.com username.", "Aucun compte speedrun.com avec ce pseudo." to "No speedrun.com account with this username.",
        "speedrun.com est injoignable." to "speedrun.com is unreachable.", "Ce compte speedrun.com est déjà lié." to "This speedrun.com account is already linked.",
        "Lien refusé (https uniquement)." to "Link refused (https only).", "Avertissement à accepter." to "Warning to accept.",
        "Mets à jour l'application." to "Update the app.", "Action non autorisée." to "Action not allowed.",
        "Galactique" to "Galactic", "Galactique Red" to "Galactic Red", "Galactique White" to "Galactic White",
        "Argent" to "Silver", "Or" to "Gold", "Starlight Galactic" to "Starlight Galactic",
        "Coffres" to "Chests", "Couleurs de texte" to "Text colors", "Anneaux de photo" to "Photo rings",
        "Cadres de profil" to "Profile frames", "Bulles" to "Bubbles", "Cadres d'icônes" to "Icon frames", "Titres" to "Titles", "Icônes de jeux" to "Game icons",
        "Curieux" to "Curious", "Joueur" to "Player", "Explorateur" to "Explorer", "Collectionneur" to "Collector", "Stratège" to "Strategist",
        "Noctambule" to "Night owl", "Légende" to "Legend", "Maître des sections" to "Section master",
        "Coffre en bois" to "Wooden chest", "Coffre de fer" to "Iron chest", "Coffre doré" to "Golden chest", "Coffre de cristal" to "Crystal chest", "Coffre cosmique" to "Cosmic chest",
        "Texte" to "Text", "Anneau" to "Ring", "Cadre de profil" to "Profile frame", "Cadre d'icône" to "Icon frame", "Titre" to "Title",
        "Avertissement : PLauncher n'héberge, ne distribue et ne vérifie aucun mod ni aucun fichier. Les publications, images et liens appartiennent à leurs auteurs, seuls responsables de leur contenu et du respect des droits d'auteur et des conditions d'utilisation des jeux concernés. PLauncher n'est affilié à aucun éditeur de jeux. Télécharge et installe un mod à tes propres risques : il peut être contraire aux règles d'un jeu (sanctions possibles, bannissement en ligne) ou contenir des programmes dangereux. Ne partage jamais de fichiers piratés ou protégés. Pour signaler un contenu, contacte l'administrateur." to
            "Warning: PLauncher does not host, distribute or verify any mod or file. Posts, images and links belong to their authors, who are solely responsible for their content and for respecting copyright and the terms of use of the games concerned. PLauncher is not affiliated with any game publisher. Download and install a mod at your own risk: it may break a game's rules (possible sanctions, online ban) or contain dangerous programs. Never share pirated or protected files. To report content, contact the administrator.",
        "à l'instant" to "just now", "Connecte-toi avec ton pseudo et ton mot de passe PLauncher (les mêmes que sur PC)." to "Log in with your PLauncher username and password (same as on PC).",
        "Mot de passe" to "Password", "Code de secours" to "Recovery code", "Se connecter" to "Log in", "Créer un compte" to "Create account",
        "Politique de modération Online" to "Online moderation policy",
        "• Les publications sont analysées avant d'être affichées ; celles jugées problématiques sont examinées par l'équipe." to "• Posts are analyzed before being shown; those judged problematic are reviewed by the team.",
        "• Un appareil = un compte. Un compte banni perd l'accès à l'Online et son pseudo est réservé." to "• One device = one account. A banned account loses access to Online and its username is reserved.",
        "• Les nouveaux comptes sont privés par défaut." to "• New accounts are private by default.",
        "Accepter pour créer le compte ?" to "Accept to create the account?", "Accepter" to "Accept",
        "Mot de passe oublié ?" to "Forgot password?", "Récupérer mon compte" to "Recover my account",
        "Mets le nouveau mot de passe dans le champ du haut." to "Put the new password in the top field.",
        "Pseudo et mot de passe requis." to "Username and password required.", "Connexion…" to "Logging in…",
        "Note ce code : il sert à récupérer ton compte si tu oublies ton mot de passe." to "Write this code down: it recovers your account if you forget your password.",
        "J'ai noté le code" to "I wrote the code down",
        "Mods de la communauté" to "Community mods", "Créations, captures et liens des moddeurs." to "Creations, screenshots and links from modders.",
        "Aucune publication pour l'instant." to "No posts yet.", "Charger plus" to "Load more",
        "Écris une publication (2000 caractères max)" to "Write a post (2000 characters max)",
        "Lien du mod (https://...) - facultatif" to "Mod link (https://...) - optional",
        "Écris quelque chose." to "Write something.", "Avertissement - Mods" to "Warning - Mods", "Je confirme" to "I confirm",
        "PLauncher n'héberge, ne vérifie et ne distribue aucun mod ni fichier. Tu es seul responsable du contenu et du lien (droits d'auteur, conditions des jeux concernés). N'envoie jamais de fichiers piratés ou protégés." to "PLauncher does not host, verify or distribute any mod or file. You alone are responsible for the content and the link (copyright, terms of the games concerned). Never send pirated or protected files.",
        "Tu confirmes ?" to "Do you confirm?",
        "Publication…" to "Publishing…", "Ta publication est en cours de vérification." to "Your post is being reviewed.", "Publié." to "Published.",
        "Lien externe non vérifié. Ouvre-le à tes risques." to "Unverified external link. Open it at your own risk.",
        "Chargement…" to "Loading…", "Écrire un commentaire" to "Write a comment",
        "Tu vas quitter PLauncher pour ouvrir un lien externe :" to "You are about to leave PLauncher to open an external link:",
        "PLauncher ne vérifie pas ce lien ni les fichiers qu'il contient et n'est pas responsable de son contenu. Un mod peut être contraire aux règles d'un jeu ou contenir des programmes dangereux : continue à tes propres risques." to "PLauncher does not verify this link or the files it contains and is not responsible for its content. A mod may break a game's rules or contain dangerous programs: continue at your own risk.",
        "Ouvrir le lien ?" to "Open the link?", "Lien externe" to "External link", "Ouvrir" to "Open",
        "Image illisible." to "Unreadable image.", "Photo mise à jour. Elle s'actualisera dans quelques instants." to "Photo updated. It will refresh in a few moments.",
        "⏱ Speedrun" to "⏱ Speedrun", "Le classement de la communauté, avec les temps de speedrun.com." to "The community ranking, with speedrun.com times.",
        "Mon compte" to "My account", "Chargement du classement…" to "Loading ranking…", "Données illisibles." to "Unreadable data.",
        "Aucun speedrunner validé pour l'instant. Lie ton compte speedrun.com dans « Mon compte »." to "No approved speedrunner yet. Link your speedrun.com account in “My account”.",
        "Score : 100 pts pour une 1re place mondiale, moins ensuite." to "Score: 100 pts for a world #1, less after that.",
        "Ton compte speedrun.com" to "Your speedrun.com account",
        "Entre ton pseudo speedrun.com. Après validation par l'équipe, tes records apparaissent ici et sur ton profil." to "Enter your speedrun.com username. After the team approves it, your records appear here and on your profile.",
        "Pseudo speedrun.com" to "speedrun.com username", "Annuler la demande" to "Cancel request", "Actualiser mes temps" to "Refresh my times",
        "Déjà à jour (toutes les 30 minutes)." to "Already up to date (every 30 minutes).", "Tes temps sont à jour." to "Your times are up to date.",
        "Délier" to "Unlink", "Compte délié." to "Account unlinked.", "Compte validé !" to "Account approved!",
        "Demande envoyée : elle doit être validée." to "Request sent: it must be approved.",
        "Écrire à un pseudo" to "Write to a username", "Aucune conversation." to "No conversations.",
        "Aucun message. Dis bonjour !" to "No messages. Say hi!", "Tu ne peux pas écrire à cette personne (compte privé)." to "You can't write to this person (private account).",
        "● en ligne" to "● online", "Quelques mots sur toi" to "A few words about you", "Enregistrer la description" to "Save description",
        "Profil enregistré." to "Profile saved.", "Privé" to "Private", "Changer la photo de profil" to "Change profile photo",
        "Abonné" to "Following", "Demande envoyée" to "Request sent", "S'abonner" to "Follow",
        "Lier mon compte speedrun.com" to "Link my speedrun.com account", "Se déconnecter" to "Log out",
        "Chargement de la boutique…" to "Loading shop…", "∞ points (admin)" to "∞ points (admin)",
        "Publier +5  ·  J'aime +1  ·  Commentaire +2  ·  10 points toutes les 10 min de présence" to "Post +5  ·  Like +1  ·  Comment +2  ·  10 points every 10 min of presence",
        "1 objet au hasard. Doublon : 40 % rendus." to "1 random item. Duplicate: 40% refunded.",
        "Équiper" to "Equip", "Acheté." to "Purchased.",
        "Publications" to "Posts", "Profil" to "Profile", "Boutique" to "Shop", "Photo" to "Photo", "Épinglé" to "Pinned",
        "Aucun résultat" to "No results", "Fermer" to "Close", "Retirer" to "Remove", "Envoyer" to "Send", "Message" to "Message",
        "Messages" to "Messages", "Succès" to "Achievements", "Jeux" to "Games", "Commentaires" to "Comments",
        "Choisis ta langue" to "Choose your language"
    )
}

// translated AlertDialog helpers
fun android.app.AlertDialog.Builder.title(s: String): android.app.AlertDialog.Builder = setTitle(Lang.t(s))
fun android.app.AlertDialog.Builder.msg(s: String): android.app.AlertDialog.Builder = setMessage(Lang.t(s))
fun android.app.AlertDialog.Builder.pos(s: String, l: ((android.content.DialogInterface, Int) -> Unit)?): android.app.AlertDialog.Builder =
    setPositiveButton(Lang.t(s)) { d, w -> l?.invoke(d, w) }
fun android.app.AlertDialog.Builder.neg(s: String, l: ((android.content.DialogInterface, Int) -> Unit)?): android.app.AlertDialog.Builder =
    setNegativeButton(Lang.t(s)) { d, w -> l?.invoke(d, w) }
