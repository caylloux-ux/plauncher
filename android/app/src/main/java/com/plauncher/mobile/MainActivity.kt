package com.plauncher.mobile

import android.app.Activity
import android.app.AlertDialog
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Color
import android.graphics.drawable.ColorDrawable
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.text.Editable
import android.text.InputType
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.AbsListView
import android.widget.BaseAdapter
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.GridView
import android.widget.HorizontalScrollView
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import com.google.zxing.integration.android.IntentIntegrator
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : Activity() {
    private lateinit var st: Store
    private lateinit var ui: Ui
    private lateinit var root: FrameLayout
    private lateinit var bgImg: ImageView
    private lateinit var scrim: View
    private lateinit var body: LinearLayout
    private lateinit var detailLayer: FrameLayout
    private lateinit var dot: TextView
    private lateinit var trophy: TextView
    private lateinit var gear: TextView
    private lateinit var updBar: TextView
    private val tabT = ArrayList<TextView>()
    private val tabL = ArrayList<View>()
    private val h = Handler(Looper.getMainLooper())

    private var screen = 0
    private var rooms = mutableListOf<Room>()
    private var openRoom: Room? = null
    private val logs = HashMap<String, MutableList<Msg>>()
    private val syncing = HashSet<String>()
    private var convCol: LinearLayout? = null
    private var convScroll: ScrollView? = null
    private var msgStatus = ""

    private var lib: Lib? = null
    private var syncStatus = ""
    private var syncOk = false
    private var syncBusy = false
    private var lastSync = 0L
    private var flushing = false
    @Volatile private var remoteAlive = true
    private var remoteCool = 0L

    // library filters (kept while switching tabs)
    private var fQ = ""
    private var fFav = false
    private var fPlat = ""
    private var fTag = ""
    private var sortMode = 0
    private var gridAd: GridAd? = null
    private var countT: TextView? = null
    private var chipHolder: LinearLayout? = null

    private var detail: Game? = null
    private var detailCommit: (() -> Unit)? = null

    private var updInfo: Updater.Info? = null
    private var updReady = false
    private var updBusy = false
    private var lastUpdCheck = 0L

    private val REQ_IMG = 7711
    private val REQ_OPIC = 7712
    private lateinit var onl: OnlineUi

    private fun dp(v: Int): Int = ui.dp(v)
    private fun toast(t: String) { Toast.makeText(this, Lang.t(t), Toast.LENGTH_SHORT).show() }
    private fun clock(ts: Long): String = SimpleDateFormat("HH:mm", Locale.getDefault()).format(Date(ts * 1000))
    private fun myName(): String = if (st.name.isEmpty()) "Téléphone" else st.name

    @Suppress("DEPRECATION")
    private fun curBuild(): Int = try { packageManager.getPackageInfo(packageName, 0).versionCode } catch (e: Exception) { 0 }

    private fun curName(): String = try { packageManager.getPackageInfo(packageName, 0).versionName ?: "" } catch (e: Exception) { "" }

    // ---------- lifecycle ----------
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        st = Store(this)
        Lang.init(this)
        ui = Ui(this)
        onl = OnlineUi(this, ui, REQ_OPIC)
        Icons.init(this, st)
        rooms = st.loadRooms()
        lib = Lib.parse(st.lib)

        root = FrameLayout(this)
        root.setBackgroundColor(Pal.bg)
        bgImg = ImageView(this)
        bgImg.scaleType = ImageView.ScaleType.CENTER_CROP
        root.addView(bgImg, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        scrim = View(this)
        scrim.setBackgroundColor(Color.parseColor("#D2121317"))
        root.addView(scrim, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        val main = LinearLayout(this)
        main.orientation = LinearLayout.VERTICAL
        main.fitsSystemWindows = true
        root.addView(main, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        // top bar: logo, sync dot, achievements, settings
        val top = LinearLayout(this)
        top.orientation = LinearLayout.HORIZONTAL
        top.gravity = Gravity.CENTER_VERTICAL
        top.setPadding(dp(16), dp(6), dp(6), 0)
        top.addView(ui.tv("PLauncher", 20f, Pal.gold, true), LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        dot = ui.tv("●", 14f, Pal.sub, false)
        dot.setPadding(dp(10), dp(8), dp(10), dp(8))
        dot.setOnClickListener {
            if (st.linked()) { refreshLib(true); toast(if (syncStatus.isEmpty()) "Synchronisation…" else syncStatus) } else show(4)
        }
        top.addView(dot)
        trophy = ui.tv("🏆", 18f, Pal.sub, false)
        trophy.setPadding(dp(10), dp(8), dp(10), dp(8))
        trophy.setOnClickListener { show(3) }
        top.addView(trophy)
        gear = ui.tv("⚙", 22f, Pal.sub, false)
        gear.setPadding(dp(10), dp(6), dp(10), dp(6))
        gear.setOnClickListener { show(4) }
        top.addView(gear)
        main.addView(top)

        // tabs like the PC launcher
        val tabs = LinearLayout(this)
        tabs.orientation = LinearLayout.HORIZONTAL
        val names = arrayOf("Accueil", "Bibliothèque", "Messages", "Online")
        for (i in names.indices) {
            val col = LinearLayout(this)
            col.orientation = LinearLayout.VERTICAL
            val t = ui.tv(names[i], 15f, Pal.sub, true)
            t.gravity = Gravity.CENTER
            t.setPadding(0, dp(10), 0, dp(8))
            val ln = View(this)
            col.addView(t, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
            col.addView(ln, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(2)))
            val idx = i
            col.setOnClickListener { show(if (idx == 3) 5 else idx) }
            tabT.add(t)
            tabL.add(ln)
            tabs.addView(col, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        }
        main.addView(tabs)

        updBar = ui.tv("", 14f, Pal.dark, true)
        updBar.gravity = Gravity.CENTER
        updBar.setPadding(dp(12), dp(10), dp(12), dp(10))
        updBar.background = ui.shape(Pal.gold, 0)
        updBar.visibility = View.GONE
        updBar.setOnClickListener { onUpdClick() }
        main.addView(updBar)

        body = LinearLayout(this)
        body.orientation = LinearLayout.VERTICAL
        main.addView(body, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))

        detailLayer = FrameLayout(this)
        detailLayer.setBackgroundColor(Color.parseColor("#F5121317"))
        detailLayer.fitsSystemWindows = true
        detailLayer.visibility = View.GONE
        root.addView(detailLayer, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        setContentView(root)
        applyBg()
        show(if (st.linked() || rooms.isNotEmpty()) 0 else 4)
        checkUpdate(true)
        if (!Lang.chosen()) askLang()
    }

    private fun askLang() {
        AlertDialog.Builder(this)
            .setTitle("Langue / Language")
            .setCancelable(false)
            .setItems(arrayOf("Français", "English")) { _, w ->
                Lang.set(w == 1)
                recreate()
            }
            .show()
    }

    override fun onResume() {
        super.onResume()
        remoteAlive = true
        onl.onResume()
        if (screen == 2 && openRoom != null) startPoll()
        if (st.linked()) refreshLib(false)
        checkUpdate(false)
        h.removeCallbacks(autoRun)
        h.postDelayed(autoRun, 45000)
    }

    override fun onPause() {
        super.onPause()
        remoteAlive = false
        onl.onPause()
        stopPoll()
        h.removeCallbacks(autoRun)
        detailCommit?.invoke()
    }

    private val autoRun = object : Runnable {
        override fun run() {
            if (st.linked() && detail == null && (screen == 0 || screen == 1)) refreshLib(false)
            h.postDelayed(this, 45000)
        }
    }

    @Suppress("DEPRECATION")
    override fun onBackPressed() {
        if (detail != null) {
            closeDetail()
        } else if (screen == 2 && openRoom != null) {
            show(2)
        } else if (screen == 5 && onl.back()) {
            // retour à l'intérieur de l'Online
        } else {
            super.onBackPressed()
        }
    }

    private fun show(n: Int) {
        if (screen == 5) onl.leave()
        screen = n
        openRoom = null
        stopPoll()
        body.removeAllViews()
        for (i in 0 until tabT.size) {
            val on = (if (n == 5) 3 else n) == i
            tabT[i].setTextColor(if (on) Pal.gold else Pal.sub)
            tabL[i].setBackgroundColor(if (on) Pal.gold else Color.TRANSPARENT)
        }
        trophy.setTextColor(if (n == 3) Pal.gold else Pal.sub)
        gear.setTextColor(if (n == 4) Pal.gold else Pal.sub)
        when (n) {
            0 -> homeScreen()
            1 -> libScreen()
            2 -> msgScreen()
            3 -> achScreen()
            5 -> onl.show(body)
            else -> setScreen()
        }
    }

    private fun page(): LinearLayout {
        val sv = ScrollView(this)
        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(16), dp(12), dp(16), dp(24))
        sv.addView(col)
        body.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        return col
    }

    private fun section(col: LinearLayout, t: String) {
        col.addView(ui.tv(t, 17f, Pal.gold, true), ui.params(18))
    }

    // ---------- sync with the PC (local network) ----------
    private fun bgFile(): File = File(filesDir, "bg.jpg")

    private fun applyBg() {
        var ok = false
        val f = bgFile()
        if (f.exists()) {
            try {
                val bmp = BitmapFactory.decodeFile(f.path)
                if (bmp != null) {
                    bgImg.setImageBitmap(bmp)
                    ok = true
                }
            } catch (e: Throwable) {
            }
        }
        if (!ok) bgImg.setImageDrawable(null)
        bgImg.visibility = if (ok) View.VISIBLE else View.GONE
        scrim.visibility = if (ok) View.VISIBLE else View.GONE
    }

    private fun refreshLib(force: Boolean) {
        if (!st.linked() || syncBusy) return
        val now = System.currentTimeMillis()
        if (!force && now - lastSync < 20000) return
        lastSync = now
        syncBusy = true
        Thread {
            // edits made while the PC was away go first
            val pend = st.drainPend()
            if (pend.isNotEmpty()) {
                val back = mutableListOf<Array<String>>()
                var fail = false
                for (p in pend) {
                    if (fail) { back.add(p); continue }
                    if (!sendEdit(p[0], p[1], p[2])) { fail = true; back.add(p) }
                }
                if (back.isNotEmpty()) st.requeue(back)
            }
            var raw = Net.fetchLib(st)
            var viaNet = false
            if (raw == null && st.sync.isNotEmpty() && (force || System.currentTimeMillis() > remoteCool)) {
                h.post {
                    syncStatus = "PC non joignable en local : demande via internet (jusqu'à 3 min)…"
                    dot.setTextColor(Pal.gold)
                }
                raw = Remote.fetch(st) { remoteAlive }
                if (raw != null) viaNet = true else remoteCool = System.currentTimeMillis() + 5 * 60 * 1000
            }
            var bgChanged = false
            var libChanged = true
            var newLib: Lib? = null
            if (raw != null) {
                newLib = Lib.parse(raw)
                val nl = newLib
                if (nl != null) {
                    libChanged = st.lib != raw
                    st.lib = raw
                    if (viaNet) {
                        // no background over the relay
                    } else if (st.bgv == -2L) {
                        val f = bgFile()
                        if (f.exists() && Net.pcPost(st, "/plauncher/setbg", f.readBytes(), 8000) != null) st.bgv = -1L
                    } else if (nl.bgv != st.bgv) {
                        if (nl.bgv == 0L) {
                            bgFile().delete()
                            st.bgv = 0L
                            bgChanged = true
                        } else {
                            val b = Net.pcBytes(st, "/plauncher/bg", "", 8000)
                            if (b != null && b.size > 100) {
                                try { bgFile().writeBytes(b); st.bgv = nl.bgv; bgChanged = true } catch (e: Exception) { }
                            }
                        }
                    }
                }
            }
            val bc = bgChanged
            val vn = viaNet
            val lc = libChanged
            val nl2 = newLib
            h.post {
                syncBusy = false
                if (nl2 != null) {
                    lib = nl2
                    syncOk = true
                    syncStatus = (if (vn) "Synchronisé via internet à " else "Synchronisé à ") + clock(System.currentTimeMillis() / 1000)
                    importRooms(nl2.json)
                    val d = detail
                    if (d != null) detail = nl2.byId(d.id) ?: d
                    if (bc) applyBg()
                    if (!vn) Icons.prefetch(nl2.games)
                    if (detail == null) {
                        if (lc || bc) { if (screen == 0) show(0) else if (screen == 1) applyLib() }
                    }
                } else {
                    syncOk = false
                    syncStatus = "PC injoignable (même Wi-Fi ? PLauncher ouvert sur le PC ?)"
                }
                dot.setTextColor(if (syncOk) (if (vn) Pal.gold else Pal.good) else Pal.bad)
            }
        }.start()
    }

    private fun importRooms(j: JSONObject) {
        try {
            val arr = j.optJSONArray("rooms") ?: return
            var changed = false
            if (st.name.isEmpty()) st.name = j.optString("name", "")
            for (i in 0 until arr.length()) {
                val o = arr.getJSONObject(i)
                val r = Crypto.makeRoom(o.optString("code", ""), o.optString("label", "")) ?: continue
                if (rooms.any { it.rid == r.rid }) continue
                rooms.add(r)
                changed = true
            }
            if (changed) st.saveRooms(rooms)
        } catch (e: Exception) {
        }
    }

    // edit a game: applied here at once, sent to the PC now or as soon as it is reachable
    private fun edit(g: Game, f: String, v: String) {
        val l = lib
        if (l != null) st.lib = l.json.toString()
        if (g.id.isEmpty() || !st.linked()) return
        st.addPend(g.id, f, v)
        flushPend()
    }

    private fun sendEdit(id: String, f: String, v: String): Boolean {
        if (Net.pcSet(st, id, f, v)) return true
        return st.sync.isNotEmpty() && Remote.sendEdit(st, id, f, v)
    }

    private fun flushPend() {
        if (flushing) return
        flushing = true
        Thread {
            val pend = st.drainPend()
            val back = mutableListOf<Array<String>>()
            var fail = false
            for (p in pend) {
                if (fail) { back.add(p); continue }
                if (!sendEdit(p[0], p[1], p[2])) { fail = true; back.add(p) }
            }
            if (back.isNotEmpty()) st.requeue(back)
            val ok = !fail
            h.post {
                flushing = false
                if (!ok) toast("PC injoignable : modification gardée, envoyée plus tard")
            }
        }.start()
    }

    // ---------- tiles ----------
    private fun tile(g: Game, w: Int): TileView {
        val t = TileView(this, ui, w)
        t.bind(g)
        t.setOnClickListener { openDetail(g) }
        return t
    }

    private fun tileRow(col: LinearLayout, list: List<Game>) {
        val hs = HorizontalScrollView(this)
        hs.isHorizontalScrollBarEnabled = false
        val row = LinearLayout(this)
        row.orientation = LinearLayout.HORIZONTAL
        for (g in list) row.addView(tile(g, dp(92)))
        hs.addView(row)
        col.addView(hs, ui.params(6))
    }

    private fun noLink(col: LinearLayout) {
        val c = LinearLayout(this)
        c.orientation = LinearLayout.VERTICAL
        c.setPadding(dp(16), dp(16), dp(16), dp(16))
        c.background = ui.shape(Pal.card, 16)
        c.addView(ui.tv("Aucun PC lié", 18f, Pal.txt, true))
        c.addView(ui.tv("Sur le PC : Réglages > Lier un téléphone. Puis scanne le QR code ici pour recevoir ta bibliothèque, tes icônes, tes succès et ton fond.", 14f, Pal.sub, false), ui.params(6))
        c.addView(ui.btn("Lier mon PC", true) { show(4) }, ui.params(14))
        col.addView(c, ui.params(4))
    }

    // ---------- home ----------
    private fun homeScreen() {
        val col = page()
        val l = lib
        if (!st.linked() || l == null) {
            noLink(col)
            if (st.linked()) col.addView(ui.tv(if (syncStatus.isEmpty()) "Synchronisation…" else syncStatus, 13f, Pal.sub, false), ui.params(10))
            return
        }
        val card = LinearLayout(this)
        card.orientation = LinearLayout.VERTICAL
        card.setPadding(dp(16), dp(14), dp(16), dp(14))
        card.background = ui.shape(Pal.card, 16)
        card.addView(ui.tv(if (l.name.isEmpty()) "Joueur" else l.name, 20f, Pal.txt, true))
        card.addView(ui.tv(ui.hm(l.total) + " de jeu au total", 15f, Pal.gold, true), ui.params(2))
        card.addView(
            ui.tv("" + l.games.size + " jeux · " + ui.hm(l.week) + " cette semaine · série " + l.streak + " j · succès " + l.ach + "/" + l.achTot, 12f, Pal.sub, false),
            ui.params(4)
        )
        col.addView(card)
        if (syncStatus.isNotEmpty()) col.addView(ui.tv(syncStatus, 11f, Pal.sub, false), ui.params(4))

        // platforms
        val counts = LinkedHashMap<String, Int>()
        for (g in l.games) if (g.plat.isNotEmpty()) counts[g.plat] = (counts[g.plat] ?: 0) + 1
        if (counts.isNotEmpty()) {
            section(col, "Plateformes")
            val hs = HorizontalScrollView(this)
            hs.isHorizontalScrollBarEnabled = false
            val row = LinearLayout(this)
            for ((name, n) in counts) {
                val c = LinearLayout(this)
                c.orientation = LinearLayout.VERTICAL
                c.setPadding(dp(14), dp(10), dp(14), dp(10))
                c.background = ui.shape(Pal.plat(name), 14)
                c.addView(ui.tv(name, 14f, Color.WHITE, true))
                c.addView(ui.tv("" + n + (if (n > 1) " jeux" else " jeu"), 11f, Color.parseColor("#CCFFFFFF"), false))
                c.setOnClickListener {
                    fPlat = name; fFav = false; fTag = ""; fQ = ""
                    show(1)
                }
                row.addView(c, ui.lp(dp(128), ViewGroup.LayoutParams.WRAP_CONTENT, 0, 0).also { it.rightMargin = dp(8) })
            }
            hs.addView(row)
            col.addView(hs, ui.params(8))
        }

        // tags (collections)
        val tags = l.allTags()
        if (tags.isNotEmpty()) {
            section(col, "Collections")
            val hs = HorizontalScrollView(this)
            hs.isHorizontalScrollBarEnabled = false
            val row = LinearLayout(this)
            for (t in tags) {
                val c = ui.chip(t, false, Pal.tag(t)) {
                    fTag = t; fFav = false; fPlat = ""; fQ = ""
                    show(1)
                }
                row.addView(c, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 0, 0).also { it.rightMargin = dp(8) })
            }
            hs.addView(row)
            col.addView(hs, ui.params(8))
        }

        val recent = l.games.filter { it.last > 0 }.sortedByDescending { it.last }.take(14)
        if (recent.isNotEmpty()) { section(col, "Récemment joués"); tileRow(col, recent) }
        val favs = l.games.filter { it.fav }.sortedByDescending { it.sec }.take(20)
        if (favs.isNotEmpty()) { section(col, "Favoris"); tileRow(col, favs) }
        val most = l.games.filter { it.sec > 0 }.sortedByDescending { it.sec }.take(14)
        if (most.isNotEmpty()) { section(col, "Les plus joués"); tileRow(col, most) }
        if (l.games.isEmpty()) col.addView(ui.tv("La bibliothèque du PC est vide.", 14f, Pal.sub, false), ui.params(16))
    }

    // ---------- library ----------
    private inner class GridAd(var items: List<Game>, val tw: Int) : BaseAdapter() {
        override fun getCount(): Int = items.size
        override fun getItem(position: Int): Any = items[position]
        override fun getItemId(position: Int): Long = position.toLong()
        override fun getView(position: Int, convertView: View?, parent: ViewGroup?): View {
            val t = (convertView as? TileView) ?: TileView(this@MainActivity, ui, tw).also {
                it.layoutParams = AbsListView.LayoutParams(tw, ViewGroup.LayoutParams.WRAP_CONTENT)
            }
            t.bind(items[position])
            return t
        }
    }

    private fun libScreen() {
        val wrap = LinearLayout(this)
        wrap.orientation = LinearLayout.VERTICAL
        wrap.setPadding(dp(12), dp(10), dp(12), 0)
        body.addView(wrap, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        val l = lib
        if (!st.linked() || l == null) {
            noLink(wrap)
            return
        }
        val search = ui.field("Rechercher un jeu", fQ)
        search.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun onTextChanged(s: CharSequence?, a: Int, b: Int, c: Int) {}
            override fun afterTextChanged(s: Editable?) {
                fQ = s?.toString() ?: ""
                applyLib()
            }
        })
        wrap.addView(search)
        val hs = HorizontalScrollView(this)
        hs.isHorizontalScrollBarEnabled = false
        val chips = LinearLayout(this)
        chips.orientation = LinearLayout.HORIZONTAL
        hs.addView(chips)
        chipHolder = chips
        wrap.addView(hs, ui.params(8))
        countT = ui.tv("", 12f, Pal.sub, false)
        wrap.addView(countT, ui.params(6))
        val tw = (resources.displayMetrics.widthPixels - dp(24)) / 3
        val gv = GridView(this)
        gv.numColumns = 3
        gv.stretchMode = GridView.STRETCH_COLUMN_WIDTH
        gv.selector = ColorDrawable(Color.TRANSPARENT)
        gv.isVerticalScrollBarEnabled = false
        gv.setPadding(0, 0, 0, dp(12))
        gv.clipToPadding = false
        val ad = GridAd(ArrayList(), tw)
        gridAd = ad
        gv.adapter = ad
        gv.setOnItemClickListener { _, _, p, _ ->
            if (p >= 0 && p < ad.items.size) openDetail(ad.items[p])
        }
        wrap.addView(gv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        applyLib()
    }

    private fun sortName(): String = when (sortMode) { 1 -> "Récents"; 2 -> "A–Z"; else -> "Plus joués" }

    private fun applyLib() {
        val l = lib ?: return
        val ad = gridAd ?: return
        val q = fQ.trim().lowercase()
        var list = l.games.filter { g ->
            (q.isEmpty() || g.name.lowercase().contains(q)) &&
                (!fFav || g.fav) &&
                (fPlat.isEmpty() || g.plat == fPlat) &&
                (fTag.isEmpty() || g.tags().any { it.equals(fTag, true) })
        }
        list = when (sortMode) {
            1 -> list.sortedByDescending { it.last }
            2 -> list.sortedBy { it.name.lowercase() }
            else -> list.sortedByDescending { it.sec }
        }
        ad.items = list
        ad.notifyDataSetChanged()
        countT?.text = Lang.t("" + list.size + " / " + l.games.size + " jeux · tri : " + sortName())
        val chips = chipHolder ?: return
        chips.removeAllViews()
        fun add(c: TextView) {
            chips.addView(c, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 0, 0).also { it.rightMargin = dp(6) })
        }
        add(ui.chip("Tri : " + sortName(), false, Pal.card2) { sortMode = (sortMode + 1) % 3; applyLib() })
        add(ui.chip("★ Favoris", fFav, Pal.card2) { fFav = !fFav; applyLib() })
        val used = l.games.map { it.plat }.filter { it.isNotEmpty() }.distinct()
        for (p in used) add(ui.chip(p, fPlat == p, Pal.plat(p)) { fPlat = if (fPlat == p) "" else p; applyLib() })
        for (t in l.allTags()) add(ui.chip("# " + t, fTag.equals(t, true), Pal.tag(t)) { fTag = if (fTag.equals(t, true)) "" else t; applyLib() })
    }

    // ---------- game details (like the PC side panel, laid out horizontally) ----------
    private fun openDetail(g: Game) {
        detail = g
        buildDetail(g)
        detailLayer.visibility = View.VISIBLE
    }

    private fun closeDetail() {
        detailCommit?.invoke()
        detailCommit = null
        detail = null
        detailLayer.visibility = View.GONE
        detailLayer.removeAllViews()
        if (screen == 0) show(0) else if (screen == 1) applyLib()
    }

    private fun buildDetail(g: Game) {
        detailCommit?.invoke()
        detailCommit = null
        detailLayer.removeAllViews()
        val l = lib
        val canEdit = g.id.isNotEmpty() && st.linked()
        val sv = ScrollView(this)
        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(16), dp(10), dp(16), dp(28))
        sv.addView(col)
        detailLayer.addView(sv, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))

        val top = LinearLayout(this)
        top.orientation = LinearLayout.HORIZONTAL
        top.gravity = Gravity.CENTER_VERTICAL
        top.addView(ui.btn("‹", false) { closeDetail() })
        val title = ui.tv(g.name, 20f, Pal.txt, true)
        title.setPadding(dp(12), 0, 0, 0)
        title.maxLines = 2
        top.addView(title, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        col.addView(top)

        // horizontal block: icon on the left, information on the right
        val hb = LinearLayout(this)
        hb.orientation = LinearLayout.HORIZONTAL
        hb.setPadding(dp(14), dp(14), dp(14), dp(14))
        hb.background = ui.shape(Pal.card, 16)
        val iconBox = FrameLayout(this)
        iconBox.background = ui.shape(Pal.tile, 18)
        val iv = ImageView(this)
        iv.scaleType = ImageView.ScaleType.FIT_CENTER
        iv.setPadding(dp(12), dp(12), dp(12), dp(12))
        iconBox.addView(iv, FrameLayout.LayoutParams(dp(110), dp(110)))
        val letter = ui.tv(g.name.take(1).uppercase(), 34f, Pal.sub, true)
        letter.gravity = Gravity.CENTER
        iconBox.addView(letter, FrameLayout.LayoutParams(dp(110), dp(110)))
        hb.addView(iconBox, LinearLayout.LayoutParams(dp(110), dp(110)))
        val want = g.id + "_" + g.ic
        iv.tag = want
        Icons.load(g) { bmp ->
            if (bmp != null && iv.tag == want) { iv.setImageBitmap(bmp); letter.visibility = View.GONE }
        }
        val info = LinearLayout(this)
        info.orientation = LinearLayout.VERTICAL
        info.addView(ui.tv(if (g.plat.isEmpty()) "Plateforme non définie" else g.plat, 13f, Pal.sub, true))
        info.addView(ui.tv(ui.hm(g.sec) + " de jeu", 16f, Pal.gold, true), ui.params(4))
        info.addView(ui.tv("" + g.runs + " lancements", 13f, Pal.sub, false), ui.params(2))
        if (g.lvl >= 0) {
            val c = if (g.lvl == 0) Pal.good else if (g.lvl == 1) Pal.gold else Pal.bad
            val txt = if (g.lvl == 0) "Léger" else if (g.lvl == 1) "Correct" else "Trop élevé"
            var s = txt + " · RAM " + g.ram + " Mo · CPU " + g.cpu + " %"
            if (g.gpu >= 0) s += " · GPU " + g.gpu + " %"
            info.addView(ui.tv(s, 12f, c, false), ui.params(4))
        }
        val favB = ui.btn(if (g.fav) "★ Favori" else "☆ Mettre en favori", g.fav) {
            if (canEdit) {
                g.fav = !g.fav
                edit(g, "fav", if (g.fav) "1" else "0")
                buildDetail(g)
            } else toast("Mets PLauncher à jour sur le PC pour modifier")
        }
        info.addView(favB, ui.params(10))
        hb.addView(info, ui.lp(0, ViewGroup.LayoutParams.WRAP_CONTENT, 14, 0).also { it.weight = 1f })
        col.addView(hb, ui.params(12))

        if (!canEdit) {
            col.addView(ui.tv("Modification impossible : lie ton PC, ou mets PLauncher à jour sur le PC.", 12f, Pal.sub, false), ui.params(10))
            return
        }

        // platform
        col.addView(ui.tv("Plateforme", 15f, Pal.gold, true), ui.params(18))
        val phs = HorizontalScrollView(this)
        phs.isHorizontalScrollBarEnabled = false
        val prow = LinearLayout(this)
        val plats = mutableListOf("")
        plats.addAll(l?.platList() ?: listOf())
        for (p in plats) {
            val on = g.plat == p
            val c = ui.chip(if (p.isEmpty()) "Aucune" else p, on, if (p.isEmpty()) Pal.card2 else Pal.plat(p)) {
                g.plat = p
                edit(g, "plat", p)
                buildDetail(g)
            }
            prow.addView(c, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 0, 0).also { it.rightMargin = dp(6) })
        }
        phs.addView(prow)
        col.addView(phs, ui.params(8))

        // tags
        col.addView(ui.tv("Tags", 15f, Pal.gold, true), ui.params(18))
        val ths = HorizontalScrollView(this)
        ths.isHorizontalScrollBarEnabled = false
        val trow = LinearLayout(this)
        val mine = g.tags()
        for (t in mine) {
            val c = ui.chip(t + "  ×", false, Pal.tag(t)) {
                val nl = g.tags().filter { !it.equals(t, true) }
                g.setTags(nl)
                edit(g, "tags", nl.joinToString(","))
                buildDetail(g)
            }
            trow.addView(c, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 0, 0).also { it.rightMargin = dp(6) })
        }
        trow.addView(ui.chip("+ Tag", false, Pal.card2) { askTag(g) })
        ths.addView(trow)
        col.addView(ths, ui.params(8))
        val others = (l?.allTags() ?: listOf()).filter { t -> mine.none { it.equals(t, true) } }
        if (others.isNotEmpty()) {
            val ohs = HorizontalScrollView(this)
            ohs.isHorizontalScrollBarEnabled = false
            val orow = LinearLayout(this)
            for (t in others) {
                val c = ui.tv("+ " + t, 12f, Pal.sub, false)
                c.setPadding(dp(10), dp(5), dp(10), dp(5))
                c.setOnClickListener { addTag(g, t) }
                orow.addView(c)
            }
            ohs.addView(orow)
            col.addView(ohs, ui.params(2))
        }

        // objective
        col.addView(ui.tv("Objectif", 15f, Pal.gold, true), ui.params(18))
        val orow2 = LinearLayout(this)
        orow2.orientation = LinearLayout.HORIZONTAL
        orow2.gravity = Gravity.CENTER_VERTICAL
        val chk = ui.tv(if (g.done) "☑" else "☐", 26f, if (g.done) Pal.good else Pal.sub, false)
        chk.setPadding(0, 0, dp(10), 0)
        val goal = ui.field("Ex : finir l'histoire, niveau 50…", g.goal)
        goal.filters = arrayOf<android.text.InputFilter>(android.text.InputFilter.LengthFilter(90))
        orow2.addView(chk)
        orow2.addView(goal, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        col.addView(orow2, ui.params(8))
        chk.setOnClickListener {
            if (goal.text.toString().trim().isEmpty()) {
                toast("Écris d'abord un objectif")
            } else {
                commitText(g, goal, null)
                g.done = !g.done
                edit(g, "done", if (g.done) "1" else "0")
                chk.text = if (g.done) "☑" else "☐"
                chk.setTextColor(if (g.done) Pal.good else Pal.sub)
            }
        }

        // note
        col.addView(ui.tv("Note", 15f, Pal.gold, true), ui.params(18))
        val note = EditText(this)
        note.setText(g.note)
        note.hint = Lang.t("Une note sur ce jeu…")
        note.setTextColor(Pal.txt)
        note.setHintTextColor(Pal.sub)
        note.inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_FLAG_MULTI_LINE or InputType.TYPE_TEXT_FLAG_CAP_SENTENCES
        note.minLines = 4
        note.gravity = Gravity.TOP
        note.filters = arrayOf<android.text.InputFilter>(android.text.InputFilter.LengthFilter(400))
        note.background = ui.shape(Pal.card, 10)
        note.setPadding(dp(12), dp(10), dp(12), dp(10))
        col.addView(note, ui.params(8))
        col.addView(ui.tv("Les modifications sont envoyées au PC automatiquement.", 11f, Pal.sub, false), ui.params(8))

        val commit = {
            commitText(g, goal, note)
        }
        detailCommit = commit
        goal.setOnFocusChangeListener { _, f -> if (!f) commit() }
        note.setOnFocusChangeListener { _, f -> if (!f) commit() }
    }

    private fun commitText(g: Game, goal: EditText, note: EditText?) {
        val gv = goal.text.toString().replace("|", "/").replace("\n", " ").trim()
        if (gv != g.goal) {
            g.goal = gv
            if (gv.isEmpty()) g.done = false
            edit(g, "goal", gv)
        }
        if (note != null) {
            val nv = note.text.toString().replace("|", "/").trim()
            if (nv != g.note) {
                g.note = nv
                edit(g, "note", nv)
            }
        }
    }

    private fun askTag(g: Game) {
        val e = EditText(this)
        e.setSingleLine(true)
        e.hint = Lang.t("Nouveau tag")
        AlertDialog.Builder(this)
            .title("Ajouter un tag")
            .setView(e)
            .pos("Ajouter") { _, _ -> addTag(g, e.text.toString()) }
            .neg("Annuler", null)
            .show()
    }

    private fun addTag(g: Game, raw: String) {
        var t = raw.replace("|", " ").replace(";", " ").replace(",", " ").replace("\n", " ").trim()
        if (t.length > 18) t = t.substring(0, 18).trim()
        if (t.isEmpty()) return
        val l = g.tags()
        if (l.any { it.equals(t, true) }) return
        if (l.size >= 8) { toast("8 tags maximum"); return }
        l.add(t)
        g.setTags(l)
        edit(g, "tags", l.joinToString(","))
        buildDetail(g)
    }

    // ---------- achievements ----------
    private fun achScreen() {
        val col = page()
        val l = lib
        if (!st.linked() || l == null) {
            noLink(col)
            return
        }
        val a = l.achs
        if (a == null) {
            col.addView(ui.tv("Succès indisponibles : mets PLauncher à jour sur le PC.", 14f, Pal.sub, false))
            return
        }
        col.addView(ui.tv("" + l.ach + " / " + l.achTot + " succès débloqués", 18f, Pal.txt, true))
        for (i in 0 until a.length()) {
            val o = a.optJSONObject(i) ?: continue
            val u = o.optInt("u", 0) == 1
            val goal = o.optLong("g", 1).coerceAtLeast(1)
            val cur = o.optLong("c", 0).coerceAtMost(goal).coerceAtLeast(0)
            val card = LinearLayout(this)
            card.orientation = LinearLayout.VERTICAL
            card.setPadding(dp(14), dp(12), dp(14), dp(12))
            val bgc = ui.shape(Pal.card, 14)
            if (u) bgc.setStroke(dp(2), Pal.gold)
            card.background = bgc
            card.addView(ui.tv((if (u) "🏆 " else "") + o.optString("n", "?"), 15f, if (u) Pal.gold else Pal.txt, true))
            card.addView(ui.tv(o.optString("d", ""), 12f, Pal.sub, false), ui.params(2))
            val bar = LinearLayout(this)
            bar.orientation = LinearLayout.HORIZONTAL
            bar.background = ui.shape(Pal.tile, 4)
            val fill = View(this)
            fill.background = ui.shape(if (u) Pal.gold else Pal.sub, 4)
            val pct = if (u) 1f else cur.toFloat() / goal.toFloat()
            bar.addView(fill, LinearLayout.LayoutParams(0, dp(6), pct.coerceIn(0.001f, 1f)))
            bar.addView(View(this), LinearLayout.LayoutParams(0, dp(6), (1f - pct).coerceIn(0.001f, 1f)))
            card.addView(bar, ui.params(8))
            if (!u) card.addView(ui.tv("" + cur + " / " + goal, 11f, Pal.sub, false), ui.params(4))
            col.addView(card, ui.params(8))
        }
    }

    // ---------- settings / link ----------
    private fun setScreen() {
        val col = page()
        col.addView(ui.tv("Réglages", 22f, Pal.txt, true))
        section(col, "Lien avec le PC")
        if (st.linked()) {
            col.addView(ui.tv(if (st.ips.isEmpty()) "Lié au PC (par internet uniquement)" else "Lié à " + st.ips.replace(",", " ou ") + " : " + st.port, 14f, Pal.gold, true), ui.params(6))
            col.addView(ui.tv(if (syncStatus.isEmpty()) "Pas encore synchronisé" else syncStatus, 12f, Pal.sub, false), ui.params(2))
            col.addView(ui.tv("Sur le même réseau : tout est reçu du PC (icônes et fond compris). Sinon, secours par internet (" + (if (st.sync.isEmpty()) "indisponible : re-scanne le QR code" else "actif") + ") : bibliothèque, succès et modifications seulement, plus lent.", 12f, Pal.sub, false), ui.params(4))
            col.addView(ui.btn("Synchroniser maintenant", true) { refreshLib(true); toast("Synchronisation…") }, ui.params(10))
        } else {
            col.addView(ui.tv("Sur le PC : Réglages > Lier un téléphone. Puis scanne le QR code ici.", 14f, Pal.sub, false), ui.params(6))
        }
        col.addView(ui.btn("Scanner le QR code du PC", !st.linked()) { scan() }, ui.params(8))
        if (st.linked()) col.addView(ui.btn("Délier ce PC", false) {
            st.unlink()
            lib = null
            show(4)
        }, ui.params(8))

        section(col, "Image de fond")
        col.addView(ui.tv("Comme sur le PC : l'image choisie ici est aussi envoyée au PC, et celle du PC arrive ici à la synchronisation.", 12f, Pal.sub, false), ui.params(4))
        col.addView(ui.btn("Choisir une image", false) { pickBg() }, ui.params(8))
        if (bgFile().exists()) col.addView(ui.btn("Retirer l'image de fond", false) { removeBg() }, ui.params(8))

        section(col, "Pseudo dans les messages")
        val name = ui.field("Pseudo", st.name)
        col.addView(name, ui.params(6))
        col.addView(ui.btn("Enregistrer le pseudo", false) {
            st.name = name.text.toString().trim().replace("\n", " ")
            toast("Pseudo enregistré")
        }, ui.params(8))

        section(col, "Langue")
        val lr = LinearLayout(this)
        lr.orientation = LinearLayout.HORIZONTAL
        lr.addView(ui.chip("Français", !Lang.en, Pal.card2) { if (Lang.en) { Lang.set(false); recreate() } })
        lr.addView(ui.chip("English", Lang.en, Pal.card2) { if (!Lang.en) { Lang.set(true); recreate() } }, ui.lp(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, 8, 0))
        col.addView(lr, ui.params(6))

        section(col, "Application")
        col.addView(ui.tv("PLauncher Android " + curName() + " (build " + curBuild() + ") · protocole 1", 12f, Pal.sub, false), ui.params(6))
        col.addView(ui.btn("Rechercher une mise à jour", false) {
            toast("Recherche…")
            checkUpdate(true)
        }, ui.params(8))
    }

    private fun scan() {
        IntentIntegrator(this)
            .setPrompt("Scanne le QR code de PLauncher (PC)")
            .setBeepEnabled(false)
            .setOrientationLocked(false)
            .initiateScan()
    }

    private fun pickBg() {
        val i = Intent(Intent.ACTION_OPEN_DOCUMENT)
        i.addCategory(Intent.CATEGORY_OPENABLE)
        i.type = "image/*"
        try { startActivityForResult(i, REQ_IMG) } catch (e: Exception) { toast("Aucune application de galerie trouvée") }
    }

    private fun removeBg() {
        bgFile().delete()
        applyBg()
        if (st.linked()) {
            Thread { Net.pcPost(st, "/plauncher/set", "f=bgdel".toByteArray(), 4000) }.start()
            st.bgv = 0L
        }
        show(4)
    }

    private fun importBg(uri: Uri) {
        Thread {
            var jpg: ByteArray? = null
            try {
                val o = BitmapFactory.Options()
                o.inJustDecodeBounds = true
                contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, o) }
                var sample = 1
                while (Math.max(o.outWidth, o.outHeight) / sample > 2200) sample *= 2
                val o2 = BitmapFactory.Options()
                o2.inSampleSize = sample
                val src = contentResolver.openInputStream(uri)?.use { BitmapFactory.decodeStream(it, null, o2) }
                if (src != null) {
                    val k = Math.min(1.0, 1080.0 / Math.max(src.width, src.height))
                    val bmp = if (k < 1.0) Bitmap.createScaledBitmap(src, Math.max(1, (src.width * k).toInt()), Math.max(1, (src.height * k).toInt()), true) else src
                    val bo = ByteArrayOutputStream()
                    bmp.compress(Bitmap.CompressFormat.JPEG, 82, bo)
                    jpg = bo.toByteArray()
                }
            } catch (e: Throwable) {
            }
            val data = jpg
            var pushed = false
            if (data != null) {
                try { bgFile().writeBytes(data) } catch (e: Exception) { }
                if (st.linked()) {
                    pushed = Net.pcPost(st, "/plauncher/setbg", data, 8000) != null
                    st.bgv = if (pushed) -1L else -2L
                }
            }
            val p = pushed
            h.post {
                if (data == null) {
                    toast("Image illisible")
                } else {
                    applyBg()
                    toast(if (!st.linked()) "Fond appliqué" else if (p) "Fond appliqué sur le téléphone et le PC" else "Fond appliqué ici, envoyé au PC à la prochaine synchro")
                    if (screen == 4) show(4)
                }
            }
        }.start()
    }

    @Suppress("DEPRECATION")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        if (requestCode == REQ_OPIC) {
            val u = data?.data
            if (resultCode == RESULT_OK && u != null) onl.onPicked(u)
            return
        }
        if (requestCode == REQ_IMG) {
            val u = data?.data
            if (resultCode == RESULT_OK && u != null) importBg(u)
            return
        }
        val res = IntentIntegrator.parseActivityResult(requestCode, resultCode, data)
        if (res != null) {
            val c = res.contents
            if (c != null) handleQr(c)
        } else {
            super.onActivityResult(requestCode, resultCode, data)
        }
    }

    private fun handleQr(c: String) {
        val p = c.trim().split("|")
        if (p.size >= 4 && p[0] == "PLK1" && p[3].length >= 16) {
            st.ips = p[1]
            st.port = p[2].toIntOrNull() ?: 47615
            st.tok = p[3]
            st.sync = if (p.size >= 5 && p[4].length >= 16) p[4] else ""
            st.rsAfter = 0L
            st.rsTs = 0L
            remoteCool = 0L
            st.lib = ""
            st.bgv = 0L
            lib = null
            toast("PC lié")
            show(0)
            refreshLib(true)
        } else {
            toast("QR code non reconnu")
        }
    }

    // ---------- app updates (GitHub release "android-latest") ----------
    private fun checkUpdate(force: Boolean) {
        val now = System.currentTimeMillis()
        if (updBusy || (!force && now - lastUpdCheck < 10 * 60 * 1000)) return
        lastUpdCheck = now
        updBusy = true
        val cur = curBuild()
        Thread {
            val info = Updater.check(cur)
            var ready = false
            if (info != null) {
                ready = Updater.download(this, info)
            }
            h.post {
                updBusy = false
                updInfo = info
                updReady = ready
                showUpdBar()
                if (force && info == null && screen == 4) toast("PLauncher est à jour")
            }
        }.start()
    }

    private fun showUpdBar() {
        val i = updInfo
        if (i == null) {
            updBar.visibility = View.GONE
            return
        }
        updBar.visibility = View.VISIBLE
        updBar.text = Lang.t(if (updReady) "Mise à jour prête (build " + i.build + ") : toucher pour installer" else "Mise à jour disponible (build " + i.build + ") : toucher pour télécharger")
    }

    private fun onUpdClick() {
        val i = updInfo ?: return
        if (updReady) {
            Updater.install(this, Updater.apkFile(this))
        } else if (!updBusy) {
            updBusy = true
            updBar.text = Lang.t("Téléchargement…")
            Thread {
                val ok = Updater.download(this, i)
                h.post {
                    updBusy = false
                    updReady = ok
                    showUpdBar()
                    if (ok) Updater.install(this, Updater.apkFile(this)) else toast("Téléchargement impossible")
                }
            }.start()
        }
    }

    // ---------- messages ----------
    private fun log(r: Room): MutableList<Msg> {
        var l = logs[r.rid]
        if (l == null) {
            l = st.loadMsgs(r.rid)
            logs[r.rid] = l
        }
        return l
    }

    private fun msgScreen() {
        val col = page()
        col.addView(ui.tv("Messages", 22f, Pal.txt, true))
        if (rooms.isEmpty()) {
            col.addView(ui.tv("Aucun groupe. Rejoins-en un avec un code, ou crée-le.", 14f, Pal.sub, false), ui.params(10))
        }
        for (r in rooms) {
            val row = ui.tv(r.label, 16f, Pal.txt, true)
            row.setPadding(ui.dp(14), ui.dp(14), ui.dp(14), ui.dp(14))
            row.background = ui.shape(Pal.card, 12)
            row.setOnClickListener { openConv(r) }
            row.setOnLongClickListener {
                AlertDialog.Builder(this)
                    .title("Quitter « " + r.label + " » ?")
                    .msg("L'historique local de ce groupe sera effacé sur ce téléphone.")
                    .pos("Quitter") { _, _ ->
                        rooms.remove(r)
                        st.deleteMsgs(r.rid)
                        logs.remove(r.rid)
                        st.saveRooms(rooms)
                        show(2)
                    }
                    .neg("Annuler", null)
                    .show()
                true
            }
            col.addView(row, ui.params(8))
        }
        col.addView(ui.tv("Rejoindre un groupe", 14f, Pal.txt, true), ui.params(24))
        val code = ui.field("PL-XXXX-XXXX-XXXX-XXXX", "")
        col.addView(code, ui.params(6))
        col.addView(ui.btn("Rejoindre", true) {
            val r = Crypto.makeRoom(code.text.toString(), "Groupe " + (rooms.size + 1))
            if (r == null) {
                toast("Code invalide")
            } else if (rooms.any { it.rid == r.rid }) {
                toast("Déjà dans ce groupe")
            } else {
                rooms.add(r)
                st.saveRooms(rooms)
                show(2)
            }
        }, ui.params(8))
        col.addView(ui.btn("Nouveau groupe", false) {
            val r = Crypto.makeRoom(Crypto.newCode(), "Groupe " + (rooms.size + 1))
            if (r != null) {
                rooms.add(r)
                st.saveRooms(rooms)
                val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                cm.setPrimaryClip(ClipData.newPlainText("code", r.code))
                AlertDialog.Builder(this)
                    .title("Groupe créé")
                    .msg("Code copié : " + r.code + "\nEnvoie-le à tes amis.")
                    .pos("OK", null)
                    .show()
                show(2)
            }
        }, ui.params(8))
        col.addView(ui.tv("Appui long sur un groupe pour le quitter.", 12f, Pal.sub, false), ui.params(16))
    }

    private fun openConv(r: Room) {
        openRoom = r
        body.removeAllViews()
        val head = LinearLayout(this)
        head.orientation = LinearLayout.HORIZONTAL
        head.gravity = Gravity.CENTER_VERTICAL
        head.setPadding(ui.dp(8), ui.dp(8), ui.dp(8), ui.dp(8))
        head.addView(ui.btn("‹", false) { show(2) })
        val title = ui.tv(r.label, 17f, Pal.txt, true)
        title.setPadding(ui.dp(12), 0, 0, 0)
        head.addView(title, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        head.addView(ui.btn("Code", false) {
            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            cm.setPrimaryClip(ClipData.newPlainText("code", r.code))
            toast("Code copié")
        })
        body.addView(head)
        val sv = ScrollView(this)
        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(ui.dp(12), ui.dp(8), ui.dp(12), ui.dp(8))
        sv.addView(col)
        convCol = col
        convScroll = sv
        body.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        val inRow = LinearLayout(this)
        inRow.orientation = LinearLayout.HORIZONTAL
        inRow.gravity = Gravity.CENTER_VERTICAL
        inRow.setPadding(ui.dp(8), ui.dp(8), ui.dp(8), ui.dp(8))
        val input = ui.field("Message", "")
        inRow.addView(input, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val send = ui.btn("Envoyer", true) {
            var t = input.text.toString().trim()
            if (t.isNotEmpty()) {
                if (t.length > 300) t = t.substring(0, 300)
                val m = Msg(Crypto.randHex(4), st.cid, myName(), System.currentTimeMillis() / 1000, 0, t)
                m.pending = true
                log(r).add(m)
                input.setText("")
                renderConv()
                syncRoom(r)
            }
        }
        val sp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        sp.leftMargin = ui.dp(8)
        inRow.addView(send, sp)
        body.addView(inRow)
        renderConv()
        startPoll()
    }

    private fun statText(t: String): String {
        val p = t.split("|")
        if (p.size < 10) return "Carte de stats"
        val sb = StringBuilder()
        sb.append("Stats : ").append(ui.hm(p[2].toLongOrNull() ?: 0)).append(" · ").append(p[3]).append(" jeux · ")
            .append(ui.hm(p[5].toLongOrNull() ?: 0)).append(" cette semaine · série ").append(p[6]).append(" j · succès ").append(p[7]).append("/").append(p[8])
        if (p.size > 10 && p[10].isNotEmpty()) {
            for (g in p[10].split(";")) {
                val f = g.split("~")
                if (f.size < 6) continue
                sb.append("\n• ").append(f[0]).append(" — ").append(ui.hm(f[1].toLongOrNull() ?: 0))
                if ((f[5].toIntOrNull() ?: -1) >= 0) sb.append(" · RAM ").append(f[2]).append(" Mo · CPU ").append(f[3]).append(" %")
            }
        }
        return sb.toString()
    }

    private fun renderConv() {
        val r = openRoom ?: return
        val col = convCol ?: return
        col.removeAllViews()
        val mine = st.cid
        for (m in log(r)) {
            val isMe = m.cid == mine
            val box = LinearLayout(this)
            box.orientation = LinearLayout.VERTICAL
            box.setPadding(ui.dp(12), ui.dp(8), ui.dp(12), ui.dp(8))
            box.background = ui.shape(if (isMe) Pal.gold else Pal.card, 14)
            val txtColor = if (isMe) Pal.dark else Pal.txt
            if (!isMe) box.addView(ui.tv(m.name, 12f, Pal.gold, true))
            val text = if (m.text.startsWith("\u0001STAT|")) statText(m.text) else m.text
            box.addView(ui.tv(text, 15f, txtColor, false))
            box.addView(ui.tv(clock(m.ts) + (if (m.pending) " · envoi…" else ""), 10f, if (isMe) Pal.dark else Pal.sub, false))
            val lp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            lp.topMargin = ui.dp(6)
            lp.gravity = if (isMe) Gravity.END else Gravity.START
            lp.leftMargin = if (isMe) ui.dp(48) else 0
            lp.rightMargin = if (isMe) 0 else ui.dp(48)
            col.addView(box, lp)
        }
        if (msgStatus.isNotEmpty()) col.addView(ui.tv(msgStatus, 11f, Pal.sub, false), ui.params(10))
        convScroll?.post { convScroll?.fullScroll(View.FOCUS_DOWN) }
    }

    private val pollRun = object : Runnable {
        override fun run() {
            val r = openRoom
            if (screen == 2 && r != null) {
                syncRoom(r)
                h.postDelayed(this, 4000)
            }
        }
    }

    private fun startPoll() {
        h.removeCallbacks(pollRun)
        h.post(pollRun)
    }

    private fun stopPoll() {
        h.removeCallbacks(pollRun)
    }

    private fun syncRoom(r: Room) {
        if (!syncing.add(r.rid)) return
        val pend = log(r).filter { it.pending }
        val after = r.after
        val known = st.relay
        Thread {
            var relay = known
            if (relay.isEmpty()) relay = Net.resolveRelay() ?: ""
            val sent = mutableListOf<String>()
            var inc: List<Net.In>? = null
            if (relay.isNotEmpty()) {
                for (m in pend) {
                    val d = Crypto.seal(r, m.id + "\n" + m.cid + "\n" + m.name + "\n" + m.ts + "\n" + m.text)
                    if (Net.send(relay, r.rid, d)) sent.add(m.id)
                }
                inc = Net.poll(relay, r.rid, after)
            }
            val rel = relay
            val got = inc
            h.post {
                syncing.remove(r.rid)
                if (rel.isNotEmpty()) st.relay = rel
                applySync(r, sent, got)
            }
        }.start()
    }

    private fun applySync(r: Room, sent: List<String>, inc: List<Net.In>?) {
        val list = log(r)
        for (m in list) if (sent.contains(m.id)) m.pending = false
        if (inc == null) {
            msgStatus = "Hors ligne : nouvel essai bientôt"
        } else {
            msgStatus = ""
            for (i in inc) {
                if (i.seq > r.after) r.after = i.seq
                val pl = Crypto.unseal(r, i.data) ?: continue
                val p = pl.split("\n", limit = 5)
                if (p.size < 5) continue
                val ex = list.find { it.id == p[0] }
                if (ex != null) {
                    ex.seq = i.seq
                    ex.pending = false
                    continue
                }
                list.add(Msg(p[0], p[1], p[2], p[3].toLongOrNull() ?: 0, i.seq, p[4]))
            }
        }
        list.sortWith(compareBy<Msg>({ it.ts }, { it.seq }, { it.id }))
        while (list.size > 500) list.removeAt(0)
        st.saveMsgs(r.rid, list)
        st.saveRooms(rooms)
        if (screen == 2 && openRoom == r) renderConv()
    }
}
