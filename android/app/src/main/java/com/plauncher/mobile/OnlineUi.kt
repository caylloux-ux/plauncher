package com.plauncher.mobile

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.Outline
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.ViewOutlineProvider
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.UUID

private fun JSONObject.s(k: String): String = if (isNull(k)) "" else optString(k, "")

// Partie « Online » de l'application : mêmes comptes et mêmes fonctions que sur PC, avec un minimum de requêtes.
class OnlineUi(private val act: Activity, private val ui: Ui, private val pickReq: Int) {
    private val sp = act.getSharedPreferences("plo", Context.MODE_PRIVATE)
    private val h = Handler(Looper.getMainLooper())

    private var host: LinearLayout? = null
    private var content: LinearLayout? = null
    private var chipRow: LinearLayout? = null
    private var bannerHolder: FrameLayout? = null
    private var alive = false
    private var resumed = true
    private var sub = 0
    private var gen = 0

    private var meJ: JSONObject? = null
    private var unread = 0
    private var points = -1L
    private var lastPollAt = 0L
    private var lastTick = 0L
    private var passMs = 0L
    private var fails = 0

    private var profUser: String? = null
    private var threadWith: String? = null
    private var threadLast = 0L
    private var threadCol: LinearLayout? = null
    private var threadSv: ScrollView? = null

    private val feedCache = HashMap<String, Pair<Long, JSONObject>>()
    private var shopJ: JSONObject? = null
    private var shopAt = 0L
    private var shopCat = 0
    private var srView = 0
    private var busy = false
    private val pendImgs = ArrayList<ByteArray>()
    private var pendLabel: TextView? = null
    private var pickMode = 0   // 0 : photo de publication, 1 : photo de profil

    private var bnCfg: JSONObject? = null
    private var bnImg: Bitmap? = null
    private var bnV = 0L
    private var bnBusy = false

    private val tierCol = intArrayOf(
        Color.rgb(205, 127, 70), Color.rgb(200, 208, 220), Color.rgb(160, 220, 235), Color.rgb(60, 180, 120), Color.rgb(240, 190, 60),
        Color.rgb(190, 90, 230), Color.rgb(230, 70, 70), Color.rgb(245, 245, 255), Color.rgb(150, 120, 255), Color.rgb(120, 205, 255)
    )
    private val tierName = arrayOf("Bronze", "Argent", "Platine", "Jade", "Or", "Galactique", "Galactique Red", "Galactique White", "Starlight", "Starlight Galactic")
    private val catKey = arrayOf("chest", "text", "ring", "card", "bubble", "iconf", "title", "gicons")
    private val catName = arrayOf("Coffres", "Couleurs de texte", "Anneaux de photo", "Cadres de profil", "Bulles", "Cadres d'icônes", "Titres", "Icônes de jeux")
    private val titleName = arrayOf("Curieux", "Joueur", "Explorateur", "Collectionneur", "Stratège", "Noctambule", "Légende", "Maître des sections")
    private val chestName = arrayOf("Coffre en bois", "Coffre de fer", "Coffre doré", "Coffre de cristal", "Coffre cosmique")
    private val chestPrice = intArrayOf(200, 400, 800, 1500, 2500)

    private val legal = "Avertissement : PLauncher n'héberge, ne distribue et ne vérifie aucun mod ni aucun fichier. Les publications, images et liens appartiennent à leurs auteurs, seuls responsables de leur contenu et du respect des droits d'auteur et des conditions d'utilisation des jeux concernés. PLauncher n'est affilié à aucun éditeur de jeux. Télécharge et installe un mod à tes propres risques : il peut être contraire aux règles d'un jeu (sanctions possibles, bannissement en ligne) ou contenir des programmes dangereux. Ne partage jamais de fichiers piratés ou protégés. Pour signaler un contenu, contacte l'administrateur."

    init {
        OApi.token = sp.getString("tok", "") ?: ""
    }

    private fun dp(v: Int): Int = ui.dp(v)
    private fun toast(t: String) { Toast.makeText(act, t, Toast.LENGTH_SHORT).show() }
    private fun logged(): Boolean = OApi.token.isNotEmpty()
    private fun myName(): String = sp.getString("pseudo", "") ?: ""
    private fun device(): String {
        var d = sp.getString("dev", "") ?: ""
        if (d.length != 32) {
            d = UUID.randomUUID().toString().replace("-", "")
            sp.edit().putString("dev", d).apply()
        }
        return d
    }
    private fun ok(code: Int) = code in 200..299
    private fun cosmGet(cs: String, key: String): Int {
        for (p in cs.split(";")) {
            val e = p.indexOf('=')
            if (e > 0 && p.substring(0, e) == key) return p.substring(e + 1).toIntOrNull() ?: -1
        }
        return -1
    }
    private fun ago(ms: Long): String {
        val d = (System.currentTimeMillis() - ms) / 1000
        if (d < 60) return "à l'instant"
        if (d < 3600) return "" + (d / 60) + " min"
        if (d < 86400) return "" + (d / 3600) + " h"
        return "" + (d / 86400) + " j"
    }
    private fun srTime(t: Double): String {
        val ms = Math.round(t * 1000)
        val hh = ms / 3600000
        val mm = (ms / 60000) % 60
        val ss = (ms / 1000) % 60
        val cc = (ms % 1000) / 10
        if (hh > 0) return String.format("%d:%02d:%02d.%02d", hh, mm, ss, cc)
        if (mm > 0) return String.format("%d:%02d.%02d", mm, ss, cc)
        return String.format("%d.%02d s", ss, cc)
    }
    private fun tags(): String {
        val a = meJ?.optJSONArray("tags") ?: return ""
        val sb = StringBuilder()
        for (i in 0 until a.length()) sb.append(a.optString(i)).append(',')
        return sb.toString()
    }
    private fun isModder(): Boolean = (meJ?.optBoolean("admin", false) ?: false) || tags().contains("modder,")

