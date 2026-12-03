package com.plauncher.mobile

import android.util.Base64
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.SecretKeyFactory
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.PBEKeySpec
import javax.crypto.spec.SecretKeySpec

const val CODE_ALPHA = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"

class Room(val code: String, var label: String, val enc: ByteArray, val mac: ByteArray, val rid: String) {
    var after: Long = 0
}

// Same protocol as the PC launcher: PBKDF2 -> AES-256-CBC + HMAC-SHA256 (encrypt then MAC)
object Crypto {
    fun norm(s: String?): String? {
        if (s == null) return null
        val sb = StringBuilder()
        for (c in s.uppercase()) if (c.isLetterOrDigit()) sb.append(c)
        var n = sb.toString()
        if (n.length == 18 && n.startsWith("PL")) n = n.substring(2)
        if (n.length != 16) return null
        for (c in n) if (CODE_ALPHA.indexOf(c) < 0) return null
        return n
    }

    fun fmt(n: String): String =
        "PL-" + n.substring(0, 4) + "-" + n.substring(4, 8) + "-" + n.substring(8, 12) + "-" + n.substring(12, 16)

    fun newCode(): String {
        val b = ByteArray(16)
        SecureRandom().nextBytes(b)
        val sb = StringBuilder()
        for (x in b) sb.append(CODE_ALPHA[x.toInt() and 31])
        return sb.toString()
    }

    fun randHex(n: Int): String {
        val b = ByteArray(n)
        SecureRandom().nextBytes(b)
        val sb = StringBuilder()
        for (x in b) sb.append(String.format("%02x", x.toInt() and 0xff))
        return sb.toString()
    }

    fun makeRoom(code: String, label: String): Room? {
        val n = norm(code) ?: return null
        return try {
            val f = SecretKeyFactory.getInstance("PBKDF2WithHmacSHA1")
            val k = f.generateSecret(PBEKeySpec(n.toCharArray(), "PLauncher chat v1".toByteArray(Charsets.UTF_8), 20000, 96 * 8)).encoded
            val sb = StringBuilder("r")
            for (i in 64 until 74) sb.append(String.format("%02x", k[i].toInt() and 0xff))
            Room(fmt(n), if (label.isEmpty()) "Groupe" else label, k.copyOfRange(0, 32), k.copyOfRange(32, 64), sb.toString())
        } catch (e: Exception) {
            null
        }
    }

    private fun b64u(b: ByteArray): String = Base64.encodeToString(b, Base64.URL_SAFE or Base64.NO_WRAP or Base64.NO_PADDING)

    private fun unb64u(s: String): ByteArray = Base64.decode(s, Base64.URL_SAFE or Base64.NO_WRAP)

    private fun hmac(key: ByteArray, data: ByteArray): ByteArray {
        val m = Mac.getInstance("HmacSHA256")
        m.init(SecretKeySpec(key, "HmacSHA256"))
        return m.doFinal(data)
    }

    fun seal(r: Room, plain: String): String {
        val iv = ByteArray(16)
        SecureRandom().nextBytes(iv)
        val c = Cipher.getInstance("AES/CBC/PKCS5Padding")
        c.init(Cipher.ENCRYPT_MODE, SecretKeySpec(r.enc, "AES"), IvParameterSpec(iv))
        val ct = c.doFinal(plain.toByteArray(Charsets.UTF_8))
        val body = iv + ct
        val tag = hmac(r.mac, body).copyOfRange(0, 16)
        return "m" + b64u(body + tag)
    }

    fun unseal(r: Room, data: String?): String? {
        try {
            if (data == null || data.length < 10 || data[0] != 'm') return null
            val all = unb64u(data.substring(1))
            if (all.size < 48) return null
            val bl = all.size - 16
            val body = all.copyOfRange(0, bl)
            val tag = hmac(r.mac, body)
            var diff = 0
            for (i in 0 until 16) diff = diff or (tag[i].toInt() xor all[bl + i].toInt())
            if (diff != 0) return null
            val c = Cipher.getInstance("AES/CBC/PKCS5Padding")
            c.init(Cipher.DECRYPT_MODE, SecretKeySpec(r.enc, "AES"), IvParameterSpec(body.copyOfRange(0, 16)))
            return String(c.doFinal(body, 16, body.size - 16), Charsets.UTF_8)
        } catch (e: Exception) {
            return null
        }
    }
}
