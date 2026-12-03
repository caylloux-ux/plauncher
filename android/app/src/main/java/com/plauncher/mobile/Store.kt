package com.plauncher.mobile

import android.content.Context
import android.util.Base64
import java.io.File

class Msg(val id: String, val cid: String, val name: String, val ts: Long, var seq: Long, val text: String) {
    var pending = false
}

class Store(private val ctx: Context) {
    private val sp = ctx.getSharedPreferences("pl", Context.MODE_PRIVATE)

    var ips: String
        get() = sp.getString("ips", "") ?: ""
        set(v) { sp.edit().putString("ips", v).apply() }
    var port: Int
        get() = sp.getInt("port", 47615)
        set(v) { sp.edit().putInt("port", v).apply() }
    var tok: String
        get() = sp.getString("tok", "") ?: ""
        set(v) { sp.edit().putString("tok", v).apply() }
    var lib: String
        get() = sp.getString("lib", "") ?: ""
        set(v) { sp.edit().putString("lib", v).apply() }
    var relay: String
        get() = sp.getString("relay", "") ?: ""
        set(v) { sp.edit().putString("relay", v).apply() }
    var name: String
        get() = sp.getString("name", "") ?: ""
        set(v) { sp.edit().putString("name", v).apply() }
    var roomsRaw: String
        get() = sp.getString("rooms", "") ?: ""
        set(v) { sp.edit().putString("rooms", v).apply() }

    val cid: String
        get() {
            var c = sp.getString("cid", "") ?: ""
            if (c.isEmpty()) {
                c = Crypto.randHex(8)
                sp.edit().putString("cid", c).apply()
            }
            return c
        }

    fun linked(): Boolean = ips.isNotEmpty() && tok.isNotEmpty()

    fun unlink() {
        sp.edit().remove("ips").remove("tok").remove("lib").apply()
    }

    fun loadRooms(): MutableList<Room> {
        val res = mutableListOf<Room>()
        for (l in roomsRaw.split("\n")) {
            val p = l.split("|")
            if (p.size < 3) continue
            val r = Crypto.makeRoom(p[0], p[1]) ?: continue
            if (res.any { it.rid == r.rid }) continue
            r.after = p[2].toLongOrNull() ?: 0
            res.add(r)
        }
        return res
    }

    fun saveRooms(rooms: List<Room>) {
        val sb = StringBuilder()
        for (r in rooms) sb.append(r.code).append('|').append(r.label.replace('|', ' ').replace('\n', ' ')).append('|').append(r.after).append('\n')
        roomsRaw = sb.toString()
    }

    private fun enc(s: String): String = Base64.encodeToString(s.toByteArray(Charsets.UTF_8), Base64.NO_WRAP)
    private fun dec(s: String): String = String(Base64.decode(s, Base64.NO_WRAP), Charsets.UTF_8)

    private fun file(rid: String) = File(ctx.filesDir, "m_$rid.txt")

    fun loadMsgs(rid: String): MutableList<Msg> {
        val res = mutableListOf<Msg>()
        try {
            val f = file(rid)
            if (!f.exists()) return res
            for (l in f.readLines()) {
                val p = l.split("|")
                if (p.size < 6) continue
                res.add(Msg(p[0], p[1], dec(p[2]), p[3].toLongOrNull() ?: 0, p[4].toLongOrNull() ?: 0, dec(p[5])))
            }
        } catch (e: Exception) {
        }
        return res
    }

    fun saveMsgs(rid: String, list: List<Msg>) {
        try {
            val sb = StringBuilder()
            for (m in list) {
                if (m.pending) continue
                sb.append(m.id).append('|').append(m.cid).append('|').append(enc(m.name)).append('|').append(m.ts).append('|')
                    .append(m.seq).append('|').append(enc(m.text)).append('\n')
            }
            file(rid).writeText(sb.toString())
        } catch (e: Exception) {
        }
    }

    fun deleteMsgs(rid: String) {
        try { file(rid).delete() } catch (e: Exception) { }
    }
}
