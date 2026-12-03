package com.plauncher.mobile

import android.util.Base64
import java.io.ByteArrayInputStream
import java.util.zip.GZIPInputStream

// fallback sync through the message relay, used when the PC can not be reached on the local network.
// Everything is encrypted with a key derived from the sync code shown in the pairing QR code.
object Remote {
    private class Buf(val total: Int) {
        val parts = HashMap<Int, String>()
        var lastSeq = 0L
    }

    private var room: Room? = null
    private var roomCode = ""
    private val bufs = HashMap<String, Buf>()
    private var lastQ = 0L

    private fun room(st: Store): Room? {
        if (st.sync.isEmpty()) return null
        if (room == null || roomCode != st.sync) {
            room = Crypto.makeRoom(st.sync, "sync")
            roomCode = st.sync
        }
        return room
    }

    private fun relay(st: Store): String {
        var r = st.relay
        if (r.isEmpty()) {
            r = Net.resolveRelay() ?: ""
            if (r.isNotEmpty()) st.relay = r
        }
        return r
    }

    // an edit (favourite, tags, note...) for the PC; true = sent or dropped for good
    fun sendEdit(st: Store, id: String, f: String, v: String): Boolean {
        val r = room(st) ?: return false
        val rel = relay(st)
        if (rel.isEmpty()) return false
        val d = Crypto.seal(r, "E\n" + Crypto.randHex(4) + "\n" + (System.currentTimeMillis() / 1000) + "\n" + id + "\n" + f + "\n" + v)
        if (d.length > 1900) return true
        return Net.send(rel, r.rid, d)
    }

    private fun decode(b: Buf): String? {
        return try {
            val sb = StringBuilder()
            for (i in 0 until b.total) {
                val p = b.parts[i] ?: return null
                sb.append(p)
            }
            val gz = Base64.decode(sb.toString(), Base64.DEFAULT)
            String(GZIPInputStream(ByteArrayInputStream(gz)).use { it.readBytes() }, Charsets.UTF_8)
        } catch (e: Exception) {
            null
        }
    }

    // asks the PC for a fresh snapshot and waits for it (the PC answers within about 2 minutes)
    fun fetch(st: Store, alive: () -> Boolean): String? {
        val r = room(st) ?: return null
        val rel = relay(st)
        if (rel.isEmpty()) return null
        val t0 = System.currentTimeMillis() / 1000
        if (System.currentTimeMillis() - lastQ > 60000) {
            val d = Crypto.seal(r, "Q\n" + Crypto.randHex(4) + "\n" + t0)
            if (Net.send(rel, r.rid, d)) lastQ = System.currentTimeMillis()
        }
        var after = st.rsAfter
        var best: String? = null
        var bestTs = 0L
        for (round in 0 until 26) {
            val inc = Net.poll(rel, r.rid, after)
            if (inc != null) {
                for (i in inc) {
                    if (i.seq > after) after = i.seq
                    val pl = Crypto.unseal(r, i.data) ?: continue
                    val p = pl.split("\n", limit = 6)
                    if (p.size < 6 || p[0] != "S") continue
                    val ts = p[2].toLongOrNull() ?: continue
                    val idx = p[3].toIntOrNull() ?: continue
                    val total = p[4].toIntOrNull() ?: continue
                    if (total < 1 || total > 60) continue
                    val b = bufs.getOrPut(p[1]) { Buf(total) }
                    b.parts[idx] = p[5]
                    if (i.seq > b.lastSeq) b.lastSeq = i.seq
                    if (b.parts.size == b.total) {
                        val js = decode(b)
                        bufs.remove(p[1])
                        if (js != null && ts >= bestTs) {
                            best = js
                            bestTs = ts
                        }
                    }
                }
            }
            if (best != null && bestTs >= t0 - 5) break
            if (!alive()) break
            try { Thread.sleep(8000) } catch (e: Exception) { }
            if (!alive()) break
        }
        if (bufs.size > 20) bufs.clear()
        if (best != null && bestTs >= st.rsTs) {
            st.rsAfter = after
            st.rsTs = bestTs
            return best
        }
        return null
    }
}
