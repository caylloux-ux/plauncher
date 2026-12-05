package com.plauncher.mobile

import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.text.InputType
import android.text.TextUtils
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView

object Pal {
    val bg = Color.parseColor("#121317")
    val card = Color.parseColor("#E61C1E26")
    val card2 = Color.parseColor("#F22A2D38")
    val tile = Color.parseColor("#F02E3039")
    val txt = Color.parseColor("#EDEDED")
    val sub = Color.parseColor("#9AA0AE")
    val gold = Color.parseColor("#DEB648")
    val dark = Color.parseColor("#281E00")
    val good = Color.parseColor("#50C878")
    val bad = Color.parseColor("#E26464")
    private val tagPal = intArrayOf(
        Color.rgb(76, 141, 224), Color.rgb(224, 110, 110), Color.rgb(96, 190, 120), Color.rgb(222, 182, 72),
        Color.rgb(170, 120, 220), Color.rgb(70, 190, 200), Color.rgb(230, 140, 70), Color.rgb(200, 110, 170)
    )

    fun plat(n: String): Int = when (n) {
        "Steam" -> Color.rgb(27, 70, 110)
        "Epic Games" -> Color.rgb(62, 62, 70)
        "GOG" -> Color.rgb(110, 50, 140)
        "Minecraft" -> Color.rgb(70, 120, 50)
        "CurseForge" -> Color.rgb(190, 80, 30)
        "Xbox" -> Color.rgb(16, 110, 16)
        "EA" -> Color.rgb(180, 50, 60)
        "Ubisoft" -> Color.rgb(20, 90, 200)
        "Battle.net" -> Color.rgb(0, 120, 190)
        "PC" -> Color.rgb(80, 80, 110)
        else -> Color.rgb(90, 90, 90)
    }

    // same colour as the PC launcher for a given tag
    fun tag(t: String): Int {
        var h = 17
        for (c in t.lowercase()) h = h * 31 + c.code
        return tagPal[(h and 0x7fffffff) % tagPal.size]
    }
}

class Ui(val ctx: Context) {
    fun dp(v: Int): Int = (v * ctx.resources.displayMetrics.density).toInt()

    fun tv(t: String, size: Float, color: Int, bold: Boolean): TextView {
        val v = TextView(ctx)
        v.text = Lang.t(t)
        v.textSize = size
        v.setTextColor(color)
        if (bold) v.setTypeface(null, Typeface.BOLD)
        return v
    }

    fun shape(color: Int, r: Int): GradientDrawable {
        val d = GradientDrawable()
        d.setColor(color)
        d.cornerRadius = dp(r).toFloat()
        return d
    }

    fun btn(t: String, gold: Boolean, onClick: () -> Unit): TextView {
        val b = tv(t, 14f, if (gold) Pal.dark else Pal.txt, true)
        b.gravity = Gravity.CENTER
        b.setPadding(dp(16), dp(12), dp(16), dp(12))
        b.background = shape(if (gold) Pal.gold else Pal.card2, 12)
        b.setOnClickListener { onClick() }
        return b
    }

    fun chip(t: String, on: Boolean, color: Int, onClick: () -> Unit): TextView {
        val c = tv(t, 13f, if (on) Pal.dark else Pal.txt, true)
        c.setPadding(dp(14), dp(7), dp(14), dp(7))
        c.background = shape(if (on) Pal.gold else color, 16)
        c.setOnClickListener { onClick() }
        return c
    }

    fun lp(w: Int, h: Int, left: Int, top: Int): LinearLayout.LayoutParams {
        val p = LinearLayout.LayoutParams(w, h)
        p.leftMargin = dp(left)
        p.topMargin = dp(top)
        return p
    }

    fun params(top: Int): LinearLayout.LayoutParams {
        val p = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        p.topMargin = dp(top)
        return p
    }

    fun field(hint: String, text: String): EditText {
        val e = EditText(ctx)
        e.hint = Lang.t(hint)
        e.setText(text)
        e.setTextColor(Pal.txt)
        e.setHintTextColor(Pal.sub)
        e.setSingleLine(true)
        e.inputType = InputType.TYPE_CLASS_TEXT
        e.background = shape(Pal.card, 10)
        e.setPadding(dp(12), dp(10), dp(12), dp(10))
        return e
    }

    fun hm(sec: Long): String {
        if (sec >= 3600) return "" + (sec / 3600) + " h " + ((sec % 3600) / 60) + " min"
        return "" + (sec / 60) + " min"
    }
}

// one game tile: icon on a rounded square, name, small caption
class TileView(ctx: Context, val ui: Ui, w: Int) : LinearLayout(ctx) {
    private val icon = ImageView(ctx)
    private val letter: TextView
    private val star: TextView
    private val nameT: TextView
    private val subT: TextView

    init {
        orientation = LinearLayout.VERTICAL
        gravity = Gravity.CENTER_HORIZONTAL
        setPadding(ui.dp(4), ui.dp(6), ui.dp(4), ui.dp(6))
        val iw = w - ui.dp(8)
        val box = FrameLayout(ctx)
        box.background = ui.shape(Pal.tile, 16)
        icon.scaleType = ImageView.ScaleType.FIT_CENTER
        icon.setPadding(ui.dp(10), ui.dp(10), ui.dp(10), ui.dp(10))
        box.addView(icon, FrameLayout.LayoutParams(iw, iw))
        letter = ui.tv("", 26f, Pal.sub, true)
        letter.gravity = Gravity.CENTER
        box.addView(letter, FrameLayout.LayoutParams(iw, iw))
        star = ui.tv("★", 14f, Pal.gold, true)
        val sp = FrameLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        sp.gravity = Gravity.TOP or Gravity.END
        sp.setMargins(0, ui.dp(4), ui.dp(6), 0)
        box.addView(star, sp)
        addView(box, LinearLayout.LayoutParams(iw, iw))
        nameT = ui.tv("", 12f, Pal.txt, true)
        nameT.maxLines = 1
        nameT.ellipsize = TextUtils.TruncateAt.END
        nameT.gravity = Gravity.CENTER
        addView(nameT, LinearLayout.LayoutParams(iw, ViewGroup.LayoutParams.WRAP_CONTENT))
        subT = ui.tv("", 10f, Pal.sub, false)
        subT.maxLines = 1
        subT.gravity = Gravity.CENTER
        addView(subT, LinearLayout.LayoutParams(iw, ViewGroup.LayoutParams.WRAP_CONTENT))
    }

    fun bind(g: Game) {
        nameT.text = g.name
        subT.text = if (g.sec > 0) ui.hm(g.sec) else if (g.plat.isNotEmpty()) g.plat else " "
        star.visibility = if (g.fav) View.VISIBLE else View.GONE
        icon.tag = g.id + "_" + g.ic
        icon.setImageBitmap(null)
        letter.text = g.name.take(1).uppercase()
        letter.visibility = View.VISIBLE
        val want = g.id + "_" + g.ic
        Icons.load(g) { bmp ->
            if (bmp != null && icon.tag == want) {
                icon.setImageBitmap(bmp)
                letter.visibility = View.GONE
            }
        }
    }
}
