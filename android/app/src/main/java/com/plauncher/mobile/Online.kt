package com.plauncher.mobile

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

// Accès au serveur Online (même serveur que le PC). Aucune requête n'est faite sans compte connecté.
object OApi {
    const val BASE = "https://plauncher-online.pseudo-plauncher.workers.dev"
    private val main = Handler(Looper.getMainLooper())

    @Volatile
    var token = ""

    // le rappel est toujours exécuté sur le thread principal
    fun request(method: String, path: String, body: ByteArray?, ctype: String?, cb: (Int, ByteArray?) -> Unit) {
        val tk = token
        Thread {
            var code = 0
            var data: ByteArray? = null
            try {
                val c = URL(BASE + path).openConnection() as HttpURLConnection
                c.connectTimeout = 15000
                c.readTimeout = 25000
                c.requestMethod = if (method == "PATCH") "POST" else method
                if (method == "PATCH") c.setRequestProperty("X-HTTP-Method-Override", "PATCH")
                c.instanceFollowRedirects = false
                c.setRequestProperty("User-Agent", "PLauncherMobile/0.5")
                c.setRequestProperty("X-PL-Proto", "2")
                if (tk.isNotEmpty()) c.setRequestProperty("Authorization", "Bearer " + tk)
                if (body != null) {
                    c.doOutput = true
                    c.setRequestProperty("Content-Type", ctype ?: "application/json")
                    c.setFixedLengthStreamingMode(body.size)
                    c.outputStream.use { it.write(body) }
                }
                code = c.responseCode
                val st = if (code in 200..299) c.inputStream else c.errorStream
                if (st != null) data = st.use { it.readBytes() }
                c.disconnect()
            } catch (e: Exception) {
            }
            main.post { cb(code, data) }
        }.start()
    }

    fun call(method: String, path: String, json: JSONObject?, cb: (Int, JSONObject?) -> Unit) {
        val b = if (json != null) json.toString().toByteArray(Charsets.UTF_8) else if (method == "GET" || method == "DELETE") null else "{}".toByteArray(Charsets.UTF_8)
        request(method, path, b, "application/json") { code, data ->
            var o: JSONObject? = null
            try {
                if (data != null) o = JSONObject(String(data, Charsets.UTF_8))
            } catch (e: Exception) {
            }
            cb(code, o)
        }
    }

    fun err(code: Int, o: JSONObject?): String {
        if (code == 0) return "Serveur injoignable. Vérifie ta connexion."
        val c = if (o != null && !o.isNull("error")) o.optString("error") else "erreur " + code
        return when (c) {
            "not_enough" -> "Pas assez de points."
            "need_post" -> "Publie au moins un post pour débloquer ça."
            "owned" -> "Tu possèdes déjà cet objet."
            "slow_down", "rate" -> "Trop de requêtes, patiente un peu."
            "bad_credentials" -> "Pseudo ou mot de passe incorrect."
            "banned" -> "Ce compte est banni de l'Online."
            "pseudo_taken" -> "Ce pseudo est déjà utilisé."
            "pseudo_reserved" -> "Ce pseudo est réservé."
            "bad_pseudo" -> "Pseudo invalide (3 à 20 caractères : lettres, chiffres, . _ -)."
            "weak_password" -> "Mot de passe trop court (8 caractères minimum)."
            "account_limit" -> "Un seul compte est autorisé sur cet appareil."
            "post_rate" -> "Une publication toutes les 5 minutes."
            "unauthorized" -> "Session expirée : reconnecte-toi."
            "cannot_message" -> "Tu ne peux pas écrire à cette personne."
            "refused" -> "Message refusé."
            "too_big" -> "Image trop lourde."
            "image_quota" -> "3 photos par jour maximum."
            "image_rate" -> "Une photo par heure maximum."
            "avatar_daily" -> "Une seule photo de profil par jour."
            "bad_sr_name" -> "Pseudo speedrun.com invalide."
            "sr_not_found" -> "Aucun compte speedrun.com avec ce pseudo."
            "sr_unreachable" -> "speedrun.com est injoignable."
            "sr_taken" -> "Ce compte speedrun.com est déjà lié."
            "bad_link" -> "Lien refusé (https uniquement)."
            "ack_required" -> "Avertissement à accepter."
            "client_too_old" -> "Mets à jour l'application."
            "forbidden" -> "Action non autorisée."
            else -> "Erreur : " + c
        }
    }
}

// images du serveur : mémoire + cache disque (avatars 6 h, photos 24 h) pour éviter de les retélécharger
object OImg {
    private val mem = LruCache<String, Bitmap>(48)
    private val miss = HashSet<String>()
    private val main = Handler(Looper.getMainLooper())

    private fun file(ctx: Context, key: String): File {
        val d = File(ctx.cacheDir, "oi")
        d.mkdirs()
        return File(d, Integer.toHexString(key.hashCode()) + "_" + key.length)
    }

    fun decode(data: ByteArray, maxPx: Int): Bitmap? {
        return try {
            val o = BitmapFactory.Options()
            o.inJustDecodeBounds = true
            BitmapFactory.decodeByteArray(data, 0, data.size, o)
            var s = 1
            while (o.outWidth / (s * 2) >= maxPx && o.outHeight / (s * 2) >= maxPx) s *= 2
            val o2 = BitmapFactory.Options()
            o2.inSampleSize = s
            BitmapFactory.decodeByteArray(data, 0, data.size, o2)
        } catch (e: Exception) {
            null
        }
    }

    fun forget(path: String) {
        mem.remove(path)
        miss.remove(path)
    }

    fun load(ctx: Context, path: String, maxPx: Int, ttlMs: Long, cb: (Bitmap?) -> Unit) {
        val m = mem.get(path)
        if (m != null) {
            cb(m)
            return
        }
        if (miss.contains(path)) {
            cb(null)
            return
        }
        val f = file(ctx, path)
        Thread {
            var bmp: Bitmap? = null
            try {
                if (f.exists() && System.currentTimeMillis() - f.lastModified() < ttlMs) bmp = decode(f.readBytes(), maxPx)
            } catch (e: Exception) {
            }
            val got = bmp
            if (got != null) {
                main.post {
                    mem.put(path, got)
                    cb(got)
                }
            } else {
                main.post {
                    OApi.request("GET", path, null, null) { code, data ->
                        if (code == 200 && data != null) {
                            Thread {
                                try {
                                    f.writeBytes(data)
                                } catch (e: Exception) {
                                }
                            }.start()
                            val b = decode(data, maxPx)
                            if (b != null) mem.put(path, b)
                            cb(b)
                        } else {
                            if (code == 404) miss.add(path)
                            cb(null)
                        }
                    }
                }
            }
        }.start()
    }
}
