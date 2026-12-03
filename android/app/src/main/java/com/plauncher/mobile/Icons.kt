package com.plauncher.mobile

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import java.io.File
import java.util.concurrent.Executors

// app icons sent by the PC: disk cache + small memory cache, fetched only when missing
object Icons {
    private val mem = LruCache<String, Bitmap>(240)
    private val pool = Executors.newFixedThreadPool(3)
    private val main = Handler(Looper.getMainLooper())
    private val failed = HashMap<String, Long>()
    private lateinit var dir: File
    private lateinit var st: Store

    fun init(c: Context, s: Store) {
        st = s
        dir = File(c.filesDir, "ic")
        dir.mkdirs()
    }

    private fun key(g: Game): String = g.id + "_" + g.ic

    private fun fromDisk(k: String): Bitmap? {
        val f = File(dir, k + ".png")
        if (!f.exists()) return null
        return try { BitmapFactory.decodeFile(f.path) } catch (e: Throwable) { null }
    }

    private fun download(g: Game): Boolean {
        val k = key(g)
        val now = System.currentTimeMillis()
        synchronized(failed) {
            val t = failed[k]
            if (t != null && now - t < 60000) return false
        }
        val b = Net.pcBytes(st, "/plauncher/icon", "&id=" + g.id, 3000)
        if (b == null || b.size < 50) {
            synchronized(failed) { failed[k] = now }
            return false
        }
        try {
            val old = dir.listFiles()
            if (old != null) for (f in old) if (f.name.startsWith(g.id + "_")) f.delete()
            File(dir, k + ".png").writeBytes(b)
        } catch (e: Exception) {
            return false
        }
        return true
    }

    fun load(g: Game, cb: (Bitmap?) -> Unit) {
        if (g.id.isEmpty()) {
            cb(null)
            return
        }
        val k = key(g)
        val m = mem.get(k)
        if (m != null) {
            cb(m)
            return
        }
        pool.execute {
            var bmp = fromDisk(k)
            if (bmp == null && st.linked() && download(g)) bmp = fromDisk(k)
            if (bmp != null) mem.put(k, bmp)
            val res = bmp
            main.post { cb(res) }
        }
    }

    // after a sync: fetch every missing icon in the background
    fun prefetch(list: List<Game>) {
        if (!st.linked()) return
        val todo = list.filter { it.id.isNotEmpty() && !File(dir, key(it) + ".png").exists() }
        if (todo.isEmpty()) return
        pool.execute {
            var fails = 0
            for (g in todo) {
                if (fails >= 3) break
                if (File(dir, key(g) + ".png").exists()) continue
                if (download(g)) fails = 0 else fails++
            }
        }
    }
}