    // ---------- cycle de vie ----------
    fun show(body: LinearLayout) {
        host = body
        alive = true
        if (!logged()) {
            renderLogin()
            return
        }
        val chips = HorizontalScrollView(act)
        chips.isHorizontalScrollBarEnabled = false
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        row.setPadding(dp(12), dp(8), dp(12), dp(4))
        chips.addView(row)
        chipRow = row
        body.addView(chips)
        val c = LinearLayout(act)
        c.orientation = LinearLayout.VERTICAL
        content = c
        body.addView(c, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        val bh = FrameLayout(act)
        bannerHolder = bh
        body.addView(bh, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        loadBannerDisk()
        renderBanner()
        if (meJ == null) loadMe(false)
        if (System.currentTimeMillis() - lastPollAt > 240000) poll()
        go(sub)
        h.removeCallbacks(pollRun)
        h.postDelayed(pollRun, 300000)
    }

    fun leave() {
        alive = false
        gen++
        h.removeCallbacks(pollRun)
        h.removeCallbacks(threadRun)
    }

    fun onResume() {
        resumed = true
        if (alive && logged()) {
            h.removeCallbacks(pollRun)
            h.postDelayed(pollRun, 300000)
            if (threadWith != null) { h.removeCallbacks(threadRun); h.postDelayed(threadRun, 30000) }
        }
    }

    fun onPause() {
        resumed = false
        h.removeCallbacks(pollRun)
        h.removeCallbacks(threadRun)
    }

    // retour : true si on a reculé d'un écran
    fun back(): Boolean {
        if (!alive || !logged()) return false
        if (threadWith != null) {
            threadWith = null
            h.removeCallbacks(threadRun)
            go(3)
            return true
        }
        if (sub == 4 && profUser != null) {
            profUser = null
            go(4)
            return true
        }
        return false
    }

    private val pollRun = object : Runnable {
        override fun run() {
            if (alive && resumed && logged()) poll()
            h.postDelayed(this, if (fails > 2) 900000 else 300000)
        }
    }

    // une seule requête légère : messages non lus, points passifs (10 par 10 min de présence), version de la bannière
    private fun poll() {
        val now = System.currentTimeMillis()
        if (lastTick > 0) passMs += Math.min(now - lastTick, 330000L)
        lastTick = now
        lastPollAt = now
        val blocks = Math.min(6L, passMs / 600000).toInt()
        OApi.call("GET", "/v1/poll" + (if (blocks > 0) "?p=" + blocks else ""), null) { code, o ->
            if (code == 200 && o != null) {
                fails = 0
                passMs -= blocks * 600000L
                unread = o.optInt("unread", 0)
                if (!o.isNull("points")) points = o.optLong("points", points)
                val bv = o.optLong("bv", 0)
                if (bv != bnV && !bnBusy && bv > 0) fetchBanner()
                if (alive) buildChips()
            } else if (code == 401) {
                fails++
                if (fails >= 2) logout(false)
            } else fails++
        }
    }

    private fun loadMe(then: Boolean) {
        OApi.call("GET", "/v1/me", null) { code, o ->
            if (code == 200 && o != null) {
                meJ = o
                if (!o.isNull("pseudo")) sp.edit().putString("pseudo", o.s("pseudo")).apply()
                if (then && alive) go(sub)
            }
        }
    }

    private fun logout(callServer: Boolean) {
        if (callServer) OApi.call("POST", "/v1/logout", null) { _, _ -> }
        OApi.token = ""
        sp.edit().remove("tok").remove("pseudo").apply()
        meJ = null; unread = 0; points = -1; shopJ = null; feedCache.clear(); sub = 0; profUser = null; threadWith = null
        if (alive) {
            host?.removeAllViews()
            renderLogin()
        }
    }

    // ---------- bannière du site ----------
    private fun loadBannerDisk() {
        if (bnCfg != null) return
        try {
            val s = sp.getString("site", "") ?: ""
            if (s.isNotEmpty()) {
                val o = JSONObject(s)
                bnCfg = o
                bnV = o.optLong("v", 0)
            }
            val f = java.io.File(act.filesDir, "site.jpg")
            if (f.exists() && bnCfg?.optInt("img", 0) == 1) bnImg = OImg.decode(f.readBytes(), 200)
        } catch (e: Exception) {
        }
    }

    private fun fetchBanner() {
        bnBusy = true
        OApi.call("GET", "/v1/site", null) { code, o ->
            val cfg = if (code == 200 && o != null) o.optJSONObject("sb") else null
            if (cfg == null) {
                bnBusy = false
            } else if (cfg.optInt("img", 0) != 1) {
                bnImg = null
                bnCfg = cfg; bnV = cfg.optLong("v", 0); bnBusy = false
                sp.edit().putString("site", cfg.toString()).apply()
                renderBanner()
            } else {
                OApi.request("GET", "/v1/site/img", null, null) { c2, data ->
                    if (c2 == 200 && data != null) {
                        try { java.io.File(act.filesDir, "site.jpg").writeBytes(data) } catch (e: Exception) { }
                        bnImg = OImg.decode(data, 200)
                    }
                    bnCfg = cfg; bnV = cfg.optLong("v", 0); bnBusy = false
                    sp.edit().putString("site", cfg.toString()).apply()
                    renderBanner()
                }
            }
        }
    }

    private fun renderBanner() {
        val holder = bannerHolder ?: return
        holder.removeAllViews()
        val cfg = bnCfg ?: return
        if (cfg.optInt("on", 0) != 1) return
        if (sp.getLong("sbhid", 0) == bnV) return
        if (sub == 3 || sub == 5) return   // pas dans Messages ni Boutique
        val title = cfg.s("title"); val text = cfg.s("text"); val btn = cfg.s("btn").ifEmpty { "Ouvrir" }; val link = cfg.s("link")
        val goal = cfg.optLong("goal", 0); val have = cfg.optLong("have", 0)
        if (title.isEmpty() && text.isEmpty() && bnImg == null) return
        val bar = LinearLayout(act)
        bar.orientation = LinearLayout.HORIZONTAL
        bar.gravity = Gravity.CENTER_VERTICAL
        bar.setPadding(dp(10), dp(8), dp(4), dp(8))
        bar.background = ui.shape(Pal.card2, 12)
        val bi = bnImg
        if (bi != null) {
            val iv = ImageView(act)
            iv.scaleType = ImageView.ScaleType.CENTER_CROP
            iv.setImageBitmap(bi)
            clipOval(iv, 8)
            bar.addView(iv, LinearLayout.LayoutParams(dp(44), dp(44)))
        }
        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(10), 0, dp(6), 0)
        if (title.isNotEmpty()) { val t = ui.tv(title, 14f, Pal.txt, true); t.maxLines = 1; col.addView(t) }
        val l2 = text + (if (goal > 0) (if (text.isNotEmpty()) "  ·  " else "") + have + " / " + goal + " €" else "")
        if (l2.isNotEmpty()) { val t = ui.tv(l2, 12f, Pal.sub, false); t.maxLines = 2; col.addView(t) }
        bar.addView(col, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        if (link.isNotEmpty()) {
            val b = ui.btn(btn, true) { openLink(link, false) }
            b.setPadding(dp(12), dp(8), dp(12), dp(8))
            bar.addView(b)
        }
        val x = ui.tv("×", 20f, Pal.sub, true)
        x.setPadding(dp(12), dp(4), dp(12), dp(4))
        x.setOnClickListener {
            sp.edit().putLong("sbhid", bnV).apply()
            renderBanner()
        }
        bar.addView(x)
        val lp = FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        lp.setMargins(dp(10), dp(4), dp(10), dp(8))
        holder.addView(bar, lp)
    }

    private fun clipOval(v: View, radiusDp: Int) {
        v.outlineProvider = object : ViewOutlineProvider() {
            override fun getOutline(view: View, outline: Outline) {
                if (radiusDp <= 0) outline.setOval(0, 0, view.width, view.height)
                else outline.setRoundRect(0, 0, view.width, view.height, dp(radiusDp).toFloat())
            }
        }
        v.clipToOutline = true
    }

    // ---------- navigation ----------
    private fun buildChips() {
        val row = chipRow ?: return
        row.removeAllViews()
        val names = arrayOf("Publications", "Mods", "Speedrun", if (unread > 0) "Messages (" + unread + ")" else "Messages", "Profil", "Boutique")
        for (i in names.indices) {
            val c = ui.chip(names[i], i == sub, if (i == 1 || i == 2) Pal.card2 else Pal.card) {
                profUser = null; threadWith = null
                h.removeCallbacks(threadRun)
                go(i)
            }
            row.addView(c, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, if (i == 0) 0 else 8, 0))
        }
    }

    private fun clear() { content?.removeAllViews() }

    private fun scrollCol(): LinearLayout {
        val sv = ScrollView(act)
        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(14), dp(8), dp(14), dp(16))
        sv.addView(col)
        content?.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        return col
    }

    private fun go(n: Int) {
        sub = n
        gen++
        buildChips()
        clear()
        renderBanner()
        when (n) {
            0 -> feedScreen(false)
            1 -> feedScreen(true)
            2 -> speedScreen()
            3 -> msgScreen()
            4 -> profScreen()
            else -> shopScreen()
        }
    }

    // ---------- connexion ----------
    private var recoverMode = false

