package com.plauncher.mobile

import org.json.JSONArray
import org.json.JSONObject

class Game(val o: JSONObject) {
    val id: String get() = o.optString("id", "")
    val name: String get() = o.optString("n", "?")
    val sec: Long get() = o.optLong("sec", 0)
    val runs: Int get() = o.optInt("runs", 0)
    val last: Long get() = o.optLong("last", 0)
    val ic: Long get() = o.optLong("ic", 0)
    val lvl: Int get() = o.optInt("lvl", -1)
    val ram: Int get() = o.optInt("ram", 0)
    val cpu: Int get() = o.optInt("cpu", 0)
    val gpu: Int get() = o.optInt("gpu", -1)

    var fav: Boolean
        get() = o.optInt("fav", 0) == 1
        set(v) { o.put("fav", if (v) 1 else 0) }
    var plat: String
        get() = o.optString("plat", "")
        set(v) { o.put("plat", v) }
    var goal: String
        get() = o.optString("goal", "")
        set(v) { o.put("goal", v) }
    var done: Boolean
        get() = o.optInt("done", 0) == 1
        set(v) { o.put("done", if (v) 1 else 0) }
    var note: String
        get() = o.optString("note", "").replace('¶', '\n')
        set(v) { o.put("note", v.replace('\n', '¶')) }

    fun tags(): MutableList<String> {
        val res = mutableListOf<String>()
        val a = o.optJSONArray("tags") ?: return res
        for (i in 0 until a.length()) res.add(a.optString(i, ""))
        return res
    }

    fun setTags(l: List<String>) {
        val a = JSONArray()
        for (t in l) a.put(t)
        o.put("tags", a)
    }
}

class Lib(val json: JSONObject) {
    val games = ArrayList<Game>()

    init {
        val a = json.optJSONArray("apps")
        if (a != null) {
            for (i in 0 until a.length()) {
                val o = a.optJSONObject(i)
                if (o != null) games.add(Game(o))
            }
        }
    }

    val name: String get() = json.optString("name", "")
    val total: Long get() = json.optLong("total", 0)
    val week: Long get() = json.optLong("week", 0)
    val streak: Int get() = json.optInt("streak", 0)
    val ach: Int get() = json.optInt("ach", 0)
    val achTot: Int get() = json.optInt("achTot", 0)
    val bgv: Long get() = json.optLong("bgv", 0)
    val pv: Int get() = json.optInt("pv", 1)
    val pcVer: String get() = json.optString("ver", "")
    val achs: JSONArray? get() = json.optJSONArray("achs")

    fun byId(id: String): Game? {
        if (id.isEmpty()) return null
        for (g in games) if (g.id == id) return g
        return null
    }

    fun platList(): List<String> {
        val a = json.optJSONArray("plats")
        val res = mutableListOf<String>()
        if (a != null) {
            for (i in 0 until a.length()) res.add(a.optString(i, ""))
        }
        if (res.isEmpty()) res.addAll(listOf("PC", "Steam", "Epic Games", "GOG", "Minecraft", "CurseForge", "Xbox", "EA", "Ubisoft", "Battle.net", "Autre"))
        return res
    }

    fun allTags(): List<String> {
        val res = mutableListOf<String>()
        for (g in games) for (t in g.tags()) if (t.isNotEmpty() && res.none { it.equals(t, true) }) res.add(t)
        res.sortWith(String.CASE_INSENSITIVE_ORDER)
        return res
    }

    companion object {
        fun parse(raw: String): Lib? {
            if (raw.isEmpty()) return null
            return try { Lib(JSONObject(raw)) } catch (e: Exception) { null }
        }
    }
}
