package com.plauncher.mobile

import android.app.Activity
import android.app.AlertDialog
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.text.InputType
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import com.google.zxing.integration.android.IntentIntegrator
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : Activity() {
    private val cBg = Color.parseColor("#121317")
    private val cCard = Color.parseColor("#1C1E26")
    private val cCard2 = Color.parseColor("#2A2D38")
    private val cTxt = Color.parseColor("#EDEDED")
    private val cSub = Color.parseColor("#9AA0AE")
    private val cGold = Color.parseColor("#DEB648")
    private val cDark = Color.parseColor("#281E00")

    private lateinit var st: Store
    private lateinit var body: LinearLayout
    private lateinit var bar: LinearLayout
    private val ui = Handler(Looper.getMainLooper())

    private var screen = 0
    private var rooms = mutableListOf<Room>()
    private var openRoom: Room? = null
    private val logs = HashMap<String, MutableList<Msg>>()
    private val syncing = HashSet<String>()
    private var libCol: LinearLayout? = null
    private var convCol: LinearLayout? = null
    private var convScroll: ScrollView? = null
    private var libStatus = ""
    private var msgStatus = ""

    // ---------- small view helpers ----------
    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()

    private fun tv(t: String, size: Float, color: Int, bold: Boolean): TextView {
        val v = TextView(this)
        v.text = t
        v.textSize = size
        v.setTextColor(color)
        if (bold) v.setTypeface(null, Typeface.BOLD)
        return v
    }

    private fun shape(color: Int, r: Int): GradientDrawable {
        val d = GradientDrawable()
        d.setColor(color)
        d.cornerRadius = dp(r).toFloat()
        return d
    }

    private fun btn(t: String, gold: Boolean, onClick: () -> Unit): TextView {
        val b = tv(t, 14f, if (gold) cDark else cTxt, true)
        b.gravity = Gravity.CENTER
        b.setPadding(dp(16), dp(12), dp(16), dp(12))
        b.background = shape(if (gold) cGold else cCard2, 12)
        b.setOnClickListener { onClick() }
        return b
    }

    private fun params(top: Int): LinearLayout.LayoutParams {
        val p = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        p.topMargin = dp(top)
        return p
    }

    private fun field(hint: String, text: String): EditText {
        val e = EditText(this)
        e.hint = hint
        e.setText(text)
        e.setTextColor(cTxt)
        e.setHintTextColor(cSub)
        e.setSingleLine(true)
        e.inputType = InputType.TYPE_CLASS_TEXT
        e.background = shape(cCard, 10)
        e.setPadding(dp(12), dp(10), dp(12), dp(10))
        return e
    }

    private fun toast(t: String) {
        Toast.makeText(this, t, Toast.LENGTH_SHORT).show()
    }

    private fun hm(sec: Long): String {
        if (sec >= 3600) return "" + (sec / 3600) + " h " + ((sec % 3600) / 60) + " min"
        return "" + (sec / 60) + " min"
    }

    private fun clock(ts: Long): String = SimpleDateFormat("HH:mm", Locale.getDefault()).format(Date(ts * 1000))

    private fun myName(): String = if (st.name.isEmpty()) "Téléphone" else st.name

    // ---------- lifecycle ----------
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        st = Store(this)
        rooms = st.loadRooms()
        val root = LinearLayout(this)
        root.orientation = LinearLayout.VERTICAL
        root.setBackgroundColor(cBg)
        root.fitsSystemWindows = true
        body = LinearLayout(this)
        body.orientation = LinearLayout.VERTICAL
        root.addView(body, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        bar = LinearLayout(this)
        bar.orientation = LinearLayout.HORIZONTAL
        bar.setBackgroundColor(cCard)
        root.addView(bar, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        val names = arrayOf("Bibliothèque", "Messages", "Lien")
        for (i in names.indices) {
            val t = tv(names[i], 14f, cSub, true)
            t.gravity = Gravity.CENTER
            t.setPadding(0, dp(14), 0, dp(14))
            val idx = i
            t.setOnClickListener { show(idx) }
            bar.addView(t, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        }
        setContentView(root)
        show(if (st.linked() || rooms.isNotEmpty()) 0 else 2)
    }

    override fun onResume() {
        super.onResume()
        if (screen == 1 && openRoom != null) startPoll()
        if (screen == 0 && st.linked()) refreshLib()
    }

    override fun onPause() {
        super.onPause()
        stopPoll()
    }

    @Suppress("DEPRECATION")
    override fun onBackPressed() {
        if (screen == 1 && openRoom != null) {
            show(1)
        } else {
            super.onBackPressed()
        }
    }

    private fun show(n: Int) {
        screen = n
        openRoom = null
        stopPoll()
        body.removeAllViews()
        for (i in 0 until bar.childCount) (bar.getChildAt(i) as TextView).setTextColor(if (i == n) cGold else cSub)
        when (n) {
            0 -> libScreen()
            1 -> msgScreen()
            else -> linkScreen()
        }
    }

    private fun page(): LinearLayout {
        val sv = ScrollView(this)
        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(16), dp(16), dp(16), dp(24))
        sv.addView(col)
        body.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
        return col
    }

    // ---------- library (read from the PC over the local network) ----------
    private fun libScreen() {
        libCol = page()
        renderLib()
        if (st.linked()) refreshLib()
    }

    private fun refreshLib() {
        libStatus = "Synchronisation…"
        if (screen == 0) renderLib()
        val ips = st.ips
        val port = st.port
        val tok = st.tok
        Thread {
            val r = Net.fetchLib(ips, port, tok)
            ui.post {
                if (r != null) {
                    st.lib = r
                    importRooms(r)
                    libStatus = "Synchronisé à " + clock(System.currentTimeMillis() / 1000)
                } else {
                    libStatus = "PC injoignable (même Wi-Fi ? PLauncher ouvert sur le PC ?)"
                }
                if (screen == 0) renderLib()
            }
        }.start()
    }

    private fun importRooms(raw: String) {
        try {
            val j = JSONObject(raw)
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

    private fun renderLib() {
        val col = libCol ?: return
        col.removeAllViews()
        col.addView(tv("Bibliothèque du PC", 22f, cTxt, true))
        if (!st.linked()) {
            col.addView(tv("Aucun PC lié. Ouvre l'onglet Lien et scanne le QR code affiché par PLauncher sur ton PC.", 14f, cSub, false), params(12))
            return
        }
        var j: JSONObject? = null
        try { j = JSONObject(st.lib) } catch (e: Exception) { }
        col.addView(tv(libStatus, 12f, cSub, false), params(4))
        col.addView(btn("Actualiser", false) { refreshLib() }, params(8))
        val jj = j ?: return
        val head = LinearLayout(this)
        head.orientation = LinearLayout.VERTICAL
        head.setPadding(dp(14), dp(12), dp(14), dp(12))
        head.background = shape(cCard, 14)
        head.addView(tv(jj.optString("name", "Joueur"), 18f, cTxt, true))
        head.addView(tv(hm(jj.optLong("total", 0)) + " de jeu au total", 14f, cGold, true), params(2))
        head.addView(
            tv("" + jj.optInt("games", 0) + " jeux · " + hm(jj.optLong("week", 0)) + " cette semaine · série " + jj.optInt("streak", 0) +
                " j · succès " + jj.optInt("ach", 0) + "/" + jj.optInt("achTot", 0), 12f, cSub, false), params(4)
        )
        col.addView(head, params(12))
        val apps = jj.optJSONArray("apps")
        if (apps != null) {
            for (i in 0 until apps.length()) {
                val a = apps.getJSONObject(i)
                val row = LinearLayout(this)
                row.orientation = LinearLayout.HORIZONTAL
                row.setPadding(dp(14), dp(10), dp(14), dp(10))
                row.background = shape(cCard, 12)
                val left = LinearLayout(this)
                left.orientation = LinearLayout.VERTICAL
                val title = (if (a.optInt("fav", 0) == 1) "★ " else "") + a.optString("n", "?")
                left.addView(tv(title, 15f, cTxt, true))
                val plat = a.optString("plat", "")
                left.addView(tv((if (plat.isEmpty()) "" else plat + " · ") + a.optInt("runs", 0) + " lancements", 12f, cSub, false))
                row.addView(left, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                val right = LinearLayout(this)
                right.orientation = LinearLayout.VERTICAL
                right.gravity = Gravity.END
                right.addView(tv(hm(a.optLong("sec", 0)), 13f, cTxt, true))
                val lvl = a.optInt("lvl", -1)
                if (lvl >= 0) {
                    val col2 = if (lvl == 0) Color.parseColor("#50C878") else if (lvl == 1) cGold else Color.parseColor("#E26464")
                    val txt = if (lvl == 0) "Léger" else if (lvl == 1) "Correct" else "Trop élevé"
                    right.addView(tv(txt + " · " + a.optInt("ram", 0) + " Mo", 12f, col2, false))
                }
                row.addView(right)
                col.addView(row, params(8))
            }
        }
    }

    // ---------- link screen ----------
    private fun linkScreen() {
        val col = page()
        col.addView(tv("Lien avec le PC", 22f, cTxt, true))
        if (st.linked()) {
            col.addView(tv("Lié à " + st.ips.replace(",", " ou ") + " : " + st.port, 14f, cGold, true), params(10))
            col.addView(tv("Les deux appareils doivent être sur le même réseau pour actualiser la bibliothèque.", 13f, cSub, false), params(4))
        } else {
            col.addView(tv("Sur le PC : Réglages > Lier un téléphone. Puis scanne le QR code ici.", 14f, cSub, false), params(10))
        }
        col.addView(btn("Scanner le QR code du PC", true) { scan() }, params(14))
        if (st.linked()) col.addView(btn("Délier ce PC", false) {
            st.unlink()
            show(2)
        }, params(8))

        col.addView(tv("Pseudo dans les messages", 14f, cTxt, true), params(24))
        val name = field("Pseudo", st.name)
        col.addView(name, params(6))
        col.addView(btn("Enregistrer le pseudo", false) {
            st.name = name.text.toString().trim().replace("\n", " ")
            toast("Pseudo enregistré")
        }, params(8))
        col.addView(tv("PLauncher Android 0.1.0 · protocole 1", 12f, cSub, false), params(24))
    }

    private fun scan() {
        IntentIntegrator(this)
            .setPrompt("Scanne le QR code de PLauncher (PC)")
            .setBeepEnabled(false)
            .setOrientationLocked(false)
            .initiateScan()
    }

    @Suppress("DEPRECATION")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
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
            st.lib = ""
            toast("PC lié")
            show(0)
        } else {
            toast("QR code non reconnu")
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
        col.addView(tv("Messages", 22f, cTxt, true))
        if (rooms.isEmpty()) {
            col.addView(tv("Aucun groupe. Rejoins-en un avec un code, ou crée-le.", 14f, cSub, false), params(10))
        }
        for (r in rooms) {
            val row = tv(r.label, 16f, cTxt, true)
            row.setPadding(dp(14), dp(14), dp(14), dp(14))
            row.background = shape(cCard, 12)
            row.setOnClickListener { openConv(r) }
            row.setOnLongClickListener {
                AlertDialog.Builder(this)
                    .setTitle("Quitter « " + r.label + " » ?")
                    .setMessage("L'historique local de ce groupe sera effacé sur ce téléphone.")
                    .setPositiveButton("Quitter") { _, _ ->
                        rooms.remove(r)
                        st.deleteMsgs(r.rid)
                        logs.remove(r.rid)
                        st.saveRooms(rooms)
                        show(1)
                    }
                    .setNegativeButton("Annuler", null)
                    .show()
                true
            }
            col.addView(row, params(8))
        }
        col.addView(tv("Rejoindre un groupe", 14f, cTxt, true), params(24))
        val code = field("PL-XXXX-XXXX-XXXX-XXXX", "")
        col.addView(code, params(6))
        col.addView(btn("Rejoindre", true) {
            val r = Crypto.makeRoom(code.text.toString(), "Groupe " + (rooms.size + 1))
            if (r == null) {
                toast("Code invalide")
            } else if (rooms.any { it.rid == r.rid }) {
                toast("Déjà dans ce groupe")
            } else {
                rooms.add(r)
                st.saveRooms(rooms)
                show(1)
            }
        }, params(8))
        col.addView(btn("Nouveau groupe", false) {
            val r = Crypto.makeRoom(Crypto.newCode(), "Groupe " + (rooms.size + 1))
            if (r != null) {
                rooms.add(r)
                st.saveRooms(rooms)
                val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                cm.setPrimaryClip(ClipData.newPlainText("code", r.code))
                AlertDialog.Builder(this)
                    .setTitle("Groupe créé")
                    .setMessage("Code copié : " + r.code + "\nEnvoie-le à tes amis.")
                    .setPositiveButton("OK", null)
                    .show()
                show(1)
            }
        }, params(8))
        col.addView(tv("Appui long sur un groupe pour le quitter.", 12f, cSub, false), params(16))
    }

    private fun openConv(r: Room) {
        openRoom = r
        body.removeAllViews()
        val head = LinearLayout(this)
        head.orientation = LinearLayout.HORIZONTAL
        head.gravity = Gravity.CENTER_VERTICAL
        head.setPadding(dp(8), dp(8), dp(8), dp(8))
        head.addView(btn("‹", false) { show(1) })
        val title = tv(r.label, 17f, cTxt, true)
        title.setPadding(dp(12), 0, 0, 0)
        head.addView(title, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        head.addView(btn("Code", false) {
            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
            cm.setPrimaryClip(ClipData.newPlainText("code", r.code))
            toast("Code copié")
        })
        body.addView(head)
        val sv = ScrollView(this)
        val col = LinearLayout(this)
        col.orientation = LinearLayout.VERTICAL
        col.setPadding(dp(12), dp(8), dp(12), dp(8))
        sv.addView(col)
        convCol = col
        convScroll = sv
        body.addView(sv, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        val inRow = LinearLayout(this)
        inRow.orientation = LinearLayout.HORIZONTAL
        inRow.gravity = Gravity.CENTER_VERTICAL
        inRow.setPadding(dp(8), dp(8), dp(8), dp(8))
        val input = field("Message", "")
        inRow.addView(input, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val send = btn("Envoyer", true) {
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
        sp.leftMargin = dp(8)
        inRow.addView(send, sp)
        body.addView(inRow)
        renderConv()
        startPoll()
    }

    private fun statText(t: String): String {
        val p = t.split("|")
        if (p.size < 10) return "Carte de stats"
        val sb = StringBuilder()
        sb.append("Stats : ").append(hm(p[2].toLongOrNull() ?: 0)).append(" · ").append(p[3]).append(" jeux · ")
            .append(hm(p[5].toLongOrNull() ?: 0)).append(" cette semaine · série ").append(p[6]).append(" j · succès ").append(p[7]).append("/").append(p[8])
        if (p.size > 10 && p[10].isNotEmpty()) {
            for (g in p[10].split(";")) {
                val f = g.split("~")
                if (f.size < 6) continue
                sb.append("\n• ").append(f[0]).append(" — ").append(hm(f[1].toLongOrNull() ?: 0))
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
            box.setPadding(dp(12), dp(8), dp(12), dp(8))
            box.background = shape(if (isMe) cGold else cCard, 14)
            val txtColor = if (isMe) cDark else cTxt
            if (!isMe) box.addView(tv(m.name, 12f, cGold, true))
            val text = if (m.text.startsWith("\u0001STAT|")) statText(m.text) else m.text
            box.addView(tv(text, 15f, txtColor, false))
            box.addView(tv(clock(m.ts) + (if (m.pending) " · envoi…" else ""), 10f, if (isMe) cDark else cSub, false))
            val lp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            lp.topMargin = dp(6)
            lp.gravity = if (isMe) Gravity.END else Gravity.START
            lp.leftMargin = if (isMe) dp(48) else 0
            lp.rightMargin = if (isMe) 0 else dp(48)
            col.addView(box, lp)
        }
        if (msgStatus.isNotEmpty()) col.addView(tv(msgStatus, 11f, cSub, false), params(10))
        convScroll?.post { convScroll?.fullScroll(View.FOCUS_DOWN) }
    }

    private val pollRun = object : Runnable {
        override fun run() {
            val r = openRoom
            if (screen == 1 && r != null) {
                syncRoom(r)
                ui.postDelayed(this, 4000)
            }
        }
    }

    private fun startPoll() {
        ui.removeCallbacks(pollRun)
        ui.post(pollRun)
    }

    private fun stopPoll() {
        ui.removeCallbacks(pollRun)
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
            ui.post {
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
        if (screen == 1 && openRoom == r) renderConv()
    }
}