    private fun renderLogin() {
        val body = host ?: return
        body.removeAllViews()
        val sv = ScrollView(act)
        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(18), dp(20), dp(18), dp(24))
        sv.addView(col)
        body.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        col.addView(ui.tv("Online", 24f, Pal.gold, true))
        col.addView(ui.tv("Connecte-toi avec ton pseudo et ton mot de passe PLauncher (les mêmes que sur PC).", 14f, Pal.sub, false), ui.params(6))
        val fp = ui.field("Pseudo", "")
        fp.imeOptions = android.view.inputmethod.EditorInfo.IME_FLAG_NO_EXTRACT_UI
        val fw = ui.field("Mot de passe", "")
        fw.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD
        val fc = ui.field("Code de secours", "")
        col.addView(fp, ui.params(18))
        col.addView(fw, ui.params(10))
        if (recoverMode) col.addView(fc, ui.params(10))
        val msg = ui.tv("", 13f, Pal.gold, false)
        col.addView(msg, ui.params(10))
        if (!recoverMode) {
            col.addView(ui.btn("Se connecter", true) {
                doAuth("/v1/login", fp.text.toString().trim(), fw.text.toString(), msg, false)
            }, ui.params(8))
            col.addView(ui.btn("Créer un compte", false) {
                val pol = "Politique de modération Online\n\n• Les publications sont analysées avant d'être affichées ; celles jugées problématiques sont examinées par l'équipe.\n• Un appareil = un compte. Un compte banni perd l'accès à l'Online et son pseudo est réservé.\n• Les nouveaux comptes sont privés par défaut.\n\nAccepter pour créer le compte ?"
                AlertDialog.Builder(act).setTitle("PLauncher Online").setMessage(pol)
                    .setPositiveButton("Accepter") { _, _ -> doAuth("/v1/register", fp.text.toString().trim(), fw.text.toString(), msg, true) }
                    .setNegativeButton("Annuler", null).show()
            }, ui.params(8))
            val f = ui.tv("Mot de passe oublié ?", 13f, Pal.sub, false)
            f.setPadding(0, dp(12), 0, dp(12))
            f.setOnClickListener { recoverMode = true; renderLogin() }
            col.addView(f)
        } else {
            col.addView(ui.btn("Récupérer mon compte", true) {
                val pseudo = fp.text.toString().trim()
                val o = JSONObject()
                o.put("pseudo", pseudo); o.put("recovery_code", fc.text.toString().trim()); o.put("new", fw.text.toString())
                msg.text = "Récupération…"
                OApi.call("POST", "/v1/recover", o) { code, r -> finishAuth(code, r, pseudo, msg, true) }
            }, ui.params(8))
            col.addView(ui.tv("Mets le nouveau mot de passe dans le champ du haut.", 12f, Pal.sub, false), ui.params(6))
            col.addView(ui.btn("Retour", false) { recoverMode = false; renderLogin() }, ui.params(8))
        }
    }

    private fun doAuth(path: String, pseudo: String, pass: String, msg: TextView, create: Boolean) {
        if (pseudo.isEmpty() || pass.isEmpty()) { msg.text = "Pseudo et mot de passe requis."; return }
        if (busy) return
        busy = true
        msg.text = "Connexion…"
        val o = JSONObject()
        o.put("pseudo", pseudo); o.put("password", pass); o.put("device", device())
        if (create) o.put("privacy", "private")
        OApi.call("POST", path, o) { code, r -> busy = false; finishAuth(code, r, pseudo, msg, create) }
    }

    private fun finishAuth(code: Int, r: JSONObject?, pseudo: String, msg: TextView, showCode: Boolean) {
        val tk = r?.s("token") ?: ""
        if (code == 200 && tk.isNotEmpty()) {
            OApi.token = tk
            val ps = if (r != null && r.s("pseudo").isNotEmpty()) r.s("pseudo") else pseudo
            sp.edit().putString("tok", tk).putString("pseudo", ps).apply()
            recoverMode = false
            meJ = null; shopJ = null; feedCache.clear(); sub = 0
            val rc = r?.s("recovery_code") ?: ""
            if (showCode && rc.isNotEmpty()) {
                AlertDialog.Builder(act).setTitle("Code de secours").setMessage("Note ce code : il sert à récupérer ton compte si tu oublies ton mot de passe.\n\n" + rc)
                    .setPositiveButton("J'ai noté le code", null).show()
            }
            host?.removeAllViews()
            show(host!!)
        } else {
            msg.text = OApi.err(code, r)
        }
    }

    // ---------- publications et mods ----------
    private fun feedScreen(mods: Boolean) {
        val col = scrollCol()
        val my = gen
        if (mods) {
            val t = LinearLayout(act)
            t.orientation = LinearLayout.VERTICAL
            t.setPadding(dp(14), dp(12), dp(14), dp(12))
            t.background = ui.shape(Color.rgb(60, 40, 120), 14)
            t.addView(ui.tv("Mods de la communauté", 18f, Color.WHITE, true))
            t.addView(ui.tv("Créations, captures et liens des moddeurs.", 13f, Color.argb(220, 255, 255, 255), false), ui.params(2))
            col.addView(t, ui.params(0))
            val lg = ui.tv(legal, 11f, Pal.sub, false)
            lg.setPadding(dp(12), dp(10), dp(12), dp(10))
            lg.background = ui.shape(Color.argb(40, 255, 190, 60), 10)
            col.addView(lg, ui.params(8))
        }
        composer(col, mods)
        val list = LinearLayout(act)
        list.orientation = LinearLayout.VERTICAL
        col.addView(list, ui.params(8))
        loadFeed(list, mods, 0L, my)
    }

    private fun loadFeed(list: LinearLayout, mods: Boolean, before: Long, my: Int) {
        val key = (if (mods) "m" else "p")
        val cached = feedCache[key]
        if (before == 0L && cached != null && System.currentTimeMillis() - cached.first < 60000) {
            showFeed(list, cached.second, mods, my)
            return
        }
        var q = "/v1/feed" + (if (mods) "?topic=mods" else "")
        if (before > 0) q += (if (mods) "&" else "?") + "before=" + before
        OApi.call("GET", q, null) { code, o ->
            if (my != gen || !alive) return@call
            if (code == 200 && o != null) {
                if (before == 0L) feedCache[key] = Pair(System.currentTimeMillis(), o)
                showFeed(list, o, mods, my)
            } else if (code == 401) logout(false) else toast(OApi.err(code, o))
        }
    }

    private fun showFeed(list: LinearLayout, o: JSONObject, mods: Boolean, my: Int) {
        val seen = HashSet<Long>()
        val pinned = o.optJSONArray("pinned")
        if (pinned != null && !mods) for (i in 0 until pinned.length()) {
            val p = pinned.optJSONObject(i) ?: continue
            seen.add(p.optLong("id"))
            postCard(list, p, true)
        }
        val posts = o.optJSONArray("posts")
        if (posts != null) for (i in 0 until posts.length()) {
            val p = posts.optJSONObject(i) ?: continue
            if (seen.contains(p.optLong("id"))) continue
            postCard(list, p, false)
        }
        if ((posts == null || posts.length() == 0) && list.childCount == 0) list.addView(ui.tv("Aucune publication pour l'instant.", 14f, Pal.sub, false))
        val next = o.optLong("next", 0)
        if (next > 0) {
            val more = ui.btn("Charger plus", false) { }
            more.setOnClickListener {
                list.removeView(more)
                loadFeed(list, mods, next, my)
            }
            list.addView(more, ui.params(8))
        }
    }

    private fun composer(col: LinearLayout, mods: Boolean) {
        val box = LinearLayout(act)
        box.orientation = LinearLayout.VERTICAL
        box.setPadding(dp(10), dp(10), dp(10), dp(10))
        box.background = ui.shape(Pal.card, 12)
        val et = ui.field("Écris une publication (2000 caractères max)", "")
        et.setSingleLine(false)
        et.minLines = 2
        et.maxLines = 6
        et.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
        box.addView(et)
        val modder = isModder()
        var linkF: EditText? = null
        if (modder) {
            linkF = ui.field("Lien du mod (https://...) - facultatif", "")
            box.addView(linkF, ui.params(8))
        }
        val maxImg = if (modder) 3 else 1
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        val lab = ui.btn("Photo " + pendImgs.size + "/" + maxImg, false) { }
        pendLabel = lab
        lab.setOnClickListener {
            if (pendImgs.size >= maxImg) { pendImgs.clear(); lab.text = "Photo 0/" + maxImg }
            else { pickMode = 0; pickImage() }
        }
        row.addView(lab, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val lf = linkF
        row.addView(ui.btn("Publier", true) {
            val text = et.text.toString().trim()
            if (text.isEmpty()) { toast("Écris quelque chose."); return@btn }
            val link = if (lf != null) lf.text.toString().trim() else ""
            if (link.isNotEmpty()) {
                AlertDialog.Builder(act).setTitle("Avertissement - Mods")
                    .setMessage("PLauncher n'héberge, ne vérifie et ne distribue aucun mod ni fichier. Tu es seul responsable du contenu et du lien (droits d'auteur, conditions des jeux concernés). N'envoie jamais de fichiers piratés ou protégés.\n\nTu confirmes ?")
                    .setPositiveButton("Je confirme") { _, _ -> publish(text, link, et, lf) }
                    .setNegativeButton("Annuler", null).show()
            } else publish(text, "", et, lf)
        }, ui.lp(0, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0).also { it.weight = 1f })
        box.addView(row, ui.params(8))
        col.addView(box, ui.params(10))
    }

    private fun publish(text: String, link: String, et: EditText, lf: EditText?) {
        if (busy) return
        busy = true
        toast("Publication…")
        val imgs = ArrayList<ByteArray>(pendImgs)
        val keys = ArrayList<String>()
        fun send() {
            val o = JSONObject()
            o.put("text", text)
            if (keys.isNotEmpty()) o.put("media", keys[0])
            if (keys.size > 1) o.put("media2", JSONArray(keys.subList(1, keys.size)))
            if (link.isNotEmpty()) { o.put("link", link); o.put("ack", true) }
            OApi.call("POST", "/v1/posts", o) { code, r ->
                busy = false
                if (code == 200) {
                    et.setText(""); lf?.setText(""); pendImgs.clear()
                    feedCache.clear()
                    toast(if (r?.s("status") == "held") "Ta publication est en cours de vérification." else "Publié.")
                    if (alive && (sub == 0 || sub == 1)) go(sub)
                } else toast(OApi.err(code, r))
            }
        }
        fun up(i: Int) {
            if (i >= imgs.size) { send(); return }
            OApi.request("PUT", "/v1/media", imgs[i], "application/octet-stream") { code, data ->
                var key = ""
                try { if (data != null) key = JSONObject(String(data, Charsets.UTF_8)).optString("key") } catch (e: Exception) { }
                if (code == 200 && key.isNotEmpty()) { keys.add(key); up(i + 1) }
                else {
                    busy = false
                    var o: JSONObject? = null
                    try { if (data != null) o = JSONObject(String(data, Charsets.UTF_8)) } catch (e: Exception) { }
                    toast(OApi.err(code, o))
                }
            }
        }
        up(0)
    }

    private fun postCard(list: LinearLayout, p: JSONObject, pinned: Boolean) {
        val card = LinearLayout(act)
        card.orientation = LinearLayout.VERTICAL
        card.setPadding(dp(12), dp(10), dp(12), dp(10))
        card.background = ui.shape(Pal.card, 12)
        val pseudo = p.s("pseudo")
        val head = LinearLayout(act)
        head.orientation = LinearLayout.HORIZONTAL
        head.gravity = Gravity.CENTER_VERTICAL
        head.addView(avatar(pseudo, p.s("cs"), 38), LinearLayout.LayoutParams(dp(38), dp(38)))
        val hc = LinearLayout(act)
        hc.orientation = LinearLayout.VERTICAL
        hc.setPadding(dp(10), 0, 0, 0)
        val nameRow = LinearLayout(act)
        nameRow.orientation = LinearLayout.HORIZONTAL
        nameRow.gravity = Gravity.CENTER_VERTICAL
        nameRow.addView(nameView(pseudo, p.s("cs")))
        val bdg = p.s("badge")
        if (bdg.isNotEmpty()) nameRow.addView(pill(if (bdg == "admin") "ADMIN" else bdg.uppercase(), if (bdg == "admin") Pal.bad else Pal.gold), ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 6, 0))
        tagPills(nameRow, p.s("tg"))
        hc.addView(nameRow)
        hc.addView(ui.tv(ago(p.optLong("created_at")) + (if (p.s("section").isNotEmpty()) "  ·  #" + p.s("section") else "") + (if (pinned) "  ·  épinglé" else ""), 12f, Pal.sub, false))
        head.addView(hc, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        head.setOnClickListener { openProfile(pseudo) }
        card.addView(head)
        val text = p.s("text")
        if (text.isNotEmpty()) card.addView(ui.tv(text, 15f, Pal.txt, false), ui.params(8))
        val mk = p.s("media_key")
        val mx = p.optJSONArray("mx")
        if (mk.isNotEmpty()) card.addView(mediaView(mk, 320), ui.params(8))
        if (mx != null && mx.length() > 0) {
            val r = LinearLayout(act)
            r.orientation = LinearLayout.HORIZONTAL
            for (i in 0 until Math.min(2, mx.length())) {
                val k = mx.optString(i)
                val iv = mediaView(k, 120)
                r.addView(iv, ui.lp(0, dp(120), if (i == 0) 0 else 8, 0).also { it.weight = 1f })
            }
            card.addView(r, ui.params(6))
        }
        val link = p.s("link")
        if (link.isNotEmpty()) {
            val lb = LinearLayout(act)
            lb.orientation = LinearLayout.VERTICAL
            lb.setPadding(dp(10), dp(8), dp(10), dp(8))
            lb.background = ui.shape(Color.argb(40, 176, 120, 255), 10)
            lb.addView(ui.tv("Lien : " + (try { Uri.parse(link).host ?: link } catch (e: Exception) { link }), 14f, Pal.txt, true))
            lb.addView(ui.tv("Lien externe non vérifié. Ouvre-le à tes risques.", 11f, Pal.sub, false))
            lb.setOnClickListener { openLink(link, true) }
            card.addView(lb, ui.params(8))
        }
        val acts = LinearLayout(act)
        acts.orientation = LinearLayout.HORIZONTAL
        val id = p.optLong("id")
        var liked = p.optBoolean("liked", false)
        var likes = p.optLong("likes", 0)
        val lk = ui.btn("J'aime  " + likes, liked) { }
        lk.setOnClickListener {
            OApi.call("POST", "/v1/posts/" + id + "/like", null) { code, r ->
                if (code == 200) {
                    liked = r?.optBoolean("liked", false) ?: false
                    likes += if (liked) 1 else -1
                    lk.text = "J'aime  " + likes
                    lk.background = ui.shape(if (liked) Pal.gold else Pal.card2, 12)
                    lk.setTextColor(if (liked) Pal.dark else Pal.txt)
                    feedCache.clear()
                } else toast(OApi.err(code, r))
            }
        }
        acts.addView(lk, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val cm = ui.btn("Commentaires  " + p.optLong("comments", 0), false) { }
        acts.addView(cm, ui.lp(0, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0).also { it.weight = 1f })
        card.addView(acts, ui.params(8))
        val cbox = LinearLayout(act)
        cbox.orientation = LinearLayout.VERTICAL
        cbox.visibility = View.GONE
        card.addView(cbox)
        cm.setOnClickListener {
            if (cbox.visibility == View.VISIBLE) { cbox.visibility = View.GONE; return@setOnClickListener }
            cbox.visibility = View.VISIBLE
            loadComments(cbox, id)
        }
        list.addView(card, ui.params(8))
    }

    private fun loadComments(box: LinearLayout, id: Long) {
        box.removeAllViews()
        box.addView(ui.tv("Chargement…", 13f, Pal.sub, false), ui.params(6))
        OApi.call("GET", "/v1/posts/" + id + "/comments", null) { code, o ->
            box.removeAllViews()
            if (code == 200 && o != null) {
                val a = o.optJSONArray("comments")
                if (a != null) for (i in 0 until a.length()) {
                    val c = a.optJSONObject(i) ?: continue
                    val t = ui.tv(c.s("pseudo") + " : " + c.s("text"), 13f, Pal.txt, false)
                    box.addView(t, ui.params(6))
                }
                val f = ui.field("Écrire un commentaire", "")
                box.addView(f, ui.params(8))
                box.addView(ui.btn("Envoyer", true) {
                    val t = f.text.toString().trim()
                    if (t.isEmpty()) return@btn
                    OApi.call("POST", "/v1/posts/" + id + "/comments", JSONObject().put("text", t)) { c2, r2 ->
                        if (c2 == 200) { feedCache.clear(); loadComments(box, id) } else toast(OApi.err(c2, r2))
                    }
                }, ui.params(6))
            } else box.addView(ui.tv(OApi.err(code, o), 13f, Pal.bad, false))
        }
    }

    private fun mediaView(key: String, maxDp: Int): ImageView {
        val iv = ImageView(act)
        iv.adjustViewBounds = true
        iv.scaleType = ImageView.ScaleType.CENTER_CROP
        iv.maxHeight = dp(maxDp)
        iv.background = ui.shape(Color.rgb(24, 24, 28), 10)
        clipOval(iv, 10)
        iv.minimumHeight = dp(60)
        val path = "/v1/media/" + key
        OImg.load(act, path, 1024, 86400000L) { b -> if (b != null) iv.setImageBitmap(b) }
        return iv
    }

    private fun openLink(url: String, strong: Boolean) {
        val u = try { Uri.parse(url) } catch (e: Exception) { null }
        if (u == null || u.scheme != "https") return
        val msg = "Tu vas quitter PLauncher pour ouvrir un lien externe :\n\n" + url + "\n\n" +
            (if (strong) "PLauncher ne vérifie pas ce lien ni les fichiers qu'il contient et n'est pas responsable de son contenu. Un mod peut être contraire aux règles d'un jeu ou contenir des programmes dangereux : continue à tes propres risques.\n\n" else "") + "Ouvrir le lien ?"
        AlertDialog.Builder(act).setTitle("Lien externe").setMessage(msg)
            .setPositiveButton("Ouvrir") { _, _ -> try { act.startActivity(Intent(Intent.ACTION_VIEW, u)) } catch (e: Exception) { } }
            .setNegativeButton("Annuler", null).show()
    }

    // ---------- pastilles, avatars ----------
    private fun pill(t: String, color: Int): TextView {
        val v = ui.tv(t, 10f, color, true)
        v.setPadding(dp(7), dp(2), dp(7), dp(2))
        val d = GradientDrawable()
        d.setColor(Color.argb(46, Color.red(color), Color.green(color), Color.blue(color)))
        d.setStroke(dp(1), Color.argb(190, Color.red(color), Color.green(color), Color.blue(color)))
        d.cornerRadius = dp(9).toFloat()
        v.background = d
        return v
    }

    private fun tagPills(row: LinearLayout, csv: String) {
        for (t in csv.split(",")) {
            if (t == "modder") row.addView(pill("MODDEUR", Color.rgb(176, 120, 255)), ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 6, 0))
            else if (t == "speedrunner") row.addView(pill("SPEEDRUNNER", Color.rgb(255, 176, 48)), ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 6, 0))
        }
    }

    private fun nameView(pseudo: String, cs: String): TextView {
        val t = ui.tv(pseudo, 15f, Pal.txt, true)
        val c = cosmGet(cs, "text")
        if (c in 0..9) t.setTextColor(tierCol[c])
        return t
    }

    private fun avatar(pseudo: String, cs: String, sizeDp: Int): View {
        val fl = FrameLayout(act)
        val ring = cosmGet(cs, "ring")
        val d = GradientDrawable()
        d.shape = GradientDrawable.OVAL
        d.setColor(Pal.card2)
        if (ring in 0..9) d.setStroke(dp(3), tierCol[ring])
        fl.background = d
        val iv = ImageView(act)
        iv.scaleType = ImageView.ScaleType.CENTER_CROP
        clipOval(iv, 0)
        val pad = dp(if (ring in 0..9) 4 else 0)
        val lp = FrameLayout.LayoutParams(dp(sizeDp) - 2 * pad, dp(sizeDp) - 2 * pad)
        lp.setMargins(pad, pad, pad, pad)
        fl.addView(iv, lp)
        val letter = ui.tv(pseudo.take(1).uppercase(), (sizeDp / 2.4f), Pal.sub, true)
        letter.gravity = Gravity.CENTER
        fl.addView(letter, FrameLayout.LayoutParams(dp(sizeDp), dp(sizeDp)))
        OImg.load(act, "/v1/avatar/" + Uri.encode(pseudo), 160, 6 * 3600000L) { b ->
            if (b != null) { iv.setImageBitmap(b); letter.visibility = View.GONE }
        }
        return fl
    }

    // ---------- photos ----------
    private fun pickImage() {
        val i = Intent(Intent.ACTION_GET_CONTENT)
        i.type = "image/*"
        act.startActivityForResult(Intent.createChooser(i, "Choisir une image"), pickReq)
    }

    // appelé par l'activité quand l'image est choisie
    fun onPicked(uri: Uri) {
        try {
            val ins = act.contentResolver.openInputStream(uri) ?: return
            val raw = ins.use { it.readBytes() }
            val avatarMode = pickMode == 1
            val side = if (avatarMode) 128 else 1024
            val bmp = OImg.decode(raw, side) ?: run { toast("Image illisible."); return }
            var out: Bitmap = bmp
            if (avatarMode) {
                val s = Math.min(bmp.width, bmp.height)
                val sq = Bitmap.createBitmap(bmp, (bmp.width - s) / 2, (bmp.height - s) / 2, s, s)
                out = Bitmap.createScaledBitmap(sq, 128, 128, true)
            } else if (Math.max(bmp.width, bmp.height) > 1024) {
                val k = 1024f / Math.max(bmp.width, bmp.height)
                out = Bitmap.createScaledBitmap(bmp, (bmp.width * k).toInt(), (bmp.height * k).toInt(), true)
            }
            var q = 80
            var data = ByteArray(0)
            while (true) {
                val bo = ByteArrayOutputStream()
                out.compress(Bitmap.CompressFormat.JPEG, q, bo)
                data = bo.toByteArray()
                if (data.size <= (if (avatarMode) 38000 else 380 * 1024) || q <= 20) break
                q -= 10
            }
            if (data.size > (if (avatarMode) 40000 else 395 * 1024)) { toast("Image trop lourde."); return }
            if (avatarMode) {
                OApi.request("PUT", "/v1/avatar", data, "image/jpeg") { code, d ->
                    if (code == 200) {
                        OImg.forget("/v1/avatar/" + Uri.encode(myName()))
                        toast("Photo mise à jour. Elle s'actualisera dans quelques instants.")
                        if (alive && sub == 4) go(4)
                    } else {
                        var o: JSONObject? = null
                        try { if (d != null) o = JSONObject(String(d, Charsets.UTF_8)) } catch (e: Exception) { }
                        toast(if (code == 429) "Une seule photo de profil par jour." else OApi.err(code, o))
                    }
                }
            } else {
                val max = if (isModder()) 3 else 1
                if (pendImgs.size >= max) pendImgs.clear()
                pendImgs.add(data)
                pendLabel?.text = "Photo " + pendImgs.size + "/" + max
            }
        } catch (e: Exception) {
            toast("Image illisible.")
        }
    }

    // ---------- speedrun ----------
    private fun speedScreen() {
        val col = scrollCol()
        val my = gen
        val hero = LinearLayout(act)
        hero.orientation = LinearLayout.VERTICAL
        hero.setPadding(dp(14), dp(14), dp(14), dp(14))
        hero.background = ui.shape(Color.rgb(120, 76, 20), 14)
        hero.addView(ui.tv("⏱ Speedrun", 22f, Color.WHITE, true))
        hero.addView(ui.tv("Le classement de la communauté, avec les temps de speedrun.com.", 13f, Color.argb(230, 255, 255, 255), false), ui.params(2))
        col.addView(hero)
        val tabs = LinearLayout(act)
        tabs.orientation = LinearLayout.HORIZONTAL
        val nm = arrayOf("Classement", "Mon compte")
        for (i in nm.indices) tabs.addView(ui.chip(nm[i], srView == i, Pal.card) { srView = i; go(2) }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, if (i == 0) 0 else 8, 0))
        col.addView(tabs, ui.params(10))
        if (srView == 1) { srAccount(col); return }
        val list = LinearLayout(act)
        list.orientation = LinearLayout.VERTICAL
        col.addView(list, ui.params(8))
        val cached = sp.getString("srtop", "") ?: ""
        val at = sp.getLong("srtopAt", 0)
        if (cached.isNotEmpty() && System.currentTimeMillis() - at < 900000) {
            try { srRows(list, JSONObject(cached)); return } catch (e: Exception) { }
        }
        list.addView(ui.tv("Chargement du classement…", 14f, Pal.sub, false))
        OApi.request("GET", "/v1/speedrun/top", null, null) { code, data ->
            if (my != gen || !alive) return@request
            list.removeAllViews()
            if (code == 200 && data != null) {
                val txt = String(data, Charsets.UTF_8)
                sp.edit().putString("srtop", txt).putLong("srtopAt", System.currentTimeMillis()).apply()
                try { srRows(list, JSONObject(txt)) } catch (e: Exception) { list.addView(ui.tv("Données illisibles.", 14f, Pal.bad, false)) }
                srMaybeRefresh(txt)
            } else list.addView(ui.tv(OApi.err(code, null), 14f, Pal.bad, false))
        }
    }

    // met à jour ses propres temps (au plus une fois toutes les 6 h)
    private fun srMaybeRefresh(txt: String) {
        try {
            val a = JSONObject(txt).optJSONArray("top") ?: return
            for (i in 0 until a.length()) {
                val d = a.optJSONObject(i) ?: continue
                if (d.s("u").equals(myName(), true) && System.currentTimeMillis() - d.optLong("at", 0) > 6L * 3600000 && System.currentTimeMillis() - sp.getLong("srRef", 0) > 6L * 3600000) {
                    sp.edit().putLong("srRef", System.currentTimeMillis()).apply()
                    OApi.call("POST", "/v1/speedrun/refresh", null) { c, _ -> if (c == 200) sp.edit().remove("srtop").apply() }
                }
            }
        } catch (e: Exception) { }
    }

    private fun srRows(list: LinearLayout, o: JSONObject) {
        val a = o.optJSONArray("top")
        if (a == null || a.length() == 0) {
            list.addView(ui.tv("Aucun speedrunner validé pour l'instant. Lie ton compte speedrun.com dans « Mon compte ».", 14f, Pal.sub, false))
            return
        }
        val medal = intArrayOf(Color.rgb(255, 200, 60), Color.rgb(200, 208, 220), Color.rgb(205, 127, 70))
        for (i in 0 until a.length()) {
            val d = a.optJSONObject(i) ?: continue
            val row = LinearLayout(act)
            row.orientation = LinearLayout.HORIZONTAL
            row.gravity = Gravity.CENTER_VERTICAL
            row.setPadding(dp(10), dp(10), dp(10), dp(10))
            row.background = ui.shape(Pal.card, 12)
            val rk = ui.tv("#" + (i + 1), if (i < 3) 18f else 15f, if (i < 3) medal[i] else Pal.sub, true)
            row.addView(rk, LinearLayout.LayoutParams(dp(44), ViewGroup.LayoutParams.WRAP_CONTENT))
            row.addView(avatar(d.s("u"), d.s("cs"), 40), LinearLayout.LayoutParams(dp(40), dp(40)))
            val mid = LinearLayout(act)
            mid.orientation = LinearLayout.VERTICAL
            mid.setPadding(dp(10), 0, dp(6), 0)
            val nr = LinearLayout(act)
            nr.orientation = LinearLayout.HORIZONTAL
            nr.gravity = Gravity.CENTER_VERTICAL
            nr.addView(nameView(d.s("u"), d.s("cs")))
            tagPills(nr, d.s("tg"))
            mid.addView(nr)
            val pb = d.optJSONArray("pb")
            if (pb != null && pb.length() > 0) {
                val b0 = pb.optJSONObject(0)
                if (b0 != null) {
                    val t = ui.tv(b0.s("g") + " · " + b0.s("c") + "  " + srTime(b0.optDouble("t", 0.0)) + "  (#" + b0.optLong("p") + ")", 12f, Pal.sub, false)
                    t.maxLines = 2
                    mid.addView(t)
                }
            }
            row.addView(mid, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            row.addView(ui.tv("" + d.optLong("s") + " pts", 14f, Pal.gold, true))
            val pu = d.s("u")
            row.setOnClickListener { openProfile(pu) }
            list.addView(row, ui.params(if (i == 0) 0 else 8))
        }
        list.addView(ui.tv("Score : 100 pts pour une 1re place mondiale, moins ensuite.", 12f, Pal.sub, false), ui.params(10))
    }

    private fun srAccount(col: LinearLayout) {
        val sr = meJ?.optJSONObject("sr")
        val st = sr?.optInt("st", 0) ?: 0
        val card = LinearLayout(act)
        card.orientation = LinearLayout.VERTICAL
        card.setPadding(dp(14), dp(12), dp(14), dp(14))
        card.background = ui.shape(Pal.card, 12)
        card.addView(ui.tv("Ton compte speedrun.com", 16f, Pal.txt, true))
        if (st == 0) {
            card.addView(ui.tv("Entre ton pseudo speedrun.com. Après validation par l'équipe, tes records apparaissent ici et sur ton profil.", 13f, Pal.sub, false), ui.params(6))
            val f = ui.field("Pseudo speedrun.com", "")
            card.addView(f, ui.params(10))
            card.addView(ui.btn("Envoyer", true) { srLink(f.text.toString().trim()) }, ui.params(8))
        } else if (st == 1) {
            card.addView(ui.tv("Demande envoyée pour « " + (sr?.s("n") ?: "") + " » : en attente de validation.", 14f, Pal.txt, false), ui.params(6))
            card.addView(ui.btn("Annuler la demande", false) { srLink("") }, ui.params(8))
        } else {
            card.addView(ui.tv("Compte validé : " + (sr?.s("n") ?: "") + "  ·  " + sr?.optLong("s") + " pts", 14f, Pal.gold, true), ui.params(6))
            card.addView(ui.btn("Actualiser mes temps", true) {
                OApi.call("POST", "/v1/speedrun/refresh", null) { c, r ->
                    toast(if (c == 200) (if (r?.optBoolean("cached", false) == true) "Déjà à jour (toutes les 30 minutes)." else "Tes temps sont à jour.") else OApi.err(c, r))
                    sp.edit().remove("srtop").apply()
                    loadMe(true)
                }
            }, ui.params(8))
            card.addView(ui.btn("Délier", false) { srLink("") }, ui.params(8))
        }
        col.addView(card, ui.params(0))
    }

    private fun srLink(name: String) {
        OApi.call("PUT", "/v1/speedrun", JSONObject().put("name", name)) { code, r ->
            if (code == 200) {
                val s = r?.optInt("state", 0) ?: 0
                toast(if (s == 0) "Compte délié." else if (s == 2) "Compte validé !" else "Demande envoyée : elle doit être validée.")
                sp.edit().remove("srtop").apply()
                loadMe(true)
            } else toast(OApi.err(code, r))
        }
    }

    // ---------- messages ----------
    private fun msgScreen() {
        val my = gen
        if (threadWith != null) { threadScreen(threadWith!!); return }
        val col = scrollCol()
        val f = ui.field("Écrire à un pseudo", "")
        val r = LinearLayout(act)
        r.orientation = LinearLayout.HORIZONTAL
        r.addView(f, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        r.addView(ui.btn("Ouvrir", true) {
            val p = f.text.toString().trim()
            if (p.isNotEmpty()) openThread(p)
        }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0))
        col.addView(r)
        val list = LinearLayout(act)
        list.orientation = LinearLayout.VERTICAL
        col.addView(list, ui.params(10))
        list.addView(ui.tv("Chargement…", 14f, Pal.sub, false))
        OApi.call("GET", "/v1/dm", null) { code, o ->
            if (my != gen || !alive) return@call
            list.removeAllViews()
            if (code == 200 && o != null) {
                val a = o.optJSONArray("chats")
                if (a == null || a.length() == 0) list.addView(ui.tv("Aucune conversation.", 14f, Pal.sub, false))
                else {
                    var tot = 0
                    for (i in 0 until a.length()) {
                        val c = a.optJSONObject(i) ?: continue
                        val un = c.optInt("unread", 0)
                        tot += un
                        val row = LinearLayout(act)
                        row.orientation = LinearLayout.HORIZONTAL
                        row.gravity = Gravity.CENTER_VERTICAL
                        row.setPadding(dp(10), dp(10), dp(10), dp(10))
                        row.background = ui.shape(Pal.card, 12)
                        row.addView(avatar(c.s("pseudo"), "", 40), LinearLayout.LayoutParams(dp(40), dp(40)))
                        val mid = LinearLayout(act)
                        mid.orientation = LinearLayout.VERTICAL
                        mid.setPadding(dp(10), 0, dp(6), 0)
                        mid.addView(ui.tv(c.s("pseudo"), 15f, Pal.txt, true))
                        val last = ui.tv((if (c.optBoolean("mine")) "Toi : " else "") + c.s("last"), 13f, Pal.sub, false)
                        last.maxLines = 1
                        mid.addView(last)
                        row.addView(mid, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                        if (un > 0) row.addView(pill("" + un, Pal.gold))
                        val pu = c.s("pseudo")
                        row.setOnClickListener { openThread(pu) }
                        list.addView(row, ui.params(if (i == 0) 0 else 8))
                    }
                    unread = tot
                    buildChips()
                }
            } else list.addView(ui.tv(OApi.err(code, o), 14f, Pal.bad, false))
        }
    }

    private fun openThread(p: String) {
        threadWith = p
        threadLast = 0
        go(3)
    }

    private val threadRun = object : Runnable {
        override fun run() {
            val p = threadWith
            if (alive && resumed && p != null) fetchThread(p, false)
            h.postDelayed(this, 30000)
        }
    }

    private fun threadScreen(p: String) {
        val top = LinearLayout(act)
        top.orientation = LinearLayout.HORIZONTAL
        top.gravity = Gravity.CENTER_VERTICAL
        top.setPadding(dp(14), dp(4), dp(14), dp(4))
        val bk = ui.tv("←", 22f, Pal.gold, true)
        bk.setPadding(0, 0, dp(14), 0)
        bk.setOnClickListener { back() }
        top.addView(bk)
        val nm = ui.tv(p, 17f, Pal.txt, true)
        nm.setOnClickListener { openProfile(p) }
        top.addView(nm)
        content?.addView(top)
        val sv = ScrollView(act)
        val col = LinearLayout(act)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(14), dp(6), dp(14), dp(10))
        sv.addView(col)
        content?.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        threadCol = col
        threadSv = sv
        val inp = LinearLayout(act)
        inp.orientation = LinearLayout.HORIZONTAL
        inp.setPadding(dp(10), dp(4), dp(10), dp(6))
        val f = ui.field("Message", "")
        inp.addView(f, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        inp.addView(ui.btn("Envoyer", true) {
            val t = f.text.toString().trim()
            if (t.isEmpty()) return@btn
            OApi.call("POST", "/v1/dm/" + Uri.encode(p), JSONObject().put("text", t)) { code, r ->
                if (code == 200) { f.setText(""); fetchThread(p, false) } else toast(OApi.err(code, r))
            }
        }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0))
        content?.addView(inp)
        fetchThread(p, true)
        h.removeCallbacks(threadRun)
        h.postDelayed(threadRun, 30000)
    }

    private fun fetchThread(p: String, first: Boolean) {
        val my = gen
        OApi.call("GET", "/v1/dm/" + Uri.encode(p) + "?after=" + threadLast, null) { code, o ->
            if (my != gen || !alive || threadWith != p) return@call
            val col = threadCol ?: return@call
            if (code == 200 && o != null) {
                val a = o.optJSONArray("msgs")
                if (a != null) for (i in 0 until a.length()) {
                    val m = a.optJSONObject(i) ?: continue
                    threadLast = Math.max(threadLast, m.optLong("id"))
                    val mine = m.optBoolean("mine")
                    val sys = m.optBoolean("sys")
                    val t = ui.tv(if (m.s("text").isEmpty() && m.s("media").isNotEmpty()) "[image]" else m.s("text"), 15f, if (mine) Pal.dark else Pal.txt, false)
                    t.setPadding(dp(12), dp(8), dp(12), dp(8))
                    if (sys) {
                        t.setTextColor(Pal.sub); t.gravity = Gravity.CENTER
                        col.addView(t, ui.params(6))
                    } else {
                        t.background = ui.shape(if (mine) Pal.gold else Pal.card2, 14)
                        val lp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
                        lp.topMargin = dp(6)
                        lp.gravity = if (mine) Gravity.END else Gravity.START
                        lp.leftMargin = dp(if (mine) 48 else 0)
                        lp.rightMargin = dp(if (mine) 0 else 48)
                        col.addView(t, lp)
                    }
                }
                if (a != null && a.length() > 0) { threadSv?.post { threadSv?.fullScroll(View.FOCUS_DOWN) }; if (!first) unread = Math.max(0, unread) }
                if (first && (a == null || a.length() == 0)) col.addView(ui.tv("Aucun message. Dis bonjour !", 14f, Pal.sub, false))
                if (first && !o.optBoolean("can_send", true)) toast("Tu ne peux pas écrire à cette personne (compte privé).")
            } else if (first) col.addView(ui.tv(OApi.err(code, o), 14f, Pal.bad, false))
        }
    }

    // ---------- profil ----------
    private fun openProfile(p: String) {
        threadWith = null
        h.removeCallbacks(threadRun)
        profUser = if (p.equals(myName(), true)) null else p
        go(4)
    }

    private fun profScreen() {
        val col = scrollCol()
        val my = gen
        val u = profUser
        val self = u == null
        col.addView(ui.tv("Chargement…", 14f, Pal.sub, false))
        OApi.call("GET", if (self) "/v1/me" else "/v1/users/" + Uri.encode(u!!), null) { code, o ->
            if (my != gen || !alive) return@call
            col.removeAllViews()
            if (code != 200 || o == null) { col.addView(ui.tv(OApi.err(code, o), 14f, Pal.bad, false)); return@call }
            if (self) meJ = o
            val pseudo = o.s("pseudo")
            val cs = o.s("cosm")
            val head = LinearLayout(act)
            head.orientation = LinearLayout.HORIZONTAL
            head.gravity = Gravity.CENTER_VERTICAL
            head.setPadding(dp(14), dp(14), dp(14), dp(14))
            head.background = ui.shape(Pal.card, 14)
            head.addView(avatar(pseudo, cs, 72), LinearLayout.LayoutParams(dp(72), dp(72)))
            val hc = LinearLayout(act)
            hc.orientation = LinearLayout.VERTICAL
            hc.setPadding(dp(14), 0, 0, 0)
            val nr = LinearLayout(act)
            nr.orientation = LinearLayout.HORIZONTAL
            nr.gravity = Gravity.CENTER_VERTICAL
            val nv = nameView(pseudo, cs)
            nv.textSize = 20f
            nr.addView(nv)
            val bdg = o.s("badge")
            if (bdg.isNotEmpty()) nr.addView(pill(if (bdg == "admin") "ADMIN" else bdg.uppercase(), if (bdg == "admin") Pal.bad else Pal.gold), ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 6, 0))
            val ta = o.optJSONArray("tags")
            val sbt = StringBuilder()
            if (ta != null) for (i in 0 until ta.length()) sbt.append(ta.optString(i)).append(',')
            tagPills(nr, sbt.toString())
            hc.addView(nr)
            if (o.optBoolean("online", false)) hc.addView(ui.tv("● en ligne", 12f, Pal.good, false))
            hc.addView(ui.tv("" + o.optLong("followers") + " abonnés  ·  " + o.optLong("following") + " abonnements  ·  " + o.optLong("posts") + " posts", 12f, Pal.sub, false), ui.params(2))
            head.addView(hc, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            col.addView(head)
            if (o.s("bio").isNotEmpty()) col.addView(ui.tv(o.s("bio"), 14f, Pal.txt, false), ui.params(10))
            if (self) {
                col.addView(ui.tv("Points : " + (if (points >= 0) points.toString() else "…"), 14f, Pal.gold, true), ui.params(8))
                val bio = ui.field("Quelques mots sur toi", o.s("bio"))
                col.addView(bio, ui.params(10))
                col.addView(ui.btn("Enregistrer la description", true) {
                    OApi.call("PATCH", "/v1/me", JSONObject().put("bio", bio.text.toString())) { c, r -> toast(if (c == 200) "Profil enregistré." else OApi.err(c, r)) }
                }, ui.params(8))
                val pub = o.s("privacy") == "public"
                val pr = LinearLayout(act)
                pr.orientation = LinearLayout.HORIZONTAL
                pr.addView(ui.chip("Privé", !pub, Pal.card) { setPrivacy("private") })
                pr.addView(ui.chip("Public", pub, Pal.card) { setPrivacy("public") }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0))
                col.addView(pr, ui.params(10))
                col.addView(ui.btn("Changer la photo de profil", false) { pickMode = 1; pickImage() }, ui.params(10))
            } else {
                val rel = o.s("relation")
                val rr = LinearLayout(act)
                rr.orientation = LinearLayout.HORIZONTAL
                val fb = ui.btn(when (rel) { "following" -> "Abonné"; "pending" -> "Demande envoyée"; else -> "S'abonner" }, rel == "none") { }
                fb.setOnClickListener {
                    val m = if (rel == "none") "POST" else "DELETE"
                    OApi.call(m, "/v1/follow/" + Uri.encode(pseudo), null) { c, r -> if (c == 200) go(4) else toast(OApi.err(c, r)) }
                }
                rr.addView(fb, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                rr.addView(ui.btn("Message", false) { openThread(pseudo) }, ui.lp(0, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0).also { it.weight = 1f })
                col.addView(rr, ui.params(10))
            }
            // records speedrun
            val sr = o.optJSONObject("sr")
            if (sr != null && sr.optInt("st") == 2) {
                val box = LinearLayout(act)
                box.orientation = LinearLayout.VERTICAL
                box.setPadding(dp(12), dp(10), dp(12), dp(10))
                box.background = ui.shape(Pal.card, 12)
                box.addView(ui.tv("Speedrun  ·  " + sr.optLong("s") + " pts", 16f, Color.rgb(255, 190, 60), true))
                val pb = sr.optJSONArray("pb")
                if (pb != null) for (i in 0 until Math.min(6, pb.length())) {
                    val d = pb.optJSONObject(i) ?: continue
                    val t = ui.tv("#" + d.optLong("p") + "  " + d.s("g") + " · " + d.s("c") + "  " + srTime(d.optDouble("t", 0.0)), 13f, Pal.txt, false)
                    val ru = d.s("u")
                    if (ru.isNotEmpty()) t.setOnClickListener { openLink(ru, false) }
                    box.addView(t, ui.params(6))
                }
                col.addView(box, ui.params(10))
            } else if (self) {
                col.addView(ui.btn("Lier mon compte speedrun.com", false) { srView = 1; go(2) }, ui.params(10))
            }
            if (self) col.addView(ui.btn("Se déconnecter", false) { logout(true) }, ui.params(16))
        }
    }

    private fun setPrivacy(v: String) {
        OApi.call("PATCH", "/v1/me", JSONObject().put("privacy", v)) { c, r -> if (c == 200) go(4) else toast(OApi.err(c, r)) }
    }

    // ---------- boutique ----------
    private fun itemName(id: String): String {
        val c = id.indexOf(':')
        if (c <= 0) return id
        val k = id.substring(0, c)
        val v = id.substring(c + 1).toIntOrNull() ?: return id
        val kind = when (k) { "text" -> "Texte"; "ring" -> "Anneau"; "card" -> "Cadre de profil"; "bubble" -> "Bulles"; "iconf" -> "Cadre d'icône"; "title" -> "Titre"; else -> "Icônes de jeux" }
        val nm = if (k == "title") (if (v in titleName.indices) titleName[v] else "?") else if (k == "gicons") "" else (if (v in tierName.indices) tierName[v] else "?")
        return kind + (if (nm.isNotEmpty()) " · " + nm else "")
    }

    private fun shopScreen() {
        val col = scrollCol()
        val my = gen
        val cur = shopJ
        if (cur != null && System.currentTimeMillis() - shopAt < 120000) { renderShop(col, cur); return }
        col.addView(ui.tv("Chargement de la boutique…", 14f, Pal.sub, false))
        OApi.call("GET", "/v1/shop", null) { code, o ->
            if (my != gen || !alive) return@call
            col.removeAllViews()
            if (code == 200 && o != null) {
                shopJ = o; shopAt = System.currentTimeMillis(); points = o.optLong("points", points)
                renderShop(col, o)
            } else col.addView(ui.tv(OApi.err(code, o), 14f, Pal.bad, false))
        }
    }

    private fun renderShop(col: LinearLayout, o: JSONObject) {
        val admin = o.optBoolean("admin", false)
        col.addView(ui.tv(if (admin) "∞ points (admin)" else "" + o.optLong("points") + " points", 18f, Pal.gold, true))
        col.addView(ui.tv("Publier +5  ·  J'aime +1  ·  Commentaire +2  ·  10 points toutes les 10 min de présence", 12f, Pal.sub, false), ui.params(2))
        val hs = HorizontalScrollView(act)
        hs.isHorizontalScrollBarEnabled = false
        val row = LinearLayout(act)
        row.orientation = LinearLayout.HORIZONTAL
        hs.addView(row)
        for (i in catName.indices) row.addView(ui.chip(catName[i], shopCat == i, if (i == 0) Pal.card2 else Pal.card) { shopCat = i; go(5) }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, if (i == 0) 0 else 8, 0))
        col.addView(hs, ui.params(10))
        val key = catKey[shopCat]
        if (key == "chest") {
            col.addView(ui.tv("1 objet au hasard. Doublon : 40 % rendus.", 12f, Pal.sub, false), ui.params(10))
            for (i in chestName.indices) {
                val r = LinearLayout(act)
                r.orientation = LinearLayout.HORIZONTAL
                r.gravity = Gravity.CENTER_VERTICAL
                r.setPadding(dp(12), dp(12), dp(12), dp(12))
                r.background = ui.shape(Pal.card, 12)
                r.addView(ui.tv(chestName[i], 15f, Pal.txt, true), LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                val ci = i
                r.addView(ui.btn("Ouvrir  " + chestPrice[i], true) { openChest(ci) })
                col.addView(r, ui.params(8))
            }
            return
        }
        val owned = HashSet<String>()
        val oa = o.optJSONArray("owned")
        if (oa != null) for (i in 0 until oa.length()) owned.add(oa.optString(i))
        val eq = o.s("equipped")
        val prices = HashMap<String, Long>()
        val cat = o.optJSONArray("catalog")
        if (cat != null) for (i in 0 until cat.length()) { val e = cat.optJSONArray(i) ?: continue; prices[e.optString(0)] = e.optLong(1) }
        val count = if (key == "title") titleName.size else if (key == "gicons") 1 else 10
        for (i in 0 until count) {
            val id = key + ":" + (if (key == "gicons") 1 else i)
            val price = prices[id] ?: continue
            val has = owned.contains(id)
            val on = has && cosmGet(eq, key) == (if (key == "gicons") 1 else i)
            val r = LinearLayout(act)
            r.orientation = LinearLayout.HORIZONTAL
            r.gravity = Gravity.CENTER_VERTICAL
            r.setPadding(dp(12), dp(10), dp(12), dp(10))
            r.background = ui.shape(Pal.card, 12)
            val dotc = if (key == "title" || key == "gicons") Pal.gold else tierCol[i]
            val dv = View(act)
            dv.background = GradientDrawable().also { it.shape = GradientDrawable.OVAL; it.setColor(dotc) }
            r.addView(dv, LinearLayout.LayoutParams(dp(14), dp(14)))
            val nm = ui.tv(itemName(id), 14f, Pal.txt, true)
            nm.setPadding(dp(10), 0, dp(6), 0)
            r.addView(nm, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            val val_ = if (key == "gicons") 1 else i
            if (!has) r.addView(ui.btn("" + price, true) { shopBuy(id) })
            else r.addView(ui.btn(if (on) "Retirer" else "Équiper", on) { shopEquip(key, if (on) -1 else val_) })
            col.addView(r, ui.params(8))
        }
    }

    private fun shopBuy(id: String) {
        OApi.call("POST", "/v1/shop/buy", JSONObject().put("id", id)) { code, r ->
            if (code == 200) { toast("Acheté."); shopJ = null; go(5) } else toast(OApi.err(code, r))
        }
    }

    private fun shopEquip(slot: String, v: Int) {
        val o = JSONObject().put("slot", slot)
        if (v < 0) o.put("value", JSONObject.NULL) else o.put("value", v)
        OApi.call("POST", "/v1/shop/equip", o) { code, r ->
            if (code == 200) {
                shopJ = null; feedCache.clear()
                for (k in arrayOf("/v1/avatar/" + Uri.encode(myName()))) OImg.forget(k)
                go(5)
            } else toast(OApi.err(code, r))
        }
    }

    private fun openChest(ci: Int) {
        OApi.call("POST", "/v1/chest/open", JSONObject().put("c", ci)) { code, r ->
            if (code == 200 && r != null) {
                val id = r.s("id")
                val cls = r.optInt("cls", 0)
                val refund = r.optLong("refund", 0)
                points = r.optLong("points", points)
                shopJ = null
                val tier = if (cls in tierName.indices) tierName[cls] else ""
                val msg = itemName(id) + "\nRareté : " + tier + (if (refund > 0) "\n\nDéjà possédé : " + refund + " points rendus." else "")
                AlertDialog.Builder(act).setTitle(chestName[ci]).setMessage(msg).setPositiveButton("OK") { _, _ -> if (alive && sub == 5) go(5) }.show()
            } else toast(OApi.err(code, r))
        }
    }
}
