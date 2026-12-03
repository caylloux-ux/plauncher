package com.plauncher.mobile

import org.json.JSONObject
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

object Net {
    const val CHAT_TXT = "https://raw.githubusercontent.com/caylloux-ux/plauncher/main/chat.txt"

    fun get(url: String, timeout: Int): String? {
        return try {
            val sep = if (url.contains("?")) "&" else "?"
            val c = URL(url + sep + "t=" + System.nanoTime()).openConnection() as HttpURLConnection
            c.connectTimeout = timeout
            c.readTimeout = timeout
            c.requestMethod = "GET"
            c.setRequestProperty("User-Agent", "PLauncherMobile/0.1.0")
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

    // library + stats from the PC, on the local network
    fun fetchLib(ips: String, port: Int, tok: String): String? {
        for (ip in ips.split(",")) {
            if (ip.isBlank()) continue
            val r = get("http://" + ip.trim() + ":" + port + "/plauncher?t=" + tok, 3500)
            if (r != null) {
                try {
                    val j = JSONObject(r)
                    if (j.has("err")) continue
                    return r
                } catch (e: Exception) {
                }
            }
        }
        return null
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
