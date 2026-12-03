package com.plauncher.mobile

import android.app.Activity
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL

// the CI publishes every build in the release "android-latest" with the text "build N" in its notes
object Updater {
    const val API = "https://api.github.com/repos/caylloux-ux/plauncher/releases/tags/android-latest"

    class Info(val build: Int, val url: String)

    fun check(cur: Int): Info? {
        val t = Net.get(API, 10000) ?: return null
        return try {
            val j = JSONObject(t)
            val m = Regex("build (\\d+)").find(j.optString("body", "")) ?: return null
            val b = m.groupValues[1].toInt()
            val assets = j.optJSONArray("assets") ?: return null
            var url: String? = null
            for (i in 0 until assets.length()) {
                val a = assets.getJSONObject(i)
                if (a.optString("name", "").endsWith(".apk")) url = a.optString("browser_download_url", "")
            }
            if (url.isNullOrEmpty() || b <= cur) null else Info(b, url)
        } catch (e: Exception) {
            null
        }
    }

    fun apkFile(c: Context): File {
        val d = File(c.filesDir, "upd")
        d.mkdirs()
        return File(d, "PLauncher.apk")
    }

    fun download(c: Context, info: Info): Boolean {
        return try {
            val f = apkFile(c)
            val tmp = File(f.path + ".part")
            val cn = URL(info.url).openConnection() as HttpURLConnection
            cn.connectTimeout = 15000
            cn.readTimeout = 30000
            cn.instanceFollowRedirects = true
            cn.setRequestProperty("User-Agent", Net.UA)
            if (cn.responseCode !in 200..299) {
                cn.disconnect()
                return false
            }
            cn.inputStream.use { ins -> tmp.outputStream().use { ins.copyTo(it) } }
            cn.disconnect()
            if (tmp.length() < 100000) {
                tmp.delete()
                return false
            }
            f.delete()
            tmp.renameTo(f)
        } catch (e: Exception) {
            false
        }
    }

    // returns false when the user first has to allow installs from this app
    fun install(act: Activity, f: File): Boolean {
        if (Build.VERSION.SDK_INT >= 26 && !act.packageManager.canRequestPackageInstalls()) {
            val i = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + act.packageName))
            act.startActivity(i)
            return false
        }
        val uri = FileProvider.getUriForFile(act, act.packageName + ".files", f)
        val i = Intent(Intent.ACTION_VIEW)
        i.setDataAndType(uri, "application/vnd.android.package-archive")
        i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        act.startActivity(i)
        return true
    }
}
