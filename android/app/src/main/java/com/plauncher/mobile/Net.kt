package com.plauncher.mobile

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

object Net {
    const val CHAT_TXT = "https://raw.githubusercontent.com/caylloux-ux/plauncher/main/chat.txt"
    const val UA = "PLauncherMobile/0.5"

    @Volatile
    var okIp = ""

    fun get(url: String, timeout: Int): String? {
        return try {
            val sep = if (url.contains("?")) "&" else "?"
            val c = URL(url + sep + "t=" + System.nanoTime()).openConnection() as HttpURLConnection
            c.connectTimeout = timeout
            c.readTimeout = timeout
            c.requestMethod = "GET"
            c.setRequestProperty("User-Agent", UA)
            val code = c.responseCode
            val txt = if (code in 200..299) c.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() } else null
            c.disconnect()
            txt
        } catch (e: Exception) {
            null
        }
    }

    // relay address, published by the PC owner in chat.txt next to PLauncher.cs
    fun resolveRelay(): String? {
        val t = get(CHAT_TXT, 8000) ?: return null
        val u = t.trim().split(Regex("[\\r\\n ]"))[0]
        return if (u.startsWith("https://script.google.com/")) u else null
    }

    private fun ipList(ips: String): List<String> {
        val l = ips.split(",").map { it.trim() }.filter { it.isNotEmpty() }.toMutableList()
        val ok = okIp
        if (ok.isNotEmpty() && l.remove(ok)) l.add(0, ok)
        return l
    }

    // GET on the PC (local network); null when unreachable or refused
    fun pcBytes(st: Store, path: String, query: String, timeout: Int): ByteArray? {
        for (ip in ipList(st.ips)) {
            try {
                val c = URL("http://" + ip + ":" + st.port + path + "?t=" + st.tok + query).openConnection() as HttpURLConnection
                c.connectTimeout = timeout
                c.readTimeout = timeout * 2
                c.setRequestProperty("User-Agent", UA)
                val code = c.responseCode
                if (code in 200..299) {
                    val b = c.inputStream.use { it.readBytes() }
                    c.disconnect()
                    okIp = ip
                    return b
                }
                c.disconnect()
                if (code == 404) return null
            } catch (e: Exception) {
            }
        }
        return null
    }

    fun pcPost(st: Store, path: String, body: ByteArray, timeout: Int): String? {
        for (ip in ipList(st.ips)) {
            try {
                val c = URL("http://" + ip + ":" + st.port + path + "?t=" + st.tok).openConnection() as HttpURLConnection
                c.connectTimeout = timeout
                c.readTimeout = timeout * 3
                c.requestMethod = "POST"
                c.doOutput = true
                c.setRequestProperty("User-Agent", UA)
                c.setRequestProperty("Content-Type", "application/octet-stream")
                c.setFixedLengthStreamingMode(body.size)
                c.outputStream.use { it.write(body) }
                val code = c.responseCode
                val txt = if (code in 200..299) c.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() } else null
                c.disconnect()
                if (txt != null) {
                    okIp = ip
                    return txt
                }
            } catch (e: Exception) {
            }
        }
        return null
    }

    // library + stats from the PC
    fun fetchLib(st: Store): String? {
        val b = pcBytes(st, "/plauncher", "", 3500) ?: return null
        return try {
            val s = String(b, Charsets.UTF_8)
            val j = JSONObject(s)
            if (j.has("err")) null else s
        } catch (e: Exception) {
            null
        }
    }

    fun pcSet(st: Store, id: String, f: String, v: String): Boolean {
        val body = "id=" + URLEncoder.encode(id, "UTF-8") + "&f=" + f + "&v=" + URLEncoder.encode(v, "UTF-8")
        val r = pcPost(st, "/plauncher/set", body.toByteArray(Charsets.UTF_8), 4000)
        return r != null && r.contains("ok")
    }

    fun send(relay: String, rid: String, data: String): Boolean {
        val r = get(relay + "?act=send&room=" + rid + "&data=" + URLEncoder.encode(data, "UTF-8"), 15000)
        return r != null && r.startsWith("OK")
    }

    class In(val seq: Long, val data: String)

    // returns null when the relay can not be reached
    fun poll(relay: String, rid: String, after: Long): List<In>? {
        val res = mutableListOf<In>()
        var last = after
        for (round in 0 until 6) {
            val t = get(relay + "?room=" + rid + "&after=" + last, 15000) ?: return null
            val lines = t.split("\n")
            if (lines.isEmpty() || !lines[0].startsWith("OK")) return null
            var got = 0
            for (i in 1 until lines.size) {
                val f = lines[i].trim().split("\t")
                if (f.size < 3) continue
                val sq = f[0].toLongOrNull() ?: continue
                res.add(In(sq, f[2]))
                if (sq > last) last = sq
                got++
            }
            if (got < 150) break
        }
        return res
    }
}
