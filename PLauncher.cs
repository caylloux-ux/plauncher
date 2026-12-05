using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("PLauncher")]
[assembly: AssemblyProduct("PLauncher")]
[assembly: AssemblyCompany("PLauncher")]
[assembly: AssemblyDescription("Launcher de jeux et d'applications")]
[assembly: AssemblyCopyright("PLauncher")]
[assembly: AssemblyVersion("0.5.3.0")]
[assembly: AssemblyFileVersion("0.5.3.0")]

// Mode simulation (version développeur) : classe volontairement légère, sans aucun champ statique lourd,
// pour que le démarrage reste identique à avant (rien du launcher n'est initialisé avant le réglage de l'écran).
static class SimMode
{
    public static readonly string Dir = Find();
    public static bool Active { get { return Dir != null; } }
    public static string DataDir { get { return Dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PLauncher"); } }

    static string Find()
    {
        try
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 1; i < a.Length - 1; i++)
            {
                if (a[i] != "/sim") continue;
                if (typeof(Canvas).GetMethod("DevBuildMarker", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null) return null;   // exe public : mode ignoré
                string d = Path.GetFullPath(a[i + 1]).TrimEnd('\\');
                string tmp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                if (!d.StartsWith(tmp + "\\", StringComparison.OrdinalIgnoreCase) || d.IndexOf("PLauncherSim", StringComparison.OrdinalIgnoreCase) < 0) return null;
                return d;
            }
        }
        catch { }
        return null;
    }
}

class App
{
    public string Exe, Png, Title, Sub;
    public int Launches, Rank, Runs;
    public long LastRun, PlaySec, Added, Size, FirstRun;
    public DateTime Mod;
    public bool Loaded, Custom, Anim, Drop;
    public Image Img;
    public Image[] Fr;
    public int[] Dl;
    public int Fi, FNext;
    public Rectangle Rect;
    public int Group;
    public bool FxNew, Sel, Lift, Fav;
    public string Plat;
    public long BinAt;
    public Color FxCol;
    public float Scale = 1f, Target = 1f, Angle, Shake, Phase, Glow, FxS, FxA, FxGlow;
    public string Label { get { return Title ?? Path.GetFileNameWithoutExtension(Exe); } }
}

class Grp
{
    public int Id, Col, Count;                 // Col = ARGB, 0 = theme default
    public Rectangle Brush, Bounds;
    public List<GraphicsPath> Paths = new List<GraphicsPath>();
}

class Prt
{
    public float X, Y, VX, VY, R, VR;
    public int S, Life;
    public Color C;
}

class Fly
{
    public Image Img;
    public bool Custom;
    public PointF From;
    public int Delay, Start;
    public Color Tile;
}

partial class Canvas : Control
{
    const int M = 12, Pad = 16, CW = 96, CH = 120, IB = 84, BR = 14, LW = 58, BtnH = 34, BW = 84, BHt = 100;
    const float Hov = 1.12f;
    const int HoldMs = 400;                    // long-press duration (ms) before an icon / bubble can be moved
    const int BinMs = 3600000;                 // items stay one hour in the bin
    static readonly int[] PalC = { 0, Ar(26, 42, 86), Ar(20, 58, 112), Ar(14, 78, 120), Ar(212, 175, 55),
                                   Ar(122, 94, 26), Ar(48, 62, 118), Ar(32, 32, 42), Ar(72, 84, 108),
                                   Ar(16, 66, 66), Ar(96, 34, 44), Ar(232, 234, 242) };
    static readonly Color Gold = Color.FromArgb(222, 182, 72);
    public static bool Sim { get { return SimMode.Active; } }
    public static string SimDir { get { return SimMode.Dir; } }
    public static string SimArgs { get { return Sim ? " /sim \"" + SimMode.Dir + "\"" : ""; } }
    static readonly string dir = SimMode.DataDir;
    public static string DataDir { get { return dir; } }
    static readonly string db = Path.Combine(dir, "apps.txt");
    static readonly StringFormat sfLM = Sf(StringAlignment.Near, StringAlignment.Center, true);
    static readonly StringFormat sfCM = Sf(StringAlignment.Center, StringAlignment.Center, true);
    static readonly StringFormat sfCW = Sf(StringAlignment.Center, StringAlignment.Near, false);
    static readonly StringFormat sfLW = Sf(StringAlignment.Near, StringAlignment.Near, false);
    static readonly StringFormat sfRM = Sf(StringAlignment.Far, StringAlignment.Center, true);
    static FontFamily fam;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

    List<App> apps = new List<App>();
    bool dark = true, info, showLabels, showTitle, showLogo, scroll, spinning;
    float swDark, swInfo, numT = 1f, spinAng, spinSpd;
    App hov, shown, chosen, lastPick, dropApp, prevGlow, winner;
    int btnHover, sy, maxSy, cols = 1, icols = 1, infoH, step, nextTick, pulseStart;
    List<App> seq = new List<App>();
    Rectangle rMenu, rDark, rInfo, rRoul, rPanel, rView;
    List<Grp> groups = new List<Grp>();
    List<Prt> parts = new List<Prt>();
    int nextGid = 1, pressStart, fxLevel, fxStart;
    float fxDur;
    bool fxBurst2;
    App pressApp, dragApp;
    Point pressPt, mouse;
    Grp dragGrp, palGrp;
    Rectangle rPal, lastDrag;
    Rectangle[] swatch = new Rectangle[12];
    List<App> bin = new List<App>();
    List<App> binVis = new List<App>();
    List<Rectangle> binRects = new List<Rectangle>();
    List<Fly> flies = new List<Fly>();
    Rectangle rDel, rBin;
    bool del = true, binOpen, binDrag, binHot, mini;
    float swDel, trashLid, trashWob, trashOver, trashPeak;
    int trackW = 40, trashStart, trashN, trashDur;
    App binPress;
    Point binPt;
    Timer expTimer, barTimer;
    bool shrink, wheelTrans, showBar = true, setOpen, sliderDrag;
    int animLv = 3, pressGrpStart, warnStart, swPad = 10;
    Rectangle rBinEmpty, rChkBtn;
    Rectangle rGear, rSet, rSegA, rSegB, rSwBar, rSwWheel, rSlider, rBinPop;
    Grp dragBub, pressGrp, lastSwap, hovWheel;
    Point grabOff;
    List<App> dragList = new List<App>();
    Timer timer;
    TextBox editBox;
    Image logo;
    Font fT, fB, fN, fS;
    Color cBack, cBar, cBub, cTile, cText, cSub, tint;
    int shA;
    Random rnd = new Random();
    float ds = 1f;
    App playApp;
    bool playHot, linkOpen, linkErr, linkSendHot;
    Rectangle rLink, rLinkPop, rLinkSend, rLinkField;
    TextBox linkBox;
    string updMsg;
    bool updErr, updBusy, updHot;
    Rectangle rUpd;
    Color cBorder;

    public Canvas(Icon ic)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AllowDrop = true;
        groups.Add(new Grp());
        try { fam = new FontFamily("Segoe UI"); } catch { fam = FontFamily.GenericSansSerif; }
        try { using (var gd = Graphics.FromHwnd(IntPtr.Zero)) ds = Math.Max(1f, gd.DpiX / 96f); } catch { ds = 1f; }
        fT = new Font(fam, 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        fB = new Font(fam, 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        fN = new Font(fam, 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        fS = new Font(fam, 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        if (ic != null) logo = ic.ToBitmap();
        Directory.CreateDirectory(dir);
        try
        {
            string ico0 = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "PLauncher.ico");
            if (File.Exists(ico0)) File.Copy(ico0, Path.Combine(dir, "PLauncher.ico"), true);
        }
        catch { }
        lite = File.Exists(Path.Combine(dir, "lite.txt"));
        LoadDb();
        if (lite) { animKeep = animLv; animLv = 0; }
        ApplyTheme();
        timer = new Timer();
        timer.Interval = 16;
        timer.Tick += Tick;
        expTimer = new Timer();
        expTimer.Tick += ExpTick;
        barTimer = new Timer();
        barTimer.Interval = 20000;
        barTimer.Tick += (s, e) => { if (TrashOn() && showBar) Invalidate(Rectangle.Inflate(rBin, 8, 14)); };
        ScheduleExpiry();
        InitExtras();
        InitV4();
        InitV5();
        if (!lite) { InitV6(); InitV7(); InitPhone(); InitBot(); OlInit(); }
        if (lite) tab = 1;
    }

    // ================= helpers =================
    static StringFormat Sf(StringAlignment h, StringAlignment v, bool nowrap)
    {
        var f = new StringFormat();
        f.Alignment = h; f.LineAlignment = v;
        f.Trimming = StringTrimming.EllipsisCharacter;
        if (nowrap) f.FormatFlags = StringFormatFlags.NoWrap;
        return f;
    }

    static GraphicsPath RR(Rectangle r, int rad, bool tl, bool tr, bool br, bool bl)
    {
        if (rad > 5) rad = 5;
        int d = rad * 2;
        var p = new GraphicsPath();
        if (tl) p.AddArc(r.X, r.Y, d, d, 180, 90); else p.AddLine(r.X, r.Y, r.X, r.Y);
        if (tr) p.AddArc(r.Right - d, r.Y, d, d, 270, 90); else p.AddLine(r.Right, r.Y, r.Right, r.Y);
        if (br) p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); else p.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);
        if (bl) p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); else p.AddLine(r.X, r.Bottom, r.X, r.Bottom);
        p.CloseFigure();
        return p;
    }

    static GraphicsPath RA(Rectangle r, int rad) { return RR(r, rad, true, true, true, true); }

    static Color Mix(Color a, Color b, float t)
    {
        t = Math.Max(0f, Math.Min(1f, t));
        return Color.FromArgb(a.A + (int)((b.A - a.A) * t), a.R + (int)((b.R - a.R) * t),
                              a.G + (int)((b.G - a.G) * t), a.B + (int)((b.B - a.B) * t));
    }

    static int Ar(int r, int g, int b) { return Color.FromArgb(r, g, b).ToArgb(); }

    static double Lum(Color c) { return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; }

    // golden shimmer (kept under the old name): no more rainbow
    static Color Hsv(float h)
    {
        float t = (float)(Math.Sin(h * Math.PI / 180.0) * 0.5 + 0.5);
        return Mix(Color.FromArgb(206, 150, 36), Color.FromArgb(255, 228, 140), t);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int idx, int cx, int cy, IntPtr[] hIcons, int[] ids, uint n, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    // sharp 128 px icon straight from the exe / ico / dll (not the blurry 32 px one)
    static Bitmap ExtractIcon(string file, int idx)
    {
        try
        {
            var h = new IntPtr[1];
            var id = new int[1];
            uint n = PrivateExtractIcons(file, idx, 128, 128, h, id, 1, 0);
            if (n == 0 || n == 0xFFFFFFFF || h[0] == IntPtr.Zero) return null;
            try { using (var ic = Icon.FromHandle(h[0])) return ic.ToBitmap(); }
            finally { DestroyIcon(h[0]); }
        }
        catch { return null; }
    }

    static Bitmap SplitExtract(string loc)
    {
        loc = Environment.ExpandEnvironmentVariables(loc.Trim().Trim('"'));
        int idx = 0;
        int c = loc.LastIndexOf(',');
        if (c > 1)
        {
            int v;
            if (int.TryParse(loc.Substring(c + 1).Trim(), out v)) { idx = v; loc = loc.Substring(0, c); }
        }
        return File.Exists(loc) ? ExtractIcon(loc, idx) : null;
    }

    static string ResolveLnk(string lnk, out string iconLoc)
    {
        iconLoc = null;
        try
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return null;
            object sh = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
            iconLoc = (string)sc.GetType().InvokeMember("IconLocation", BindingFlags.GetProperty, null, sc, null);
            string tp = (string)sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
            return string.IsNullOrEmpty(tp) ? null : tp;
        }
        catch { return null; }
    }

    static Bitmap BigIcon(string path)
    {
        Bitmap b = null;
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".lnk")
            {
                string il;
                string tg = ResolveLnk(path, out il);
                if (!string.IsNullOrEmpty(il)) b = SplitExtract(il);
                if (b == null && tg != null && File.Exists(tg)) b = ExtractIcon(tg, 0);
            }
            else if (ext == ".url")
            {
                string file = null;
                int idx = 0;
                foreach (var l in File.ReadAllLines(path))
                {
                    if (l.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase)) file = l.Substring(9).Trim();
                    else if (l.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(10).Trim(), out idx);
                }
                if (file != null) b = SplitExtract(file + "," + idx);
            }
            else b = ExtractIcon(path, 0);
        }
        catch { }
        if (b == null)
        {
            try { using (var ic = Icon.ExtractAssociatedIcon(path)) b = ic.ToBitmap(); } catch { }
        }
        return b;
    }

    int VW { get { return (int)Math.Ceiling(ClientSize.Width / ds); } }
    int VH { get { return (int)Math.Ceiling(ClientSize.Height / ds); } }

    Point PC(Point p)
    {
        var q = PointToClient(p);
        return new Point((int)Math.Round(q.X / ds), (int)Math.Round(q.Y / ds));
    }

    MouseEventArgs Sc(MouseEventArgs e)
    {
        return new MouseEventArgs(e.Button, e.Clicks, (int)Math.Round(e.X / ds), (int)Math.Round(e.Y / ds), e.Delta);
    }

    new void Invalidate(Rectangle r)
    {
        base.Invalidate(new Rectangle((int)Math.Floor(r.X * ds) - 2, (int)Math.Floor(r.Y * ds) - 2,
                                      (int)Math.Ceiling(r.Width * ds) + 5, (int)Math.Ceiling(r.Height * ds) + 5));
    }

    Rectangle PlayRect(App a) { return new Rectangle(a.Rect.X + 16, a.Rect.Y + 50, 64, 22); }

    Grp Main { get { return G(0); } }

    public static bool IsApp(string f)
    {
        var x = Path.GetExtension(f).ToLowerInvariant();
        return x == ".exe" || x == ".lnk" || x == ".url" || x == ".bat";
    }

    Grp G(int id)
    {
        foreach (var gp in groups) if (gp.Id == id) return gp;
        return null;
    }

    Color BubCol(Grp gp) { return gp.Col == 0 ? cBub : Color.FromArgb(gp.Col); }

    Color TileCol(Grp gp)
    {
        if (gp.Col == 0) return cTile;
        var b = Color.FromArgb(gp.Col);
        return Lum(b) > 140 ? Mix(b, Color.Black, 0.1f) : Mix(b, Color.White, 0.16f);
    }

    Color TextCol(Grp gp)
    {
        if (gp.Col == 0) return cText;
        return Lum(Color.FromArgb(gp.Col)) > 150 ? Color.FromArgb(26, 28, 38) : Color.FromArgb(242, 243, 248);
    }

    static int Al(float v) { return (int)Math.Max(0f, Math.Min(255f, v)); }

    static float EaseBack(float t)
    {
        float c1 = 1.70158f, c3 = c1 + 1f, u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    public static bool IsImg(string f)
    {
        var x = Path.GetExtension(f).ToLowerInvariant();
        return x == ".png" || x == ".jpg" || x == ".jpeg" || x == ".jpe" || x == ".jfif" || x == ".tif" || x == ".tiff" || x == ".bmp" || x == ".ico" || x == ".gif";
    }

    static string Dur(long s)
    {
        if (s <= 0) return "—";
        if (s < 60) return "< 1 min";
        long m = s / 60;
        if (m < 60) return m + " min";
        long h = m / 60; m %= 60;
        return m == 0 ? h + " h" : h + " h " + m.ToString("00");
    }

    static string Ago(long ticks)
    {
        if (ticks == 0) return "Jamais";
        var d = new DateTime(ticks, DateTimeKind.Utc);
        var t = DateTime.UtcNow - d;
        if (t.TotalMinutes < 1) return "À l'instant";
        if (t.TotalMinutes < 60) return "Il y a " + (int)t.TotalMinutes + " min";
        if (t.TotalHours < 24) return "Il y a " + (int)t.TotalHours + " h";
        if (t.TotalDays < 30) return "Il y a " + (int)t.TotalDays + " j";
        return d.ToLocalTime().ToString("d");
    }

    static string Sz(long b)
    {
        if (b <= 0) return "—";
        double v = b;
        if (v < 1048576) return (v / 1024).ToString("0.#") + " Ko";
        if (v < 1073741824) return (v / 1048576).ToString("0.#") + " Mo";
        return (v / 1073741824).ToString("0.##") + " Go";
    }

    void Txt(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
    {
        using (var b = new SolidBrush(c)) g.DrawString(Lang.T(s), f, b, r, sf);
    }

    // ================= data =================
    App ParseApp(string[] p)
    {
        if (p.Length < 2 || !File.Exists(p[0])) return null;
        var a = new App();
        a.Exe = p[0];
        a.Png = p[1] == "" ? null : p[1];
        a.Title = (p.Length > 2 && p[2] != "") ? p[2] : null;
        if (p.Length > 3) int.TryParse(p[3], out a.Launches);
        if (p.Length > 4) long.TryParse(p[4], out a.LastRun);
        if (p.Length > 5) long.TryParse(p[5], out a.PlaySec);
        if (p.Length > 6) long.TryParse(p[6], out a.Added);
        if (p.Length > 7) int.TryParse(p[7], out a.Group);
        if (p.Length > 8) long.TryParse(p[8], out a.BinAt);
        if (p.Length > 11) long.TryParse(p[11], out a.FirstRun);
        a.Fav = p.Length > 9 && p[9] == "1";
        a.Plat = p.Length > 10 ? (p[10] == "" ? null : p[10]) : GuessPlat(a.Exe);
        if (G(a.Group) == null) a.Group = 0;
        if (a.Added == 0) a.Added = DateTime.UtcNow.Ticks;
        LoadImg(a);
        return a;
    }

    void LoadDb()
    {
        var order = new List<int>();
        bool foreignDb = false;
        try
        {
            if (File.Exists(db))
                foreach (var l in File.ReadAllLines(db))
                {
                    if (l.StartsWith("&"))
                    {
                        // profile of another Windows user (copied save): start fresh like a first launch
                        var pf = l.Substring(1).Split('|');
                        if (pf.Length > 0 && !string.Equals(pf[0], Environment.UserName, StringComparison.OrdinalIgnoreCase)) { foreignDb = true; break; }
                        if (pf.Length > 3) long.TryParse(pf[3], out created);
                        continue;
                    }
                    if (l.StartsWith("#"))
                    {
                        var h = l.Substring(1).Split('|');
                        dark = h[0] != "0";
                        info = false;
                        int mc;
                        if (h.Length > 2 && int.TryParse(h[2], out mc)) Main.Col = mc;
                        continue;
                    }
                    if (l.StartsWith("$"))
                    {
                        var h = l.Substring(1).Split('|');
                        shrink = h.Length > 0 && h[0] == "1";
                        showBar = !(h.Length > 1 && h[1] == "0");
                        int lv;
                        if (h.Length > 2 && int.TryParse(h[2], out lv)) animLv = Math.Max(0, Math.Min(5, lv));
                        wheelTrans = h.Length > 3 && h[3] == "1";
                        sortPlay = h.Length > 4 && h[4] == "1";
                        usbWatch = h.Length > 5 && h[5] == "1";
                        perfOn = !(h.Length > 6 && h[6] == "0");
                        scanDone = h.Length > 7 && h[7] == "1";
                        if (h.Length > 8) for (int pi = 0; pi < h[8].Length && pi + 1 < platOn.Length; pi++) platOn[pi + 1] = h[8][pi] != '0';
                        if (h.Length > 9) padOn = h[9] != "0";
                        continue;
                    }
                    if (l.StartsWith("@"))
                    {
                        var h = l.Substring(1).Split('|');
                        int gid, gcol;
                        if (h.Length > 1 && int.TryParse(h[0], out gid) && int.TryParse(h[1], out gcol))
                        {
                            if (gid == 0) { Main.Col = gcol; order.Add(0); }
                            else if (G(gid) == null)
                            {
                                var ng = new Grp();
                                ng.Id = gid; ng.Col = gcol;
                                groups.Add(ng);
                                order.Add(gid);
                                if (gid >= nextGid) nextGid = gid + 1;
                            }
                        }
                        continue;
                    }
                    if (l.StartsWith("!"))
                    {
                        var b = ParseApp(l.Substring(1).Split('|'));
                        if (b == null) continue;
                        b.Group = 0;
                        if (b.BinAt == 0 || DateTime.UtcNow.Ticks - b.BinAt >= BinMs * TimeSpan.TicksPerMillisecond)
                        {
                            DeleteIcon(b.Png);
                            if (b.Img != null) b.Img.Dispose();
                        }
                        else bin.Add(b);
                        continue;
                    }
                    var a = ParseApp(l.Split('|'));
                    if (a != null) apps.Add(a);
                }
        }
        catch { }
        if (foreignDb)
        {
            try { File.Copy(db, db + ".bak", true); } catch { }
            try { File.Delete(perfFile); } catch { }
            try { File.Delete(daysFile); File.Delete(metaFile); File.Delete(achFile); } catch { }
        }
        if (created == 0) created = DateTime.UtcNow.Ticks;
        if (!order.Contains(0)) order.Insert(0, 0);
        var nl = new List<Grp>();
        foreach (var id in order)
        {
            var g0 = G(id);
            if (g0 != null && !nl.Contains(g0)) nl.Add(g0);
        }
        foreach (var g1 in groups) if (!nl.Contains(g1)) nl.Add(g1);
        groups = nl;
        swDark = dark ? 1f : 0f;
        swInfo = info ? 1f : 0f;
        RankAll();
    }

    void Save()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("&" + Environment.UserName.Replace('|', ' ') + "|" + Environment.MachineName.Replace('|', ' ') + "|" + Ver + "|" + created);
            sb.AppendLine("#" + (dark ? "1" : "0") + "|" + (info ? "1" : "0") + "|" + Main.Col);
            sb.AppendLine("$" + (shrink ? "1" : "0") + "|" + (showBar ? "1" : "0") + "|" + (lite ? animKeep : animLv) + "|" + (wheelTrans ? "1" : "0") +
                          "|" + (sortPlay ? "1" : "0") + "|" + (usbWatch ? "1" : "0") + "|" + (perfOn ? "1" : "0") + "|" + (scanDone ? "1" : "0") + "|" + PlatBits() + "|" + (padOn ? "1" : "0"));
            foreach (var gp in groups) sb.AppendLine("@" + gp.Id + "|" + gp.Col);
            foreach (var a in apps)
                sb.AppendLine(a.Exe + "|" + (a.Png ?? "") + "|" + (a.Title ?? "") + "|" +
                              a.Launches + "|" + a.LastRun + "|" + a.PlaySec + "|" + a.Added + "|" + a.Group + "|0|" +
                              (a.Fav ? "1" : "0") + "|" + (a.Plat ?? "") + "|" + a.FirstRun);
            foreach (var a in bin)
                sb.AppendLine("!" + a.Exe + "|" + (a.Png ?? "") + "|" + (a.Title ?? "") + "|" +
                              a.Launches + "|" + a.LastRun + "|" + a.PlaySec + "|" + a.Added + "|0|" + a.BinAt + "|" +
                              (a.Fav ? "1" : "0") + "|" + (a.Plat ?? "") + "|" + a.FirstRun);
            File.WriteAllText(db, sb.ToString());
        }
        catch { }
    }

    // one-shot timer set on the oldest bin item: no polling
    void ScheduleExpiry()
    {
        expTimer.Stop();
        if (bin.Count == 0) { barTimer.Stop(); return; }
        if (!barTimer.Enabled) barTimer.Start();
        long min = long.MaxValue;
        foreach (var a in bin) if (a.BinAt < min) min = a.BinAt;
        long ms = (min + BinMs * TimeSpan.TicksPerMillisecond - DateTime.UtcNow.Ticks) / TimeSpan.TicksPerMillisecond;
        expTimer.Interval = (int)Math.Max(1000L, Math.Min(ms + 500L, 3700000L));
        expTimer.Start();
    }

    void ExpTick(object s, EventArgs e)
    {
        expTimer.Stop();
        PurgeBin();
        ScheduleExpiry();
    }

    void PurgeBin()
    {
        long now = DateTime.UtcNow.Ticks;
        bool ch = false;
        for (int i = bin.Count - 1; i >= 0; i--)
        {
            var a = bin[i];
            if (now - a.BinAt >= BinMs * TimeSpan.TicksPerMillisecond)
            {
                DeleteIcon(a.Png);
                if (a.Img != null) a.Img.Dispose();
                bin.RemoveAt(i);
                ch = true;
            }
        }
        if (ch) { Relayout(); Save(); }
    }

    void LoadImg(App a)
    {
        FreeGif(a);
        if (a.Img != null) { a.Img.Dispose(); a.Img = null; }
        a.Custom = false;
        try
        {
            if (a.Png != null && File.Exists(a.Png))
            {
                using (var s = File.OpenRead(a.Png))
                using (var t = new Bitmap(s)) a.Img = new Bitmap(t);
                a.Custom = true;
            }
        }
        catch { }
        if (a.Img == null) a.Img = BigIcon(a.Exe);
        if (a.Img == null)
        {
            try { a.Img = SystemIcons.Application.ToBitmap(); } catch { }
        }
    }

    // info that never changes while the launcher runs is read once, on first hover
    void EnsureInfo(App a)
    {
        if (a.Loaded) return;
        a.Loaded = true;
        try
        {
            string src = a.Exe;
            if (src.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string il;
                var tg = ResolveLnk(src, out il);
                if (tg != null && File.Exists(tg)) src = tg;
            }
            var fi = new FileInfo(src);
            a.Size = fi.Length;
            a.Mod = fi.LastWriteTime;
            var v = FileVersionInfo.GetVersionInfo(src);
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(v.CompanyName)) parts.Add(v.CompanyName.Trim());
            if (!string.IsNullOrEmpty(v.FileVersion)) parts.Add("v" + v.FileVersion.Trim());
            a.Sub = string.Join("  •  ", parts.ToArray());
        }
        catch { }
    }

    void RankAll()
    {
        int old = shown != null ? shown.Rank : 0;
        var l = new List<App>(apps);
        l.Sort(delegate(App x, App y)
        {
            int c = y.Launches.CompareTo(x.Launches);
            if (c == 0) c = y.PlaySec.CompareTo(x.PlaySec);
            if (c == 0) c = y.LastRun.CompareTo(x.LastRun);
            if (c == 0) c = x.Added.CompareTo(y.Added);
            return c;
        });
        for (int i = 0; i < l.Count; i++) l[i].Rank = i + 1;
        if (shown != null && shown.Rank != old && info) { numT = 0f; Kick(); }
    }

    void ApplyTheme()
    {
        if (dark)
        {
            cBack = Color.FromArgb(16, 16, 16); cBar = Color.FromArgb(24, 24, 24);
            cBub = Color.FromArgb(30, 30, 30); cTile = Color.FromArgb(46, 46, 46);
            cText = Color.FromArgb(242, 242, 242); cSub = Color.FromArgb(150, 150, 150);
            cBorder = Color.FromArgb(48, 48, 48); cField = Color.FromArgb(52, 52, 52);
            tint = Color.White; shA = 0;
        }
        else
        {
            cBack = Color.FromArgb(250, 250, 250); cBar = Color.FromArgb(255, 255, 255);
            cBub = Color.FromArgb(238, 238, 238); cTile = Color.FromArgb(222, 222, 222);
            cText = Color.FromArgb(20, 20, 20); cSub = Color.FromArgb(110, 110, 110);
            cBorder = Color.FromArgb(224, 224, 224); cField = Color.FromArgb(236, 236, 236);
            tint = Color.Black; shA = 6;
        }
        if (editBox != null) { editBox.BackColor = cBar; editBox.ForeColor = cText; }
        if (linkBox != null) { linkBox.BackColor = cTile; linkBox.ForeColor = cText; }
        if (srchBox != null) { srchBox.BackColor = cField; srchBox.ForeColor = cText; }
        Invalidate();
    }

    // ================= layout (responsive) =================
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    Rectangle Scr(Rectangle r) { return new Rectangle(r.X, r.Y - sy, r.Width, r.Height); }
    void Inv(App a) { Invalidate(Rectangle.Inflate(Scr(a.Rect), 14, 14)); }

    void EnsureVisible(App a)
    {
        if (!scroll) return;
        if (a.Rect.Y - sy < rView.Y) sy = a.Rect.Y - rView.Y;
        else if (a.Rect.Bottom - sy > rView.Bottom) sy = a.Rect.Bottom - rView.Bottom;
        sy = Math.Max(0, Math.Min(maxSy, sy));
        Invalidate();
    }

    // ================= animation (one shared timer, only runs while something moves) =================
    void Kick() { if (timer != null && !timer.Enabled) timer.Start(); }
    void Go(App a, float t) { a.Target = t; a.Anim = true; Kick(); }

    void Tick(object s, EventArgs e)
    {
        bool any = false;
        foreach (var a in apps) if (StepApp(a)) any = true;
        if (StepSw()) any = true;
        if (StepUi()) any = true;
        if (StepNum()) any = true;
        if (StepRoulette()) any = true;
        if (StepFx()) any = true;
        if (StepPress()) any = true;
        if (StepTrash()) any = true;
        if (StepParts()) any = true;
        if (!any) timer.Stop();
    }

    bool StepApp(App a)
    {
        if (!a.Anim) return false;
        a.Scale += (a.Target - a.Scale) * 0.28f;
        if (a.Shake > 0.02f)
        {
            a.Phase += 0.9f;
            a.Shake *= 0.93f;
            a.Angle = (float)Math.Sin(a.Phase) * a.Shake * 8f;
        }
        else { a.Shake = 0; a.Angle *= 0.6f; }
        if (Math.Abs(a.Target - a.Scale) < 0.002f && a.Shake == 0 && Math.Abs(a.Angle) < 0.1f)
        {
            a.Scale = a.Target; a.Angle = 0; a.Anim = false;
        }
        Inv(a);
        return a.Anim;
    }

    // ---- animations d'interface : glissement des panneaux/onglets, roue des paramètres (durée liée au curseur « Durée des animations ») ----
    float uiSet, uiSlide = 1f; int uiSlideDir = 1, uiLast;
    int UiMs() { return (lite || animLv <= 0) ? 0 : 110 + animLv * 80; }
    static float UiEase(float t) { t = Math.Max(0f, Math.Min(1f, t)); float u = 1f - t; return 1f - u * u * u; }
    void UiSlideStart(int dir)
    {
        if (UiMs() == 0) { uiSlide = 1f; return; }
        uiSlide = 0f; uiSlideDir = dir; uiLast = Environment.TickCount; Kick();
    }
    bool StepUi()
    {
        int ms = UiMs(); int now = Environment.TickCount;
        float dt = now - uiLast; uiLast = now;
        if (dt < 0f || dt > 100f) dt = 16f;
        bool m = false;
        float tgt = setOpen ? 1f : 0f;
        if (ms == 0) { if (uiSet != tgt) { uiSet = tgt; m = true; } if (uiSlide < 1f) { uiSlide = 1f; m = true; } }
        else
        {
            float st = dt / ms;
            if (uiSet < tgt) { uiSet = Math.Min(tgt, uiSet + st); m = true; }
            else if (uiSet > tgt) { uiSet = Math.Max(tgt, uiSet - st); m = true; }
            if (uiSlide < 1f) { uiSlide = Math.Min(1f, uiSlide + dt / (ms * 1.1f)); m = true; }
        }
        if (m) Invalidate();
        return m;
    }

    bool StepSw()
    {
        bool m = false;
        float td = dark ? 1f : 0f, ti = info ? 1f : 0f;
        if (Math.Abs(td - swDark) > 0.01f) { swDark += (td - swDark) * 0.3f; m = true; } else swDark = td;
        if (Math.Abs(ti - swInfo) > 0.01f) { swInfo += (ti - swInfo) * 0.3f; m = true; } else swInfo = ti;
        float tl = del ? 1f : 0f;
        if (Math.Abs(tl - swDel) > 0.01f) { swDel += (tl - swDel) * 0.3f; m = true; } else swDel = tl;
        if (m) Invalidate();
        return m;
    }

    bool StepNum()
    {
        if (numT >= 1f) return false;
        numT = Math.Min(1f, numT + 0.03f);
        Invalidate(Rectangle.Inflate(rPanel, 20, 20));
        return numT < 1f;
    }

    bool StepRoulette()
    {
        bool act = false;
        int now = Environment.TickCount;
        if (spinSpd > 0.4f)
        {
            spinAng += spinSpd;
            if (!spinning) spinSpd *= 0.9f;
            Invalidate(Rectangle.Inflate(rRoul, 8, 8));
            act = true;
        }
        else spinSpd = 0;

        if (spinning && now - nextTick >= 0)
        {
            if (prevGlow != null) { prevGlow.Glow = 0; Inv(prevGlow); }
            step++;
            var a = seq[step];
            a.Glow = 0.7f; prevGlow = a; Inv(a);
            if (step >= seq.Count - 1)
            {
                spinning = false; winner = a; chosen = a; lastPick = a; prevGlow = null;
                pulseStart = now;
                EnsureVisible(a);
                SetShown(a);
                SetSel(a);
            }
            else nextTick = now + 40 + step * step + step * 8;
        }
        if (spinning) act = true;

        if (winner != null)
        {
            int dt = now - pulseStart;
            if (dt < animLv * 1000) { winner.Glow = 0.65f + 0.35f * (float)Math.Sin(dt / 120.0); act = true; }
            else { winner.Glow = 0.85f; winner = null; }
            if (winner != null) Inv(winner); else if (chosen != null) Inv(chosen);
        }
        return act;
    }

    bool StepPress()
    {
        bool act = false;
        if (pressApp != null)
        {
            if (tab == 1 && Environment.TickCount - pressStart >= HoldMs) BeginDrag();
            else { Inv(pressApp); act = true; }
        }
        if (pressGrp != null)
        {
            if (Environment.TickCount - pressGrpStart >= HoldMs) BeginGroupDrag();
            else { Invalidate(Rectangle.Inflate(Scr(pressGrp.Bounds), 24, 24)); act = true; }
        }
        return act;
    }

    bool StepFx()
    {
        if (fxLevel == 0) return false;
        float t = (Environment.TickCount - fxStart) / 1000f;
        if (t >= fxDur)
        {
            foreach (var a in apps) { a.FxS = 0; a.FxA = 0; a.FxGlow = 0; a.FxNew = false; }
            fxLevel = 0;
            Invalidate();
            return false;
        }
        float k = t / fxDur;
        float fade = k > 0.8f ? (1f - k) / 0.2f : 1f;
        for (int i = 0; i < apps.Count; i++)
        {
            var a = apps[i];
            if (fxLevel == 2)
            {
                a.FxS = 0.07f * Math.Max(0f, (float)Math.Sin(t * 7 - i * 0.6)) * fade;
                if (a.FxNew)
                {
                    a.FxCol = Color.FromArgb(255, 205, 70);
                    a.FxGlow = (0.55f + 0.45f * (float)Math.Sin(t * 9)) * fade;
                }
            }
            else
            {
                a.FxS = 0.14f * Math.Abs((float)Math.Sin(t * 10 - i * 0.7)) * fade;
                a.FxA = 9f * (float)Math.Sin(t * 14 + i) * fade;
                a.FxCol = Hsv(t * 420 + i * 35);
                a.FxGlow = 0.9f * fade;
            }
        }
        if (fxLevel == 3 && !fxBurst2 && t > 1.2f)
        {
            fxBurst2 = true;
            Burst(new Point(VW / 2, VH / 3), 70, true);
        }
        Invalidate();
        return true;
    }

    void Burst(Point pt, int count, bool rainbow)
    {
        for (int i = 0; i < count; i++)
        {
            var p = new Prt();
            double ang = rnd.NextDouble() * Math.PI * 2;
            float sp = 3f + (float)rnd.NextDouble() * (rainbow ? 12f : 7f);
            p.X = pt.X; p.Y = pt.Y;
            p.VX = (float)Math.Cos(ang) * sp;
            p.VY = (float)Math.Sin(ang) * sp - 4f;
            p.R = rnd.Next(360);
            p.VR = (float)(rnd.NextDouble() - 0.5) * 20f;
            p.S = 3 + rnd.Next(5);
            p.Life = 220;
            p.C = rainbow ? Hsv(rnd.Next(360)) : Color.FromArgb(255, 200 + rnd.Next(55), 60 + rnd.Next(60));
            parts.Add(p);
        }
    }

    // 1 new app: the others shake / 2: wave + golden glow / 3+: rainbow, big bounce and confetti for 3 s
    void TriggerFx(List<App> added, Point pt)
    {
        if (animLv == 0) return;
        foreach (var a in apps) a.FxNew = added.Contains(a);
        foreach (var x in added) { x.Scale = 0.3f; Go(x, 1f); }
        int n = added.Count;
        if (n == 1)
        {
            foreach (var a in apps)
                if (!a.FxNew) { a.Shake = 1f; a.Phase = 0; Go(a, a == hov ? Hov : 1f); }
            return;
        }
        fxLevel = n == 2 ? 2 : 3;
        fxDur = n == 2 ? animLv * 0.6f : (float)animLv;
        fxStart = Environment.TickCount;
        fxBurst2 = false;
        parts.Clear();
        Burst(pt, n == 2 ? 28 : 110, n > 2);
        Kick();
    }

    bool StepParts()
    {
        if (parts.Count == 0) return false;
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            var p = parts[i];
            p.VY += 0.4f; p.VX *= 0.99f;
            p.X += p.VX; p.Y += p.VY; p.R += p.VR; p.Life--;
            if (p.Y > VH + 30 || p.Life <= 0) parts.RemoveAt(i);
        }
        Invalidate();
        return parts.Count > 0;
    }

    bool StepTrash()
    {
        int now = Environment.TickCount;
        int sel = SelCount();
        bool warn = del && sel > 0 && animLv > 0 && now - warnStart < animLv * 1000;
        bool active = trashN > 0 || flies.Count > 0 || binHot || trashLid > 0.02f || trashWob > 0.02f || trashOver > 0.02f || warn;
        if (!active) return false;
        float lidT = (flies.Count > 0 || binHot) ? 1f : (del && sel > 0 ? 0.3f : 0f);
        trashLid += (lidT - trashLid) * 0.25f;
        if (trashN > 0 && now - trashStart > trashDur) trashN = 0;
        trashWob *= 0.94f;
        trashOver += ((trashN > 0 ? trashPeak : 0f) - trashOver) * 0.12f;
        for (int i = flies.Count - 1; i >= 0; i--)
        {
            var f = flies[i];
            if ((now - f.Start - f.Delay) / 520f >= 1f)
            {
                flies.RemoveAt(i);
                trashWob = Math.Min(2f, trashWob + 0.4f + 0.45f * trashPeak);
                if (trashPeak > 0.2f) BinBurst(trashPeak);
            }
        }
        if (trashLid < 0.02f && lidT == 0f) trashLid = 0;
        if (trashWob < 0.02f) trashWob = 0;
        if (flies.Count > 0) Invalidate(); else Invalidate(Rectangle.Inflate(rBin, 30, 30));
        return trashN > 0 || flies.Count > 0 || binHot || trashLid > 0.02f || trashWob > 0.02f || trashOver > 0.02f || warn;
    }

    // paper bits and sparks flying out of an overloaded bin
    void BinBurst(float over)
    {
        int n = 6 + (int)(18 * over);
        float cx = rBin.X + rBin.Width / 2f, cy = rBin.Y + rBin.Height / 2f;
        for (int i = 0; i < n; i++)
        {
            var p = new Prt();
            p.X = cx + rnd.Next(-14, 15); p.Y = cy;
            p.VX = (float)(rnd.NextDouble() - 0.5) * 9f * (0.6f + over);
            p.VY = -(4f + (float)rnd.NextDouble() * 9f * (0.5f + over));
            p.R = rnd.Next(360);
            p.VR = (float)(rnd.NextDouble() - 0.5) * 24f;
            p.S = 3 + rnd.Next(4);
            p.Life = 90;
            int k = rnd.Next(4);
            p.C = k == 0 ? Color.FromArgb(255, 255, 255) : k == 1 ? Color.FromArgb(200, 205, 215) :
                  k == 2 ? Color.FromArgb(255, 150, 50) : Color.FromArgb(255, 80, 60);
            parts.Add(p);
        }
    }

    // ================= painting =================
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(cBack);
        g.ScaleTransform(ds, ds);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        var clip = new Rectangle((int)(e.ClipRectangle.X / ds) - 3, (int)(e.ClipRectangle.Y / ds) - 3,
                                 (int)(e.ClipRectangle.Width / ds) + 8, (int)(e.ClipRectangle.Height / ds) + 8);
        DrawBg(g, clip);
        DrawApps(g, clip);
        DrawPadRing(g);
        DrawFilter(g);
        DrawTagFilter(g);
        DrawBgBtn(g);
        if (uiSlide < 1f && UiMs() > 0)
        {
            var sc2 = g.Save();
            g.SetClip(new Rectangle(0, navH, VW, Math.Max(0, VH - navH)), CombineMode.Intersect);
            g.TranslateTransform(uiSlideDir * (1f - UiEase(uiSlide)) * 56f, 0);
            if (tab == 2) DrawChatTab(g); else if (tab == 3) DrawInputTab(g); else DrawSide(g);
            g.Restore(sc2);
        }
        else if (tab == 2) DrawChatTab(g); else if (tab == 3) DrawInputTab(g); else DrawSide(g);
        DrawUpdBanner(g);
        DrawMenu(g);
        DrawBinPop(g);
        DrawSettings(g);
        DrawPhone(g);
        DrawLinkPop(g);
        DrawProf(g);
        DrawHub(g);
        DrawPerf(g);
        DrawFlies(g);
        if (dragApp != null)
        {
            if (dragList.Count > 1)
                for (int k = 2; k >= 1; k--)
                    DrawGhost(g, dragApp.Img, dragApp.Custom, cTile, mouse.X + k * 9, mouse.Y + k * 7, 1.05f - k * 0.05f, k * 5);
            DrawTile(g, dragApp, new Point(mouse.X - CW / 2, mouse.Y - 42));
            if (dragList.Count > 1)
            {
                using (var b = new SolidBrush(Color.FromArgb(240, 190, 60))) g.FillEllipse(b, mouse.X + 24, mouse.Y - 52, 22, 22);
                Txt(g, dragList.Count.ToString(), fB, Color.FromArgb(40, 30, 0), new RectangleF(mouse.X + 24, mouse.Y - 52, 22, 22), sfCM);
            }
            if (!binHot && dragGrp == null && dropApp == null && IsOutside(mouse)) DrawHint(g, "+ Nouvelle bulle", mouse.X, mouse.Y + 62);
        }
        DrawBinGhost(g);
        DrawPal(g);
        DrawScan(g);
        DrawParts(g);
        DrawPerfPick(g);
        DrawToast(g);
        DrawDraftBar(g);
        DrawSimBadge(g);
    }

    void Sh(Graphics g, GraphicsPath p)
    {
        if (shA <= 0) return;
        using (var b = new SolidBrush(Color.FromArgb(shA / 2, 0, 0, 0)))
        using (var p1 = new Pen(Color.FromArgb(shA / 4, 0, 0, 0), 12f))
        using (var p2 = new Pen(Color.FromArgb(shA / 3, 0, 0, 0), 6f))
        {
            p1.LineJoin = LineJoin.Round; p2.LineJoin = LineJoin.Round;
            var st = g.Save();
            g.TranslateTransform(0, 4);
            g.DrawPath(p1, p); g.DrawPath(p2, p); g.FillPath(b, p);
            g.Restore(st);
        }
    }

    void DrawGear(Graphics g, float cx, float cy, Color c)
    {
        float ang = lite ? 0f : UiEase(uiSet) * 180f;
        if (!lite && uiSet != (setOpen ? 1f : 0f)) Kick();
        if (ang <= 0.01f) { DrawGearRaw(g, cx, cy, c); return; }
        var sg = g.Save();
        g.TranslateTransform(cx, cy); g.RotateTransform(ang); g.TranslateTransform(-cx, -cy);
        DrawGearRaw(g, cx, cy, c);
        g.Restore(sg);
    }

    void DrawGearRaw(Graphics g, float cx, float cy, Color c)
    {
        using (var pen = new Pen(c, 3f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                g.DrawLine(pen, cx + ca * 7.5f, cy + sa * 7.5f, cx + ca * 10.5f, cy + sa * 10.5f);
            }
        }
        using (var pen = new Pen(c, 3f)) g.DrawEllipse(pen, cx - 6f, cy - 6f, 12f, 12f);
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - 2f, cy - 2f, 4f, 4f);
    }

    void DrawSw(Graphics g, Rectangle r, int id)
    {
        float t = id == 1 ? swDark : (id == 2 ? swInfo : swDel);
        Color bg = cBar;
        if (btnHover == id)
        {
            using (var p = RA(r, 17))
            using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
            bg = Mix(cBar, tint, 0.11f);
        }
        int cy = r.Y + r.Height / 2;
        int x = r.X + swPad;
        Color accent = id == 3 ? Color.FromArgb(226, 74, 74) : Color.FromArgb(56, 170, 108);
        if (id == 1)
        {
            if (t < 0.5f) DrawSun(g, x + 9, cy, Color.FromArgb(240, 170, 20));
            else DrawMoon(g, x + 9, cy, Color.FromArgb(190, 200, 255), bg);
        }
        else if (id == 2)
        {
            using (var pen = new Pen(Mix(cSub, accent, t), 1.6f))
                g.DrawEllipse(pen, x + 1f, cy - 8f, 16f, 16f);
            Txt(g, "i", fB, Mix(cSub, accent, t), new RectangleF(x + 1, cy - 9, 16, 18), sfCM);
        }
        else DrawMiniBin(g, x + 9, cy, Mix(cSub, accent, t));
        x += 24;
        if (showLabels)
        {
            string s = id == 1 ? (dark ? "Sombre" : "Clair") : (id == 2 ? "Infos" : "Supprimer");
            Txt(g, s, fN, cText, new RectangleF(x, r.Y, LW, r.Height), sfLM);
            x += LW + 4;
        }
        var tr = new Rectangle(x, cy - 11, trackW, 22);
        Color off = id == 1 ? Color.FromArgb(246, 190, 60) : Color.FromArgb(128, 132, 148);
        Color on = id == 1 ? Color.FromArgb(44, 64, 160) : accent;
        using (var p = RA(tr, 11))
        using (var b = new SolidBrush(Mix(off, on, t))) g.FillPath(b, p);
        float kx = tr.X + 3 + (trackW - 22) * t;
        g.FillEllipse(Brushes.White, kx, tr.Y + 3f, 16f, 16f);
    }

    void DrawMiniBin(Graphics g, float cx, float cy, Color c)
    {
        using (var pen = new Pen(c, 1.7f))
        {
            pen.LineJoin = LineJoin.Round; pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawLine(pen, cx - 8, cy - 5, cx + 8, cy - 5);
            g.DrawLine(pen, cx - 2.5f, cy - 8, cx + 2.5f, cy - 8);
            g.DrawLines(pen, new PointF[] { new PointF(cx - 6, cy - 5), new PointF(cx - 5, cy + 8),
                                            new PointF(cx + 5, cy + 8), new PointF(cx + 6, cy - 5) });
        }
    }

    void DrawSun(Graphics g, float cx, float cy, Color c)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - 4.5f, cy - 4.5f, 9f, 9f);
        using (var pen = new Pen(c, 1.6f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
                g.DrawLine(pen, cx + ca * 7f, cy + sa * 7f, cx + ca * 9.5f, cy + sa * 9.5f);
            }
        }
    }

    void DrawMoon(Graphics g, float cx, float cy, Color c, Color cut)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - 7.5f, cy - 7.5f, 15f, 15f);
        using (var b = new SolidBrush(cut)) g.FillEllipse(b, cx - 2f, cy - 9f, 13f, 13f);
    }

    void DrawCyl(Graphics g, float cx, float cy, float r, float ang, Color c, Color hole)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
        using (var b = new SolidBrush(hole))
        {
            for (int i = 0; i < 6; i++)
            {
                double a = (ang + i * 60) * Math.PI / 180.0;
                float hx = cx + (float)Math.Cos(a) * r * 0.58f, hy = cy + (float)Math.Sin(a) * r * 0.58f;
                g.FillEllipse(b, hx - r * 0.2f, hy - r * 0.2f, r * 0.4f, r * 0.4f);
            }
            g.FillEllipse(b, cx - r * 0.18f, cy - r * 0.18f, r * 0.36f, r * 0.36f);
        }
    }

    void DrawRoul(Graphics g)
    {
        Color bg = cBar;
        if (btnHover == 4)
        {
            using (var p = RA(rRoul, 17))
            using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
            bg = Mix(cBar, tint, 0.11f);
        }
        DrawCyl(g, rRoul.X + rRoul.Width / 2f, rRoul.Y + rRoul.Height / 2f, 12f, spinAng, Color.FromArgb(240, 190, 60), bg);
    }

    void GlowRing(Graphics g, GraphicsPath p, Color c, float k)
    {
        for (int i = 3; i >= 1; i--)
            using (var pen = new Pen(Color.FromArgb(Al(k * (60 - i * 14)), c), 2 + i * 2f))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, p);
            }
        using (var pen = new Pen(Color.FromArgb(Al(k * 255), c), 2.5f)) g.DrawPath(pen, p);
    }

    // gold ring whose centre shows the current bubble colour
    void DrawWheel(Graphics g, Rectangle r, Color center, float alpha)
    {
        using (var b = new SolidBrush(Color.FromArgb(Al(alpha * 255), Gold)))
            g.FillEllipse(b, r.X + 3, r.Y + 3, r.Width - 6, r.Height - 6);
        using (var b = new SolidBrush(center)) g.FillEllipse(b, r.X + 7, r.Y + 7, r.Width - 14, r.Height - 14);
    }

    float WheelAlpha(Grp gp)
    {
        if (!wheelTrans) return 1f;
        return (hovWheel == gp || palGrp == gp) ? 1f : 0.28f;
    }

    void DrawGroup(Graphics g, Grp gp, Rectangle clip, bool lifted)
    {
        foreach (var p in gp.Paths) { Sh(g, p); if (lifted) Sh(g, p); }
        using (var b = new SolidBrush(BubCol(gp)))
            foreach (var p in gp.Paths) g.FillPath(b, p);
        if (dragGrp == gp && dropApp == null && !lifted)
            using (var b = new SolidBrush(Color.FromArgb(46, 255, 205, 70)))
                foreach (var p in gp.Paths) g.FillPath(b, p);
        if (pressGrp == gp)
            using (var b = new SolidBrush(Color.FromArgb(Al((Environment.TickCount - pressGrpStart) / (float)HoldMs * 70f), 255, 205, 70)))
                foreach (var p in gp.Paths) g.FillPath(b, p);
        if (gp.Count == 0)
            Txt(g, Filtering() ? "Aucun résultat" : "Glisse des fichiers ici (exe, raccourcis…)", fN, TextCol(gp),
                new RectangleF(gp.Bounds.X, gp.Bounds.Y, gp.Bounds.Width, gp.Bounds.Height), sfCM);
        foreach (var a in apps)
        {
            if (a.Group != gp.Id || a.Lift || a.Rect.IsEmpty) continue;
            if (lifted || Rectangle.Inflate(Scr(a.Rect), 14, 14).IntersectsWith(clip)) DrawTile(g, a, a.Rect.Location);
        }
        DrawWheel(g, gp.Brush, BubCol(gp), WheelAlpha(gp));
    }

    void DrawApps(Graphics g, Rectangle clip)
    {
        if (tab >= 2) return;
        if (tab == 0) { DrawHome(g, clip); return; }
        var st = g.Save();
        if (scroll) g.SetClip(rView, CombineMode.Intersect);
        g.TranslateTransform(0, -sy);
        foreach (var gp in groups)
            if (gp != dragBub && gp.Paths.Count > 0) DrawGroup(g, gp, clip, false);
        if (dragBub != null)
        {
            var st3 = g.Save();
            g.TranslateTransform(mouse.X - grabOff.X - dragBub.Bounds.X, mouse.Y + sy - grabOff.Y - dragBub.Bounds.Y);
            DrawGroup(g, dragBub, clip, true);
            g.Restore(st3);
        }
        g.Restore(st);
    }

    void DrawPal(Graphics g)
    {
        if (palGrp == null) return;
        using (var p = RA(rPal, 16))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
        }
        for (int i = 0; i < 12; i++)
        {
            var r = swatch[i];
            Color c = PalC[i] == 0 ? cBub : Color.FromArgb(PalC[i]);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, r);
            using (var pen = new Pen(Color.FromArgb(90, tint), 1f)) g.DrawEllipse(pen, r);
            if (PalC[i] == 0)
                using (var pen = new Pen(cSub, 1.6f)) g.DrawLine(pen, r.X + 6, r.Bottom - 6, r.Right - 6, r.Y + 6);
            if (PalC[i] == palGrp.Col)
                using (var pen = new Pen(Color.FromArgb(240, 190, 60), 2.5f)) g.DrawEllipse(pen, Rectangle.Inflate(r, 3, 3));
        }
    }

    void DrawParts(Graphics g)
    {
        if (parts.Count == 0) return;
        using (var b = new SolidBrush(Color.White))
            foreach (var p in parts)
            {
                b.Color = p.C;
                var st = g.Save();
                g.TranslateTransform(p.X, p.Y);
                g.RotateTransform(p.R);
                g.FillRectangle(b, -p.S, -p.S / 2f, p.S * 2f, (float)p.S);
                g.Restore(st);
            }
    }

    void DrawTile(Graphics g, App a, Point org)
    {
        var gp = G(a.Group) ?? Main;
        Color bubC = BubCol(gp), tileC = TileCol(gp), textC = TextCol(gp);
        Color ht = Lum(bubC) > 150 ? Color.Black : Color.White;
        var st = g.Save();
        g.TranslateTransform(org.X, org.Y);
        float h = Math.Max(0f, Math.Min(1f, (a.Scale - 1f) / (Hov - 1f)));
        if (h > 0.01f || a.Sel)
            using (var p = RA(new Rectangle(0, 0, CW - 1, CH - 1), 12))
            using (var b = new SolidBrush(a.Sel ? Color.FromArgb(30, Gold) : Color.FromArgb(Al(h * 22), ht)))
                g.FillPath(b, p);

        var r = new Rectangle(16, 10, 64, 64);
        var st2 = g.Save();
        g.TranslateTransform(48, 42);
        g.RotateTransform(a.Angle + a.FxA);
        float sc = a.Scale + a.FxS;
        g.ScaleTransform(sc, sc);
        g.TranslateTransform(-48, -42);

        using (var p = RA(r, 10))
        {
            using (var b = new SolidBrush(tileC)) g.FillPath(b, p);
            DrawImgTile(g, ImgOf(a), r, p);
            if (a.Glow > 0.01f) GlowRing(g, p, Gold, a.Glow);
            if (a.FxGlow > 0.01f) GlowRing(g, p, a.FxCol, a.FxGlow);
            if (a == pressApp && dragApp == null)
                GlowRing(g, p, Gold, Math.Min(1f, (Environment.TickCount - pressStart) / (float)HoldMs) * 0.9f);
            if (a.Sel)
                using (var pen = new Pen(Gold, 2.5f)) g.DrawPath(pen, p);
            else if (h > 0.01f)
                using (var pen = new Pen(Color.FromArgb(Al(h * 255), Gold), 1.5f)) g.DrawPath(pen, p);
            else
                using (var pen = new Pen(Color.FromArgb(38, ht), 1f)) g.DrawPath(pen, p);
            if (a.Drop)
                using (var pen = new Pen(Color.FromArgb(230, 212, 175, 55), 2.5f)) g.DrawPath(pen, p);
        }
        { int ift = OwnIconf; if (ift >= 0) { cosmLite = true; CosmFrame(g, r, 10, ift, 2.6f); cosmLite = false; } }
        if (a.Sel)
        {
            float bx = r.X - 5, by = r.Y - 5;
            using (var b = new SolidBrush(Gold)) g.FillEllipse(b, bx, by, 20, 20);
            using (var pen = new Pen(Color.FromArgb(14, 20, 40), 2.2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(bx + 5, by + 10.5f), new PointF(bx + 8.5f, by + 14), new PointF(bx + 15, by + 6.5f) });
            }
        }
        if (!a.Sel && h > 0.2f && dragApp == null)
            using (var pen = new Pen(Color.FromArgb(200, Gold), 1.6f)) g.DrawEllipse(pen, r.X - 5, r.Y - 5, 19, 19);
        if (a.Runs > 0)
        {
            using (var b = new SolidBrush(Color.FromArgb(60, 200, 110))) g.FillEllipse(b, r.Right - 7, r.Y - 3, 12, 12);
            using (var pen = new Pen(bubC, 2f)) g.DrawEllipse(pen, r.Right - 7, r.Y - 3, 12, 12);
        }
        if (a.Fav) DrawStar(g, r.Right - 9, r.Bottom - 9, 8f, Gold, true);
        g.Restore(st2);

        if (a == hov && dragApp == null && !a.Lift)
        {
            var pr = new Rectangle(16, 50, 64, 22);
            Color dk = Color.FromArgb(14, 20, 40);
            using (var p = RA(pr, 10))
            using (var b = new SolidBrush(playHot ? Color.FromArgb(246, 212, 110) : Gold)) g.FillPath(b, p);
            using (var b = new SolidBrush(dk))
                g.FillPolygon(b, new PointF[] { new PointF(pr.X + 11, pr.Y + 6), new PointF(pr.X + 11, pr.Y + 16), new PointF(pr.X + 18, pr.Y + 11) });
            Txt(g, "JOUER", fB, dk, new RectangleF(pr.X + 16, pr.Y, pr.Width - 16, pr.Height), sfCM);
        }

        Txt(g, a.Label, fN, textC, new RectangleF(2, 88, CW - 4, 32), sfCW);
        g.Restore(st);
    }

    int SelCount()
    {
        int c = 0;
        foreach (var a in apps) if (a.Sel) c++;
        return c;
    }

    string Rest(App a)
    {
        long ms = (a.BinAt + BinMs * TimeSpan.TicksPerMillisecond - DateTime.UtcNow.Ticks) / TimeSpan.TicksPerMillisecond;
        int m = (int)Math.Ceiling(ms / 60000.0);
        return m <= 1 ? "< 1 min" : m + " min";
    }

    void DrawHint(Graphics g, string text, int cx, int cy)
    {
        var sz = Lang.MS(g, text, fB);
        var r = new Rectangle((int)(cx - sz.Width / 2 - 10), cy - 11, (int)sz.Width + 20, 22);
        using (var p = RA(r, 11))
        {
            using (var b = new SolidBrush(Color.FromArgb(235, 240, 190, 60))) g.FillPath(b, p);
        }
        Txt(g, text, fB, Color.FromArgb(40, 30, 0), r, sfCM);
    }

    // full tile (default) or shrunk image
    void DrawImgTile(Graphics g, Image img, Rectangle r, GraphicsPath p)
    {
        if (img == null) return;
        if (shrink) g.DrawImage(img, Rectangle.Inflate(r, -r.Width / 5, -r.Height / 5));
        else
        {
            var s2 = g.Save();
            g.SetClip(p, CombineMode.Intersect);
            g.DrawImage(img, r);
            g.Restore(s2);
        }
    }

    void DrawGhost(Graphics g, Image img, bool custom, Color tile, float cx, float cy, float sc, float ang)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(ang);
        g.ScaleTransform(sc, sc);
        var r = new Rectangle(-32, -32, 64, 64);
        using (var p = RA(r, 12))
        {
            using (var b = new SolidBrush(tile)) g.FillPath(b, p);
            DrawImgTile(g, img, r, p);
        }
        g.Restore(st);
    }

    void DrawFlies(Graphics g)
    {
        if (flies.Count == 0) return;
        int now = Environment.TickCount;
        var tg = new PointF(rBin.X + rBin.Width / 2f, rBin.Y + rBin.Height / 2f);
        foreach (var f in flies)
        {
            float p = Math.Max(0f, Math.Min(1f, (now - f.Start - f.Delay) / 520f));
            float e = p * p, u = 1f - e;
            var c = new PointF((f.From.X + tg.X) / 2f, Math.Min(f.From.Y, tg.Y) - 90f);
            float x = u * u * f.From.X + 2 * u * e * c.X + e * e * tg.X;
            float y = u * u * f.From.Y + 2 * u * e * c.Y + e * e * tg.Y;
            DrawGhost(g, f.Img, f.Custom, f.Tile, x, y, 1f - 0.8f * e, 540f * e);
        }
    }

    void DrawBinGhost(Graphics g)
    {
        if (!binDrag) return;
        int c = 0, k = 0;
        foreach (var a in bin) if (a.Sel) c++;
        foreach (var a in bin)
        {
            if (!a.Sel) continue;
            if (k >= 3) break;
            DrawGhost(g, a.Img, a.Custom, cTile, mouse.X + k * 8, mouse.Y + k * 6, 1.1f - k * 0.06f, k * 4 - 4);
            k++;
        }
        if (c > 1)
        {
            using (var b = new SolidBrush(Color.FromArgb(240, 190, 60))) g.FillEllipse(b, mouse.X + 24, mouse.Y - 44, 22, 22);
            Txt(g, c.ToString(), fB, Color.FromArgb(40, 30, 0), new RectangleF(mouse.X + 24, mouse.Y - 44, 22, 22), sfCM);
        }
    }

    void DrawBin(Graphics g, float cx, float cy, float sc, float lid, float wob, float over)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(sc, sc);
        g.TranslateTransform(-cx, -cy);
        g.TranslateTransform(cx, cy + 36);
        g.RotateTransform(wob);
        g.TranslateTransform(-cx, -(cy + 36));
        Color body = Mix(dark ? Color.FromArgb(104, 112, 138) : Color.FromArgb(120, 128, 152), Color.FromArgb(235, 70, 60), over * 0.8f);
        if (over > 0.05f)
            for (int i = 3; i >= 1; i--)
                using (var b = new SolidBrush(Color.FromArgb(Al(over * 26), 255, 90, 70)))
                    g.FillEllipse(b, cx - 30 - i * 7, cy - 18 - i * 7, 60 + i * 14, 60 + i * 14);
        using (var path = new GraphicsPath())
        {
            path.AddPolygon(new PointF[] { new PointF(cx - 22, cy - 6), new PointF(cx + 22, cy - 6),
                                           new PointF(cx + 18, cy + 36), new PointF(cx - 18, cy + 36) });
            using (var b = new SolidBrush(body)) g.FillPath(b, path);
            using (var pen = new Pen(body, 4f)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
        }
        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 2f))
            for (int k = -1; k <= 1; k++) g.DrawLine(pen, cx + k * 9, cy + 2, cx + k * 8, cy + 30);
        var st2 = g.Save();
        g.TranslateTransform(cx - 26, cy - 10);
        g.RotateTransform(-lid * 58f);
        g.TranslateTransform(-(cx - 26), -(cy - 10));
        using (var b = new SolidBrush(Mix(body, Color.White, 0.18f)))
        {
            using (var p = RA(new Rectangle((int)cx - 26, (int)cy - 16, 52, 8), 4)) g.FillPath(b, p);
            using (var p = RA(new Rectangle((int)cx - 8, (int)cy - 22, 16, 7), 3)) g.FillPath(b, p);
        }
        g.Restore(st2);
        g.Restore(st);
    }

    void DrawBinItem(Graphics g, App a, Rectangle r)
    {
        var ic = new Rectangle(r.X + 18, r.Y + 4, 48, 48);
        if (a.Sel)
            using (var p = RA(Rectangle.Inflate(r, -2, -2), 14))
            using (var b = new SolidBrush(Color.FromArgb(34, 255, 205, 70))) g.FillPath(b, p);
        using (var p = RA(ic, 10))
        {
            using (var b = new SolidBrush(cTile)) g.FillPath(b, p);
            DrawImgTile(g, ImgOf(a), ic, p);
            if (a.Sel)
                using (var pen = new Pen(Color.FromArgb(240, 200, 70), 2.5f)) g.DrawPath(pen, p);
        }
        Txt(g, a.Label, fS, cText, new RectangleF(r.X, r.Y + 56, r.Width, 16), sfCM);
        Txt(g, Rest(a), fS, cSub, new RectangleF(r.X, r.Y + 72, r.Width, 14), sfCM);
    }

    bool TrashOn() { return true; }

    // average share of the one hour that is left before the bin items disappear
    float AvgFrac()
    {
        if (bin.Count == 0) return 0f;
        double sum = 0;
        long now = DateTime.UtcNow.Ticks, full = BinMs * TimeSpan.TicksPerMillisecond;
        foreach (var a in bin)
        {
            double rem = (a.BinAt + full - now) / (double)full;
            sum += Math.Max(0.0, Math.Min(1.0, rem));
        }
        return (float)(sum / bin.Count);
    }

    // bin icon in the top bar: warns (pulse) when apps are selected, shows the average countdown under it
    void DrawTrashBtn(Graphics g)
    {
        var r = rBin;
        if (r.IsEmpty || !TrashOn()) return;
        if (btnHover == 6 || binHot)
            using (var p = RA(r, 17))
            using (var b = new SolidBrush(Color.FromArgb(binHot ? 60 : 28, binHot ? Color.FromArgb(255, 90, 70) : tint)))
                g.FillPath(b, p);
        int now = Environment.TickCount;
        int sel = SelCount();
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f - 1;
        if (sel > 0)
        {
            bool pulsing = animLv > 0 && now - warnStart < animLv * 1000;
            float wp = pulsing ? 0.55f + 0.45f * (float)Math.Sin(now * 0.012) : 0.7f;
            for (int i = 3; i >= 1; i--)
                using (var pen = new Pen(Color.FromArgb(Al(wp * (80 - i * 18)), 255, 110, 60), 1.5f + i * 2f))
                    g.DrawEllipse(pen, cx - 17 - i, cy - 17 - i, 34 + 2 * i, 34 + 2 * i);
        }
        float lid = trashLid + trashOver * 0.25f * (flies.Count > 0 ? (float)Math.Abs(Math.Sin(now * 0.03)) : 0f);
        float wob = (float)Math.Sin(now * 0.06) * trashWob * (3f + 6f * trashOver);
        DrawBin(g, cx, cy, 0.46f, lid, wob, Math.Max(trashOver, binHot ? 0.35f : 0f));
        int cnt = sel > 0 ? sel : bin.Count;
        if (cnt > 0)
        {
            using (var b = new SolidBrush(sel > 0 ? Gold : Color.FromArgb(120, 134, 168)))
                g.FillEllipse(b, r.Right - 15, r.Y - 1, 15, 15);
            Txt(g, cnt.ToString(), fS, Color.FromArgb(14, 20, 40), new RectangleF(r.Right - 15, r.Y - 1, 15, 15), sfCM);
        }
        if (showBar && bin.Count > 0)
        {
            float fr = AvgFrac();
            var tr = new Rectangle(r.X + 6, rMenu.Y + 46, r.Width - 12, 3);
            using (var p = RA(tr, 1))
            using (var b = new SolidBrush(Color.FromArgb(70, tint))) g.FillPath(b, p);
            int fw = Math.Max(2, (int)(tr.Width * fr));
            using (var p = RA(new Rectangle(tr.X, tr.Y, fw, tr.Height), 1))
            using (var b = new SolidBrush(Mix(Color.FromArgb(235, 70, 60), Color.FromArgb(60, 200, 110), fr))) g.FillPath(b, p);
        }
    }

    // list of removed apps, opens under the bin icon
    void DrawBinPop(Graphics g)
    {
        if (!binOpen || binDrag || bin.Count == 0 || rBinPop.IsEmpty) return;
        var P = rBinPop;
        using (var p = RA(P, 20))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Corbeille", fB, cText, new RectangleF(P.X + 14, P.Y + 8, P.Width - 28, 18), sfLM);
        Txt(g, "Clique pour sélectionner, glisse sur le launcher pour restaurer. Suppression auto après 1 h.",
            fS, cSub, new RectangleF(P.X + 14, P.Y + 25, P.Width - 28, 14), sfLM);
        for (int i = 0; i < binVis.Count; i++) DrawBinItem(g, binVis[i], binRects[i]);
        if (bin.Count > binVis.Count)
            Txt(g, "+" + (bin.Count - binVis.Count) + " autres", fS, cSub, new RectangleF(P.X + 14, P.Bottom - 56, P.Width - 28, 14), sfLM);
        if (!rBinEmpty.IsEmpty)
        {
            using (var p = RA(rBinEmpty, 8)) using (var b = new SolidBrush(Color.FromArgb(226, 74, 74))) g.FillPath(b, p);
            Txt(g, "Vider la corbeille", fB, Color.White, rBinEmpty, sfCM);
        }
    }

    void DrawMiniSw(Graphics g, Rectangle r, bool on)
    {
        using (var p = RA(r, 13))
        using (var b = new SolidBrush(on ? Color.FromArgb(56, 170, 108) : Color.FromArgb(128, 132, 148))) g.FillPath(b, p);
        g.FillEllipse(Brushes.White, on ? r.Right - 23 : r.X + 3, r.Y + 3, 20, 20);
    }

    void DrawSettings(Graphics g)
    {
        if (!setOpen || rSet.IsEmpty) return;
        float e = UiEase(uiSet);
        if (lite || e >= 0.999f || UiMs() == 0) { DrawSettingsCore(g); return; }
        var ss = g.Save();
        g.TranslateTransform((1f - e) * 44f, 0);
        DrawSettingsCore(g);
        g.Restore(ss);
    }

    void DrawSettingsCore(Graphics g)
    {
        if (!setOpen || rSet.IsEmpty) return;
        if (lite) { DrawSetLite(g); return; }
        var P = rSet;
        Color gold = Color.FromArgb(240, 190, 60);
        using (var p = RA(P, 18))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        var stS = g.Save();
        g.SetClip(Rectangle.Inflate(P, -2, -2), CombineMode.Intersect);
        int ix = P.X + 16, iw = P.Width - 32, y0 = P.Y + 16 - setSy;
        Txt(g, "Taille des icônes", fB, cText, new RectangleF(ix, y0, iw, 20), sfLM);
        using (var p = RA(new Rectangle(ix, y0 + 22, iw, 30), 15))
        using (var b = new SolidBrush(Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
        using (var p = RA(Rectangle.Inflate(shrink ? rSegB : rSegA, -3, -3), 12))
        using (var b = new SolidBrush(gold)) g.FillPath(b, p);
        Color dk = Color.FromArgb(40, 30, 0);
        Txt(g, "Pleine (défaut)", fN, shrink ? cText : dk, rSegA, sfCM);
        Txt(g, "Rapetissée", fN, shrink ? dk : cText, rSegB, sfCM);

        Txt(g, "Barre de la corbeille", fN, cText, new RectangleF(ix, y0 + 358, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwBar, showBar);
        Txt(g, "Palette transparente", fN, cText, new RectangleF(ix, y0 + 396, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwWheel, wheelTrans);

        Txt(g, "Durée des animations", fB, cText, new RectangleF(ix, y0 + 66, iw - 50, 20), sfLM);
        Txt(g, animLv + " s", fB, gold, new RectangleF(P.Right - 16 - 50, y0 + 66, 50, 20), sfRM);
        int tx0 = rSlider.X, tx1 = rSlider.Right, ty = rSlider.Y + rSlider.Height / 2;
        int kx = tx0 + (tx1 - tx0) * animLv / 5;
        using (var pen = new Pen(Mix(cBar, tint, 0.18f), 4f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawLine(pen, tx0, ty, tx1, ty);
        }
        using (var pen = new Pen(gold, 4f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawLine(pen, tx0, ty, kx, ty);
        }
        for (int i = 0; i <= 5; i++)
        {
            int nx = tx0 + (tx1 - tx0) * i / 5;
            using (var b = new SolidBrush(i <= animLv ? gold : Mix(cBar, tint, 0.3f))) g.FillEllipse(b, nx - 4, ty - 4, 8, 8);
        }
        g.FillEllipse(Brushes.White, kx - 9, ty - 9, 18, 18);
        using (var pen = new Pen(gold, 2f)) g.DrawEllipse(pen, kx - 9, ty - 9, 18, 18);
        Txt(g, "0 s", fS, cSub, new RectangleF(tx0 - 8, ty + 12, 40, 16), sfLM);
        Txt(g, "5 s", fS, cSub, new RectangleF(tx1 - 32, ty + 12, 40, 16), sfRM);
        Txt(g, "Options", fB, cText, new RectangleF(ix, y0 + 142, iw, 20), sfLM);
        DrawLangSwitch(g);

        Txt(g, "Mise à jour", fB, cText, new RectangleF(ix, y0 + 930, iw - 140, 20), sfLM);
        using (var p = RA(rChkBtn, 8))
        {
            using (var b = new SolidBrush(Mix(cBar, tint, 0.08f))) g.FillPath(b, p);
            using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Vérifier maintenant", fS, cText, rChkBtn, sfCM);
        using (var p = RA(rUpd, 12))
        {
            using (var b = new SolidBrush(updHot ? Color.FromArgb(40, gold) : Mix(cBar, tint, 0.06f))) g.FillPath(b, p);
            using (var pen = new Pen(updHot ? gold : Mix(cBar, tint, 0.3f), 1.5f))
            {
                pen.DashStyle = DashStyle.Dash;
                g.DrawPath(pen, p);
            }
        }
        Txt(g, updBusy ? "Compilation en cours…" : "Glisse ici le nouveau PLauncher.cs", fN, cText,
            new RectangleF(rUpd.X, rUpd.Y + 9, rUpd.Width, 20), sfCM);
        if (!updBusy)
            Txt(g, "ou clique pour le choisir", fS, cSub, new RectangleF(rUpd.X, rUpd.Y + 30, rUpd.Width, 16), sfCM);
        if (updMsg != null)
            Txt(g, updMsg, fS, updErr ? Color.FromArgb(226, 100, 100) : cSub, new RectangleF(ix, y0 + 1016, iw, 16), sfLM);
        else if (remInfo != null)
            Txt(g, remInfo, fS, remInfo.StartsWith("Vérif") ? Color.FromArgb(226, 100, 100) : cSub, new RectangleF(ix, y0 + 1016, iw, 32), sfLW);
        DrawSettingsExtra(g, P, ix, iw, y0, gold, dk);
        g.Restore(stS);
    }

    Color RankColor(int rank, int n)
    {
        float t = n <= 1 ? 0f : (rank - 1f) / (n - 1f);          // 0 = gold (most launched) ... 1 = deep blue
        return Mix(Color.FromArgb(255, 196, 36), Color.FromArgb(30, 76, 210), t);
    }

    void DrawRank(Graphics g, App a, float cx, float cy)
    {
        string t = a.Rank.ToString();
        float em = t.Length <= 2 ? 36f : 26f;
        Color col = RankColor(a.Rank, apps.Count);
        float k = numT;
        float sc = 0.4f + 0.6f * EaseBack(k);
        float flare = k < 1f ? 1f - 0.45f * k : 0.55f;
        using (var path = new GraphicsPath())
        {
            path.AddString(t, fam, (int)FontStyle.Bold, em, new RectangleF(cx - 60, cy - 36, 120, 72), sfCM);
            var st = g.Save();
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(sc, sc);
            g.TranslateTransform(-cx, -cy);
            for (int i = 4; i >= 1; i--)
                using (var pen = new Pen(Color.FromArgb(Al(flare * (70 - i * 12)), col), i * 3.2f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
            RectangleF bb = path.GetBounds();
            if (bb.Width < 1f) bb.Width = 1f;
            if (bb.Height < 1f) bb.Height = 1f;
            using (var br = new LinearGradientBrush(bb, Mix(col, Color.White, 0.5f), col, 90f))
                g.FillPath(br, path);
            if (k < 1f)
            {
                g.SetClip(path, CombineMode.Intersect);
                float bx = bb.X - 16 + (bb.Width + 32) * k;
                using (var lb = new LinearGradientBrush(new RectangleF(bx - 14, bb.Y, 28, bb.Height), Color.White, Color.White, 0f))
                {
                    var cb = new ColorBlend(3);
                    cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(210, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                    cb.Positions = new float[] { 0f, 0.5f, 1f };
                    lb.InterpolationColors = cb;
                    g.FillRectangle(lb, bx - 14, bb.Y, 28f, bb.Height);
                }
            }
            g.Restore(st);
        }
    }

    // ================= mouse =================
    int HitBtn(Point p)
    {
        if (rTabHome.Contains(p)) return 11;
        if (rTabLib.Contains(p)) return 12;
        if (rTabMsg.Contains(p)) return 19;
        if (rTabInp.Contains(p)) return 20;
        if (tab != 2 && !rBotBar.IsEmpty && rBotBar.Contains(p)) return 21;
        if (rAvatar.Contains(p)) return 13;
        if (rBgBtn.Contains(p)) return 14;
        if (rTagL.Contains(p)) return 15;
        if (rTagR.Contains(p)) return 16;
        if (rHub.Contains(p)) return 17;
        if (rFavF.Contains(p)) return 8;
        if (rPlatL.Contains(p)) return 9;
        if (rPlatR.Contains(p)) return 10;
        if (rDark.Contains(p)) return 1;
        if (rInfo.Contains(p)) return 2;
        if (rDel.Contains(p)) return 3;
        if (rRoul.Contains(p)) return 4;
        if (rGear.Contains(p)) return 5;
        if (rLink.Contains(p)) return 7;
        if (!rBin.IsEmpty && rBin.Contains(p) && TrashOn()) return 6;
        return 0;
    }

    App BinItemAt(Point p)
    {
        if (!binOpen || binDrag) return null;
        for (int i = 0; i < binVis.Count; i++) if (binRects[i].Contains(p)) return binVis[i];
        return null;
    }

    bool OverPopup(Point p)
    {
        return (hubOpen && rHubP.Contains(p)) || (setOpen && rSet.Contains(p)) || (linkOpen && rLinkPop.Contains(p)) || (scanOpen && rScan.Contains(p)) || (profOpen && rProf.Contains(p)) || (palGrp != null && rPal.Contains(p)) || (binOpen && !binDrag && rBinPop.Contains(p));
    }

    App HitApp(Point p) { return HitApp(p, null); }

    App HitApp(Point p, App skip)
    {
        if (tab >= 2) return null;
        if (scroll && !rView.Contains(p)) return null;
        var q = new Point(p.X, p.Y + sy);
        foreach (var a in apps) if (a != skip && !a.Lift && a.Rect.Contains(q)) return a;
        return null;
    }

    Grp GroupAt(Point p) { return GroupAt(p, null); }

    Grp GroupAt(Point p, Grp skip)
    {
        if (scroll && !rView.Contains(p)) return null;
        var q = new Point(p.X, p.Y + sy);
        foreach (var gp in groups)
        {
            if (gp == skip) continue;
            foreach (var path in gp.Paths)
                if (path.IsVisible(q.X, q.Y)) return gp;
        }
        return null;
    }

    Grp BrushAt(Point p)
    {
        if (tab >= 2) return null;
        if (scroll && !rView.Contains(p)) return null;
        var q = new Point(p.X, p.Y + sy);
        foreach (var gp in groups)
            if (Rectangle.Inflate(gp.Brush, 5, 5).Contains(q)) return gp;
        return null;
    }

    void UpdateHover(Point pt)
    {
        if (dragApp != null || binDrag || dragBub != null || sliderDrag || scanOpen) return;
        int hb = HitBtn(pt);
        bool pop = OverPopup(pt);
        var wg = (hb == 0 && !pop) ? BrushAt(pt) : null;
        bool onBin = binOpen && BinItemAt(pt) != null;
        var a = (hb == 0 && wg == null && !pop) ? HitApp(pt) : null;
        if (hb != btnHover) { btnHover = hb; Invalidate(Rectangle.Inflate(rMenu, 6, 6)); Invalidate(Rectangle.Inflate(rSearch, 6, 6)); Invalidate(Rectangle.Inflate(rFilter, 6, 6)); Invalidate(Rectangle.Inflate(rBgBtn, 6, 6)); }
        if (wg != hovWheel) { hovWheel = wg; if (wheelTrans) Invalidate(); }
        if (a != hov)
        {
            if (hov != null) { hov.Shake = 0; Go(hov, 1f); }
            hov = a;
            if (a != null) { a.Shake = 1.5f; a.Phase = 0; Go(a, Hov); SetShown(a); }
        }
        bool lsh = linkOpen && rLinkSend.Contains(pt);
        if (lsh != linkSendHot) { linkSendHot = lsh; Invalidate(Rectangle.Inflate(rLinkPop, 6, 6)); }
        bool ph = a != null && PlayRect(a).Contains(pt.X, pt.Y + sy);
        if (ph != playHot) { playHot = ph; if (a != null) Inv(a); }
        var hp = (hb == 0 && a == null && !pop) ? HitPlat(pt) : null;
        if (hp != hovPlat) { hovPlat = hp; Invalidate(); }
        Cursor = (hb != 0 || a != null || hp != null || SideHot(pt) || HubHot(pt) || ChatHot(pt) || OlHot(pt) || InputHot(pt) || UpdHot(pt) || (profOpen && ProfNameRect().Contains(pt)) || wg != null || onBin || (setOpen && rSet.Contains(pt)) || (linkOpen && rLinkSend.Contains(pt))) ? Cursors.Hand : Cursors.Default;
    }

    void SetShown(App a)
    {
        if (shown == a) return;
        shown = a;
        if (info) { numT = 0f; Kick(); }
        Invalidate(Rectangle.Inflate(rPanel, 20, 20));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        e = Sc(e);
        base.OnMouseMove(e);
        mouse = e.Location;
        if (padActive && Math.Abs(e.X - padMouse.X) + Math.Abs(e.Y - padMouse.Y) > 6) { padActive = false; Invalidate(); }
        if (sliderDrag) { SetLevel(e.X); return; }
        if (dragBub != null) { UpdateGroupDrag(e.Location); return; }
        if (dragApp != null || binDrag) { UpdateDrag(e.Location); return; }
        if (binPress != null)
        {
            int bx = e.X - binPt.X, by = e.Y - binPt.Y;
            if (bx * bx + by * by > 64) BeginBinDrag();
            return;
        }
        if (pressGrp != null)
        {
            int gx = e.X - pressPt.X, gy = e.Y - pressPt.Y;
            if (gx * gx + gy * gy > 100) { pressGrp = null; Invalidate(); }
        }
        if (pressApp != null)
        {
            int dx = e.X - pressPt.X, dy = e.Y - pressPt.Y;
            if (dx * dx + dy * dy > 100)
            {
                var pa = pressApp;
                pressApp = null;
                Go(pa, pa == hov ? Hov : 1f);
            }
        }
        UpdateHover(e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (dragApp != null || binDrag || dragBub != null) return;
        if (hov != null) { hov.Shake = 0; Go(hov, 1f); hov = null; }
        if (btnHover != 0) { btnHover = 0; Invalidate(Rectangle.Inflate(rMenu, 6, 6)); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        e = Sc(e);
        base.OnMouseDown(e);
        mouse = e.Location;
        padActive = false;
        if (e.Button != MouseButtons.Left) return;
        if (perfPick != 0) { PerfPickClick(e.Location); return; }
        if (scanOpen || phoneOpen) return;
        if (setOpen)
        {
            if (rSet.Contains(e.Location) && Rectangle.Inflate(rSlider, 6, 10).Contains(e.Location)) { sliderDrag = true; SetLevel(e.X); }
            return;
        }
        if (linkOpen) return;
        if (profOpen) return;
        if (hubOpen) return;
        if (tab >= 2) return;
        if (palGrp != null) return;
        if (BrushAt(e.Location) != null) return;
        var bi = BinItemAt(e.Location);
        if (bi != null) { binPress = bi; binPt = e.Location; return; }
        if (binOpen && rBinPop.Contains(e.Location)) return;
        var a = HitApp(e.Location);
        if (a != null && a == hov && PlayRect(a).Contains(e.X, e.Y + sy)) { playApp = a; return; }
        if (a != null)
        {
            if (del || e.Y + sy - a.Rect.Y < IB)
            {
                Go(a, 0.95f);
                pressApp = a; pressStart = Environment.TickCount; pressPt = e.Location;
                Kick();
            }
            return;
        }
        var gp = GroupAt(e.Location);
        if (gp != null)
        {
            pressGrp = gp; pressGrpStart = Environment.TickCount; pressPt = e.Location;
            Kick();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        e = Sc(e);
        base.OnMouseUp(e);
        if (perfPick != 0) { pressApp = null; binPress = null; pressGrp = null; return; }
        var pa = pressApp;
        var pl = playApp; playApp = null;
        var bp = binPress;
        var pg = pressGrp;
        pressApp = null; binPress = null; pressGrp = null;
        if (scanOpen) { if (e.Button == MouseButtons.Left) ScanClick(e.Location); return; }
        if (phoneOpen) { if (e.Button == MouseButtons.Left) PhoneClick(e.Location); return; }
        if (sliderDrag) { sliderDrag = false; Save(); return; }
        if (dragBub != null) { EndGroupDrag(); return; }
        if (binDrag) { EndBinDrag(e.Location); return; }
        if (dragApp != null) { EndDrag(e.Location); return; }
        if (pg != null) Invalidate();
        if (hov != null) Go(hov, Hov);
        if (pa != null && pa != hov) Go(pa, 1f);
        if (e.Button == MouseButtons.Left)
        {
            if (DraftBarClick(e.Location)) return;
            int hb = HitBtn(e.Location);
            if (olGate) { if (hb == 0) OlClick(e.Location); Invalidate(); return; }
            if (setOpen && hb != 5) { HandleSettingsClick(e.Location); return; }
            if (linkOpen && hb == 0)
            {
                if (rLinkSend.Contains(e.Location)) SubmitLink();
                else if (!rLinkPop.Contains(e.Location)) CloseLink();
                return;
            }
            if (profOpen && hb != 13 && ProfNameRect().Contains(e.Location)) { EditName(); return; }
            if (profOpen && hb != 13) { if (!rProf.Contains(e.Location)) CloseProf(); return; }
            if (hubOpen && hb != 17) { HubClick(e.Location); return; }
            if (palGrp != null)
            {
                for (int i = 0; i < 12; i++)
                    if (swatch[i].Contains(e.Location)) { palGrp.Col = PalC[i]; Save(); break; }
                palGrp = null;
                Invalidate();
                return;
            }
            if (binOpen && hb != 6)
            {
                if (!rBinEmpty.IsEmpty && rBinEmpty.Contains(e.Location)) { EmptyBin(); return; }
                if (bp != null && bp == BinItemAt(e.Location))
                {
                    if (e.Clicks < 2) { bp.Sel = !bp.Sel; Invalidate(Rectangle.Inflate(rBinPop, 12, 12)); }
                    return;
                }
                if (!rBinPop.Contains(e.Location)) { binOpen = false; LayoutBinPop(); Invalidate(); }
                return;
            }
            if (tab == 2) foreach (var chp in olChipHits) if (chp.Key.Contains(e.Location)) { OlChip(chp.Value); return; }
            if (hb == 0 && UpdBannerClick(e.Location)) return;
            if (hb == 0 && tab == 2) { if (OlClick(e.Location)) return; ChatClick(e.Location); return; }
            if (hb == 0 && tab == 3) { InputClick(e.Location); return; }
            if (hb == 0 && rSide.Contains(e.Location)) { DetailClick(e.Location); return; }
            var bg = BrushAt(e.Location);
            if (bg != null) { OpenPal(bg); return; }
            if (hb == 1) { dark = !dark; ApplyTheme(); Kick(); Save(); BotEvent("custom", 1); }
            else if (hb == 11) SetTab(0);
            else if (hb == 12) SetTab(1);
            else if (hb == 19) SetTab(2);
            else if (hb == 20) SetTab(3);
            else if (hb == 21) { botSel = true; if (tab == 2) { chatDirty = true; chatStick = true; BotOpened(); Invalidate(); } else SetTab(2); }
            else if (hb == 13) ToggleProf();
            else if (hb == 14) BgMenu();
            else if (hb == 3) ToggleDel();
            else if (hb == 4) Spin();
            else if (hb == 5) ToggleSettings();
            else if (hb == 6) ThrowSel();
            else if (hb == 7) ToggleLink();
            else if (hb == 8) { favOnly = !favOnly; Relayout(); }
            else if (hb == 9) CyclePlat(-1);
            else if (hb == 10) CyclePlat(1);
            else if (hb == 15) CycleTag(-1);
            else if (hb == 16) CycleTag(1);
            else if (hb == 17) ToggleHub();
            else if (pl != null && HitApp(e.Location) == pl && PlayRect(pl).Contains(e.X, e.Y + sy)) Launch(pl);
            else if (pa != null && HitApp(e.Location) == pa)
            {
                if (Rectangle.Inflate(CheckRect(pa), 4, 4).Contains(e.X, e.Y + sy)) ToggleSel(pa);
                else ShowDetail(pa);
            }
            else if (tab == 0 && HitPlat(e.Location) != null) OpenPlat(HitPlat(e.Location));
        }
        else if (e.Button == MouseButtons.Right)
        {
            var a = HitApp(e.Location);
            if (a != null) ShowMenu(a, e.Location);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        e = Sc(e);
        base.OnMouseDoubleClick(e);
        if (perfPick != 0) return;
        if (e.Button != MouseButtons.Left) return;
        if (binOpen)
        {
            var bi = BinItemAt(e.Location);
            if (bi != null)
            {
                var one = new List<App>();
                one.Add(bi);
                Restore(one, 0, e.Location);
            }
            return;
        }
        if (OverPopup(e.Location)) return;
        var a = HitApp(e.Location);
        if (a == null) return;
        if (e.Y + sy - a.Rect.Y >= IB) Rename(a);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        e = Sc(e);
        base.OnMouseWheel(e);
        if (scanOpen) { if (rScan.Contains(e.Location)) ScanWheel(e.Delta); return; }
        if (edTb != null) EndEd(true);
        if (HubWheel(e.Location, e.Delta)) return;
        if (tab == 2 && !(setOpen && rSet.Contains(e.Location))) { if (olSub != 0) OlWheel(e.Location, e.Delta); else ChatWheel(e.Location, e.Delta); return; }
        if (tab == 3 && !(setOpen && rSet.Contains(e.Location))) { InputWheel(e.Location, e.Delta); return; }
        if (rSide.Contains(e.Location) && !(setOpen && rSet.Contains(e.Location))) { sideSy = Math.Max(0, Math.Min(sideMax, sideSy - e.Delta / 3)); SideLayout(); Invalidate(rSide); return; }
        if (setOpen && rSet.Contains(e.Location)) { SetWheel(e.Delta); return; }
        if (!scroll) return;
        sy = Math.Max(0, Math.Min(maxSy, sy - e.Delta / 3));
        Invalidate();
        UpdateHover(PC(Cursor.Position));
    }

    // ================= drag & drop =================
    protected override void OnDragEnter(DragEventArgs e)
    {
        e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        var f = e.Data.GetData(DataFormats.FileDrop) as string[];
        var pt = PC(new Point(e.X, e.Y));
        bool uh = setOpen && f != null && f.Length > 0 && IsCs(f[0]) && rSet.Contains(pt);
        if (uh != updHot) { updHot = uh; Invalidate(Rectangle.Inflate(rSet, 6, 6)); }
        if (uh) { SetDrop(null); return; }
        bool bgt = f != null && f.Length > 0 && IsImg(f[0]) && rBgBtn.Contains(pt);
        if (bgt != bgHot) { bgHot = bgt; Invalidate(Rectangle.Inflate(rBgBtn, 8, 8)); }
        if (bgt) { SetDrop(null); return; }
        bool avt = f != null && f.Length > 0 && IsImg(f[0]) && (rAvatar.Contains(pt) || (profOpen && rProf.Contains(pt)));
        if (avt != avHot) { avHot = avt; Invalidate(); }
        if (avt) { SetDrop(null); return; }
        if (f != null && f.Length > 0 && IsImg(f[0])) { SetDrop(HitApp(pt)); return; }
        SetDrop(null);
        var gg = GroupAt(pt);
        if (gg != dragGrp) { dragGrp = gg; Invalidate(); }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        if (avHot) { avHot = false; Invalidate(); }
        if (bgHot) { bgHot = false; Invalidate(); }
        if (updHot) { updHot = false; Invalidate(); }
        SetDrop(null);
        if (dragGrp != null) { dragGrp = null; Invalidate(); }
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        if (perfPick != 0) return;
        var target = dropApp;
        var pt = PC(new Point(e.X, e.Y));
        var gg = GroupAt(pt);
        SetDrop(null);
        dragGrp = null;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null) return;
        if (files.Length > 0 && IsPlp(files[0])) { ImportProfile(files[0]); return; }
        if (files.Length > 0 && botRoom != null && IsBotPack(files[0])) { BotImport(files[0]); return; }
        if (updHot || (setOpen && rSet.Contains(pt) && files.Length > 0 && IsCs(files[0])))
        {
            updHot = false;
            Invalidate();
            if (files.Length > 0 && IsCs(files[0])) StartUpdate(files[0]);
            return;
        }
        if (files.Length > 0 && IsImg(files[0]) && rBgBtn.Contains(pt)) { bgHot = false; SetBg(files[0]); return; }
        if (files.Length > 0 && IsImg(files[0]) && (rAvatar.Contains(pt) || (profOpen && rProf.Contains(pt)))) { avHot = false; SetAvatar(files[0]); return; }
        var added = new List<App>();
        foreach (var f in files)
        {
            if (IsApp(f))
            {
                bool exists = false;
                foreach (var a in apps)
                    if (string.Equals(a.Exe, f, StringComparison.OrdinalIgnoreCase)) exists = true;
                if (exists) continue;
                var n = new App();
                n.Exe = f;
                n.Added = DateTime.UtcNow.Ticks;
                n.Group = gg != null ? gg.Id : 0;
                n.Plat = GuessPlat(f);
                LoadImg(n);
                apps.Add(n);
                added.Add(n);
            }
            else if (target != null && IsImg(f)) SetIcon(target, f);
        }
        if (added.Count > 0)
        {
            BotEvent("add", added.Count);
            RankAll(); Relayout(); Save();
            TriggerFx(added, pt);
        }
        else Invalidate();
    }

    void SetDrop(App t)
    {
        if (dropApp == t) return;
        if (dropApp != null) { dropApp.Drop = false; Inv(dropApp); }
        dropApp = t;
        if (t != null) { t.Drop = true; Inv(t); }
    }

    // ================= long-press move & bubbles =================
    void BeginDrag()
    {
        dragApp = pressApp;
        pressApp = null;
        dragList.Clear();
        if (del && dragApp.Sel)
            foreach (var a in apps) if (a.Sel) { dragList.Add(a); a.Lift = true; }
        dragApp.Lift = true;
        dragApp.Shake = 0.6f; dragApp.Phase = 0;
        Go(dragApp, 1.2f);
        Cursor = Cursors.SizeAll;
        UpdateDrag(mouse);
        Invalidate();
    }

    void UpdateDrag(Point pt)
    {
        var t = HitApp(pt, dragApp);
        var gg = t == null ? GroupAt(pt) : null;
        SetDrop(t);
        if (dragGrp != gg) { dragGrp = gg; Invalidate(); }
        bool hot = dragApp != null && TrashOn() && rBin.Contains(pt);
        if (hot != binHot) { binHot = hot; Kick(); }
        var dr = new Rectangle(pt.X - CW, pt.Y - 80, CW * 2, CH + 60);
        Invalidate(Rectangle.Union(lastDrag.IsEmpty ? dr : lastDrag, dr));
        lastDrag = dr;
    }

    bool IsOutside(Point pt)
    {
        if (tab != 1 || pt.Y <= rMenu.Bottom || pt.X < 0 || pt.X > VW || pt.Y > VH || rSide.Contains(pt) || rFilter.Contains(pt)) return false;
        if (scroll && !rView.Contains(pt)) return false;
        if (OverPopup(pt)) return false;
        return true;
    }

    int MakeGroup()
    {
        var ng = new Grp();
        ng.Id = nextGid++;
        ng.Col = PalC[1 + (ng.Id - 1) % 11];
        groups.Add(ng);
        return ng.Id;
    }

    void NewGroup(List<App> list)
    {
        int id = MakeGroup();
        foreach (var a in list) { a.Group = id; a.Shake = 1f; a.Phase = 0; Go(a, 1f); }
    }

    void EndDrag(Point pt)
    {
        var lead = dragApp;
        var list = new List<App>();
        if (dragList.Count > 1) list.AddRange(dragList); else list.Add(lead);
        var t = HitApp(pt, lead);
        var gg = t == null ? GroupAt(pt) : null;
        bool toBin = TrashOn() && rBin.Contains(pt);
        bool outside = !toBin && t == null && gg == null && IsOutside(pt);
        foreach (var a in list) a.Lift = false;
        lead.Lift = false;
        dragApp = null; dragList.Clear(); binHot = false;
        SetDrop(null);
        dragGrp = null;
        lastDrag = Rectangle.Empty;
        Cursor = Cursors.Default;
        hov = null;
        foreach (var a in list) Go(a, 1f);
        if (toBin) { Throw(list); return; }
        bool changed = false;
        if (list.Count == 1)
        {
            var one = list[0];
            if (t != null)
            {
                if (t.Group == one.Group) { apps.Remove(one); apps.Insert(apps.IndexOf(t), one); changed = true; }   // reorder
                else { one.Group = t.Group; changed = true; }                                                      // join that bubble
            }
            else if (gg != null)
            {
                if (gg.Id != one.Group) { one.Group = gg.Id; changed = true; }
            }
            else if (outside)
            {
                var og = G(one.Group);
                if (!(one.Group != 0 && og != null && og.Count == 1)) { NewGroup(list); changed = true; }       // blank area = new bubble
            }
        }
        else
        {
            int target = t != null ? t.Group : (gg != null ? gg.Id : -1);
            if (target >= 0)
            {
                foreach (var a in list) if (a.Group != target) { a.Group = target; changed = true; }
            }
            else if (outside) { NewGroup(list); changed = true; }
        }
        if (changed) foreach (var a in list) a.Sel = false;
        if (changed) { Prune(); Relayout(); Save(); }
        else Invalidate();
    }

    // ---- moving a whole bubble (long press on its background) ----
    void BeginGroupDrag()
    {
        dragBub = pressGrp;
        pressGrp = null;
        grabOff = new Point(pressPt.X - dragBub.Bounds.X, pressPt.Y + sy - dragBub.Bounds.Y);
        lastSwap = null;
        Cursor = Cursors.SizeAll;
        Invalidate();
    }

    void UpdateGroupDrag(Point pt)
    {
        var tg = GroupAt(pt, dragBub);
        if (tg == null) lastSwap = null;
        else if (tg != lastSwap)
        {
            int di = groups.IndexOf(dragBub), ti = groups.IndexOf(tg);
            groups.RemoveAt(di);
            groups.Insert(ti, dragBub);
            lastSwap = tg;
            Relayout();
        }
        Invalidate();
    }

    void EndGroupDrag()
    {
        dragBub = null;
        lastSwap = null;
        Cursor = Cursors.Default;
        Relayout();
        Save();
    }

    // a secondary bubble disappears as soon as it is empty
    void Prune()
    {
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i].Id == 0) continue;
            bool any = false;
            foreach (var a in apps) if (a.Group == groups[i].Id) { any = true; break; }
            if (any) continue;
            if (palGrp == groups[i]) palGrp = null;
            if (dragGrp == groups[i]) dragGrp = null;
            foreach (var p in groups[i].Paths) p.Dispose();
            groups.RemoveAt(i);
        }
    }

    // ================= delete mode / bin / settings =================
    void LayoutBinPop()
    {
        binVis.Clear(); binRects.Clear();
        rBinEmpty = Rectangle.Empty;
        if (!binOpen || bin.Count == 0 || rBin.IsEmpty) { rBinPop = Rectangle.Empty; return; }
        int availW = VW - 2 * M;
        int c2 = Math.Max(1, Math.Min(5, (availW - 28) / BW));
        int vis = Math.Min(bin.Count, c2 * 3);
        int r2 = (vis + c2 - 1) / c2;
        int w = c2 * BW + 28, h = 40 + r2 * BHt + 12 + (bin.Count > vis ? 18 : 0) + 34;
        int x = Math.Max(M, Math.Min(rBin.X, VW - M - w));
        int y = rMenu.Bottom + 8;
        rBinPop = new Rectangle(x, y, w, h);
        rBinEmpty = new Rectangle(x + w - 14 - 150, y + h - 36, 150, 26);
        for (int i = 0; i < vis; i++)
        {
            binVis.Add(bin[i]);
            binRects.Add(new Rectangle(x + 14 + (i % c2) * BW, y + 40 + (i / c2) * BHt, BW, BHt));
        }
    }

    void LayoutSet()
    {
        if (!setOpen) { rSet = Rectangle.Empty; return; }
        if (lite) { LayoutSetLite(); return; }
        int content = 1076 + (DevRowAvail() ? 44 : 0);
        int w = 312;
        int x = Math.Max(M, Math.Min(rGear.Right - w, VW - M - w));
        int y = rMenu.Bottom + 8;
        int h = Math.Max(160, Math.Min(content, VH - y - M));
        setMax = Math.Max(0, content - h);
        setSy = Math.Max(0, Math.Min(setMax, setSy));
        rSet = new Rectangle(x, y, w, h);
        int ix = x + 16, iw = w - 32, y0 = y + 16 - setSy;
        rSegA = new Rectangle(ix, y0 + 22, iw / 2, 30);
        rSegB = new Rectangle(ix + iw / 2, y0 + 22, iw - iw / 2, 30);
        rSwBar = new Rectangle(x + w - 16 - 44, y0 + 358, 44, 26);
        rSwWheel = new Rectangle(x + w - 16 - 44, y0 + 396, 44, 26);
        rSlider = new Rectangle(ix + 6, y0 + 94, iw - 12, 24);
        rUpd = new Rectangle(ix, y0 + 954, iw, 56);
        rChkBtn = new Rectangle(ix + iw - 132, y0 + 927, 132, 24);
        rSwDark = new Rectangle(x + w - 16 - 44, y0 + 168, 44, 26);
        rLang = new Rectangle(ix + iw - 88, y0 + 138, 88, 24);
        rSwSort = new Rectangle(x + w - 16 - 44, y0 + 206, 44, 26);
        rSwStart = new Rectangle(x + w - 16 - 44, y0 + 244, 44, 26);
        rSwUsb = new Rectangle(x + w - 16 - 44, y0 + 282, 44, 26);
        rSwPerf = new Rectangle(x + w - 16 - 44, y0 + 320, 44, 26);
        rSwAdm = new Rectangle(x + w - 16 - 44, y0 + 1056, 44, 26);
        int pcw = (iw - 12) / 3;
        for (int i = 1; i < PlatNames.Length; i++)
            rPlatChip[i] = new Rectangle(ix + ((i - 1) % 3) * (pcw + 6), y0 + 580 + ((i - 1) / 3) * 32, pcw, 26);
        rScanBtn = new Rectangle(ix, y0 + 712, iw, 36);
        LayoutSetV4(x, w, y0);
    }

    // ================= self update (drop the new PLauncher.cs) =================
    static bool IsCs(string f)
    {
        return string.Equals(Path.GetExtension(f), ".cs", StringComparison.OrdinalIgnoreCase);
    }

    static string FindCsc()
    {
        string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string a = Path.Combine(w, @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        if (File.Exists(a)) return a;
        a = Path.Combine(w, @"Microsoft.NET\Framework\v4.0.30319\csc.exe");
        return File.Exists(a) ? a : null;
    }

    string FindIco()
    {
        try
        {
            string a = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "PLauncher.ico");
            if (File.Exists(a)) return a;
            a = Path.Combine(dir, "PLauncher.ico");
            if (File.Exists(a)) return a;
            string t = Path.Combine(Path.GetTempPath(), "PLauncher_icon.ico");
            using (var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using (var fs = File.Create(t)) ic.Save(fs);
            return t;
        }
        catch { return null; }
    }

    void SetUpd(string msg, bool err)
    {
        UpdLog((err ? "ERROR " : "info ") + msg);
        updMsg = msg; updErr = err;
        if (err) updAuto = false;
        Invalidate(Rectangle.Inflate(rSet, 6, 6));
        Invalidate(rSide);
    }

    void PickUpdate()
    {
        if (updBusy) return;
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Choisis le nouveau PLauncher.cs");
            d.Filter = Lang.T("Code C# (*.cs)|*.cs");
            if (d.ShowDialog() == DialogResult.OK) StartUpdate(d.FileName);
        }
    }

    void StartUpdate(string src)
    {
        if (updBusy) return;
        if (Sim) { SetUpd("Mises à jour désactivées pendant une simulation.", true); return; }
        string text;
        try { text = File.ReadAllText(src, Encoding.UTF8); }
        catch { SetUpd("Impossible de lire ce fichier.", true); return; }
        if (text.IndexOf("class Canvas", StringComparison.Ordinal) < 0 || text.IndexOf("PLauncher", StringComparison.Ordinal) < 0)
        {
            SetUpd("Ce fichier ne ressemble pas à PLauncher.cs.", true);
            return;
        }
        string nv = Rx1(text, "const string Ver = \"([^\"]+)\"");
        Version vn, vc;
        if (nv != null && Version.TryParse(nv, out vn) && Version.TryParse(Ver, out vc) && vn < vc &&
            Lang.Show("Ce fichier est la v" + nv + ", plus ancienne que ta v" + Ver + ".\nInstaller quand même ?", "PLauncher",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        { SetUpd("Mise à jour annulée.", false); return; }
        updTo = nv;
        try { updSrcHash = HashOf(File.ReadAllBytes(src)); } catch { updSrcHash = null; }
        string csc = FindCsc();
        if (csc == null) { SetUpd("Compilateur .NET introuvable.", true); return; }
        string ico = FindIco();
        string outExe;
        try { Directory.CreateDirectory(updDir); outExe = Path.Combine(updDir, "PLauncher_" + Guid.NewGuid().ToString("N") + ".exe"); }
        catch { outExe = Path.Combine(Path.GetTempPath(), "PLauncher_" + Guid.NewGuid().ToString("N") + ".exe"); }
        string devSrc = null;
        devSrc = DevSrcFind();
        if (devSrc == null && IsDevBuild())
        {
            // la version développeur ne doit jamais se transformer en version classique
            string picked = null;
            if (!updAuto)
                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = Lang.T("Version développeur : indique ton fichier PLauncherDev.cs (sinon la mise à jour est annulée)");
                    dlg.Filter = Lang.T("PLauncherDev.cs|PLauncherDev.cs");
                    if (dlg.ShowDialog() == DialogResult.OK) picked = dlg.FileName;
                }
            if (picked == null) { SetUpd("Mise à jour annulée : PLauncherDev.cs introuvable (ta version développeur est conservée).", true); return; }
            try { File.WriteAllText(Path.Combine(dir, "devsrc.txt"), picked); } catch { }
            devSrc = picked;
        }
        string args = "/nologo /codepage:65001 /target:winexe /optimize+ " +
                      (ico != null ? "/win32icon:\"" + ico + "\" " : "") +
                      "/out:\"" + outExe + "\" /r:System.Windows.Forms.dll /r:System.Drawing.dll \"" + src + "\"" + (devSrc != null ? " \"" + devSrc + "\"" : "");
        var log = new StringBuilder();
        var psi = new ProcessStartInfo(csc, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        try
        {
            var p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = true;
            p.SynchronizingObject = this;
            p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
            p.Exited += (s, e) =>
            {
                p.WaitForExit();
                int code = p.ExitCode;
                p.Dispose();
                string output;
                lock (log) output = log.ToString();
                FinishUpdate(code, outExe, output);
            };
            updBusy = true;
            SetUpd("Compilation en cours…", false);
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
        catch
        {
            updBusy = false;
            SetUpd("Impossible de lancer le compilateur.", true);
        }
    }

    // fichier privé de la version développeur : à côté de l'exe, sinon dernier emplacement connu
    string DevSrcFind()
    {
        try
        {
            string dd = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "PLauncherDev.cs");
            string mem = Path.Combine(dir, "devsrc.txt");
            string keep = Path.Combine(Path.Combine(dir, "dev"), "PLauncherDev.cs");
            if (File.Exists(dd))
            {
                try { Directory.CreateDirectory(Path.GetDirectoryName(keep)); File.Copy(dd, keep, true); } catch { }   // copie de sécurité locale
                try { File.WriteAllText(mem, dd); } catch { }
                return dd;
            }
            if (File.Exists(mem)) { string m = File.ReadAllText(mem).Trim(); if (File.Exists(m)) return m; }
            if (File.Exists(keep)) return keep;
        }
        catch { }
        return null;
    }

    // vrai si cet exe a été compilé avec PLauncherDev.cs (la version développeur définit DevBuildMarker)
    static bool IsDevBuild()
    {
        try { return typeof(Canvas).GetMethod("DevBuildMarker", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null; }
        catch { return false; }
    }

    void FinishUpdate(int code, string outExe, string output)
    {
        updBusy = false;
        UpdLog("compile finished code=" + code + (code != 0 ? " " + (output.Length > 600 ? output.Substring(0, 600) : output).Replace('\n', ' ') : ""));
        bool auto = updAuto;
        updAuto = false;
        if (code != 0 || !File.Exists(outExe))
        {
            var sb = new StringBuilder();
            int n = 0;
            foreach (var l0 in output.Split('\n'))
            {
                string l = l0.Trim();
                if (l.Length > 0 && l.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 && n++ < 6)
                    sb.AppendLine(l.Length > 170 ? l.Substring(0, 170) + "…" : l);
            }
            if (n == 0) sb.Append(output.Length > 400 ? output.Substring(0, 400) : output);
            SetUpd("Échec de la compilation, rien n'a été modifié.", true);
            try { File.Delete(outExe); } catch { }
            Lang.Show("La compilation a échoué. Ton launcher actuel n'a pas été modifié.\n\n" + sb, "PLauncher",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!auto && Lang.Show("Compilation réussie" + (updTo != null ? " (v" + Ver + " → v" + updTo + ")" : "") + ".\nInstaller la mise à jour et redémarrer PLauncher ?", "PLauncher",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            SetUpd("Mise à jour annulée.", false);
            try { File.Delete(outExe); } catch { }
            return;
        }
        BackupData();
        InstallUpdate(outExe);
    }

    // a running exe can be renamed but not overwritten: old -> .old, new -> PLauncher.exe, restart
    void InstallUpdate(string newExe)
    {
        string exe = Application.ExecutablePath;
        string old = exe + ".old";
        try
        {
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            try { File.Move(newExe, exe); }
            catch { File.Move(old, exe); throw; }
        }
        catch
        {
            SetUpd("Installation impossible (dossier protégé ?).", true);
            Lang.Show("Impossible de remplacer PLauncher.exe. Vérifie qu'il est dans un dossier où tu peux écrire " +
                            "(pas Program Files). Ton launcher actuel est intact.", "PLauncher",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
            try { File.Delete(newExe); } catch { }
            return;
        }
        Save();
        try { if (updSrcHash != null) File.WriteAllText(Path.Combine(dir, "updhash.txt"), updSrcHash); } catch { }
        try
        {
            var psi = new ProcessStartInfo(exe);
            psi.Arguments = "/restart";
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            Process.Start(psi);
        }
        catch { }
        Application.Exit();
    }

    // ================= link bubble =================
    void DrawGlobe(Graphics g, float cx, float cy, Color c)
    {
        using (var pen = new Pen(c, 1.7f))
        {
            g.DrawEllipse(pen, cx - 9f, cy - 9f, 18f, 18f);
            g.DrawEllipse(pen, cx - 4f, cy - 9f, 8f, 18f);
            g.DrawLine(pen, cx - 9f, cy, cx + 9f, cy);
        }
    }

    void LayoutLink()
    {
        if (!linkOpen) { rLinkPop = Rectangle.Empty; return; }
        int w = Math.Min(360, Math.Max(220, VW - 2 * M)), h = 108;
        int x = Math.Max(M, Math.Min(rLink.Right - w, VW - M - w));
        int y = rMenu.Bottom + 8;
        rLinkPop = new Rectangle(x, y, w, h);
        rLinkSend = new Rectangle(x + w - 16 - 84, y + 42, 84, 34);
        rLinkField = new Rectangle(x + 16, y + 42, w - 32 - 84 - 8, 34);
        if (linkBox != null)
        {
            linkBox.Left = (int)((rLinkField.X + 12) * ds);
            linkBox.Width = (int)((rLinkField.Width - 24) * ds);
            linkBox.Top = (int)(rLinkField.Y * ds + (rLinkField.Height * ds - linkBox.Height) / 2f);
        }
    }

    void ToggleLink()
    {
        if (linkOpen) { CloseLink(); return; }
        setOpen = false; rSet = Rectangle.Empty; palGrp = null; binOpen = false;
        if (hubOpen) CloseHub();
        LayoutBinPop();
        linkOpen = true; linkErr = false;
        var tb = new TextBox();
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = cTile; tb.ForeColor = cText;
        tb.Font = new Font(fam, 13f * ds, FontStyle.Regular, GraphicsUnit.Pixel);
        tb.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SubmitLink(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseLink(); }
        };
        tb.TextChanged += (s, e) =>
        {
            if (linkErr) { linkErr = false; Invalidate(Rectangle.Inflate(rLinkPop, 6, 6)); }
        };
        linkBox = tb;
        Controls.Add(tb);
        LayoutLink();
        tb.Focus();
        try { SendMessage(tb.Handle, 0x1501, IntPtr.Zero, "Colle un lien ici (https://…)"); } catch { }
        Invalidate();
    }

    void CloseLink()
    {
        profOpen = false; rProf = Rectangle.Empty;
        if (hubOpen) CloseHub();
        if (!linkOpen && linkBox == null) return;
        linkOpen = false; linkErr = false; linkSendHot = false;
        rLinkPop = Rectangle.Empty;
        if (linkBox != null)
        {
            var tb = linkBox;
            linkBox = null;
            Controls.Remove(tb);
            tb.Dispose();
        }
        Invalidate();
    }

    void DrawLinkPop(Graphics g)
    {
        if (!linkOpen || rLinkPop.IsEmpty) return;
        var P = rLinkPop;
        Color dk = Color.FromArgb(14, 20, 40);
        using (var p = RA(P, 18))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Ajouter un lien", fB, cText, new RectangleF(P.X + 16, P.Y + 14, P.Width - 32, 20), sfLM);
        using (var p = RA(rLinkField, 10))
        {
            using (var b = new SolidBrush(cTile)) g.FillPath(b, p);
            using (var pen = new Pen(linkErr ? Color.FromArgb(226, 74, 74) : cBorder, 1f)) g.DrawPath(pen, p);
        }
        using (var p = RA(rLinkSend, 10))
        using (var b = new SolidBrush(linkSendHot ? Color.FromArgb(246, 212, 110) : Gold)) g.FillPath(b, p);
        Txt(g, "Envoyer", fB, dk, rLinkSend, sfCM);
        if (linkErr) Txt(g, "Lien invalide", fS, Color.FromArgb(226, 100, 100), new RectangleF(P.X + 16, P.Y + 84, P.Width - 32, 16), sfLM);
        else Txt(g, "Entrée pour ajouter  ·  s'ouvre dans ton navigateur", fS, cSub, new RectangleF(P.X + 16, P.Y + 84, P.Width - 32, 16), sfLM);
    }

    // square icon with the first letter of the site, in the blue / gold theme
    static string MakeLinkIcon(string host)
    {
        try
        {
            string dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".png");
            using (var bmp = new Bitmap(128, 128))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    using (var br = new LinearGradientBrush(new Rectangle(0, 0, 128, 128), Color.FromArgb(34, 56, 112), Color.FromArgb(14, 24, 56), 90f))
                        g.FillRectangle(br, 0, 0, 128, 128);
                    string l = host.Length > 0 ? host.Substring(0, 1).ToUpperInvariant() : "?";
                    using (var f = new Font(fam, 68f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var b = new SolidBrush(Gold))
                        g.DrawString(l, f, b, new RectangleF(0, 0, 128, 128), sfCM);
                }
                bmp.Save(dest, ImageFormat.Png);
            }
            return dest;
        }
        catch { return null; }
    }

    void SubmitLink()
    {
        if (linkBox == null) return;
        string u = linkBox.Text.Trim();
        if (u == "") return;
        if (u.IndexOf("://", StringComparison.Ordinal) < 0) u = "https://" + u;
        Uri uri;
        bool ok = u.IndexOf(' ') < 0 && Uri.TryCreate(u, UriKind.Absolute, out uri) &&
                  (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0;
        if (!ok)
        {
            linkErr = true;
            Invalidate(Rectangle.Inflate(rLinkPop, 6, 6));
            return;
        }
        uri = new Uri(u);
        try
        {
            string lk = Path.Combine(dir, "links");
            Directory.CreateDirectory(lk);
            string f = Path.Combine(lk, Guid.NewGuid().ToString("N") + ".url");
            File.WriteAllText(f, "[InternetShortcut]\r\nURL=" + uri.AbsoluteUri + "\r\n");
            string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host.Substring(4) : uri.Host;
            var n = new App();
            n.Exe = f;
            n.Title = host;
            n.Png = MakeLinkIcon(host);
            n.Added = DateTime.UtcNow.Ticks;
            n.Group = 0;
            LoadImg(n);
            apps.Add(n);
            var added = new List<App>();
            added.Add(n);
            BotEvent("add", 1);
            CloseLink();
            RankAll(); Relayout(); Save();
            TriggerFx(added, new Point(VW / 2, VH / 2));
        }
        catch { linkErr = true; Invalidate(); }
    }

    void ToggleSettings()
    {
        CloseLink();
        setOpen = !setOpen;
        uiLast = Environment.TickCount; Kick();
        if (setOpen) { setSy = 0; startOn = ReadStartup(); }
        palGrp = null;
        binOpen = false;
        LayoutBinPop();
        LayoutSet();
        Invalidate();
    }

    void SetLevel(int x)
    {
        int lv = (int)Math.Round((x - rSlider.X) * 5.0 / Math.Max(1, rSlider.Width));
        lv = Math.Max(0, Math.Min(5, lv));
        if (lv != animLv) { animLv = lv; Invalidate(Rectangle.Inflate(rSet, 6, 6)); }
    }

    void HandleSettingsClick(Point pt)
    {
        if (lite) { LiteSetClick(pt); return; }
        if (!rSet.Contains(pt)) { setOpen = false; rSet = Rectangle.Empty; Invalidate(); return; }
        if (rSegA.Contains(pt)) shrink = false;
        else if (rLang.Contains(pt)) { Lang.Set(pt.X >= rLang.X + rLang.Width / 2); Relayout(); }
        else if (rSegB.Contains(pt)) shrink = true;
        else if (rSwBar.Contains(pt)) showBar = !showBar;
        else if (rSwWheel.Contains(pt)) wheelTrans = !wheelTrans;
        else if (rSwDark.Contains(pt)) { dark = !dark; ApplyTheme(); Kick(); }
        else if (rSwSort.Contains(pt)) { sortPlay = !sortPlay; Relayout(); }
        else if (rSwStart.Contains(pt)) SetStartup(!startOn);
        else if (rSwUsb.Contains(pt)) usbWatch = !usbWatch;
        else if (rSwPerf.Contains(pt)) perfOn = !perfOn;
        else if (DevRowAvail() && rSwAdm.Contains(pt)) DevToggleClassic();
        else if (rScanBtn.Contains(pt)) { if (!scanning) { setOpen = false; rSet = Rectangle.Empty; StartScan(false); } }
        else if (ChipClick(pt)) { }
        else if (SetV4Click(pt)) { }
        else if (rChkBtn.Contains(pt)) { remInfo = "Vérification en cours…"; remLast = 0; CheckRemote(); Invalidate(rSet); }
        else if (rUpd.Contains(pt)) PickUpdate();
        else if (!rSet.Contains(pt)) { setOpen = false; rSet = Rectangle.Empty; Invalidate(); return; }
        Save();
        Invalidate();
    }

    void ToggleDel()
    {
        del = !del;
        if (!del)
        {
            foreach (var a in apps) a.Sel = false;
            foreach (var a in bin) a.Sel = false;
            binOpen = false;
        }
        Relayout();
        Kick();
    }

    void ToggleSel(App a)
    {
        a.Sel = !a.Sel;
        if (a.Sel) warnStart = Environment.TickCount;
        Go(a, a == hov ? Hov : 1f);
        Invalidate(Rectangle.Inflate(rMenu, 8, 8));
    }

    void EmptyBin()
    {
        foreach (var a in bin)
        {
            DeleteIcon(a.Png);
            if (a.Img != null) a.Img.Dispose();
        }
        bin.Clear();
        binOpen = false; LayoutBinPop();
        Relayout(); Save(); ScheduleExpiry(); Invalidate();
    }

    void ThrowSel()
    {
        var sel = new List<App>();
        foreach (var a in apps) if (a.Sel) sel.Add(a);
        if (sel.Count == 0 && bin.Count == 0) { trashWob = 1.2f; Kick(); return; }
        if (sel.Count == 0)
        {
            CloseLink();
            binOpen = !binOpen;
            setOpen = false; rSet = Rectangle.Empty; palGrp = null;
            foreach (var a in bin) a.Sel = false;
            LayoutBinPop();
            Invalidate();
            return;
        }
        Throw(sel);
    }

    void Throw(List<App> list)
    {
        int now = Environment.TickCount;
        long ticks = DateTime.UtcNow.Ticks;
        bool fly = animLv > 0 && TrashOn();
        int i = 0;
        foreach (var a in list)
        {
            if (fly)
            {
                var f = new Fly();
                var rc = Scr(a.Rect);
                f.Img = a.Img; f.Custom = a.Custom;
                f.From = new PointF(rc.X + 48, rc.Y + 42);
                f.Delay = i * 85; f.Start = now;
                f.Tile = TileCol(G(a.Group) ?? Main);
                flies.Add(f);
            }
            i++;
            Detach(a);
            a.Sel = false; a.Lift = false; a.BinAt = ticks; a.Group = 0;
            a.Scale = 1f; a.Target = 1f; a.Angle = 0; a.Shake = 0; a.Anim = false; a.Glow = 0;
            apps.Remove(a);
            bin.Insert(0, a);
        }
        Prune(); RankAll(); Relayout(); Save(); ScheduleExpiry();
        if (TrashOn() && bin.Count > 0)
        {
            CloseLink(); setOpen = false; rSet = Rectangle.Empty; palGrp = null;
            foreach (var bx in bin) bx.Sel = false;
            binOpen = true; LayoutBinPop();
        }
        int n = list.Count;
        if (animLv > 0)
        {
            trashN = n;
            trashPeak = Math.Min(1f, (n - 1) / 7f);
            trashStart = now;
            trashDur = (n - 1) * 85 + 520 + (int)(animLv * 1000 * (0.3f + 0.7f * trashPeak));
            Kick();
        }
    }

    void Detach(App a)
    {
        spinning = false; prevGlow = null; winner = null;
        if (pressApp == a) pressApp = null;
        if (dragApp == a) dragApp = null;
        if (hov == a) hov = null;
        if (shown == a) shown = null;
        if (chosen == a) chosen = null;
        if (lastPick == a) lastPick = null;
        if (dropApp == a) dropApp = null;
        if (detailApp == a) detailApp = null;
    }

    void BeginBinDrag()
    {
        var bi = binPress;
        binPress = null;
        if (bi == null) return;
        if (!bi.Sel) bi.Sel = true;
        binDrag = true;
        Cursor = Cursors.SizeAll;
        UpdateDrag(mouse);
        Invalidate();
    }

    void EndBinDrag(Point pt)
    {
        binDrag = false;
        Cursor = Cursors.Default;
        SetDrop(null);
        dragGrp = null;
        lastDrag = Rectangle.Empty;
        var t = HitApp(pt, null);
        var gg = t == null ? GroupAt(pt) : null;
        int gid = t != null ? t.Group : (gg != null ? gg.Id : -1);
        bool outside = gid < 0 && IsOutside(pt);
        if (gid < 0 && !outside) { Invalidate(); return; }
        var items = new List<App>();
        foreach (var a in bin) if (a.Sel) items.Add(a);
        if (items.Count == 0) { Invalidate(); return; }
        if (gid < 0) gid = MakeGroup();              // blank area = restore into a new bubble
        Restore(items, gid, pt);
    }

    void Restore(List<App> items, int gid, Point pt)
    {
        if (items.Count == 0) return;
        foreach (var a in items)
        {
            bin.Remove(a);
            a.Sel = false; a.BinAt = 0; a.Group = gid;
            a.Scale = 1f; a.Target = 1f; a.Anim = false;
            apps.Add(a);
        }
        RankAll(); Relayout(); Save(); ScheduleExpiry();
        TriggerFx(items, pt);
    }

    void OpenPal(Grp gp)
    {
        CloseLink();
        setOpen = false; rSet = Rectangle.Empty;
        binOpen = false; LayoutBinPop();
        int pw = 6 * 24 + 5 * 8 + 20, ph = 2 * 24 + 8 + 20;
        var br = Scr(gp.Brush);
        int x = Math.Max(M, Math.Min(br.Right - pw, VW - M - pw));
        int y = br.Bottom + 8;
        if (y + ph > VH - M) y = br.Y - ph - 8;
        y = Math.Max(M, y);
        rPal = new Rectangle(x, y, pw, ph);
        for (int i = 0; i < 12; i++)
            swatch[i] = new Rectangle(x + 10 + (i % 6) * 32, y + 10 + (i / 6) * 32, 24, 24);
        palGrp = gp;
        Invalidate();
    }

    // ================= actions =================
    void ShowMenu(App a, Point pt)
    {
        var m = new ContextMenuStrip();
        if (lite)
        {
            m.Items.Add("Lancer", null, (s, x) => Launch(a));
            m.Items.Add("Renommer", null, (s, x) => Rename(a));
            m.Items.Add("Icône par défaut", null, (s, x) => SetIcon(a, null));
            m.Items.Add("Ouvrir l'emplacement", null, (s, x) => Locate(a));
            m.Items.Add("Jeter à la corbeille", null, (s, x) => { var one = new List<App>(); one.Add(a); Throw(one); });
            m.Closed += (s, x) => m.BeginInvoke((Action)m.Dispose);
            m.Show(this, new Point((int)(pt.X * ds), (int)(pt.Y * ds)));
            return;
        }
        m.Items.Add("Lancer", null, (s, x) => Launch(a));
        m.Items.Add(a.Fav ? "Retirer des favoris" : "Ajouter aux favoris", null, (s, x) => { a.Fav = !a.Fav; Relayout(); Save(); });
        var pm = new ToolStripMenuItem("Plateforme");
        foreach (var pn in PlatNames)
        {
            var nm = pn;
            var it = new ToolStripMenuItem(nm == "" ? "Aucune" : nm);
            it.Checked = (a.Plat ?? "") == nm;
            it.Click += (s, x) => { a.Plat = nm == "" ? null : nm; Relayout(); Save(); };
            pm.DropDownItems.Add(it);
        }
        m.Items.Add(pm);
        m.Items.Add("Historique de performance", null, (s, x) => ShowPerfHistory(a));
        m.Items.Add("Renommer", null, (s, x) => Rename(a));
        m.Items.Add("Icône par défaut", null, (s, x) => SetIcon(a, null));
        m.Items.Add("Ouvrir l'emplacement", null, (s, x) => Locate(a));
        m.Items.Add("Remettre les stats à zéro", null, (s, x) => ResetStats(a));
        if (a.Group != 0) m.Items.Add("Remettre dans la bulle principale", null, (s, x) => { a.Group = 0; Prune(); Relayout(); Save(); });
        m.Items.Add("Jeter à la corbeille", null, (s, x) => { var one = new List<App>(); one.Add(a); Throw(one); });
        m.Closed += (s, x) => m.BeginInvoke((Action)m.Dispose);
        m.Show(this, new Point((int)(pt.X * ds), (int)(pt.Y * ds)));
    }

    void Launch(App a)
    {
        try
        {
            var psi = new ProcessStartInfo(a.Exe);
            psi.UseShellExecute = true;
            if (a.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) psi.WorkingDirectory = Path.GetDirectoryName(a.Exe);
            var p = Process.Start(psi);
            a.Launches++;
            if (a.FirstRun == 0) a.FirstRun = DateTime.UtcNow.Ticks;
            a.LastRun = DateTime.UtcNow.Ticks;
            if (a == chosen) ClearGlow();
            MarkLaunch(a);
            BotEvent("play", 1);
            if (p != null)
            {
                try
                {
                    long t0 = DateTime.UtcNow.Ticks;
                    p.EnableRaisingEvents = true;
                    p.SynchronizingObject = this;
                    a.Runs++;
                    PerfStart(a, p);
                    p.Exited += (s, ev) =>
                    {
                        a.PlaySec += (DateTime.UtcNow.Ticks - t0) / TimeSpan.TicksPerSecond;
                        LogPlay(a, t0, DateTime.UtcNow.Ticks);
                        BotEvent("session", (int)((DateTime.UtcNow.Ticks - t0) / TimeSpan.TicksPerSecond));
                        if (a.Runs > 0) a.Runs--;
                        PerfEnd(a);
                        try { if (remVer != null && !ContainsFocus && !AnyRunning() && !updBusy && !remBusy) InstallRemote(); } catch { }
                        RankAll(); Save(); Invalidate();
                        p.Dispose();
                    };
                }
                catch { }
            }
            RankAll(); Save();
            a.Scale = 0.85f; Go(a, Hov);
            Invalidate(Rectangle.Inflate(rPanel, 20, 20));
        }
        catch { }
    }

    void Rename(App a)
    {
        if (editBox != null) return;
        var tb = new TextBox();
        tb.Text = a.Label;
        tb.Font = new Font(fam, 12f * ds, FontStyle.Regular, GraphicsUnit.Pixel);
        tb.Left = (int)((a.Rect.X + 2) * ds);
        tb.Top = (int)((a.Rect.Y - sy + 88) * ds);
        tb.Width = (int)((CW - 4) * ds);
        tb.TextAlign = HorizontalAlignment.Center;
        tb.BorderStyle = BorderStyle.FixedSingle;
        tb.BackColor = cBar; tb.ForeColor = cText;
        editBox = tb;
        bool done = false;
        Action<bool> end = ok =>
        {
            if (done) return;
            done = true;
            if (ok)
            {
                var v = tb.Text.Replace('|', ' ').Trim();
                a.Title = v == "" ? null : v;
            }
            editBox = null;
            Controls.Remove(tb);
            tb.Dispose();
            Inv(a);
            Save();
        };
        tb.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; end(true); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; end(false); }
        };
        tb.Leave += (s, e) => end(true);
        Controls.Add(tb);
        tb.Focus();
        tb.SelectAll();
    }

    void Remove(App a)
    {
        spinning = false; prevGlow = null; winner = null;
        if (pressApp == a) pressApp = null;
        if (dragApp == a) dragApp = null;
        if (hov == a) hov = null;
        if (shown == a) shown = null;
        if (chosen == a) chosen = null;
        if (lastPick == a) lastPick = null;
        if (dropApp == a) dropApp = null;
        DeleteIcon(a.Png);
        if (a.Img != null) a.Img.Dispose();
        apps.Remove(a);
        Prune();
        RankAll(); Relayout(); Save();
    }

    void SetIcon(App a, string src)
    {
        try
        {
            string dest = null;
            if (src != null && IsGifPath(src) && new FileInfo(src).Length <= 3145728)
            {
                dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".gif");
                File.Copy(src, dest, true);
            }
            else if (src != null)
            {
                dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".png");
                using (var s = File.OpenRead(src))
                using (var i = Image.FromStream(s))
                using (var r = new Bitmap(128, 128))
                {
                    using (var g = Graphics.FromImage(r))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(i, 0, 0, 128, 128);
                    }
                    r.Save(dest, ImageFormat.Png);
                }
            }
            DeleteIcon(a.Png);
            a.Png = dest;
            LoadImg(a);
            Inv(a);
            Save();
        }
        catch { }
    }

    static void DeleteIcon(string p)
    {
        try { if (p != null) File.Delete(p); } catch { }
    }

    void Locate(App a)
    {
        try { Process.Start("explorer.exe", "/select,\"" + a.Exe + "\""); } catch { }
    }

    void ResetStats(App a)
    {
        a.Launches = 0; a.LastRun = 0; a.PlaySec = 0;
        RankAll(); Save(); Invalidate();
    }

    // ================= roulette =================
    void ClearGlow()
    {
        if (chosen != null) { chosen.Glow = 0; Inv(chosen); chosen = null; }
        if (prevGlow != null) { prevGlow.Glow = 0; Inv(prevGlow); prevGlow = null; }
        winner = null;
    }

    void Spin()
    {
        if (apps.Count == 0 || spinning) return;
        ClearGlow();
        if (tab != 1) GoLibrary();
        pool.Clear();
        foreach (var pa0 in apps) if (!Filtering() || Vis(pa0)) pool.Add(pa0);
        int n = pool.Count;
        if (n == 0) { Toast("Roulette impossible", "Aucun jeu ne correspond au filtre"); return; }
        if (Filtering()) Toast("Roulette filtrée", n + (n > 1 ? " jeux en lice" : " jeu en lice"));
        var win = Pick();
        seq.Clear();
        if (n > 1)
        {
            int len = 12 + rnd.Next(5);
            App prev = null;
            for (int i = 0; i < len - 1; i++)
            {
                App a;
                int guard = 0;
                do { a = pool[rnd.Next(n)]; }
                while ((a == prev || (i == len - 2 && a == win)) && ++guard < 30);
                seq.Add(a);
                prev = a;
            }
        }
        seq.Add(win);
        step = -1; prevGlow = null; winner = null;
        spinning = true; spinSpd = 26f;
        nextTick = Environment.TickCount;
        Kick();
    }

    // weighted pick: likes what you play, but avoids overplayed / just-played games and favors never-launched ones
    App Pick()
    {
        int n = pool.Count;
        if (n == 1) return pool[0];
        double tot = 0;
        foreach (var a in pool) tot += a.Launches;
        double avg = tot / n;
        var w = new double[n];
        double sum = 0;
        for (int i = 0; i < n; i++)
        {
            var a = pool[i];
            double x = 1 + a.Launches;
            if (a.Launches == 0) x = avg + 2;
            else if (a.Launches > 2 * avg + 3) x *= 0.35;
            double hrs = a.LastRun == 0 ? 9999 : (DateTime.UtcNow - new DateTime(a.LastRun, DateTimeKind.Utc)).TotalHours;
            if (hrs < 4) x *= 0.1; else if (hrs < 24) x *= 0.5;
            if (a == lastPick) x *= 0.2;
            if (a.Runs > 0) x *= 0.05;
            w[i] = x; sum += x;
        }
        double r = rnd.NextDouble() * sum;
        for (int i = 0; i < n; i++) { r -= w[i]; if (r <= 0) return pool[i]; }
        return pool[n - 1];
    }
}

class Cand
{
    public string Name, Plat, Url, Exe, IconExe;
    public bool On = true;
}

class PerfS
{
    public App A;
    public Process P;
    public long T0;
    public TimeSpan LastCpu;
    public long LastTick;
    public double SRam, SCpu, SGpu, RamPeak, CurRam, CurCpu, CurGpu = -1, TotMb;
    public int N, NG;
    public bool Done;
}

partial class Canvas
{
    const int SrchH = 36;
    public const string Ver = "0.5.3";          // bump together with the AssemblyVersion lines at the top of the file
    string updTo;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string[] PlatNames = { "", "PC", "Steam", "Epic Games", "GOG", "Minecraft", "CurseForge", "Xbox", "EA", "Ubisoft", "Battle.net", "Autre" };
    static readonly string perfFile = Path.Combine(dir, "perf.txt");

    bool favOnly, sortPlay, usbWatch, perfOn = true, scanDone, startOn;
    string platF, qry = "", scanMsg;
    TextBox srchBox;
    Rectangle rSearch, rSrchField, rFavF, rPlatF;
    int setSy, setMax;
    Rectangle rSwAdm;
    Rectangle rSwSort, rSwStart, rSwUsb, rSwPerf, rScanBtn, rPlatL, rPlatR;
    Rectangle[] rPlatChip = new Rectangle[12];
    bool[] platOn = { true, true, true, true, true, true, true, true, true, true, true, true };
    Timer platTimer;
    int platT0, platDir;
    string platOld;
    App detailApp;
    Rectangle rDetPlay, rDetFav, rDetPlL, rDetPlR, rDetX;
    double dRamAvg, dRamMax, dCpu, dGpu = -1, dTot;
    int dSess;

    // game detection
    bool scanOpen, scanning, scanAuto;
    List<Cand> cands = new List<Cand>();
    Rectangle rScan, rScanList, rScanAll, rScanAdd, rScanClose;
    int scanSy, scanMax;
    const int RowH = 34;

    // performance
    List<PerfS> perfs = new List<PerfS>();
    PerfS perfShow;
    Timer perfTimer, perfHide;
    int gpuState;
    Dictionary<string, CounterSample> gpuPrev = new Dictionary<string, CounterSample>();
    static readonly int cores = Math.Max(1, Environment.ProcessorCount);

    [StructLayout(LayoutKind.Sequential)]
    struct MEMSTAT
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MEMSTAT m);

    public bool UsbOn { get { return usbWatch; } }

    void InitExtras()
    {
        srchBox = new TextBox();
        srchBox.BorderStyle = BorderStyle.None;
        srchBox.Font = new Font(fam, 13f * ds, FontStyle.Regular, GraphicsUnit.Pixel);
        srchBox.BackColor = cField; srchBox.ForeColor = cText;
        InitFonts();
        if (!lite) LoadBg();
        srchBox.TextChanged += (s, e) => { qry = srchBox.Text.Trim().ToLowerInvariant(); if (qry.Length > 0 && tab == 0) tab = 1; Relayout(); };
        srchBox.GotFocus += (s, e) => Invalidate(Rectangle.Inflate(rSearch, 6, 6));
        srchBox.LostFocus += (s, e) => Invalidate(Rectangle.Inflate(rSearch, 6, 6));
        srchBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; srchBox.Text = ""; }
        };
        Controls.Add(srchBox);
        perfTimer = new Timer();
        perfTimer.Interval = 3000;
        perfTimer.Tick += PerfTick;
        platTimer = new Timer();
        platTimer.Interval = 16;
        platTimer.Tick += (s, e) => { Invalidate(Rectangle.Inflate(rPlatF, 6, 6)); if (Environment.TickCount - platT0 >= 240) platTimer.Stop(); };
        perfHide = new Timer();
        perfHide.Interval = 12000;
        perfHide.Tick += (s, e) => { perfHide.Stop(); if (perfShow != null && perfShow.Done) { perfShow = null; Invalidate(); } };
        HandleCreated += (s, e) => BeginInvoke((Action)(() =>
        {
            try { SendMessage(srchBox.Handle, 0x1501, (IntPtr)1, "Rechercher un jeu ou logiciel…"); } catch { }
            if (!scanDone && !lite)
            {
                if (OlOn && !OlLogged) OlGateStart();          // premier lancement : compte Online d'abord, détection des jeux ensuite
                else { scanDone = true; Save(); StartScan(true); }
            }
        }));
    }

    // ================= search / favorites / platforms =================
    bool Filtering() { return favOnly || platF != null || tagF != null || qry.Length > 0; }

    bool Vis(App a)
    {
        if (favOnly && !a.Fav) return false;
        if (platF != null && a.Plat != platF) return false;
        if (tagF != null && !HasTag(a, tagF)) return false;
        if (qry.Length > 0 && a.Label.ToLowerInvariant().IndexOf(qry, StringComparison.Ordinal) < 0) return false;
        return true;
    }

    static void SortPlay(List<App> l)
    {
        l.Sort(delegate(App x, App y)
        {
            int c = y.PlaySec.CompareTo(x.PlaySec);
            if (c == 0) c = y.Launches.CompareTo(x.Launches);
            if (c == 0) c = x.Added.CompareTo(y.Added);
            return c;
        });
    }

    static string GuessPlat(string p)
    {
        if (string.IsNullOrEmpty(p)) return null;
        string s = p.ToLowerInvariant().Replace('/', '\\');
        if (s.Contains("\\steamapps\\")) return "Steam";
        if (s.Contains("\\epic games\\")) return "Epic Games";
        if (s.Contains("\\gog")) return "GOG";
        if (s.Contains("minecraft")) return "Minecraft";
        if (s.Contains("curseforge")) return "CurseForge";
        if (s.Contains("\\xboxgames\\")) return "Xbox";
        if (s.Contains("\\ea games\\") || s.Contains("\\origin games\\") || s.Contains("\\ea app\\")) return "EA";
        if (s.Contains("\\ubisoft")) return "Ubisoft";
        if (s.Contains("battle.net") || s.Contains("\\blizzard")) return "Battle.net";
        return null;
    }

    bool PlatOn(string n)
    {
        for (int i = 1; i < PlatNames.Length; i++) if (PlatNames[i] == n) return platOn[i];
        return true;
    }

    void CyclePlat(int dir)
    {
        var l = new List<string>();
        l.Add(null);
        var names = new List<string>();
        foreach (var a in apps) if (a.Plat != null && PlatOn(a.Plat) && !names.Contains(a.Plat)) names.Add(a.Plat);
        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        l.AddRange(names);
        int i = l.IndexOf(platF);
        if (i < 0) i = 0;
        int j = (i + dir + l.Count) % l.Count;
        if (j == i) { platF = l[j]; Relayout(); return; }
        platOld = platF ?? "Toutes"; platDir = dir; platT0 = Environment.TickCount;
        platF = l[j];
        platTimer.Start();
        Relayout();
    }

    static PointF[] StarPts(float cx, float cy, float R)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double a = -Math.PI / 2 + i * Math.PI / 5;
            float rr = (i % 2 == 0) ? R : R * 0.45f;
            pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
        }
        return pts;
    }

    void DrawStar(Graphics g, float cx, float cy, float R, Color c, bool fill)
    {
        var pts = StarPts(cx, cy, R);
        if (fill)
        {
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
            using (var pen = new Pen(Color.FromArgb(110, 60, 40, 0), 1f)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, pts); }
        }
        else
            using (var pen = new Pen(c, 1.7f)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, pts); }
    }

    // ================= startup with Windows / USB =================
    static bool ReadStartup()
    {
        if (Sim) return false;
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue("PLauncher") != null;
        }
        catch { return false; }
    }

    void SetStartup(bool on)
    {
        if (Sim) return;              // la simulation ne touche jamais au registre
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue("PLauncher", "\"" + Application.ExecutablePath + "\" /min");
                else k.DeleteValue("PLauncher", false);
            }
            startOn = on;
        }
        catch { }
    }

    public bool HasRemovable(int mask)
    {
        for (int i = 0; i < 26; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            try
            {
                var di = new DriveInfo(((char)('A' + i)).ToString() + ":\\");
                if (di.DriveType == DriveType.Removable) return true;
            }
            catch { }
        }
        return false;
    }

    // ================= settings extras =================
    void SetWheel(int delta)
    {
        setSy = Math.Max(0, Math.Min(setMax, setSy - delta / 3));
        LayoutSet();
        Invalidate(Rectangle.Inflate(rSet, 6, 6));
    }

    void DrawSettingsExtra(Graphics g, Rectangle P, int ix, int iw, int y0, Color gold, Color dk)
    {
        DrawSetV4(g, ix, iw, y0);
        bool dAv = false, dCl = false; DevSetRow(ref dAv, ref dCl);
        if (dAv) { Txt(g, "Mode classique (sans pouvoirs admin)", fN, cText, new RectangleF(ix, y0 + 1056, iw - 56, 26), sfLM); DrawMiniSw(g, rSwAdm, dCl); }
        Txt(g, "Mode sombre", fN, cText, new RectangleF(ix, y0 + 168, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwDark, dark);
        Txt(g, "Trier par temps de jeu", fN, cText, new RectangleF(ix, y0 + 206, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwSort, sortPlay);
        Txt(g, "Lancer avec Windows", fN, cText, new RectangleF(ix, y0 + 244, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwStart, startOn);
        Txt(g, "Ouvrir au branchement d'une clé USB", fN, cText, new RectangleF(ix, y0 + 282, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwUsb, usbWatch);
        Txt(g, "Suivi des performances", fN, cText, new RectangleF(ix, y0 + 320, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwPerf, perfOn);
        Txt(g, "Plateformes du défilement", fB, cText, new RectangleF(ix, y0 + 556, iw, 20), sfLM);
        for (int i = 1; i < PlatNames.Length; i++)
        {
            var r = rPlatChip[i];
            bool on = platOn[i];
            using (var p = RA(r, 10))
            {
                using (var b = new SolidBrush(on ? Color.FromArgb(60, gold) : Mix(cBar, tint, 0.06f))) g.FillPath(b, p);
                using (var pen = new Pen(on ? gold : cBorder, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, PlatNames[i], fS, on ? cText : cSub, r, sfCM);
        }
        using (var p = RA(rScanBtn, 12))
        using (var b = new SolidBrush(scanning ? Mix(cBar, tint, 0.12f) : gold)) g.FillPath(b, p);
        Txt(g, scanning ? "Recherche en cours…" : "Rechercher les jeux", fB, scanning ? cText : dk, rScanBtn, sfCM);
        if (scanMsg != null) Txt(g, scanMsg, fS, cSub, new RectangleF(ix, y0 + 752, iw, 16), sfLM);
        if (setMax > 0)
        {
            int th = Math.Max(24, (int)(P.Height * (float)P.Height / (P.Height + setMax)));
            int ty = P.Y + (int)((P.Height - th) * (float)setSy / setMax);
            using (var p = RA(new Rectangle(P.Right - 7, ty, 3, th), 1))
            using (var b = new SolidBrush(Mix(cBar, tint, 0.3f))) g.FillPath(b, p);
        }
    }

    bool ChipClick(Point pt)
    {
        for (int i = 1; i < PlatNames.Length; i++)
            if (rPlatChip[i].Contains(pt))
            {
                platOn[i] = !platOn[i];
                if (platF == PlatNames[i] && !platOn[i]) platF = null;
                Relayout();
                return true;
            }
        return false;
    }

    string PlatBits()
    {
        var sb = new StringBuilder();
        for (int i = 1; i < PlatNames.Length; i++) sb.Append(platOn[i] ? '1' : '0');
        return sb.ToString();
    }

    // ================= game detection =================
    Dictionary<string, bool> ExistingKeys()
    {
        var ex = new Dictionary<string, bool>();
        var all = new List<App>(apps);
        all.AddRange(bin);
        foreach (var a in all)
        {
            ex[a.Exe.ToLowerInvariant()] = true;
            ex["n:" + Norm(a.Label)] = true;
        }
        return ex;
    }

    void StartScan(bool auto)
    {
        if (scanning) return;
        scanning = true; scanAuto = auto;
        scanMsg = "Recherche en cours…";
        var ex = ExistingKeys();
        Invalidate();
        var th = new System.Threading.Thread(() =>
        {
            List<Cand> res;
            try { res = Scan(ex); } catch { res = new List<Cand>(); }
            try { BeginInvoke((Action)(() => ScanFinished(res))); } catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.SetApartmentState(System.Threading.ApartmentState.STA);
        th.Start();
    }

    void ScanFinished(List<Cand> res)
    {
        scanning = false;
        cands = res;
        scanMsg = res.Count == 0 ? "Aucun nouveau jeu trouvé" : res.Count + " jeu(x) trouvé(s)";
        if (res.Count > 0 || !scanAuto)
        {
            scanOpen = true; scanSy = 0;
            setOpen = false; rSet = Rectangle.Empty;
            binOpen = false; LayoutBinPop(); palGrp = null;
            CloseLink();
            if (hov != null) { hov.Shake = 0; Go(hov, 1f); hov = null; }
            LayoutScan();
        }
        Invalidate();
    }

    static string Norm(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in (s ?? ""))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    static string LinkPath(string pre, string id)
    {
        var sb = new StringBuilder();
        foreach (char c in id) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
        return Path.Combine(Path.Combine(dir, "links"), pre + "_" + sb + ".url");
    }

    static string RegStr(Microsoft.Win32.RegistryKey hive, string sub, string name)
    {
        try
        {
            using (var k = hive.OpenSubKey(sub))
            {
                if (k == null) return null;
                var v = k.GetValue(name);
                return v == null ? null : v.ToString();
            }
        }
        catch { return null; }
    }

    static string Rx1(string t, string pat)
    {
        var m = System.Text.RegularExpressions.Regex.Match(t, pat);
        return m.Success ? m.Groups[1].Value : null;
    }

    static string JStr(string t, string key)
    {
        string v = Rx1(t, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        return v == null ? null : v.Replace("\\\\", "\\").Replace("\\\"", "\"").Replace("\\/", "/");
    }

    List<Cand> Scan(Dictionary<string, bool> ex)
    {
        var res = new List<Cand>();
        var seen = new Dictionary<string, bool>();
        Action<Cand> add = c =>
        {
            if (c == null || string.IsNullOrEmpty(c.Name) || string.IsNullOrEmpty(c.Exe) || res.Count >= 500) return;
            c.Name = c.Name.Replace('|', ' ').Trim();
            if (c.Name.Length == 0) return;
            string k1 = c.Exe.ToLowerInvariant(), kn = "n:" + Norm(c.Name);
            if (ex.ContainsKey(k1) || seen.ContainsKey(k1) || ex.ContainsKey(kn) || seen.ContainsKey(kn)) return;
            if (c.IconExe != null && (ex.ContainsKey(c.IconExe.ToLowerInvariant()) || seen.ContainsKey(c.IconExe.ToLowerInvariant()))) return;
            seen[k1] = true; seen[kn] = true;
            if (c.IconExe != null) seen[c.IconExe.ToLowerInvariant()] = true;
            res.Add(c);
        };
        try { ScanSteam(add); } catch { }
        try { ScanEpic(add); } catch { }
        try { ScanGog(add); } catch { }
        try { ScanLaunchers(add); } catch { }
        try { ScanShortcuts(add); } catch { }
        try { ScanFolders(add); } catch { }
        res.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
        return res;
    }

    void ScanSteam(Action<Cand> add)
    {
        string sp = RegStr(Microsoft.Win32.Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        if (sp == null) sp = RegStr(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        if (sp == null) sp = RegStr(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
        if (sp == null) return;
        sp = sp.Replace('/', '\\');
        var libs = new List<string>();
        libs.Add(sp);
        string vdf = Path.Combine(sp, @"steamapps\libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
            {
                string lp = m.Groups[1].Value.Replace(@"\\", @"\");
                if (!libs.Contains(lp)) libs.Add(lp);
            }
        string steamExe = Path.Combine(sp, "steam.exe");
        foreach (var lib in libs)
        {
            string sa = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(sa)) continue;
            foreach (var f in Directory.GetFiles(sa, "appmanifest_*.acf"))
            {
                string t = File.ReadAllText(f);
                string id = Rx1(t, "\"appid\"\\s+\"(\\d+)\"");
                string name = Rx1(t, "\"name\"\\s+\"([^\"]*)\"");
                string inst = Rx1(t, "\"installdir\"\\s+\"([^\"]*)\"");
                string fl = Rx1(t, "\"StateFlags\"\\s+\"(\\d+)\"");
                int flags;
                if (id == null || name == null) continue;
                if (fl != null && int.TryParse(fl, out flags) && (flags & 4) == 0) continue;
                if (id == "228980" || name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                    name.IndexOf("Redistributable", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Dedicated Server", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var c = new Cand();
                c.Name = name.Replace("\\\"", "\"");
                c.Plat = "Steam";
                c.Url = "steam://rungameid/" + id;
                c.Exe = LinkPath("steam", id);
                c.IconExe = BestExe(Path.Combine(sa, "common\\" + (inst ?? "")), name);
                if (c.IconExe == null && File.Exists(steamExe)) c.IconExe = steamExe;
                add(c);
            }
        }
    }

    void ScanEpic(Action<Cand> add)
    {
        string md = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(md)) return;
        foreach (var f in Directory.GetFiles(md, "*.item"))
        {
            string t = File.ReadAllText(f);
            string name = JStr(t, "DisplayName"), app = JStr(t, "AppName"), loc = JStr(t, "InstallLocation"), exe = JStr(t, "LaunchExecutable");
            if (name == null || app == null || string.IsNullOrEmpty(exe)) continue;
            if (System.Text.RegularExpressions.Regex.IsMatch(t, "\"bIsIncompleteInstall\"\\s*:\\s*true")) continue;
            if (name.IndexOf("Epic Games Launcher", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            var c = new Cand();
            c.Name = name;
            c.Plat = "Epic Games";
            c.Url = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(app) + "?action=launch&silent=true";
            c.Exe = LinkPath("epic", app);
            string ie = loc == null ? null : Path.Combine(loc, exe);
            c.IconExe = (ie != null && File.Exists(ie)) ? ie : BestExe(loc, name);
            add(c);
        }
    }

    void ScanGog(Action<Cand> add)
    {
        string[] subs = { @"SOFTWARE\WOW6432Node\GOG.com\Games", @"SOFTWARE\GOG.com\Games" };
        foreach (var sub in subs)
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(sub))
            {
                if (k == null) continue;
                foreach (var n in k.GetSubKeyNames())
                    using (var g = k.OpenSubKey(n))
                    {
                        if (g == null) continue;
                        object nm = g.GetValue("gameName"), ex = g.GetValue("exe");
                        if (nm == null || ex == null || !File.Exists(ex.ToString())) continue;
                        var c = new Cand();
                        c.Name = nm.ToString(); c.Plat = "GOG"; c.Exe = ex.ToString();
                        add(c);
                    }
            }
        }
    }

    void ScanLaunchers(Action<Cand> add)
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[][] known =
        {
            new[] { "Minecraft Launcher", "Minecraft", pf86 + @"\Minecraft Launcher\MinecraftLauncher.exe" },
            new[] { "Minecraft Launcher", "Minecraft", pf + @"\Minecraft Launcher\MinecraftLauncher.exe" },
            new[] { "Minecraft Launcher", "Minecraft", la + @"\Programs\Minecraft Launcher\MinecraftLauncher.exe" },
            new[] { "CurseForge", "CurseForge", la + @"\Programs\CurseForge\CurseForge.exe" },
            new[] { "CurseForge", "CurseForge", pf + @"\CurseForge\CurseForge.exe" },
            new[] { "Prism Launcher", "Minecraft", la + @"\Programs\PrismLauncher\prismlauncher.exe" },
            new[] { "Battle.net", "Battle.net", pf86 + @"\Battle.net\Battle.net Launcher.exe" },
            new[] { "EA app", "EA", pf + @"\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe" },
            new[] { "Ubisoft Connect", "Ubisoft", pf86 + @"\Ubisoft\Ubisoft Game Launcher\UbisoftConnect.exe" },
            new[] { "Riot Client", "Autre", @"C:\Riot Games\Riot Client\RiotClientServices.exe" }
        };
        foreach (var k in known)
            if (File.Exists(k[2])) { var c = new Cand(); c.Name = k[0]; c.Plat = k[1]; c.Exe = k[2]; add(c); }
    }

    static readonly string[] KwNames = { "minecraft", "curseforge", "tlauncher", "prism launcher", "battle.net", "ea app", "ubisoft connect", "riot client", "roblox" };
    static readonly string[] GamePaths = { "\\steamapps\\common\\", "\\epic games\\", "\\gog", "\\xboxgames\\", "\\games\\", "\\jeux\\", "\\riot games\\", "\\origin games\\", "\\ea games\\", "\\ubisoft game launcher\\games\\" };

    void ScanShortcuts(Action<Cand> add)
    {
        var roots = new List<string>();
        roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
        roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));
        roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        int cnt = 0;
        foreach (var r in roots)
        {
            if (string.IsNullOrEmpty(r) || !Directory.Exists(r)) continue;
            string[] files;
            try { files = Directory.GetFiles(r, "*.lnk", SearchOption.AllDirectories); } catch { continue; }
            foreach (var f in files)
            {
                if (++cnt > 600) return;
                string name = Path.GetFileNameWithoutExtension(f);
                string ln = name.ToLowerInvariant();
                if (ln.Contains("uninstall") || ln.Contains("désinstall") || ln.Contains("readme") || ln.Contains("manual") ||
                    ln.Contains("website") || ln.Contains("site web") || ln.Contains("support")) continue;
                string il;
                string tg = ResolveLnk(f, out il);
                bool kw = false;
                foreach (var k in KwNames) if (ln.Contains(k)) { kw = true; break; }
                bool ok = kw;
                string tl = tg == null ? "" : tg.ToLowerInvariant();
                if (!ok && tl.EndsWith(".exe"))
                {
                    foreach (var gp in GamePaths) if (tl.Contains(gp)) { ok = true; break; }
                    if (!ok)
                    {
                        string td = Path.GetDirectoryName(tg);
                        if (td != null && !BadDir(Path.GetFileName(td)) && HasGameSignals(td)) ok = true;
                    }
                }
                if (!ok) continue;
                var c = new Cand();
                c.Name = name; c.Exe = f;
                c.Plat = GuessPlat(tg) ?? GuessPlat(name) ?? "PC";
                add(c);
            }
        }
    }

    static bool BadDir(string n)
    {
        n = (n ?? "").ToLowerInvariant();
        string[] bad = { "windows", "$recycle.bin", "system volume information", "programdata", "users", "microsoft", "common files",
                         "windowsapps", "intel", "nvidia", "nvidia corporation", "amd", "msbuild", "dotnet", "reference assemblies",
                         "windows defender", "internet explorer", "java", "steam", "temp", "recovery", "perflogs", "config.msi",
                         "$winreagent", "documents and settings", "modifiableapps", "uninstall information", "packages" };
        foreach (var b in bad) if (n == b) return true;
        return n.StartsWith("$");
    }

    static bool BadExe(string fn)
    {
        string[] bad = { "unins", "setup", "install", "redist", "crash", "report", "vcredist", "dxsetup", "dotnet", "prereq",
                         "easyanticheat", "benchmark", "updater", "uninst", "helper", "cefsub", "notification", "vc_", "directx", "oalinst", "physx" };
        foreach (var b in bad) if (fn.Contains(b)) return true;
        return false;
    }

    // picks the most plausible game executable of a folder (name match + size), without recursing deeply
    static string BestExe(string d, string name)
    {
        try
        {
            if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) return null;
            string best = null;
            double bs = -1;
            string nn = Norm(name);
            var dirs = new List<string>();
            dirs.Add(d);
            foreach (var s in Directory.GetDirectories(d))
            {
                string sn = Path.GetFileName(s).ToLowerInvariant();
                if (sn.StartsWith("bin") || sn == "game" || sn == "x64" || sn == "win64")
                {
                    dirs.Add(s);
                    try
                    {
                        foreach (var s2 in Directory.GetDirectories(s))
                            if (Path.GetFileName(s2).ToLowerInvariant().StartsWith("win")) dirs.Add(s2);
                    }
                    catch { }
                }
            }
            foreach (var dd in dirs)
                foreach (var f in Directory.GetFiles(dd, "*.exe"))
                {
                    string fn = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (BadExe(fn)) continue;
                    double sc = 0;
                    try { sc = Math.Min(60.0, new FileInfo(f).Length / 1048576.0); } catch { }
                    string nf = Norm(fn);
                    if (nf.Length > 2 && nn.Length > 2 && (nf == nn || nn.Contains(nf) || nf.Contains(nn))) sc += 100;
                    if (dd == d) sc += 5;
                    if (sc > bs) { bs = sc; best = f; }
                }
            return best;
        }
        catch { return null; }
    }

    // a folder looks like a game when it holds typical engine / store SDK files
    static bool HasGameSignals(string d)
    {
        try
        {
            int sc = 0;
            foreach (var f in Directory.GetFiles(d))
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                string x = Path.GetExtension(n);
                if (n == "steam_api.dll" || n == "steam_api64.dll" || n == "unityplayer.dll" || n == "gameassembly.dll" ||
                    n.StartsWith("unitycrashhandler") || n.StartsWith("galaxy") || n.StartsWith("eossdk") ||
                    n == "openvr_api.dll" || n == "discord_game_sdk.dll" || n == "data.win") sc += 2;
                else if (x == ".pak" || x == ".bsa" || x == ".wad" || x == ".vpk" || x == ".ba2" || x == ".pck" ||
                         n.StartsWith("fmod") || n.StartsWith("physx")) sc += 1;
                if (sc >= 2) return true;
            }
            bool eng = false, bin = false;
            foreach (var s in Directory.GetDirectories(d))
            {
                string n = Path.GetFileName(s).ToLowerInvariant();
                if (n.EndsWith("_data") || n == "easyanticheat" || n == "battleye" || n == "eos_anticheat") return true;
                if (n == "engine") eng = true;
                if (n == "binaries") bin = true;
            }
            return (eng && bin) || sc >= 2;
        }
        catch { return false; }
    }

    void TryGameDir(string d, Action<Cand> add, int depth, bool lib)
    {
        string name = Path.GetFileName(d);
        if (BadDir(name)) return;
        bool sig = HasGameSignals(d);
        string ex = (sig || lib) ? BestExe(d, name) : null;
        if (ex != null)
        {
            bool big = false;
            try { big = new FileInfo(ex).Length > 3 * 1048576; } catch { }
            if (sig || big)
            {
                var c = new Cand();
                c.Name = name; c.Exe = ex; c.Plat = GuessPlat(d) ?? "PC";
                add(c);
                return;
            }
        }
        if (lib && depth < 2)
            try { foreach (var s in Directory.GetDirectories(d)) TryGameDir(s, add, depth + 1, true); } catch { }
    }

    void ScanFolders(Action<Cand> add)
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string[] libNames = { "Games", "Jeux", "Game", "XboxGames", "GOG Games", "Epic Games", "Riot Games", "EA Games", "Origin Games", "Ubisoft", "SteamLibrary", "Games Library" };
        var libs = new List<string>();
        var general = new List<string>();
        foreach (var di in DriveInfo.GetDrives())
        {
            try
            {
                if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                string r = di.RootDirectory.FullName;
                foreach (var ln in libNames)
                {
                    string p = Path.Combine(r, ln);
                    if (Directory.Exists(p)) libs.Add(p);
                }
                general.Add(r);
            }
            catch { }
        }
        foreach (var root in new[] { pf, pf86 })
        {
            if (string.IsNullOrEmpty(root)) continue;
            general.Add(root);
            string[] sub = { "Epic Games", "EA Games", "Origin Games", @"Ubisoft\Ubisoft Game Launcher\games", @"GOG Galaxy\Games", "Games" };
            foreach (var s in sub)
            {
                string p = Path.Combine(root, s);
                if (Directory.Exists(p) && !libs.Contains(p)) libs.Add(p);
            }
        }
        foreach (var l in libs)
            try { foreach (var s in Directory.GetDirectories(l)) TryGameDir(s, add, 0, true); } catch { }
        foreach (var gdir in general)
            try { foreach (var s in Directory.GetDirectories(gdir)) TryGameDir(s, add, 2, false); } catch { }
    }

    // ----- results panel -----
    void LayoutScan()
    {
        if (!scanOpen) { rScan = Rectangle.Empty; return; }
        int w = Math.Min(460, VW - 2 * M), h = Math.Min(560, VH - 2 * M);
        w = Math.Max(w, 200); h = Math.Max(h, 220);
        rScan = new Rectangle(Math.Max(0, (VW - w) / 2), Math.Max(0, (VH - h) / 2), w, h);
        rScanList = new Rectangle(rScan.X + 10, rScan.Y + 58, w - 20, h - 58 - 62);
        scanMax = Math.Max(0, cands.Count * RowH - rScanList.Height);
        scanSy = Math.Max(0, Math.Min(scanMax, scanSy));
        int by = rScan.Bottom - 50;
        rScanClose = new Rectangle(rScan.Right - 16 - 80, by, 80, 36);
        rScanAdd = new Rectangle(rScanClose.X - 8 - 120, by, 120, 36);
        rScanAll = new Rectangle(rScan.X + 16, by, Math.Max(60, rScanAdd.X - 8 - rScan.X - 16), 36);
    }

    void ScanWheel(int delta)
    {
        scanSy = Math.Max(0, Math.Min(scanMax, scanSy - delta / 2));
        Invalidate(rScan);
    }

    int CheckedCount()
    {
        int n = 0;
        foreach (var c in cands) if (c.On) n++;
        return n;
    }

    void ScanClick(Point pt)
    {
        if (!rScan.Contains(pt)) { scanOpen = false; Invalidate(); return; }
        if (rScanClose.Contains(pt)) { scanOpen = false; Invalidate(); return; }
        if (rScanAdd.Contains(pt)) { if (CheckedCount() > 0) AddCands(); return; }
        if (rScanAll.Contains(pt))
        {
            bool to = CheckedCount() < cands.Count;
            foreach (var c in cands) c.On = to;
            Invalidate(rScan);
            return;
        }
        if (rScanList.Contains(pt))
        {
            int i = (pt.Y - rScanList.Y + scanSy) / RowH;
            if (i >= 0 && i < cands.Count) { cands[i].On = !cands[i].On; Invalidate(rScan); }
        }
    }

    void AddCands()
    {
        var added = new List<App>();
        foreach (var c in cands)
        {
            if (!c.On) continue;
            try
            {
                if (c.Url != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(c.Exe));
                    var sb = new StringBuilder();
                    sb.AppendLine("[InternetShortcut]");
                    sb.AppendLine("URL=" + c.Url);
                    if (c.IconExe != null) { sb.AppendLine("IconFile=" + c.IconExe); sb.AppendLine("IconIndex=0"); }
                    File.WriteAllText(c.Exe, sb.ToString());
                }
                var n = new App();
                n.Exe = c.Exe; n.Title = c.Name; n.Plat = c.Plat;
                n.Added = DateTime.UtcNow.Ticks; n.Group = 0;
                LoadImg(n);
                apps.Add(n);
                added.Add(n);
            }
            catch { }
        }
        scanOpen = false; cands.Clear();
        scanMsg = added.Count + " jeu(x) ajouté(s)";
        bool first = scanAuto;
        scanAuto = false;
        if (added.Count > 0) { BotEvent("add", added.Count); RankAll(); if (first) GoLibrary(); Relayout(); Save(); TriggerFx(added, new Point(VW / 2, VH / 2)); }
        else Invalidate();
    }

    void DrawScan(Graphics g)
    {
        if (!scanOpen || rScan.IsEmpty) return;
        using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(b, 0, 0, VW, VH);
        var P = rScan;
        using (var p = RA(P, 18))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, cands.Count == 0 ? "Détection des jeux" : "Jeux détectés (" + cands.Count + ")", fT, cText, new RectangleF(P.X + 18, P.Y + 14, P.Width - 36, 24), sfLM);
        Txt(g, cands.Count == 0 ? "Aucun nouveau jeu trouvé." : "Coche ceux à ajouter au launcher.", fN, cSub, new RectangleF(P.X + 18, P.Y + 36, P.Width - 36, 18), sfLM);
        var st = g.Save();
        g.SetClip(rScanList, CombineMode.Intersect);
        Color dk = Color.FromArgb(40, 30, 0);
        for (int i = 0; i < cands.Count; i++)
        {
            int y = rScanList.Y + i * RowH - scanSy;
            if (y + RowH < rScanList.Y || y > rScanList.Bottom) continue;
            var c = cands[i];
            if (i % 2 == 0)
                using (var b = new SolidBrush(Color.FromArgb(14, tint))) g.FillRectangle(b, rScanList.X, y, rScanList.Width, RowH);
            var cb = new Rectangle(rScanList.X + 8, y + 8, 18, 18);
            using (var p = RA(cb, 5))
            {
                using (var b = new SolidBrush(c.On ? Gold : Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
                if (!c.On) using (var pen = new Pen(cBorder, 1.2f)) g.DrawPath(pen, p);
            }
            if (c.On)
                using (var pen = new Pen(dk, 2.2f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[] { new PointF(cb.X + 4, cb.Y + 9.5f), new PointF(cb.X + 7.5f, cb.Y + 13), new PointF(cb.X + 14, cb.Y + 5.5f) });
                }
            Txt(g, c.Name, fN, cText, new RectangleF(cb.Right + 10, y, rScanList.Width - 150, RowH), sfLM);
            Txt(g, c.Plat ?? "", fS, cSub, new RectangleF(rScanList.Right - 120, y, 112, RowH), sfRM);
        }
        g.Restore(st);
        if (scanMax > 0)
        {
            int th = Math.Max(24, rScanList.Height * rScanList.Height / (rScanList.Height + scanMax));
            int ty = rScanList.Y + (int)((rScanList.Height - th) * (float)scanSy / scanMax);
            using (var p = RA(new Rectangle(rScanList.Right - 2, ty, 3, th), 1))
            using (var b = new SolidBrush(Mix(cBar, tint, 0.3f))) g.FillPath(b, p);
        }
        using (var p = RA(rScanAll, 12))
        using (var b = new SolidBrush(Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
        Txt(g, CheckedCount() < cands.Count ? "Tout cocher" : "Tout décocher", fN, cText, rScanAll, sfCM);
        int k = CheckedCount();
        using (var p = RA(rScanAdd, 12))
        using (var b = new SolidBrush(k > 0 ? Gold : Mix(cBar, tint, 0.12f))) g.FillPath(b, p);
        Txt(g, "Ajouter (" + k + ")", fB, k > 0 ? dk : cSub, rScanAdd, sfCM);
        using (var p = RA(rScanClose, 12))
        using (var b = new SolidBrush(Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
        Txt(g, "Fermer", fN, cText, rScanClose, sfCM);
    }

    // ================= performance monitor (only while a launched program runs) =================
    static double TotalRamMb()
    {
        try
        {
            var m = new MEMSTAT();
            m.dwLength = (uint)Marshal.SizeOf(typeof(MEMSTAT));
            if (GlobalMemoryStatusEx(ref m)) return m.ullTotalPhys / 1048576.0;
        }
        catch { }
        return 0;
    }

    void PerfStart(App a, Process p)
    {
        if (!perfOn || lite || p == null) return;
        try
        {
            var s = new PerfS();
            s.A = a; s.P = p;
            s.T0 = DateTime.UtcNow.Ticks;
            s.LastCpu = p.TotalProcessorTime;
            s.LastTick = s.T0;
            perfs.Add(s);
            perfShow = s;
            perfHide.Stop();
            if (!perfTimer.Enabled) perfTimer.Start();
            Invalidate(Rectangle.Inflate(RectPerf(), 8, 8));
        }
        catch { }
    }

    Dictionary<int, double> SampleGpu()
    {
        if (gpuState < 0) return null;
        try
        {
            if (gpuState == 0)
            {
                if (!PerformanceCounterCategory.Exists("GPU Engine")) { gpuState = -1; return null; }
                gpuState = 1;
            }
            var all = new PerformanceCounterCategory("GPU Engine").ReadCategory();
            var col = all["Utilization Percentage"];
            var cur = new Dictionary<string, CounterSample>();
            var res = new Dictionary<int, double>();
            bool first = gpuPrev.Count == 0;
            foreach (string inst in col.Keys)
            {
                var d = col[inst];
                cur[inst] = d.Sample;
                CounterSample pv;
                if (first || !gpuPrev.TryGetValue(inst, out pv)) continue;
                if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int pi = inst.IndexOf("pid_", StringComparison.Ordinal);
                if (pi < 0) continue;
                int pe = inst.IndexOf('_', pi + 4);
                int pid;
                if (pe < 0 || !int.TryParse(inst.Substring(pi + 4, pe - pi - 4), out pid)) continue;
                double v = CounterSampleCalculator.ComputeCounterValue(pv, d.Sample);
                double t;
                res.TryGetValue(pid, out t);
                res[pid] = t + v;
            }
            gpuPrev = cur;
            return first ? null : res;
        }
        catch { gpuState = -1; return null; }
    }

    void PerfTick(object o, EventArgs e)
    {
        double tot = TotalRamMb();
        var gpu = SampleGpu();
        foreach (var s in new List<PerfS>(perfs))
        {
            try
            {
                if (s.Done || s.P.HasExited) continue;
                s.P.Refresh();
                double ram = s.P.WorkingSet64 / 1048576.0;
                long now = DateTime.UtcNow.Ticks;
                var cpuT = s.P.TotalProcessorTime;
                double wall = Math.Max(0.001, (now - s.LastTick) / (double)TimeSpan.TicksPerSecond);
                double cpu = Math.Max(0.0, Math.Min(100.0, (cpuT - s.LastCpu).TotalSeconds / wall / cores * 100.0));
                s.LastCpu = cpuT; s.LastTick = now;
                double gv = -1;
                if (gpu != null)
                {
                    double v;
                    gv = gpu.TryGetValue(s.P.Id, out v) ? Math.Min(100.0, v) : 0.0;
                }
                s.CurRam = ram; s.CurCpu = cpu; s.CurGpu = gv; s.TotMb = tot;
                s.SRam += ram; s.SCpu += cpu; s.N++;
                if (gv >= 0) { s.SGpu += gv; s.NG++; }
                if (ram > s.RamPeak) s.RamPeak = ram;
            }
            catch { }
        }
        Invalidate(Rectangle.Inflate(RectPerf(), 8, 8));
    }

    static string Verdict(double ramPct, double ramMb, double cpu, double gpu, out int lvl)
    {
        if (ramMb >= 8000 || ramPct > 40 || cpu > 75 || gpu > 90) { lvl = 2; return "Consommation trop élevée"; }
        if (ramPct < 4 && cpu < 8 && gpu < 8) { lvl = 0; return "Logiciel léger"; }
        lvl = 1;
        return "Consommation bonne";
    }

    void PerfEnd(App a)
    {
        PerfS s = null;
        foreach (var x in perfs) if (x.A == a && !x.Done) { s = x; break; }
        if (s == null) return;
        s.Done = true;
        perfs.Remove(s);
        if (perfs.Count == 0) perfTimer.Stop();
        if (s.N > 0)
        {
            try
            {
                int lvl;
                double rp = s.TotMb > 0 ? s.SRam / s.N / s.TotMb * 100.0 : 0;
                string v = Verdict(rp, s.SRam / s.N, s.SCpu / s.N, s.NG > 0 ? s.SGpu / s.NG : -1, out lvl);
                long dur = (DateTime.UtcNow.Ticks - s.T0) / TimeSpan.TicksPerSecond;
                string line = a.Exe.Replace('|', ' ') + "|" + s.T0 + "|" + dur + "|" + (long)(s.SRam / s.N) + "|" + (long)s.RamPeak + "|" +
                              (long)(s.SCpu / s.N) + "|" + (s.NG > 0 ? ((long)(s.SGpu / s.NG)).ToString() : "-") + "|" + v;
                File.AppendAllText(perfFile, line + Environment.NewLine);
                var fi = new FileInfo(perfFile);
                if (fi.Length > 120000)
                {
                    var l = File.ReadAllLines(perfFile);
                    var keep = new List<string>();
                    for (int i = Math.Max(0, l.Length - 400); i < l.Length; i++) keep.Add(l[i]);
                    File.WriteAllLines(perfFile, keep.ToArray());
                }
            }
            catch { }
            perfShow = s;
            perfHide.Stop(); perfHide.Start();
        }
        else if (perfShow == s) perfShow = null;
        if (detailApp == a) { LoadPerfSum(a); Invalidate(rSide); }
        Invalidate(Rectangle.Inflate(RectPerf(), 8, 8));
    }

    Rectangle RectPerf() { return new Rectangle(Math.Max(M, VW - sideW - M - 280), Math.Max(M, VH - M - 96), 280, 96); }

    void DrawPerf(Graphics g)
    {
        var s = perfShow;
        if (s == null) return;
        var P = RectPerf();
        using (var p = RA(P, 14))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, s.A.Label + (s.Done ? "  •  session terminée" : ""), fB, cText, new RectangleF(P.X + 14, P.Y + 8, P.Width - 28, 20), sfLM);
        if (s.N == 0)
        {
            Txt(g, "Mesure en cours…", fN, cSub, new RectangleF(P.X + 14, P.Y + 34, P.Width - 28, 40), sfLM);
            return;
        }
        double ram = s.Done ? s.SRam / s.N : s.CurRam;
        double cpu = s.Done ? s.SCpu / s.N : s.CurCpu;
        double gpu = s.NG == 0 ? -1 : (s.Done ? s.SGpu / s.NG : s.CurGpu);
        string[] lab = { s.Done ? "RAM moy." : "RAM", s.Done ? "CPU moy." : "CPU", s.Done ? "GPU moy." : "GPU" };
        string[] val = { ram >= 1024 ? (ram / 1024).ToString("0.0") + " Go" : ((int)ram) + " Mo", ((int)cpu) + " %", gpu < 0 ? "n/d" : ((int)gpu) + " %" };
        float cw = (P.Width - 28) / 3f;
        for (int i = 0; i < 3; i++)
        {
            Txt(g, lab[i], fS, cSub, new RectangleF(P.X + 14 + i * cw, P.Y + 32, cw, 14), sfLM);
            Txt(g, val[i], fT, cText, new RectangleF(P.X + 14 + i * cw, P.Y + 44, cw, 22), sfLM);
        }
        int lvl;
        double rp = s.TotMb > 0 ? s.SRam / s.N / s.TotMb * 100.0 : 0;
        string v = Verdict(rp, s.SRam / s.N, s.SCpu / s.N, s.NG > 0 ? s.SGpu / s.NG : -1, out lvl);
        Color vc = lvl == 2 ? Color.FromArgb(226, 100, 100) : (lvl == 0 ? Color.FromArgb(90, 200, 230) : Color.FromArgb(60, 200, 110));
        Txt(g, v, fB, vc, new RectangleF(P.X + 14, P.Y + 70, P.Width - 28, 20), sfLM);
    }


    void ShowPerfHistory(App a)
    {
        var rows = new List<string[]>();
        try
        {
            if (File.Exists(perfFile))
                foreach (var l in File.ReadAllLines(perfFile))
                {
                    var p = l.Split('|');
                    if (p.Length >= 8 && string.Equals(p[0], a.Exe.Replace('|', ' '), StringComparison.OrdinalIgnoreCase)) rows.Add(p);
                }
        }
        catch { }
        if (rows.Count == 0)
        {
            Lang.Show("Aucune session enregistrée pour « " + a.Label + " ».\n\nLe suivi (paramètres → Suivi des performances) mesure les programmes lancés depuis PLauncher. " +
                            "Les jeux lancés via Steam ou Epic ne sont pas suivis.", "PLauncher", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var f = new Form();
        f.Text = Lang.T("Historique — ") + a.Label;
        f.StartPosition = FormStartPosition.CenterParent;
        f.ClientSize = new Size((int)(700 * ds), (int)(340 * ds));
        try { f.Icon = FindForm().Icon; } catch { }
        var lv = new ListView();
        lv.Dock = DockStyle.Fill; lv.View = View.Details; lv.FullRowSelect = true; lv.GridLines = true;
        string[] cols = { "Date", "Durée", "RAM moy.", "RAM max", "CPU moy.", "GPU moy.", "Verdict" };
        int[] ws = { 120, 80, 80, 80, 80, 80, 200 };
        for (int i = 0; i < cols.Length; i++) lv.Columns.Add(Lang.T(cols[i]), (int)(ws[i] * ds));
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            var r = rows[i];
            long t0, dur, ram, rmax, cpu;
            long.TryParse(r[1], out t0); long.TryParse(r[2], out dur); long.TryParse(r[3], out ram);
            long.TryParse(r[4], out rmax); long.TryParse(r[5], out cpu);
            var it = new ListViewItem(new DateTime(t0, DateTimeKind.Utc).ToLocalTime().ToString("g"));
            it.SubItems.Add(Dur(dur));
            it.SubItems.Add(ram + " Mo");
            it.SubItems.Add(rmax + " Mo");
            it.SubItems.Add(cpu + " %");
            it.SubItems.Add(r[6] == "-" ? Lang.T("n/d") : r[6] + " %");
            it.SubItems.Add(Lang.T(r[7]));
            lv.Items.Add(it);
        }
        f.Controls.Add(lv);
        f.ShowDialog(FindForm());
        f.Dispose();
    }
}

partial class Canvas
{
    static readonly string bgPath = Path.Combine(dir, "bg.jpg");
    Image bgSrc;
    Bitmap bgCache;
    Size bgCacheSz;
    Rectangle rBgBtn;
    bool bgHot;

    void LoadBg()
    {
        try
        {
            if (File.Exists(bgPath))
                using (var s = File.OpenRead(bgPath))
                using (var t = new Bitmap(s)) bgSrc = new Bitmap(t);
        }
        catch { }
    }

    void SetBg(string f)
    {
        try
        {
            Bitmap src;
            using (var s = File.OpenRead(f))
            using (var t = new Bitmap(s)) src = new Bitmap(t);
            // keep it light: at most 1920 px wide
            double k = Math.Min(1.0, 1920.0 / src.Width);
            var bmp = new Bitmap(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)));
            using (var gr = Graphics.FromImage(bmp))
            {
                gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gr.DrawImage(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
            }
            src.Dispose();
            var enc = ImageCodecInfo.GetImageEncoders();
            ImageCodecInfo jpg = null;
            foreach (var c in enc) if (c.MimeType == "image/jpeg") jpg = c;
            using (var ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                if (jpg != null) bmp.Save(bgPath, jpg, ep); else bmp.Save(bgPath, ImageFormat.Jpeg);
            }
            if (bgSrc != null) bgSrc.Dispose();
            bgSrc = bmp;
            BuildBgCache();
            BotEvent("custom", 1);
            Invalidate();
        }
        catch { }
    }

    void RemoveBg()
    {
        try { File.Delete(bgPath); } catch { }
        if (bgSrc != null) { bgSrc.Dispose(); bgSrc = null; }
        if (bgCache != null) { bgCache.Dispose(); bgCache = null; }
        bgCacheSz = Size.Empty;
        Invalidate();
    }

    void PickBg()
    {
        using (var d = new OpenFileDialog())
        {
            d.Filter = ImgFilter();
            d.Title = Lang.T("Image de fond");
            if (d.ShowDialog() == DialogResult.OK) SetBg(d.FileName);
        }
    }

    void BgMenu()
    {
        var m = new ContextMenuStrip();
        m.Items.Add("Choisir une image de fond…", null, (s, x) => PickBg());
        if (bgSrc != null) m.Items.Add("Retirer l'image de fond", null, (s, x) => RemoveBg());
        m.Show(this, new Point((int)(rBgBtn.X * ds), (int)(rBgBtn.Bottom * ds) + 4));
    }

    // image scaled once to the content area (cover), so painting is a single 1:1 blit
    void BuildBgCache()
    {
        if (bgSrc == null) return;
        int w = VW - sideW, h = VH - navH;
        if (w < 10 || h < 10) return;
        if (bgCache != null && bgCacheSz.Width == w && bgCacheSz.Height == h) return;
        if (bgCache != null) bgCache.Dispose();
        bgCache = new Bitmap(w, h);
        bgCacheSz = new Size(w, h);
        double sc = Math.Max(w / (double)bgSrc.Width, h / (double)bgSrc.Height);
        int sw = (int)Math.Round(w / sc), sh = (int)Math.Round(h / sc);
        using (var g = Graphics.FromImage(bgCache))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(bgSrc, new Rectangle(0, 0, w, h),
                        new Rectangle((bgSrc.Width - sw) / 2, (bgSrc.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel);
        }
    }

    void DrawBg(Graphics g, Rectangle clip)
    {
        if (bgCache == null) return;
        var area = new Rectangle(0, navH, bgCacheSz.Width, bgCacheSz.Height);
        if (!area.IntersectsWith(clip)) return;
        g.DrawImage(bgCache, area.X, area.Y, area.Width, area.Height);
        using (var b = new SolidBrush(dark ? Color.FromArgb(150, 12, 12, 12) : Color.FromArgb(170, 255, 255, 255))) g.FillRectangle(b, area);
    }

    void DrawBgBtn(Graphics g)
    {
        if (rBgBtn.IsEmpty) return;
        bool on = btnHover == 14 || bgHot;
        using (var p = RA(rBgBtn, 4))
        {
            using (var b = new SolidBrush(on ? Color.FromArgb(60, Gold) : Color.FromArgb(bgSrc != null ? 215 : 255, cBar))) g.FillPath(b, p);
            using (var pen = new Pen(on || bgSrc != null ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        Color c = on || bgSrc != null ? Gold : cSub;
        float cx = rBgBtn.X + rBgBtn.Width / 2f, cy = rBgBtn.Y + rBgBtn.Height / 2f;
        using (var pen = new Pen(c, 1.6f))
        {
            pen.LineJoin = LineJoin.Round;
            g.DrawRectangle(pen, cx - 9, cy - 7, 18, 14);
            g.DrawLines(pen, new PointF[] { new PointF(cx - 9, cy + 5), new PointF(cx - 3, cy - 1), new PointF(cx + 1, cy + 3), new PointF(cx + 4, cy), new PointF(cx + 9, cy + 5) });
        }
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx + 3, cy - 5, 4, 4);
    }
}

class HomeSec
{
    public string Title;
    public int Y;
}

class PlatCard
{
    public string Name;
    public Rectangle R;
    public List<App> Apps = new List<App>();
    public long Last, Sec;
    public int Favs;
    public bool IsTag;
}

partial class Canvas
{
    const int ML = 24;
    int tab, navH = 56, sideW, sideSy, sideMax, visCount;
    Rectangle rSide, rTabHome, rTabLib, rLogo, rAvatar, rFilter, rSwDark, sArt;
    int sTitleY, sPlayY, sStatsY, sVerdictY;
    List<HomeSec> homeSecs = new List<HomeSec>();
    List<PlatCard> homePlats = new List<PlatCard>();
    PlatCard hovPlat;
    Font fH, fM;
    Color cField;

    // profile
    static readonly string avatarPath = Path.Combine(dir, "avatar.png");
    Image avatar;
    bool profOpen, avHot;
    long created;
    Rectangle rProf;
    double pTotal, pDaily, pRam, pCpu, pGpu = -1;
    int pGames, pFavN, pSess;
    List<App> pTop = new List<App>(), pFavs = new List<App>();

    void InitFonts()
    {
        fH = new Font(fam, 22f, FontStyle.Bold, GraphicsUnit.Pixel);
        fM = new Font(fam, 18f, FontStyle.Bold, GraphicsUnit.Pixel);
        try
        {
            if (File.Exists(avatarPath))
                using (var s = File.OpenRead(avatarPath))
                using (var t = new Bitmap(s)) avatar = new Bitmap(t);
        }
        catch { }
    }

    // ================= helpers =================
    App LastPlayed()
    {
        App best = null;
        foreach (var a in apps) if (best == null || a.LastRun > best.LastRun) best = a;
        return best;
    }

    void SetSel(App a)
    {
        if (detailApp == a) return;
        detailApp = a;
        sideSy = 0;
        if (a != null) { EnsureInfo(a); LoadPerfSum(a); }
        numT = 0f; Kick();
        Invalidate(rSide);
    }

    void ShowDetail(App a) { SetSel(a); }

    void SetTab(int t)
    {
        if (olGate && t != 2) return;
        if (tab == t) return;
        UiSlideStart(t > tab ? 1 : -1);
        tab = t; sy = 0; hovPlat = null;
        TabChanged();
        Relayout();
    }

    void GoLibrary()
    {
        if (Filtering())
        {
            favOnly = false; platF = null; tagF = null;
            if (srchBox != null && srchBox.Text.Length > 0) srchBox.Text = "";
        }
        SetTab(1);
    }

    void OpenPlat(PlatCard c)
    {
        if (c.Name != null && c.Name.StartsWith("@")) { OpenFeature(c.Name.Substring(1)); return; }
        favOnly = false;
        if (srchBox != null && srchBox.Text.Length > 0) srchBox.Text = "";
        if (c.IsTag) { platF = null; tagF = c.Name; }
        else { tagF = null; platF = c.Name == "*" ? null : c.Name; }
        tab = 1; sy = 0; hovPlat = null;
        Relayout();
    }

    PlatCard HitPlat(Point p)
    {
        if (tab != 0) return null;
        if (scroll && !rView.Contains(p)) return null;
        var q = new Point(p.X, p.Y + sy);
        foreach (var c in homePlats) if (c.R.Contains(q)) return c;
        return null;
    }

    Rectangle CheckRect(App a) { return new Rectangle(a.Rect.X + 11, a.Rect.Y + 5, 22, 22); }

    bool SideHot(Point pt)
    {
        return tab < 2 && detailApp != null && rSide.Contains(pt) &&
               (rDetPlay.Contains(pt) || rDetFav.Contains(pt) || rDetPlL.Contains(pt) || rDetPlR.Contains(pt) || SideExtraHot(pt));
    }

    static string DisplayPlat(string n)
    {
        if (n == "*") return "Tous les jeux";
        if (n == "-") return "Sans plateforme";
        return n;
    }

    static Color PlatCol(string n)
    {
        switch (n)
        {
            case "Steam": return Color.FromArgb(27, 70, 110);
            case "Epic Games": return Color.FromArgb(62, 62, 70);
            case "GOG": return Color.FromArgb(110, 50, 140);
            case "Minecraft": return Color.FromArgb(70, 120, 50);
            case "CurseForge": return Color.FromArgb(190, 80, 30);
            case "Xbox": return Color.FromArgb(16, 110, 16);
            case "EA": return Color.FromArgb(180, 50, 60);
            case "Ubisoft": return Color.FromArgb(20, 90, 200);
            case "Battle.net": return Color.FromArgb(0, 120, 190);
            case "PC": return Color.FromArgb(80, 80, 110);
            default: return Color.FromArgb(90, 90, 90);
        }
    }

    static string Hours(double sec) { return (sec / 3600.0).ToString("0.#") + " h"; }

    // ================= layout =================
    void Relayout()
    {
        tagCache = null;
        if (detailApp != null && !apps.Contains(detailApp)) detailApp = null;
        if (detailApp == null && apps.Count > 0) SetSel(LastPlayed());
        palGrp = null;
        int W = VW, H = VH;
        sideW = lite ? 0 : Math.Max(240, Math.Min(360, (int)(W * 0.32f)));
        rMenu = new Rectangle(0, 0, W, navH);
        rSide = new Rectangle(W - sideW, navH, sideW, Math.Max(0, H - navH));
        int mainW = W - sideW;
        int availW = Math.Max(10, mainW - 2 * ML);
        int bsz = 40, y = (navH - BtnH) / 2;
        rGear = new Rectangle(W - 14 - bsz, y, bsz, BtnH);
        rAvatar = new Rectangle(rGear.X - 10 - 34, (navH - 34) / 2, 34, 34);
        rBin = new Rectangle(rAvatar.X - 12 - 44, y, 44, BtnH);
        rLink = new Rectangle(rBin.X - 4 - bsz, y, bsz, BtnH);
        rRoul = new Rectangle(rLink.X - 4 - bsz, y, bsz, BtnH);
        rHub = new Rectangle(rRoul.X - 4 - bsz, y, bsz, BtnH);
        if (lite)
        {
            rAvatar = Rectangle.Empty; rLink = Rectangle.Empty; rRoul = Rectangle.Empty; rHub = Rectangle.Empty;
            rBin = new Rectangle(rGear.X - 8 - 44, y, 44, BtnH);
        }
        // mode Online : espace à part, seules les réglages restent
        if (tab == 2 && !lite) { rAvatar = Rectangle.Empty; rLink = Rectangle.Empty; rRoul = Rectangle.Empty; rHub = Rectangle.Empty; rBin = Rectangle.Empty; }
        rDark = Rectangle.Empty; rInfo = Rectangle.Empty; rDel = Rectangle.Empty; rPanel = Rectangle.Empty;
        LayoutNav();

        int top;
        if (tab == 1 && !lite)
        {
            int fy = navH + 16;
            rFavF = new Rectangle(ML, fy, 108, 30);
            rPlatF = new Rectangle(rFavF.Right + 10, fy, 180, 30);
            rPlatL = new Rectangle(rPlatF.X, fy, 28, 30);
            rPlatR = new Rectangle(rPlatF.Right - 28, fy, 28, 30);
            bool hasTags = UsedTags().Count > 0 || tagF != null;
            bool two = hasTags && availW < 600;
            if (!hasTags) { rTagF = Rectangle.Empty; rTagL = Rectangle.Empty; rTagR = Rectangle.Empty; }
            else
            {
                rTagF = two ? new Rectangle(ML, fy + 38, 190, 30) : new Rectangle(rPlatF.Right + 10, fy, 190, 30);
                rTagL = new Rectangle(rTagF.X, rTagF.Y, 28, 30);
                rTagR = new Rectangle(rTagF.Right - 28, rTagF.Y, 28, 30);
            }
            rFilter = new Rectangle(ML - 6, fy - 6, availW + 12, two ? 80 : 42);
            top = fy + 30 + 16 + (two ? 38 : 0);
        }
        else
        {
            rFavF = Rectangle.Empty; rPlatF = Rectangle.Empty; rPlatL = Rectangle.Empty; rPlatR = Rectangle.Empty; rFilter = Rectangle.Empty;
            rTagF = Rectangle.Empty; rTagL = Rectangle.Empty; rTagR = Rectangle.Empty;
            top = navH + 10;
        }
        cols = Math.Max(1, (availW - 2 * Pad) / CW);
        foreach (var gp in groups)
        {
            foreach (var p in gp.Paths) p.Dispose();
            gp.Paths.Clear();
        }
        visCount = 0;
        int totalH = tab >= 2 ? 0 : (tab == 1 ? LayoutLibrary(top, availW) : LayoutHome(top, availW));
        int avail = H - top - M;
        scroll = totalH > avail && avail > 80;
        maxSy = scroll ? totalH - avail : 0;
        sy = Math.Max(0, Math.Min(sy, maxSy));
        rView = scroll ? new Rectangle(0, top, mainW, avail) : Rectangle.Empty;
        rBgBtn = new Rectangle(mainW - ML - 34, navH + 16, 34, 30);
        if (tab >= 2 || lite) rBgBtn = Rectangle.Empty;
        BuildBgCache();
        SideLayout();
        if (binOpen && !TrashOn()) binOpen = false;
        LayoutBinPop();
        LayoutSet();
        LayoutLink();
        LayoutProf();
        LayoutHub();
        LayoutChat();
        PollCtl();
        Invalidate();
    }

    void LayoutNav()
    {
        rLogo = new Rectangle(18, (navH - 28) / 2, 28, 28);
        rTabHome = new Rectangle(58, 0, 86, navH);
        rTabLib = new Rectangle(rTabHome.Right, 0, 128, navH);
        rTabInp = new Rectangle(rTabLib.Right, 0, 86, navH);
        rTabMsg = new Rectangle(rTabInp.Right, 0, 116, navH);
        if (lite) { rTabHome = Rectangle.Empty; rTabLib = Rectangle.Empty; rTabMsg = Rectangle.Empty; rTabInp = Rectangle.Empty; }
        int sx = lite ? rLogo.Right + 14 : rTabMsg.Right + 16;
        rBotBar = Rectangle.Empty;
        int sw = Math.Max(110, Math.Min(460, (lite ? rBin.X : rHub.X) - 16 - sx));
        rSrchField = new Rectangle(sx, (navH - 34) / 2, sw, 34);
        rSearch = rSrchField;
        if (srchBox != null)
        {
            srchBox.Left = (int)((rSrchField.X + 12) * ds);
            srchBox.Width = (int)Math.Max(10, (rSrchField.Width - 46) * ds);
            srchBox.Top = (int)(rSrchField.Y * ds + (rSrchField.Height * ds - srchBox.Height) / 2f);
        }
    }

    int LayoutLibrary(int top, int availW)
    {
        int cx = ML, cy = top, rowH = 0;
        foreach (var gp in groups)
        {
            var list = new List<App>();
            foreach (var a in apps) if (a.Group == gp.Id) { if (Vis(a)) list.Add(a); else a.Rect = Rectangle.Empty; }
            if (sortPlay) SortPlay(list);
            if (list.Count == 0 && gp.Id != 0 && Filtering())
            {
                gp.Count = 0; gp.Bounds = new Rectangle(-10000, -10000, 0, 0); gp.Brush = gp.Bounds;
                continue;
            }
            int n = list.Count;
            visCount += n;
            gp.Count = n;
            int rows = n == 0 ? 0 : (n + cols - 1) / cols;
            int bh = n == 0 ? 100 : rows * CH + 2 * Pad;
            int bwid = n == 0 ? Math.Max(80, Math.Min(availW, 260)) : Math.Min(n, cols) * CW + 2 * Pad;
            if (cx > ML && cx + bwid > ML + availW) { cx = ML; cy += rowH + 14; rowH = 0; }
            int ox = cx, oy = cy;
            for (int i = 0; i < n; i++)
                list[i].Rect = new Rectangle(ox + Pad + (i % cols) * CW, oy + Pad + (i / cols) * CH, CW, CH);
            if (n == 0) gp.Paths.Add(RA(new Rectangle(ox, oy, bwid, bh), BR));
            else
            {
                for (int k = 0; k < rows; k++)
                {
                    int cnt = k < rows - 1 ? cols : n - cols * (rows - 1);
                    int nxt = k < rows - 1 ? (k + 1 < rows - 1 ? cols : n - cols * (rows - 1)) : 0;
                    int y0 = k == 0 ? oy : oy + Pad + k * CH;
                    int y1 = k == rows - 1 ? oy + Pad + (k + 1) * CH + Pad : oy + Pad + (k + 1) * CH + 2;
                    var rc = new Rectangle(ox, y0, cnt * CW + 2 * Pad, y1 - y0);
                    gp.Paths.Add(RR(rc, BR, k == 0, k == 0, k == rows - 1 || nxt < cnt, k == rows - 1));
                }
            }
            gp.Bounds = new Rectangle(ox, oy, bwid, bh);
            gp.Brush = new Rectangle(ox + bwid - 36, oy + 6, 22, 22);
            cx += bwid + 14;
            rowH = Math.Max(rowH, bh);
        }
        return cy + rowH - top + 8;
    }

    static void StatCard(PlatCard c)
    {
        c.Apps.Sort(delegate(App x, App y)
        {
            int r = y.PlaySec.CompareTo(x.PlaySec);
            if (r == 0) r = y.Launches.CompareTo(x.Launches);
            return r;
        });
        foreach (var a in c.Apps)
        {
            if (a.LastRun > c.Last) c.Last = a.LastRun;
            if (a.Fav) c.Favs++;
            c.Sec += a.PlaySec;
        }
    }

    int LayoutHome(int top, int availW)
    {
        foreach (var gp in groups)
        {
            gp.Count = 0; gp.Bounds = new Rectangle(-10000, -10000, 0, 0); gp.Brush = gp.Bounds;
        }
        foreach (var a in apps) a.Rect = Rectangle.Empty;
        homeSecs.Clear(); homePlats.Clear();
        int y = top + 6;
        if (OlOn)
        {
            var hc = new HomeSec(); hc.Title = "Communauté"; hc.Y = y; homeSecs.Add(hc);
            y += 44;
            int fw = Math.Max(260, Math.Min(560, (availW - 20) / 2));
            bool stack = availW < 2 * 260 + 20;
            if (stack) fw = Math.Min(560, availW);
            var fs1 = new PlatCard(); fs1.Name = "@speedrun"; fs1.R = new Rectangle(ML, y, fw, 124);
            var fs2 = new PlatCard(); fs2.Name = "@mods";
            fs2.R = stack ? new Rectangle(ML, y + 124 + 14, fw, 124) : new Rectangle(ML + fw + 20, y, fw, 124);
            homePlats.Add(fs1); homePlats.Add(fs2);
            y += (stack ? 124 * 2 + 14 : 124) + 22;
        }
        if (apps.Count == 0) return y - top + 240;

        const int cw = 150, gap = 20;
        var map = new Dictionary<string, PlatCard>();
        var all = new PlatCard();
        all.Name = "*";
        foreach (var a in apps)
        {
            string k = a.Plat ?? "-";
            PlatCard c;
            if (!map.TryGetValue(k, out c)) { c = new PlatCard(); c.Name = k; map[k] = c; }
            c.Apps.Add(a);
            all.Apps.Add(a);
        }
        var list = new List<PlatCard>(map.Values);
        foreach (var c in list) StatCard(c);
        StatCard(all);
        list.Sort(delegate(PlatCard p, PlatCard q)
        {
            int r = q.Last.CompareTo(p.Last);
            if (r == 0) r = q.Favs.CompareTo(p.Favs);
            if (r == 0) r = q.Apps.Count.CompareTo(p.Apps.Count);
            return r;
        });
        list.Insert(0, all);

        var h1 = new HomeSec();
        h1.Title = "Plateformes"; h1.Y = y;
        homeSecs.Add(h1);
        y += 44;
        int perRow = Math.Max(1, (availW + gap) / (cw + gap));
        for (int i = 0; i < list.Count; i++)
        {
            list[i].R = new Rectangle(ML + (i % perRow) * (cw + gap), y + (i / perRow) * (cw + 62), cw, cw + 52);
            homePlats.Add(list[i]);
        }
        int prow = (list.Count + perRow - 1) / perRow;
        y += prow * (cw + 62) + 14;
        y = HomeCollections(y, cw, gap, perRow);

        int n2 = Math.Max(1, Math.Min(8, availW / CW));
        var used = new Dictionary<App, bool>();
        var recent = new List<App>();
        foreach (var a in apps) if (a.LastRun > 0) recent.Add(a);
        recent.Sort((p, q) => q.LastRun.CompareTo(p.LastRun));
        var favs = new List<App>();
        foreach (var a in apps) if (a.Fav) favs.Add(a);
        favs.Sort((p, q) => q.LastRun.CompareTo(p.LastRun));
        var topp = new List<App>();
        foreach (var a in apps) if (a.PlaySec > 0) topp.Add(a);
        topp.Sort((p, q) => q.PlaySec.CompareTo(p.PlaySec));
        string[] titles = { "Récemment joués", "Favoris", "Les plus joués" };
        var rowsL = new List<List<App>>();
        rowsL.Add(recent); rowsL.Add(favs); rowsL.Add(topp);
        for (int r = 0; r < 3; r++)
        {
            var take = new List<App>();
            foreach (var a in rowsL[r])
            {
                if (take.Count >= n2) break;
                if (used.ContainsKey(a)) continue;
                take.Add(a);
                used[a] = true;
            }
            if (take.Count == 0) continue;
            var hs = new HomeSec();
            hs.Title = titles[r]; hs.Y = y;
            homeSecs.Add(hs);
            y += 44;
            for (int i = 0; i < take.Count; i++) take[i].Rect = new Rectangle(ML + i * CW, y, CW, CH);
            y += CH + 18;
        }
        return y - top + 10;
    }

    // ================= nav bar =================
    void DrawMenu(Graphics g)
    {
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, rMenu);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, 0, rMenu.Bottom - 1, rMenu.Right, rMenu.Bottom - 1);
        if (logo != null) g.DrawImage(logo, rLogo);
        if (olGate)
        {
            olChipHits.Clear();
            Txt(g, "Bienvenue sur PLauncher", fT, Gold, new RectangleF(rLogo.Right + 14, 0, 420, navH), sfLM);
            return;
        }
        if (lite)
        {
            DrawSearch(g);
            DrawTrashBtn(g);
            if (btnHover == 5 || setOpen)
                using (var p = RA(rGear, 4))
                using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
            DrawGear(g, rGear.X + rGear.Width / 2f, rGear.Y + rGear.Height / 2f, setOpen ? Gold : cSub);
            return;
        }
        DrawTab(g, rTabHome, "Accueil", tab == 0, btnHover == 11);
        DrawTab(g, rTabLib, "Bibliothèque", tab == 1, btnHover == 12);
        DrawTab(g, rTabInp, "Input", tab == 3, btnHover == 20);
        DrawOnlineTab(g);
        DrawMsgBadge(g);
        if (tab == 2)
        {
            OlChips(g);
            if (btnHover == 5 || setOpen)
                using (var p = RA(rGear, 4))
                using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
            DrawGear(g, rGear.X + rGear.Width / 2f, rGear.Y + rGear.Height / 2f, setOpen ? Gold : cSub);
            return;
        }
        DrawBotBar(g);
        if (tab < 2) DrawSearch(g);
        DrawTrashBtn(g);
        DrawRoul(g);
        DrawHubBtn(g);
        if (btnHover == 7 || linkOpen)
            using (var p = RA(rLink, 4))
            using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
        DrawGlobe(g, rLink.X + rLink.Width / 2f, rLink.Y + rLink.Height / 2f, linkOpen ? Gold : cSub);
        DrawAvatar(g, rAvatar);
        using (var pen = new Pen(btnHover == 13 || profOpen || avHot ? Gold : Color.FromArgb(70, tint), btnHover == 13 || profOpen || avHot ? 2f : 1f))
            g.DrawEllipse(pen, rAvatar.X, rAvatar.Y, rAvatar.Width - 1, rAvatar.Height - 1);
        if (btnHover == 5 || setOpen)
            using (var p = RA(rGear, 4))
            using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
        DrawGear(g, rGear.X + rGear.Width / 2f, rGear.Y + rGear.Height / 2f, setOpen ? Gold : cSub);
    }

    // onglet Online : cadre bleu nuit, écriture dorée (style du logo)
    void DrawOnlineTab(Graphics g)
    {
        var r = Rectangle.Inflate(rTabMsg, -4, 0); r.Y = 9; r.Height = navH - 18;
        bool on = tab == 2, hot = btnHover == 19;
        using (var p = RA(r, 8))
        {
            using (var b = new SolidBrush(Color.FromArgb(on ? 26 : 18, on ? 40 : 30, on ? 100 : 78))) g.FillPath(b, p);
            if (hot && !on) using (var b = new SolidBrush(Color.FromArgb(24, Gold))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(on ? 255 : 130, Gold), on ? 1.6f : 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Online", fT, Gold, r, sfCM);
    }

    void DrawTab(Graphics g, Rectangle r, string text, bool on, bool hot)
    {
        Txt(g, text, fT, on || hot ? cText : cSub, r, sfCM);
        if (on)
        {
            var sz = Lang.MS(g, text, fT);
            using (var b = new SolidBrush(Gold)) g.FillRectangle(b, r.X + (r.Width - sz.Width) / 2f + 2, r.Bottom - 3, Math.Max(10f, sz.Width - 4), 3);
        }
    }

    void DrawAvatar(Graphics g, Rectangle r)
    {
        Image oa = OlOn && OlLogged ? OlAvatarOf(OlPseudo) : null;
        if (oa != null)
        {
            var sto = g.Save();
            using (var gpo = new GraphicsPath())
            {
                gpo.AddEllipse(r);
                g.SetClip(gpo, CombineMode.Intersect);
            }
            g.DrawImage(oa, r);
            g.Restore(sto);
            return;
        }
        if (avatar != null)
        {
            var st = g.Save();
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(r);
                g.SetClip(gp, CombineMode.Intersect);
            }
            g.DrawImage(avFr != null ? avFr[avFi % avFr.Length] : avatar, r);
            g.Restore(st);
        }
        else
        {
            using (var b = new SolidBrush(Gold)) g.FillEllipse(b, r);
            string u = ProfName();
            Txt(g, string.IsNullOrEmpty(u) ? "?" : u.Substring(0, 1).ToUpperInvariant(), fB, Color.FromArgb(40, 30, 0), r, sfCM);
        }
    }

    void DrawSearch(Graphics g)
    {
        using (var p = RA(rSrchField, 4))
        {
            using (var b = new SolidBrush(cField)) g.FillPath(b, p);
            if (srchBox != null && srchBox.Focused)
                using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p);
        }
        float mx = rSrchField.Right - 22, my = rSrchField.Y + 17;
        using (var pen = new Pen(cSub, 1.8f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
            g.DrawEllipse(pen, mx - 6, my - 7, 11, 11);
            g.DrawLine(pen, mx + 3, my + 2, mx + 7, my + 6);
        }
    }

    // ================= library filter row =================
    void DrawFilter(Graphics g)
    {
        if (tab != 1 || rFavF.IsEmpty) return;
        using (var p = RA(rFavF, 4))
        {
            using (var b = new SolidBrush(favOnly ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
            if (btnHover == 8) using (var b = new SolidBrush(Color.FromArgb(24, tint))) g.FillPath(b, p);
            using (var pen = new Pen(favOnly ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        DrawStar(g, rFavF.X + 18, rFavF.Y + 15.5f, 8f, favOnly ? Gold : cSub, favOnly);
        Txt(g, "Favoris", fN, favOnly ? Gold : cText, new RectangleF(rFavF.X + 32, rFavF.Y, rFavF.Width - 36, rFavF.Height), sfLM);
        using (var p = RA(rPlatF, 4))
        {
            using (var b = new SolidBrush(platF != null ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(platF != null ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        float at = platTimer != null && platTimer.Enabled ? Math.Min(1f, (Environment.TickCount - platT0) / 220f) : 1f;
        float nudge = (float)Math.Sin(at * Math.PI) * 4f;
        for (int k = 0; k < 2; k++)
        {
            var ar = k == 0 ? rPlatL : rPlatR;
            if (btnHover == 9 + k)
                using (var p = RA(Rectangle.Inflate(ar, -2, -3), 3))
                using (var b = new SolidBrush(Color.FromArgb(34, tint))) g.FillPath(b, p);
            float cx = ar.X + ar.Width / 2f + (platDir == (k == 0 ? -1 : 1) ? (k == 0 ? -1 : 1) * nudge : 0f);
            float cy = ar.Y + ar.Height / 2f, dx = k == 0 ? -1f : 1f;
            using (var pen = new Pen(btnHover == 9 + k ? Gold : cSub, 2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(cx - dx * 3f, cy - 6f), new PointF(cx + dx * 3f, cy), new PointF(cx - dx * 3f, cy + 6f) });
            }
        }
        var rt = new RectangleF(rPlatF.X + 28, rPlatF.Y, rPlatF.Width - 56, rPlatF.Height);
        Color tc = platF != null ? Gold : cSub;
        string cur = platF == null ? "Toutes" : DisplayPlat(platF);
        if (at < 1f && platOld != null)
        {
            float e = 1f - (1f - at) * (1f - at);
            var st = g.Save();
            g.SetClip(rt, CombineMode.Intersect);
            Txt(g, platOld, fB, Color.FromArgb(Al(255 * (1f - e)), tc), new RectangleF(rt.X - platDir * e * rt.Width, rt.Y, rt.Width, rt.Height), sfCM);
            Txt(g, cur, fB, Color.FromArgb(Al(255 * e), tc), new RectangleF(rt.X + platDir * (1f - e) * rt.Width, rt.Y, rt.Width, rt.Height), sfCM);
            g.Restore(st);
        }
        else Txt(g, cur, fB, tc, rt, sfCM);
        DrawCount(g);
    }

    // ================= home =================
    void DrawHome(Graphics g, Rectangle clip)
    {
        var st = g.Save();
        if (scroll) g.SetClip(rView, CombineMode.Intersect);
        g.TranslateTransform(0, -sy);
        int mw = VW - sideW - 2 * ML;
        if (apps.Count == 0)
        {
            int ey = 0;
            if (OlOn)
            {
                foreach (var s0 in homeSecs) Txt(g, s0.Title, fH, cText, new RectangleF(ML, s0.Y, 520, 34), sfLM);
                foreach (var c0 in homePlats) DrawPlatCard(g, c0);
                ey = homePlats.Count > 0 ? Math.Max(0, homePlats[homePlats.Count - 1].R.Bottom + 30 - navH - 50) : 0;
            }
            Txt(g, "Ta bibliothèque est vide", fH, cText, new RectangleF(ML, navH + 50 + ey, mw, 34), sfLM);
            Txt(g, "Glisse des jeux ou des raccourcis ici, ou lance la recherche automatique dans les paramètres.", fN, cSub,
                new RectangleF(ML, navH + 92 + ey, mw, 44), sfLW);
            g.Restore(st);
            return;
        }
        foreach (var s in homeSecs) Txt(g, s.Title, fH, cText, new RectangleF(ML, s.Y, 520, 34), sfLM);
        foreach (var c in homePlats) DrawPlatCard(g, c);
        foreach (var a in apps)
            if (!a.Rect.IsEmpty && !a.Lift && Rectangle.Inflate(Scr(a.Rect), 14, 14).IntersectsWith(clip)) DrawTile(g, a, a.Rect.Location);
        g.Restore(st);
    }

    void DrawPlatCard(Graphics g, PlatCard c)
    {
        if (c.Name != null && c.Name.StartsWith("@")) { DrawFeatureCard(g, c); return; }
        var R = c.R;
        var art = new Rectangle(R.X, R.Y, R.Width, R.Width);
        bool hot = hovPlat == c;
        Color bc = c.Name == "*" ? (dark ? Color.FromArgb(70, 60, 30) : Color.FromArgb(226, 212, 160)) : (c.IsTag ? TagCol(c.Name) : PlatCol(c.Name));
        using (var p = RA(art, 4))
        {
            Sh(g, p);
            using (var br = new LinearGradientBrush(art, Mix(bc, Color.White, hot ? 0.2f : 0.07f), Mix(bc, Color.Black, 0.38f), 55f)) g.FillPath(br, p);
        }
        int n = Math.Min(4, c.Apps.Count);
        if (n == 1)
        {
            if (c.Apps[0].Img != null) g.DrawImage(c.Apps[0].Img, new Rectangle(art.X + (art.Width - 96) / 2, art.Y + (art.Width - 96) / 2, 96, 96));
        }
        else
        {
            int cell = (art.Width - 36) / 2;
            for (int i = 0; i < n; i++)
                if (c.Apps[i].Img != null)
                    g.DrawImage(c.Apps[i].Img, new Rectangle(art.X + 12 + (i % 2) * (cell + 12), art.Y + 12 + (i / 2) * (cell + 12), cell, cell));
        }
        { int ift = OwnIconf; if (ift >= 0) { cosmLite = true; CosmFrame(g, art, 4, ift, 4f); cosmLite = false; } }
        if (hot)
            using (var p = RA(art, 4))
            using (var pen = new Pen(Gold, 2f)) g.DrawPath(pen, p);
        Txt(g, DisplayPlat(c.Name), fB, cText, new RectangleF(R.X, art.Bottom + 8, R.Width, 20), sfLM);
        Txt(g, c.Apps.Count + (c.Apps.Count > 1 ? " jeux" : " jeu") + "  •  " + Dur(c.Sec), fS, cSub, new RectangleF(R.X, art.Bottom + 28, R.Width, 18), sfLM);
    }

    // ================= right side bar =================
    void SideLayout()
    {
        var S = rSide;
        if (S.Width <= 0) return;
        int pad = 20;
        int artS = Math.Max(110, Math.Min(S.Width - 2 * pad, Math.Min(260, S.Height / 3 + 40)));
        int y = S.Y + pad - sideSy;
        sArt = new Rectangle(S.X + (S.Width - artS) / 2, y, artS, artS);
        y += artS + 14;
        sTitleY = y; y += 30 + 20 + 8;
        sPlayY = y;
        rDetPlay = new Rectangle(S.X + pad, y, S.Width - 2 * pad - 76, 48);
        y += 56 + 12;
        rDetFav = new Rectangle(S.X + pad, y, 96, 30);
        int px = rDetFav.Right + 8;
        int pw = Math.Max(96, S.Right - pad - px);
        rDetPlL = new Rectangle(px, y, 26, 30);
        rDetPlR = new Rectangle(px + pw - 26, y, 26, 30);
        y += 30 + 18;
        sStatsY = y; y += 5 * 40 + 6;
        sVerdictY = y; y += 44;
        y = SideLayoutExtra(y);
        sideMax = Math.Max(0, y + sideSy - S.Y - S.Height);
        if (sideSy > sideMax) { sideSy = sideMax; SideLayout(); }
    }

    void DrawSide(Graphics g)
    {
        var S = rSide;
        if (S.Width <= 0) return;
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, S);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, S.X, S.Y, S.X, S.Bottom);
        var a = detailApp;
        if (a == null)
        {
            Txt(g, "Aucun jeu sélectionné", fN, cSub, S, sfCM);
            return;
        }
        SideLayout();
        var st = g.Save();
        g.SetClip(S, CombineMode.Intersect);
        Color dk = Color.FromArgb(40, 30, 0);
        int pad = 20;
        using (var p = RA(sArt, 4))
        {
            using (var b = new SolidBrush(cTile)) g.FillPath(b, p);
            DrawImgTile(g, ImgOf(a), sArt, p);
        }
        bool tag = a.Runs > 0 || a == chosen;
        Txt(g, a.Label, fM, cText, new RectangleF(S.X + pad, sTitleY, S.Width - 2 * pad - (tag ? 96 : 0), 30), sfLM);
        if (a.Runs > 0) Txt(g, "● En cours", fB, Color.FromArgb(60, 200, 110), new RectangleF(S.Right - pad - 96, sTitleY, 96, 30), sfRM);
        else if (a == chosen) Txt(g, "Suggestion", fB, Gold, new RectangleF(S.Right - pad - 96, sTitleY, 96, 30), sfRM);
        Txt(g, (a.Plat != null ? DisplayPlat(a.Plat) + (string.IsNullOrEmpty(a.Sub) ? "" : "  •  ") : "") + (a.Sub ?? ""), fS, cSub,
            new RectangleF(S.X + pad, sTitleY + 30, S.Width - 2 * pad, 18), sfLM);

        using (var p = RA(rDetPlay, 4))
        using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        using (var b = new SolidBrush(dk))
            g.FillPolygon(b, new PointF[] { new PointF(rDetPlay.X + 26, rDetPlay.Y + 14), new PointF(rDetPlay.X + 26, rDetPlay.Y + 34), new PointF(rDetPlay.X + 42, rDetPlay.Y + 24) });
        Txt(g, a.Runs > 0 ? "EN COURS" : "JOUER", fT, dk, new RectangleF(rDetPlay.X + 36, rDetPlay.Y, rDetPlay.Width - 36, rDetPlay.Height), sfCM);
        DrawRank(g, a, S.Right - pad - 34, sPlayY + 22);
        Txt(g, "rang sur " + apps.Count, fS, cSub, new RectangleF(S.Right - pad - 76, sPlayY + 42, 76, 14), sfCM);

        using (var p = RA(rDetFav, 4))
        {
            using (var b = new SolidBrush(a.Fav ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(a.Fav ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        DrawStar(g, rDetFav.X + 17, rDetFav.Y + 15.5f, 7.5f, a.Fav ? Gold : cSub, a.Fav);
        Txt(g, "Favori", fN, a.Fav ? Gold : cText, new RectangleF(rDetFav.X + 30, rDetFav.Y, rDetFav.Width - 30, rDetFav.Height), sfLM);
        var rp = Rectangle.Union(rDetPlL, rDetPlR);
        using (var p = RA(rp, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        for (int k = 0; k < 2; k++)
        {
            var ar = k == 0 ? rDetPlL : rDetPlR;
            float cx = ar.X + ar.Width / 2f, cy = ar.Y + ar.Height / 2f, dx = k == 0 ? -1f : 1f;
            using (var pen = new Pen(cSub, 2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(cx - dx * 3f, cy - 5f), new PointF(cx + dx * 3f, cy), new PointF(cx - dx * 3f, cy + 5f) });
            }
        }
        Txt(g, a.Plat ?? "Aucune plateforme", fN, a.Plat != null ? Gold : cSub, new RectangleF(rDetPlL.Right, rp.Y, rp.Width - 52, rp.Height), sfCM);

        bool has = dSess > 0;
        string[] lab = { "Temps de jeu", "Lancements", "Dernier lancement", "Premier lancement", "RAM moyenne", "RAM max", "CPU moyen", "GPU moyen", "Taille", "Modifié le" };
        string[] val =
        {
            Dur(a.PlaySec), a.Launches.ToString(), Ago(a.LastRun),
            a.FirstRun == 0 ? "—" : new DateTime(a.FirstRun, DateTimeKind.Utc).ToLocalTime().ToString("d"),
            has ? Mb(dRamAvg) : "—", has ? Mb(dRamMax) : "—",
            has ? ((int)dCpu) + " %" : "—", has && dGpu >= 0 ? ((int)dGpu) + " %" : "—",
            Sz(a.Size), a.Mod.Year > 1601 ? a.Mod.ToString("d") : "—"
        };
        float cw = (S.Width - 2 * pad) / 2f;
        for (int i = 0; i < 10; i++)
        {
            float x = S.X + pad + (i % 2) * cw, y = sStatsY + (i / 2) * 40;
            Txt(g, lab[i], fS, cSub, new RectangleF(x, y, cw - 6, 16), sfLM);
            Txt(g, val[i], fB, cText, new RectangleF(x, y + 16, cw - 6, 18), sfLM);
        }
        if (!has)
            Txt(g, "Lance le programme depuis PLauncher pour mesurer ses performances.", fS, cSub,
                new RectangleF(S.X + pad, sVerdictY, S.Width - 2 * pad, 34), sfLW);
        else
        {
            int lvl;
            string v = Verdict(dTot > 0 ? dRamAvg / dTot * 100.0 : 0, dRamAvg, dCpu, dGpu, out lvl);
            Color vc = lvl == 2 ? Color.FromArgb(226, 100, 100) : (lvl == 0 ? Color.FromArgb(90, 200, 230) : Color.FromArgb(60, 200, 110));
            Txt(g, v, fB, vc, new RectangleF(S.X + pad, sVerdictY, S.Width - 2 * pad, 20), sfLM);
            Txt(g, dSess + (dSess > 1 ? " sessions mesurées" : " session mesurée"), fS, cSub, new RectangleF(S.X + pad, sVerdictY + 20, S.Width - 2 * pad, 16), sfLM);
        }
        DrawSideExtra(g, a, S, pad);
        g.Restore(st);
    }

    void DetailClick(Point pt)
    {
        SideLayout();
        var a = detailApp;
        if (a == null) return;
        if (SideExtraClick(pt, a)) return;
        if (rDetPlay.Contains(pt)) Launch(a);
        else if (rDetFav.Contains(pt)) { a.Fav = !a.Fav; Relayout(); Save(); }
        else if (rDetPlL.Contains(pt) || rDetPlR.Contains(pt))
        {
            int d = rDetPlL.Contains(pt) ? -1 : 1;
            int i = Array.IndexOf(PlatNames, a.Plat ?? "");
            if (i < 0) i = 0;
            i = (i + d + PlatNames.Length) % PlatNames.Length;
            a.Plat = PlatNames[i] == "" ? null : PlatNames[i];
            Relayout(); Save();
        }
    }

    void LoadPerfSum(App a)
    {
        dSess = 0; dRamAvg = dRamMax = dCpu = 0; dGpu = -1;
        dTot = TotalRamMb();
        double sg = 0; int ng = 0;
        try
        {
            if (!File.Exists(perfFile)) return;
            string key = a.Exe.Replace('|', ' ');
            foreach (var l in File.ReadAllLines(perfFile))
            {
                var p = l.Split('|');
                if (p.Length < 8 || !string.Equals(p[0], key, StringComparison.OrdinalIgnoreCase)) continue;
                long ra, rm, cp, gp;
                long.TryParse(p[3], out ra); long.TryParse(p[4], out rm); long.TryParse(p[5], out cp);
                dRamAvg += ra; dCpu += cp;
                if (rm > dRamMax) dRamMax = rm;
                if (long.TryParse(p[6], out gp)) { sg += gp; ng++; }
                dSess++;
            }
        }
        catch { }
        if (dSess > 0) { dRamAvg /= dSess; dCpu /= dSess; if (ng > 0) dGpu = sg / ng; }
    }

    static string Mb(double mb) { return mb >= 1024 ? (mb / 1024).ToString("0.0") + " Go" : ((int)mb) + " Mo"; }

    // ================= profile =================
    void ToggleProf()
    {
        if (profOpen) { CloseProf(); return; }
        CloseLink();
        setOpen = false; rSet = Rectangle.Empty;
        binOpen = false; LayoutBinPop();
        palGrp = null;
        ComputeProf();
        profOpen = true;
        LayoutProf();
        Invalidate();
    }

    void CloseProf()
    {
        profOpen = false; rProf = Rectangle.Empty; avHot = false;
        Invalidate();
    }

    void LayoutProf()
    {
        if (!profOpen) { rProf = Rectangle.Empty; return; }
        int w = 330, h = Math.Min(452, VH - navH - 12);
        int x = Math.Max(M, Math.Min(rAvatar.Right + 20 - w, VW - M - w));
        rProf = new Rectangle(x, navH + 4, w, Math.Max(200, h));
    }

    void ComputeProf()
    {
        pTotal = 0; pGames = apps.Count; pFavN = 0;
        pTop.Clear(); pFavs.Clear();
        var byPlay = new List<App>(apps);
        byPlay.Sort((x, y) => y.PlaySec.CompareTo(x.PlaySec));
        foreach (var a in apps)
        {
            pTotal += a.PlaySec;
            if (a.Fav) { pFavN++; pFavs.Add(a); }
        }
        foreach (var a in byPlay) { if (pTop.Count >= 3) break; if (a.PlaySec > 0) pTop.Add(a); }
        if (pFavs.Count > 3) pFavs.RemoveRange(3, pFavs.Count - 3);
        double days = Math.Max(1.0, Math.Ceiling((DateTime.UtcNow.Ticks - created) / (double)TimeSpan.TicksPerDay));
        pDaily = pTotal / days;
        pRam = 0; pCpu = 0; pGpu = -1; pSess = 0;
        double sg = 0; int ng = 0;
        try
        {
            if (File.Exists(perfFile))
                foreach (var l in File.ReadAllLines(perfFile))
                {
                    var p = l.Split('|');
                    if (p.Length < 8) continue;
                    long ra, cp, gp;
                    long.TryParse(p[3], out ra); long.TryParse(p[5], out cp);
                    pRam += ra; pCpu += cp; pSess++;
                    if (long.TryParse(p[6], out gp)) { sg += gp; ng++; }
                }
        }
        catch { }
        if (pSess > 0) { pRam /= pSess; pCpu /= pSess; if (ng > 0) pGpu = sg / ng; }
    }

    void SetAvatar(string f)
    {
        if (OlOn && OlLogged) { OlUploadAvatarFile(f, false); return; }   // un seul profil : la photo du compte Online
        try
        {
            Bitmap src;
            using (var s = File.OpenRead(f))
            using (var t = new Bitmap(s)) src = new Bitmap(t);
            int m = Math.Min(src.Width, src.Height);
            var bmp = new Bitmap(160, 160);
            using (var gr = Graphics.FromImage(bmp))
            {
                gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gr.DrawImage(src, new Rectangle(0, 0, 160, 160), new Rectangle((src.Width - m) / 2, (src.Height - m) / 2, m, m), GraphicsUnit.Pixel);
            }
            src.Dispose();
            bmp.Save(avatarPath, ImageFormat.Png);
            if (avatar != null) avatar.Dispose();
            avatar = bmp;
            AvatarGif(f);
            BotEvent("custom", 1);
            Invalidate();
        }
        catch { }
    }

    void DrawProf(Graphics g)
    {
        if (!profOpen || rProf.IsEmpty) return;
        var P = rProf;
        using (var p = RA(P, 4))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        var st = g.Save();
        g.SetClip(Rectangle.Inflate(P, -1, -1), CombineMode.Intersect);
        var ra = new Rectangle(P.X + 18, P.Y + 18, 72, 72);
        DrawAvatar(g, ra);
        using (var pen = new Pen(avHot ? Gold : Color.FromArgb(80, tint), avHot ? 2.5f : 1f))
        {
            if (avHot) pen.DashStyle = DashStyle.Dash;
            g.DrawEllipse(pen, ra.X, ra.Y, ra.Width - 1, ra.Height - 1);
        }
        Txt(g, ProfName(), fM, cCol(nameHot), new RectangleF(P.X + 104, P.Y + 20, P.Width - 120, 28), sfLM);
        Txt(g, "bêta v" + Ver, fS, cSub, new RectangleF(P.X + 104, P.Y + 48, P.Width - 120, 16), sfLM);
        Txt(g, "Clique sur le nom pour le changer, glisse une image sur la photo.", fS, cSub, new RectangleF(P.X + 104, P.Y + 64, P.Width - 120, 30), sfLW);

        string[] lab = { "Heures jouées", "Moyenne par jour", "Jeux", "Favoris", "RAM moyenne", "CPU moyen", "GPU moyen", "Sessions mesurées" };
        bool has = pSess > 0;
        string[] val =
        {
            Hours(pTotal), Dur((long)pDaily), pGames.ToString(), pFavN.ToString(),
            has ? Mb(pRam) : "—", has ? ((int)pCpu) + " %" : "—", has && pGpu >= 0 ? ((int)pGpu) + " %" : "—", pSess.ToString()
        };
        float cw = (P.Width - 36) / 2f;
        int y0 = P.Y + 108;
        for (int i = 0; i < 8; i++)
        {
            float x = P.X + 18 + (i % 2) * cw, y = y0 + (i / 2) * 40;
            Txt(g, lab[i], fS, cSub, new RectangleF(x, y, cw - 6, 16), sfLM);
            Txt(g, val[i], fB, cText, new RectangleF(x, y + 16, cw - 6, 18), sfLM);
        }
        int yy = y0 + 4 * 40 + 8;
        Txt(g, "Les plus joués", fB, Gold, new RectangleF(P.X + 18, yy, P.Width - 36, 20), sfLM);
        yy += 24;
        if (pTop.Count == 0) Txt(g, "Pas encore de temps de jeu", fS, cSub, new RectangleF(P.X + 18, yy, P.Width - 36, 18), sfLM);
        for (int i = 0; i < pTop.Count; i++)
        {
            Txt(g, (i + 1) + ".  " + pTop[i].Label, fN, cText, new RectangleF(P.X + 18, yy + i * 20, P.Width - 120, 18), sfLM);
            Txt(g, Dur(pTop[i].PlaySec), fS, cSub, new RectangleF(P.Right - 108, yy + i * 20, 90, 18), sfRM);
        }
        yy += 3 * 20 + 6;
        Txt(g, "Favoris", fB, Gold, new RectangleF(P.X + 18, yy, P.Width - 36, 20), sfLM);
        yy += 24;
        if (pFavs.Count == 0) Txt(g, "Aucun favori", fS, cSub, new RectangleF(P.X + 18, yy, P.Width - 36, 18), sfLM);
        for (int i = 0; i < pFavs.Count; i++)
        {
            DrawStar(g, P.X + 25, yy + i * 20 + 9, 6f, Gold, true);
            Txt(g, pFavs[i].Label, fN, cText, new RectangleF(P.X + 38, yy + i * 20, P.Width - 56, 18), sfLM);
        }
        g.Restore(st);
    }
}

// ======================= v0.0.4 : journal, succes, recap, carte, tags, notes, manette, profil =======================
class Meta
{
    public List<string> Tags = new List<string>();
    public string Goal = "", Note = "";
    public bool Done;

    public bool Has(string t)
    {
        foreach (var x in Tags) if (string.Equals(x, t, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

class Ach
{
    public string Id, Name, Desc;
    public double Goal;
    public Func<double> Cur;
}

partial class Canvas
{
    static readonly string daysFile = Path.Combine(dir, "days.txt");
    static readonly string metaFile = Path.Combine(dir, "meta.txt");
    static readonly string achFile = Path.Combine(dir, "ach.txt");
    static readonly string[] PresetTags = { "Coop", "Solo", "À finir", "Multi", "Chill", "Compétitif" };
    static readonly Color[] TagPal =
    {
        Color.FromArgb(76, 141, 224), Color.FromArgb(224, 110, 110), Color.FromArgb(96, 190, 120), Color.FromArgb(222, 182, 72),
        Color.FromArgb(170, 120, 220), Color.FromArgb(70, 190, 200), Color.FromArgb(230, 140, 70), Color.FromArgb(200, 110, 170)
    };
    static readonly Graphics mg = Graphics.FromImage(new Bitmap(1, 1));

    Dictionary<int, Dictionary<string, long>> dayLog = new Dictionary<int, Dictionary<string, long>>();
    Dictionary<string, Meta> metas = new Dictionary<string, Meta>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, long> achDone = new Dictionary<string, long>();
    List<Ach> achs = new List<Ach>();
    bool padOn = true;
    string tagF, profMsg;
    List<App> pool = new List<App>();
    List<string> tagCache;

    static float MeasW(string s, Font f)
    {
        try { return Lang.MS(mg, s, f, 4000, sfLM).Width; }
        catch { return s.Length * 7f; }
    }

    static Color TagCol(string t)
    {
        int h = 17;
        foreach (char c in t.ToLowerInvariant()) h = h * 31 + c;
        return TagPal[(h & 0x7fffffff) % TagPal.Length];
    }

    static bool ContainsCI(List<string> l, string t)
    {
        foreach (var x in l) if (string.Equals(x, t, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static string CleanTag(string s)
    {
        s = (s ?? "").Replace('|', ' ').Replace(';', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (s.Length > 18) s = s.Substring(0, 18).Trim();
        return s;
    }

    static int DayKey(DateTime d) { return d.Year * 10000 + d.Month * 100 + d.Day; }
    static DateTime KeyDay(int k) { return new DateTime(k / 10000, (k / 100) % 100, k % 100); }

    void InitV4()
    {
        LoadV4();
        InitAch();
        if (srchBox != null) srchBox.TabStop = false;
        padTimer = new Timer();
        padTimer.Interval = 60;
        padTimer.Tick += PadTick;
        if (padOn && !lite) padTimer.Start();
        if (!lite) HandleCreated += (s, e) => BeginInvoke((Action)(() => { try { CheckAch(); } catch { } }));
    }

    // ---------- storage ----------
    void AddDay(int day, string exe, long sec)
    {
        Dictionary<string, long> m;
        if (!dayLog.TryGetValue(day, out m))
        {
            m = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            dayLog[day] = m;
        }
        long o;
        m.TryGetValue(exe, out o);
        m[exe] = o + sec;
    }

    void MaxDay(int day, string exe, long sec)
    {
        Dictionary<string, long> m;
        if (!dayLog.TryGetValue(day, out m))
        {
            m = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            dayLog[day] = m;
        }
        long o;
        m.TryGetValue(exe, out o);
        m[exe] = Math.Max(o, sec);
    }

    void LoadV4()
    {
        try
        {
            if (File.Exists(daysFile))
                foreach (var l in File.ReadAllLines(daysFile))
                {
                    var p = l.Split('|');
                    int d; long s;
                    if (p.Length >= 3 && int.TryParse(p[0], out d) && long.TryParse(p[2], out s)) AddDay(d, p[1], s);
                }
        }
        catch { }
        try
        {
            if (File.Exists(metaFile))
                foreach (var l in File.ReadAllLines(metaFile))
                {
                    var p = l.Split('|');
                    if (p.Length < 5 || p[0].Length == 0) continue;
                    var m = new Meta();
                    foreach (var t in p[1].Split(';')) if (t.Length > 0 && !m.Has(t)) m.Tags.Add(t);
                    m.Done = p[2] == "1";
                    m.Goal = p[3];
                    m.Note = p[4].Replace('¶', '\n');
                    metas[p[0]] = m;
                }
        }
        catch { }
        try
        {
            if (File.Exists(achFile))
                foreach (var l in File.ReadAllLines(achFile))
                {
                    var p = l.Split('|');
                    long t;
                    if (p.Length >= 2 && long.TryParse(p[1], out t)) achDone[p[0]] = t;
                }
        }
        catch { }
    }

    void SaveDays()
    {
        try
        {
            int cut = DayKey(DateTime.Now.Date.AddDays(-400));
            var sb = new StringBuilder();
            var keys = new List<int>(dayLog.Keys);
            keys.Sort();
            foreach (int k in keys)
            {
                if (k < cut) continue;
                foreach (var kv in dayLog[k]) sb.AppendLine(k + "|" + kv.Key.Replace('|', ' ') + "|" + kv.Value);
            }
            File.WriteAllText(daysFile, sb.ToString());
        }
        catch { }
    }

    void SaveMeta()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var kv in metas)
            {
                var m = kv.Value;
                if (m.Tags.Count == 0 && m.Goal.Length == 0 && m.Note.Length == 0 && !m.Done) continue;
                sb.AppendLine(kv.Key.Replace('|', ' ') + "|" + string.Join(";", m.Tags.ToArray()) + "|" + (m.Done ? "1" : "0") + "|" +
                              m.Goal.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                              m.Note.Replace('|', '/').Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', '¶'));
            }
            File.WriteAllText(metaFile, sb.ToString());
        }
        catch { }
    }

    void SaveAch()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var kv in achDone) sb.AppendLine(kv.Key + "|" + kv.Value);
            File.WriteAllText(achFile, sb.ToString());
        }
        catch { }
    }

    // ---------- play log (one entry per day and per game) ----------
    void MarkLaunch(App a)
    {
        try
        {
            AddDay(DayKey(DateTime.Now), a.Exe, 0);
            SaveDays();
            if (DateTime.Now.Hour < 5) Unlock("night");
        }
        catch { }
        CheckAch();
    }

    void LogPlay(App a, long t0, long t1)
    {
        try
        {
            var s = new DateTime(t0, DateTimeKind.Utc).ToLocalTime();
            var e = new DateTime(t1, DateTimeKind.Utc).ToLocalTime();
            if (e <= s) AddDay(DayKey(e), a.Exe, 0);
            else
            {
                var cur = s;
                int guard = 0;
                while (cur < e && guard++ < 400)
                {
                    var mid = cur.Date.AddDays(1);
                    var stop = mid < e ? mid : e;
                    AddDay(DayKey(cur), a.Exe, (long)(stop - cur).TotalSeconds);
                    cur = stop;
                }
            }
            SaveDays();
            if ((t1 - t0) / TimeSpan.TicksPerSecond >= 4 * 3600) Unlock("marathon");
        }
        catch { }
        CheckAch();
    }

    void StreakInfo(out int cur, out int best)
    {
        var days = new List<DateTime>();
        foreach (int k in dayLog.Keys)
        {
            try { days.Add(KeyDay(k)); } catch { }
        }
        days.Sort();
        best = 0; cur = 0;
        int run = 0;
        DateTime prev = DateTime.MinValue;
        foreach (var d in days)
        {
            if (prev != DateTime.MinValue && (d - prev).Days == 1) run++; else run = 1;
            if (run > best) best = run;
            prev = d;
        }
        if (days.Count > 0 && (DateTime.Now.Date - days[days.Count - 1]).Days <= 1) cur = run;
    }

    string LabelOf(string exe)
    {
        foreach (var a in apps) if (string.Equals(a.Exe, exe, StringComparison.OrdinalIgnoreCase)) return a.Label;
        return Path.GetFileNameWithoutExtension(exe);
    }

    // ---------- achievements ----------
    void DefA(string id, string name, string desc, double goal, Func<double> cur)
    {
        var a = new Ach();
        a.Id = id; a.Name = name; a.Desc = desc; a.Goal = goal; a.Cur = cur;
        achs.Add(a);
    }

    double TotalSec() { double s = 0; foreach (var a in apps) s += a.PlaySec; return s; }
    double MaxGameSec() { double s = 0; foreach (var a in apps) if (a.PlaySec > s) s = a.PlaySec; return s; }
    double BestStreak() { int c, b; StreakInfo(out c, out b); return b; }
    double LaunchCount() { double n = 0; foreach (var a in apps) n += a.Launches; return n; }
    double PlayedCount() { int n = 0; foreach (var a in apps) if (a.Launches > 0) n++; return n; }
    double FavCount() { int n = 0; foreach (var a in apps) if (a.Fav) n++; return n; }
    double PlatCount()
    {
        var l = new List<string>();
        foreach (var a in apps) if (a.Plat != null && !ContainsCI(l, a.Plat)) l.Add(a.Plat);
        return l.Count;
    }
    double TaggedCount()
    {
        int n = 0;
        foreach (var a in apps) { var m = GetMeta(a, false); if (m != null && m.Tags.Count > 0) n++; }
        return n;
    }
    double DoneCount()
    {
        int n = 0;
        foreach (var a in apps) { var m = GetMeta(a, false); if (m != null && m.Done) n++; }
        return n;
    }
    int UnlockedCount()
    {
        int n = 0;
        foreach (var a in achs) if (achDone.ContainsKey(a.Id)) n++;
        return n;
    }

    void InitAch()
    {
        achs.Clear();
        DefA("first", "Premier lancement", "Lancer un jeu", 1, LaunchCount);
        DefA("h10", "Échauffement", "10 h de jeu au total", 36000, TotalSec);
        DefA("h100", "Joueur assidu", "100 h de jeu au total", 360000, TotalSec);
        DefA("h500", "Légende", "500 h de jeu au total", 1800000, TotalSec);
        DefA("g10", "Accro", "10 h sur un même jeu", 36000, MaxGameSec);
        DefA("g50", "Fidèle", "50 h sur un même jeu", 180000, MaxGameSec);
        DefA("g100", "Centenaire", "100 h sur un même jeu", 360000, MaxGameSec);
        DefA("s3", "Régulier", "3 jours de jeu d'affilée", 3, BestStreak);
        DefA("s7", "Semaine parfaite", "7 jours d'affilée", 7, BestStreak);
        DefA("s30", "Mois de feu", "30 jours d'affilée", 30, BestStreak);
        DefA("lib10", "Collectionneur", "10 jeux dans la bibliothèque", 10, () => apps.Count);
        DefA("lib50", "Ludothèque", "50 jeux dans la bibliothèque", 50, () => apps.Count);
        DefA("fav5", "Coups de cœur", "5 jeux en favoris", 5, FavCount);
        DefA("plat3", "Multi-plateformes", "Des jeux sur 3 plateformes", 3, PlatCount);
        DefA("play10", "Curieux", "Lancer 10 jeux différents", 10, PlayedCount);
        DefA("tag5", "Organisé", "Taguer 5 jeux", 5, TaggedCount);
        DefA("done3", "Objectif atteint", "Terminer 3 objectifs", 3, DoneCount);
        DefA("night", "Oiseau de nuit", "Lancer un jeu entre minuit et 5 h", 1, () => 0.0);
        DefA("marathon", "Marathon", "Une session de 4 h d'affilée", 1, () => 0.0);
        DefA("share", "Fier de soi", "Partager ta carte de stats", 1, () => 0.0);
    }

    void CheckAch()
    {
        var nw = new List<Ach>();
        foreach (var a in achs)
        {
            if (achDone.ContainsKey(a.Id)) continue;
            double v = 0;
            try { v = a.Cur(); } catch { }
            if (v >= a.Goal) nw.Add(a);
        }
        UnlockList(nw);
    }

    void Unlock(string id)
    {
        if (achDone.ContainsKey(id)) return;
        foreach (var a in achs)
            if (a.Id == id)
            {
                var l = new List<Ach>();
                l.Add(a);
                UnlockList(l);
                return;
            }
    }

    void UnlockList(List<Ach> l)
    {
        if (l.Count == 0) return;
        long now = DateTime.UtcNow.Ticks;
        foreach (var a in l) achDone[a.Id] = now;
        SaveAch();
        BotEvent("ach", l.Count);
        if (l.Count == 1) Toast("Succès débloqué", l[0].Name);
        else Toast(l.Count + " succès débloqués", l[0].Name + ", " + l[1].Name + (l.Count > 2 ? "…" : ""));
        if (hubOpen) Invalidate(rHubP);
    }

    // ---------- toast ----------
    string toastTxt, toastSub;
    Timer toastTimer;

    void Toast(string title, string sub)
    {
        toastTxt = title; toastSub = sub;
        if (toastTimer == null)
        {
            toastTimer = new Timer();
            toastTimer.Interval = 4200;
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); toastTxt = null; Invalidate(); };
        }
        toastTimer.Stop();
        toastTimer.Start();
        Invalidate();
    }

    // ---------- barre rouge : photo / bannière préparées mais pas encore validées ----------
    Rectangle rDraftBar, rDraftOk, rDraftNo;

    bool DraftOn() { return OlOn && OlLogged && (olDraftAv != null || olDraftBn != null); }

    bool DraftBarClick(Point pt)
    {
        if (rDraftBar.IsEmpty || !DraftOn() || !rDraftBar.Contains(pt)) return false;
        if (rDraftOk.Contains(pt)) OlCommitDrafts();
        else if (rDraftNo.Contains(pt)) { olDraftAv = null; olDraftBn = null; olMsg = null; }
        Invalidate();
        return true;
    }

    void DrawDraftBar(Graphics g)
    {
        if (!DraftOn()) { rDraftBar = Rectangle.Empty; rDraftOk = Rectangle.Empty; rDraftNo = Rectangle.Empty; return; }
        int mainW = Math.Max(200, VW - sideW);
        int w = Math.Min(640, mainW - 2 * M), h = 58;
        var r = new Rectangle(Math.Max(M, (mainW - w) / 2), navH + 10, w, h);
        rDraftBar = r;
        string what = (olDraftAv != null ? Lang.T("photo") : "") + (olDraftAv != null && olDraftBn != null ? " + " : "") + (olDraftBn != null ? Lang.T("bannière") : "");
        using (var p = RA(r, 8))
        {
            Sh(g, p);
            using (var b = new SolidBrush(Color.FromArgb(205, 45, 45))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(255, 200, 200), 1.5f)) g.DrawPath(pen, p);
        }
        Txt(g, "Modifications non validées : " + what, fB, Color.White, new RectangleF(r.X + 14, r.Y + 6, r.Width - 250, 24), sfLM);
        Txt(g, "Rien n'est enregistré tant que tu ne valides pas.", fS, Color.FromArgb(255, 225, 225), new RectangleF(r.X + 14, r.Y + 30, r.Width - 250, 20), sfLM);
        rDraftOk = new Rectangle(r.Right - 232, r.Y + 13, 140, 32);
        rDraftNo = new Rectangle(r.Right - 84, r.Y + 13, 76, 32);
        using (var p = RA(rDraftOk, 6)) using (var b = new SolidBrush(Color.White)) g.FillPath(b, p);
        Txt(g, "Valider", fB, Color.FromArgb(170, 30, 30), rDraftOk, sfCM);
        using (var p = RA(rDraftNo, 6)) using (var pen = new Pen(Color.White, 1.5f)) g.DrawPath(pen, p);
        Txt(g, "Annuler", fB, Color.White, rDraftNo, sfCM);
    }

    void DrawToast(Graphics g)
    {
        if (toastTxt == null) return;
        int mainW = Math.Max(200, VW - sideW);
        int w = Math.Min(340, mainW - 2 * M), h = 54;
        var r = new Rectangle(Math.Max(M, (mainW - w) / 2), VH - h - 22, w, h);
        using (var p = RA(r, 4))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p);
        }
        DrawStar(g, r.X + 28, r.Y + h / 2f, 11f, Gold, true);
        Txt(g, toastTxt, fB, cText, new RectangleF(r.X + 52, r.Y + 8, r.Width - 62, 18), sfLM);
        if (toastSub != null) Txt(g, toastSub, fS, cSub, new RectangleF(r.X + 52, r.Y + 28, r.Width - 62, 18), sfLM);
    }

    // ---------- week recap ----------
    long[] wDay = new long[7];
    DateTime[] wDate = new DateTime[7];
    long wTot, wPrev, wTopSec;
    string wTopName;
    int wActive, wBest, wStreak, wBestStreak;

    void BuildWeek()
    {
        var today = DateTime.Now.Date;
        wTot = 0; wPrev = 0; wActive = 0; wBest = 0; wTopSec = 0; wTopName = null;
        var per = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 14; i++)
        {
            var d = today.AddDays(-i);
            Dictionary<string, long> m;
            bool has = dayLog.TryGetValue(DayKey(d), out m);
            long s = 0;
            if (has)
                foreach (var kv in m)
                {
                    s += kv.Value;
                    if (i < 7)
                    {
                        long o;
                        per.TryGetValue(kv.Key, out o);
                        per[kv.Key] = o + kv.Value;
                    }
                }
            if (i < 7)
            {
                wDay[6 - i] = s; wDate[6 - i] = d; wTot += s;
                if (has) wActive++;
            }
            else wPrev += s;
        }
        for (int i = 1; i < 7; i++) if (wDay[i] > wDay[wBest]) wBest = i;
        foreach (var kv in per) if (kv.Value > wTopSec) { wTopSec = kv.Value; wTopName = LabelOf(kv.Key); }
        StreakInfo(out wStreak, out wBestStreak);
    }

    static string DayAbbr(DateTime d)
    {
        string s = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[(int)d.DayOfWeek];
        s = s.TrimEnd('.');
        return s.Length > 3 ? s.Substring(0, 3) : s;
    }

    static string ShortDur(long s)
    {
        if (s <= 0) return "";
        if (s < 3600) return Math.Max(1L, s / 60) + " min";
        return (s / 3600.0).ToString("0.#") + " h";
    }

    // ---------- hub (recap / succes / partage) ----------
    bool hubOpen;
    int hubPage, hubSy, hubMax;
    Rectangle rHub, rHubP, rHubBody, rCardPrev, rCopy, rSave, rShareChat;
    Rectangle[] rHubTabs = new Rectangle[3];
    Bitmap cardBmp;
    string shareMsg;

    void ToggleHub()
    {
        if (hubOpen) { CloseHub(); return; }
        CloseLink();
        setOpen = false; rSet = Rectangle.Empty;
        binOpen = false; LayoutBinPop();
        palGrp = null;
        hubOpen = true; hubSy = 0; shareMsg = null;
        BuildWeek();
        if (hubPage == 2) RebuildCard();
        LayoutHub();
        Invalidate();
    }

    void CloseHub()
    {
        hubOpen = false; rHubP = Rectangle.Empty;
        if (cardBmp != null) { cardBmp.Dispose(); cardBmp = null; }
        Invalidate();
    }

    void SetHubPage(int p)
    {
        hubPage = p; hubSy = 0;
        if (p == 2) RebuildCard();
        LayoutHub();
        Invalidate();
    }

    void RebuildCard()
    {
        try
        {
            if (cardBmp != null) cardBmp.Dispose();
            cardBmp = BuildCard();
        }
        catch { cardBmp = null; }
    }

    void LayoutHub()
    {
        if (!hubOpen) { rHubP = Rectangle.Empty; return; }
        int w = 440;
        int h = Math.Max(300, Math.Min(560, VH - navH - 12));
        int x = Math.Max(M, Math.Min(rHub.Right + 10 - w, VW - M - w));
        rHubP = new Rectangle(x, navH + 4, w, h);
        int tw = (w - 32) / 3;
        for (int i = 0; i < 3; i++) rHubTabs[i] = new Rectangle(x + 16 + i * tw, rHubP.Y + 14, tw - 6, 30);
        rHubBody = new Rectangle(x, rHubP.Y + 56, w, h - 56);
        int rows = (achs.Count + 1) / 2;
        hubMax = Math.Max(0, 34 + rows * 70 - rHubBody.Height + 8);
        hubSy = Math.Max(0, Math.Min(hubMax, hubSy));
        rCardPrev = new Rectangle(x + 16, rHubP.Y + 86, w - 32, (w - 32) * 480 / 880);
        int bw = (w - 32 - 8) / 2;
        rCopy = new Rectangle(x + 16, rCardPrev.Bottom + 16, bw, 36);
        rSave = new Rectangle(rCopy.Right + 8, rCopy.Y, w - 32 - bw - 8, 36);
        rShareChat = new Rectangle(x + 16, rCopy.Bottom + 10, w - 32, 36);
    }

    bool HubHot(Point pt)
    {
        if (!hubOpen) return false;
        for (int i = 0; i < 3; i++) if (rHubTabs[i].Contains(pt)) return true;
        return hubPage == 2 && (rCopy.Contains(pt) || rSave.Contains(pt) || rShareChat.Contains(pt));
    }

    void HubClick(Point pt)
    {
        if (!rHubP.Contains(pt)) { CloseHub(); return; }
        for (int i = 0; i < 3; i++) if (rHubTabs[i].Contains(pt)) { SetHubPage(i); return; }
        if (hubPage == 2)
        {
            if (rCopy.Contains(pt)) CopyCard();
            else if (rSave.Contains(pt)) SaveCard();
            else if (rShareChat.Contains(pt)) ShareToChat();
        }
    }

    bool HubWheel(Point pt, int delta)
    {
        if (!hubOpen || !rHubP.Contains(pt)) return false;
        if (hubPage == 1)
        {
            hubSy = Math.Max(0, Math.Min(hubMax, hubSy - delta / 3));
            Invalidate(rHubP);
        }
        return true;
    }

    void DrawHubBtn(Graphics g)
    {
        if (rHub.IsEmpty) return;
        if (btnHover == 17 || hubOpen)
            using (var p = RA(rHub, 4))
            using (var b = new SolidBrush(Color.FromArgb(28, tint))) g.FillPath(b, p);
        float cx = rHub.X + rHub.Width / 2f, cy = rHub.Y + rHub.Height / 2f + 3f;
        using (var b = new SolidBrush(hubOpen ? Gold : cSub))
        {
            g.FillRectangle(b, cx - 9f, cy - 4f, 4f, 10f);
            g.FillRectangle(b, cx - 2f, cy - 12f, 4f, 18f);
            g.FillRectangle(b, cx + 5f, cy - 8f, 4f, 14f);
        }
    }

    void DrawHub(Graphics g)
    {
        if (!hubOpen || rHubP.IsEmpty) return;
        var P = rHubP;
        using (var p = RA(P, 4))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        var st = g.Save();
        g.SetClip(Rectangle.Inflate(P, -1, -1), CombineMode.Intersect);
        string[] tabs = { "Récap", "Succès", "Partager" };
        for (int i = 0; i < 3; i++)
        {
            var r = rHubTabs[i];
            bool on = hubPage == i;
            using (var p = RA(r, 4))
            {
                using (var b = new SolidBrush(on ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
                using (var pen = new Pen(on ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, tabs[i], fB, on ? Gold : cSub, r, sfCM);
        }
        if (hubPage == 0) DrawHubWeek(g, P);
        else if (hubPage == 1) DrawHubAch(g, P);
        else DrawHubShare(g, P);
        g.Restore(st);
    }

    void DrawHubWeek(Graphics g, Rectangle P)
    {
        int x = P.X + 20, w = P.Width - 40, y = P.Y + 62;
        Txt(g, "7 derniers jours", fS, cSub, new RectangleF(x, y, w, 16), sfLM);
        Txt(g, wTot > 0 ? Dur(wTot) : "—", fH, cText, new RectangleF(x, y + 16, 150, 34), sfLM);
        string dt;
        Color dc = cSub;
        int dir = 0;
        if (wPrev > 0)
        {
            double pc = (wTot - wPrev) * 100.0 / wPrev;
            dir = pc >= 0 ? 1 : -1;
            dc = dir > 0 ? Color.FromArgb(60, 200, 110) : Color.FromArgb(226, 100, 100);
            dt = (pc >= 0 ? "+" : "-") + Math.Abs((int)Math.Round(pc)) + " % vs semaine précédente";
        }
        else dt = wTot > 0 ? "Première semaine enregistrée" : "Rien d'enregistré pour l'instant";
        var dr = new RectangleF(x + 150, y + 22, w - 150, 22);
        Txt(g, dt, fN, dc, dr, sfRM);
        if (dir != 0)
        {
            float tw = MeasW(dt, fN), tx = dr.Right - tw - 14f, ty = dr.Y + 11f;
            PointF[] tri = dir > 0
                ? new PointF[] { new PointF(tx - 4f, ty + 4f), new PointF(tx + 4f, ty + 4f), new PointF(tx, ty - 4f) }
                : new PointF[] { new PointF(tx - 4f, ty - 4f), new PointF(tx + 4f, ty - 4f), new PointF(tx, ty + 4f) };
            using (var b = new SolidBrush(dc)) g.FillPolygon(b, tri);
        }
        int baseY = y + 70 + 118;
        long mx = 3600;
        for (int i = 0; i < 7; i++) if (wDay[i] > mx) mx = wDay[i];
        int gap = 10, bw = (w - 6 * gap) / 7;
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, x, baseY, x + w, baseY);
        for (int i = 0; i < 7; i++)
        {
            int bx = x + i * (bw + gap);
            int bh = wDay[i] > 0 ? Math.Max(4, (int)(96.0 * wDay[i] / mx)) : 0;
            bool today = i == 6;
            if (bh > 0)
            {
                var bar = new Rectangle(bx, baseY - bh, bw, bh);
                using (var p = RR(bar, 3, true, true, false, false))
                using (var b = new SolidBrush(today ? Gold : Mix(Gold, cBar, 0.5f))) g.FillPath(b, p);
                Txt(g, ShortDur(wDay[i]), fS, cSub, new RectangleF(bx - 8, baseY - bh - 17, bw + 16, 15), sfCM);
            }
            Txt(g, DayAbbr(wDate[i]), fS, today ? cText : cSub, new RectangleF(bx - 6, baseY + 4, bw + 12, 16), sfCM);
        }
        int gy = baseY + 34;
        string[] lab = { "Jeu le plus joué", "Jours actifs", "Meilleur jour", "Moyenne par jour actif", "Série en cours", "Meilleure série" };
        string[] val =
        {
            wTopName != null ? wTopName + "  •  " + Dur(wTopSec) : "—",
            wActive + " / 7",
            wDay[wBest] > 0 ? DayAbbr(wDate[wBest]) + "  •  " + Dur(wDay[wBest]) : "—",
            wActive > 0 && wTot > 0 ? Dur(wTot / wActive) : "—",
            wStreak + (wStreak > 1 ? " jours" : " jour"),
            wBestStreak + (wBestStreak > 1 ? " jours" : " jour")
        };
        float cw = w / 2f;
        for (int i = 0; i < 6; i++)
        {
            float cx = x + (i % 2) * cw, cy = gy + (i / 2) * 40;
            Txt(g, lab[i], fS, cSub, new RectangleF(cx, cy, cw - 8, 16), sfLM);
            Txt(g, val[i], fB, cText, new RectangleF(cx, cy + 16, cw - 8, 18), sfLM);
        }
        Txt(g, "Le temps de jeu est compté pour les jeux lancés depuis PLauncher.", fS, cSub, new RectangleF(x, P.Bottom - 34, w, 28), sfLW);
    }

    void DrawHubAch(Graphics g, Rectangle P)
    {
        var st = g.Save();
        g.SetClip(Rectangle.Intersect(rHubBody, Rectangle.Inflate(P, -1, -1)), CombineMode.Intersect);
        int y = rHubBody.Y + 4 - hubSy;
        Txt(g, UnlockedCount() + " / " + achs.Count + " succès débloqués", fB, cText, new RectangleF(P.X + 20, y, P.Width - 40, 20), sfLM);
        y += 30;
        int cw = (P.Width - 40 - 8) / 2;
        for (int i = 0; i < achs.Count; i++)
            DrawAchCard(g, achs[i], new Rectangle(P.X + 20 + (i % 2) * (cw + 8), y + (i / 2) * 70, cw, 62));
        if (hubMax > 0)
        {
            int th = Math.Max(24, (int)(rHubBody.Height * (float)rHubBody.Height / (rHubBody.Height + hubMax)));
            int ty = rHubBody.Y + (int)((rHubBody.Height - th) * (float)hubSy / hubMax);
            using (var p = RA(new Rectangle(P.Right - 8, ty, 3, th), 1))
            using (var b = new SolidBrush(Mix(cBar, tint, 0.3f))) g.FillPath(b, p);
        }
        g.Restore(st);
    }

    void DrawAchCard(Graphics g, Ach a, Rectangle r)
    {
        bool ok = achDone.ContainsKey(a.Id);
        double pr = 1.0;
        if (!ok)
        {
            pr = 0;
            try { pr = Math.Max(0.0, Math.Min(1.0, a.Cur() / a.Goal)); } catch { }
        }
        using (var p = RA(r, 4))
        {
            using (var b = new SolidBrush(ok ? Color.FromArgb(34, Gold) : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(ok ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        var bc = new Rectangle(r.X + 10, r.Y + 12, 34, 34);
        using (var b = new SolidBrush(ok ? Gold : Mix(cBar, tint, 0.14f))) g.FillEllipse(b, bc);
        DrawStar(g, bc.X + 17f, bc.Y + 17.5f, 10f, ok ? Color.FromArgb(40, 30, 0) : cSub, ok);
        Txt(g, a.Name, fB, cText, new RectangleF(r.X + 52, r.Y + 6, r.Width - 58, 18), sfLM);
        Txt(g, a.Desc, fS, cSub, new RectangleF(r.X + 52, r.Y + 24, r.Width - 58, 28), sfLW);
        var tr = new Rectangle(r.X + 52, r.Bottom - 9, r.Width - 64, 4);
        using (var p = RA(tr, 2))
        using (var b = new SolidBrush(Mix(cBar, tint, 0.14f))) g.FillPath(b, p);
        int fw = (int)(tr.Width * pr);
        if (fw > 1)
            using (var p = RA(new Rectangle(tr.X, tr.Y, fw, tr.Height), 2))
            using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
    }

    void DrawHubShare(Graphics g, Rectangle P)
    {
        Txt(g, "Ta carte de stats à partager", fS, cSub, new RectangleF(P.X + 20, P.Y + 62, P.Width - 40, 16), sfLM);
        using (var p = RA(Rectangle.Inflate(rCardPrev, 1, 1), 4))
        using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        if (cardBmp != null) g.DrawImage(cardBmp, rCardPrev);
        else Txt(g, "Carte indisponible", fN, cSub, rCardPrev, sfCM);
        Color dk = Color.FromArgb(40, 30, 0);
        using (var p = RA(rCopy, 5)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, "Copier l'image", fB, dk, rCopy, sfCM);
        using (var p = RA(rSave, 5))
        {
            using (var b = new SolidBrush(Mix(cBar, tint, 0.08f))) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Enregistrer en PNG…", fB, cText, rSave, sfCM);
        using (var p = RA(rShareChat, 5))
        {
            using (var b = new SolidBrush(Color.FromArgb(40, Gold))) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Envoyer mes stats dans la messagerie", fB, Gold, rShareChat, sfCM);
        Txt(g, shareMsg ?? "Copie l'image pour Discord, ou envoie tes stats (avec ta consommation) à tes amis dans un groupe.", fS, cSub,
            new RectangleF(P.X + 20, rShareChat.Bottom + 10, P.Width - 40, 34), sfLW);
    }

    void CopyCard()
    {
        if (cardBmp == null) RebuildCard();
        if (cardBmp == null) return;
        try
        {
            Clipboard.SetImage(new Bitmap(cardBmp));
            shareMsg = "Image copiée : colle-la dans Discord avec Ctrl+V.";
            Unlock("share");
        }
        catch { shareMsg = "Copie impossible (presse-papiers occupé). Réessaie."; }
        Invalidate(rHubP);
    }

    void SaveCard()
    {
        if (cardBmp == null) RebuildCard();
        if (cardBmp == null) return;
        try
        {
            using (var d = new SaveFileDialog())
            {
                d.Filter = Lang.T("Image PNG|*.png");
                d.FileName = "PLauncher-stats.png";
                d.Title = Lang.T("Enregistrer ma carte de stats");
                if (d.ShowDialog() != DialogResult.OK) return;
                cardBmp.Save(d.FileName, ImageFormat.Png);
                shareMsg = "Image enregistrée : " + Path.GetFileName(d.FileName);
                Unlock("share");
            }
        }
        catch { shareMsg = "Enregistrement impossible."; }
        Invalidate(rHubP);
    }

    // 880 x 480 card, drawn off-screen (independent of the window DPI)
    Bitmap BuildCard()
    {
        ComputeProf();
        BuildWeek();
        const int W = 880, H = 480;
        var bmp = new Bitmap(W, H);
        var fonts = new List<Font>();
        Func<float, bool, Font> F = (px, bold) =>
        {
            var f = new Font(fam, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            fonts.Add(f);
            return f;
        };
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var full = new Rectangle(0, 0, W, H);
                using (var br = new LinearGradientBrush(full, Color.FromArgb(32, 32, 38), Color.FromArgb(12, 12, 14), 60f)) g.FillRectangle(br, full);
                using (var b = new SolidBrush(Gold)) g.FillRectangle(b, 0, 0, W, 6);
                Color white = Color.FromArgb(242, 242, 242), grey = Color.FromArgb(150, 150, 156);

                var ar = new Rectangle(40, 34, 84, 84);
                if (avatar != null)
                {
                    var st = g.Save();
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddEllipse(ar);
                        g.SetClip(gp, CombineMode.Intersect);
                    }
                    g.DrawImage(avatar, ar);
                    g.Restore(st);
                }
                else
                {
                    using (var b = new SolidBrush(Gold)) g.FillEllipse(b, ar);
                    string u = ProfName();
                    Txt(g, string.IsNullOrEmpty(u) ? "?" : u.Substring(0, 1).ToUpperInvariant(), F(40, true), Color.FromArgb(40, 30, 0), ar, sfCM);
                }
                using (var pen = new Pen(Gold, 2f)) g.DrawEllipse(pen, ar.X, ar.Y, ar.Width - 1, ar.Height - 1);
                Txt(g, ProfName(), F(34, true), white, new RectangleF(144, 40, 520, 44), sfLM);
                Txt(g, "Mes stats de jeu", F(17, false), grey, new RectangleF(144, 86, 520, 24), sfLM);
                if (logo != null) g.DrawImage(logo, new Rectangle(W - 80, 38, 40, 40));
                Txt(g, "PLauncher", F(24, true), Gold, new RectangleF(W - 300, 40, 210, 36), sfRM);

                string[] lab = { "HEURES JOUÉES", "CETTE SEMAINE", "SÉRIE EN COURS", "SUCCÈS" };
                string[] val =
                {
                    Hours(pTotal), wTot > 0 ? Dur(wTot) : "—",
                    wStreak + (wStreak > 1 ? " jours" : " jour"), UnlockedCount() + " / " + achs.Count
                };
                for (int i = 0; i < 4; i++)
                {
                    int x = 40 + i * 205;
                    Txt(g, lab[i], F(14, true), grey, new RectangleF(x, 144, 200, 20), sfLM);
                    Txt(g, val[i], F(36, true), white, new RectangleF(x, 166, 200, 52), sfLM);
                }
                using (var pen = new Pen(Color.FromArgb(60, 255, 255, 255), 1f)) g.DrawLine(pen, 40, 236, W - 40, 236);

                Txt(g, "LES PLUS JOUÉS", F(16, true), Gold, new RectangleF(40, 250, 400, 22), sfLM);
                long mx = pTop.Count > 0 && pTop[0].PlaySec > 0 ? pTop[0].PlaySec : 1;
                for (int i = 0; i < pTop.Count; i++)
                {
                    int y = 284 + i * 46;
                    if (pTop[i].Img != null) g.DrawImage(pTop[i].Img, new Rectangle(40, y, 36, 36));
                    Txt(g, pTop[i].Label, F(20, true), white, new RectangleF(90, y - 3, 340, 26), sfLM);
                    Txt(g, Dur(pTop[i].PlaySec), F(16, false), grey, new RectangleF(430, y - 3, 120, 26), sfRM);
                    var tr = new Rectangle(90, y + 26, 460, 6);
                    using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(b, tr);
                    using (var b = new SolidBrush(Gold)) g.FillRectangle(b, tr.X, tr.Y, Math.Max(2, (int)(tr.Width * (double)pTop[i].PlaySec / mx)), tr.Height);
                }
                if (pTop.Count == 0) Txt(g, "Pas encore de temps de jeu", F(18, false), grey, new RectangleF(40, 288, 500, 26), sfLM);

                bool has = pSess > 0;
                Txt(g, "PERFORMANCES", F(16, true), Gold, new RectangleF(620, 250, 220, 22), sfLM);
                string[] pl = { "RAM moyenne", "CPU moyen", "GPU moyen", "Jeux" };
                string[] pv =
                {
                    has ? Mb(pRam) : "—", has ? ((int)pCpu) + " %" : "—",
                    has && pGpu >= 0 ? ((int)pGpu) + " %" : "—", pGames.ToString()
                };
                for (int i = 0; i < 4; i++)
                {
                    int y = 284 + i * 36;
                    Txt(g, pl[i], F(16, false), grey, new RectangleF(620, y, 120, 26), sfLM);
                    Txt(g, pv[i], F(20, true), white, new RectangleF(730, y - 2, 110, 28), sfRM);
                }
                Txt(g, "bêta v" + Ver + "   •   " + DateTime.Now.ToString("d"), F(14, false), Color.FromArgb(110, 110, 116), new RectangleF(40, H - 36, 500, 22), sfLM);
            }
        }
        finally { foreach (var f in fonts) f.Dispose(); }
        return bmp;
    }
}

partial class Canvas
{
    // ================= tags / goals / notes =================
    Meta GetMeta(App a, bool create)
    {
        Meta m;
        if (metas.TryGetValue(a.Exe, out m)) return m;
        if (!create) return null;
        m = new Meta();
        metas[a.Exe] = m;
        return m;
    }

    bool HasTag(App a, string t)
    {
        var m = GetMeta(a, false);
        return m != null && m.Has(t);
    }

    // sorted list of the tags used by at least one game (cached until the next Relayout)
    List<string> UsedTags()
    {
        if (tagCache != null) return tagCache;
        var l = new List<string>();
        foreach (var a in apps)
        {
            var m = GetMeta(a, false);
            if (m == null) continue;
            foreach (var t in m.Tags) if (!ContainsCI(l, t)) l.Add(t);
        }
        l.Sort(StringComparer.CurrentCultureIgnoreCase);
        tagCache = l;
        return l;
    }

    void ToggleTag(App a, string t)
    {
        var m = GetMeta(a, true);
        if (m.Has(t))
        {
            for (int i = m.Tags.Count - 1; i >= 0; i--)
                if (string.Equals(m.Tags[i], t, StringComparison.OrdinalIgnoreCase)) m.Tags.RemoveAt(i);
        }
        else m.Tags.Add(t);
        tagCache = null;
        if (tagF != null && !ContainsCI(UsedTags(), tagF)) tagF = null;
        SaveMeta();
        Relayout();
        CheckAch();
    }

    // generic one-shot text editor laid over the canvas
    TextBox edTb;
    Action<string> edDone;

    void EditText(Rectangle rv, string init, bool multi, Action<string> done)
    {
        EndEd(true);
        var tb = new TextBox();
        tb.Multiline = multi;
        tb.BorderStyle = BorderStyle.FixedSingle;
        tb.Font = new Font(fam, 12f * ds, FontStyle.Regular, GraphicsUnit.Pixel);
        tb.BackColor = cField; tb.ForeColor = cText;
        tb.MaxLength = multi ? 400 : 90;
        if (multi) tb.ScrollBars = ScrollBars.Vertical;
        tb.Text = (init ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
        tb.SetBounds((int)(rv.X * ds), (int)(rv.Y * ds), (int)(rv.Width * ds), (int)(rv.Height * ds));
        edTb = tb; edDone = done;
        tb.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndEd(false); }
            else if (e.KeyCode == Keys.Enter && (!multi || e.Control)) { e.SuppressKeyPress = true; EndEd(true); }
        };
        tb.Leave += (s, e) => EndEd(true);
        Controls.Add(tb);
        tb.Focus();
        tb.SelectAll();
    }

    void EndEd(bool ok)
    {
        var tb = edTb;
        if (tb == null) return;
        var cb = edDone;
        edTb = null; edDone = null;
        string v = tb.Text;
        Controls.Remove(tb);
        tb.Dispose();
        Focus();
        if (ok && cb != null) cb(v);
        Invalidate();
    }

    bool TextFocus()
    {
        return (srchBox != null && srchBox.Focused) || (editBox != null && editBox.Focused) ||
               (linkBox != null && linkBox.Focused) || (edTb != null && edTb.Focused) || (tab == 2 && tbMode != 0);
    }

    List<Rectangle> sChipR = new List<Rectangle>();
    List<string> sChipT = new List<string>();
    Rectangle rChipAdd, rGoal, rGoalChk, rNote;
    int sTagsY, sGoalY, sNoteY;

    int SideLayoutExtra(int y)
    {
        sChipR.Clear(); sChipT.Clear();
        rChipAdd = Rectangle.Empty; rGoal = Rectangle.Empty; rGoalChk = Rectangle.Empty; rNote = Rectangle.Empty;
        var a = detailApp;
        if (a == null || rSide.Width <= 0) return y;
        var S = rSide;
        int pad = 20;
        sTagsY = y; y += 26;
        var names = new List<string>(PresetTags);
        foreach (var t in UsedTags()) if (!ContainsCI(names, t)) names.Add(t);
        var m = GetMeta(a, false);
        if (m != null) foreach (var t in m.Tags) if (!ContainsCI(names, t)) names.Add(t);
        int x = S.X + pad, maxX = S.Right - pad, rowY = y;
        for (int i = 0; i < names.Count; i++)
        {
            int cw = (int)MeasW(names[i], fS) + 20;
            if (x + cw > maxX && x > S.X + pad) { x = S.X + pad; rowY += 28; }
            sChipR.Add(new Rectangle(x, rowY, cw, 24));
            sChipT.Add(names[i]);
            x += cw + 6;
        }
        if (x + 30 > maxX && x > S.X + pad) { x = S.X + pad; rowY += 28; }
        rChipAdd = new Rectangle(x, rowY, 30, 24);
        y = rowY + 24 + 20;
        sGoalY = y; y += 26;
        rGoalChk = new Rectangle(S.X + pad, y, 22, 22);
        rGoal = new Rectangle(S.X + pad + 32, y - 2, S.Width - 2 * pad - 32, 26);
        y += 26 + 18;
        sNoteY = y; y += 26;
        rNote = new Rectangle(S.X + pad, y, S.Width - 2 * pad, 80);
        y += 80 + 28 + (UpdShown() ? 100 : 0);
        return y;
    }

    void DrawSideExtra(Graphics g, App a, Rectangle S, int pad)
    {
        var m = GetMeta(a, false);
        Txt(g, "Tags", fB, Gold, new RectangleF(S.X + pad, sTagsY, S.Width - 2 * pad, 20), sfLM);
        for (int i = 0; i < sChipR.Count; i++)
        {
            var r = sChipR[i];
            bool on = m != null && m.Has(sChipT[i]);
            Color tc = TagCol(sChipT[i]);
            using (var p = RA(r, 4))
            {
                using (var b = new SolidBrush(on ? Color.FromArgb(70, tc) : cBub)) g.FillPath(b, p);
                using (var pen = new Pen(on ? tc : cBorder, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, sChipT[i], fS, on ? cText : cSub, r, sfCM);
        }
        if (!rChipAdd.IsEmpty)
        {
            using (var p = RA(rChipAdd, 4))
            using (var pen = new Pen(cBorder, 1f) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            Txt(g, "+", fB, cSub, rChipAdd, sfCM);
        }
        bool done = m != null && m.Done;
        string goal = m != null ? m.Goal : "";
        Txt(g, "Objectif", fB, Gold, new RectangleF(S.X + pad, sGoalY, S.Width - 2 * pad, 20), sfLM);
        using (var p = RA(rGoalChk, 4))
        {
            using (var b = new SolidBrush(done ? Gold : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(done ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        if (done)
            using (var pen = new Pen(Color.FromArgb(40, 30, 0), 2.2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(rGoalChk.X + 5.5f, rGoalChk.Y + 11.5f), new PointF(rGoalChk.X + 9.5f, rGoalChk.Y + 15.5f), new PointF(rGoalChk.X + 16.5f, rGoalChk.Y + 6.5f) });
            }
        if (goal.Length > 0)
        {
            Txt(g, goal, fN, done ? cSub : cText, rGoal, sfLM);
            if (done)
            {
                float tw = Math.Min(rGoal.Width - 6f, MeasW(goal, fN));
                using (var pen = new Pen(cSub, 1f)) g.DrawLine(pen, rGoal.X + 3, rGoal.Y + 13, rGoal.X + 3 + tw, rGoal.Y + 13);
            }
        }
        else Txt(g, "Ex. : finir le chapitre 3", fN, cSub, rGoal, sfLM);
        Txt(g, "Notes", fB, Gold, new RectangleF(S.X + pad, sNoteY, S.Width - 2 * pad, 20), sfLM);
        using (var p = RA(rNote, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        string note = m != null ? m.Note : "";
        if (note.Length > 0) Txt(g, note, fS, cText, new RectangleF(rNote.X + 8, rNote.Y + 6, rNote.Width - 16, rNote.Height - 12), sfLW);
        else Txt(g, "Clique pour écrire une note…", fS, cSub, new RectangleF(rNote.X + 8, rNote.Y + 6, rNote.Width - 16, rNote.Height - 12), sfLW);
    }

    bool SideExtraHot(Point pt)
    {
        if (detailApp == null || !rSide.Contains(pt)) return false;
        for (int i = 0; i < sChipR.Count; i++) if (sChipR[i].Contains(pt)) return true;
        return rChipAdd.Contains(pt) || rGoalChk.Contains(pt) || rGoal.Contains(pt) || rNote.Contains(pt);
    }

    bool SideExtraClick(Point pt, App a)
    {
        for (int i = 0; i < sChipR.Count; i++)
            if (sChipR[i].Contains(pt)) { ToggleTag(a, sChipT[i]); return true; }
        if (rChipAdd.Contains(pt))
        {
            var rr = new Rectangle(rSide.X + 20, rChipAdd.Y - 1, rSide.Width - 40, 26);
            EditText(rr, "", false, v => { v = CleanTag(v); if (v.Length > 0 && !HasTag(a, v)) ToggleTag(a, v); });
            return true;
        }
        if (rGoalChk.Contains(pt))
        {
            var mc = GetMeta(a, true);
            mc.Done = !mc.Done;
            SaveMeta(); CheckAch(); Invalidate(rSide);
            return true;
        }
        if (rGoal.Contains(pt))
        {
            var m0 = GetMeta(a, false);
            EditText(rGoal, m0 != null ? m0.Goal : "", false, v =>
            {
                var m1 = GetMeta(a, true);
                m1.Goal = v.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
                SaveMeta(); Invalidate(rSide);
            });
            return true;
        }
        if (rNote.Contains(pt))
        {
            var m2 = GetMeta(a, false);
            EditText(rNote, m2 != null ? m2.Note : "", true, v =>
            {
                var m3 = GetMeta(a, true);
                m3.Note = v.Replace('|', '/').Replace("\r\n", "\n").Replace('\r', '\n').Trim();
                SaveMeta(); Invalidate(rSide);
            });
            return true;
        }
        return false;
    }

    // ================= tag filter (library) and collections (home) =================
    Rectangle rTagF, rTagL, rTagR;

    void DrawTagFilter(Graphics g)
    {
        if (tab != 1 || rTagF.IsEmpty) return;
        using (var p = RA(rTagF, 4))
        {
            using (var b = new SolidBrush(tagF != null ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(tagF != null ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        for (int k = 0; k < 2; k++)
        {
            var ar = k == 0 ? rTagL : rTagR;
            if (btnHover == 15 + k)
                using (var p = RA(Rectangle.Inflate(ar, -2, -3), 3))
                using (var b = new SolidBrush(Color.FromArgb(34, tint))) g.FillPath(b, p);
            float cx = ar.X + ar.Width / 2f, cy = ar.Y + ar.Height / 2f, dx = k == 0 ? -1f : 1f;
            using (var pen = new Pen(btnHover == 15 + k ? Gold : cSub, 2f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(cx - dx * 3f, cy - 6f), new PointF(cx + dx * 3f, cy), new PointF(cx - dx * 3f, cy + 6f) });
            }
        }
        Txt(g, tagF == null ? "Tag : tous" : tagF, fB, tagF != null ? Gold : cSub,
            new RectangleF(rTagF.X + 28, rTagF.Y, rTagF.Width - 56, rTagF.Height), sfCM);
    }

    void CycleTag(int dir)
    {
        var l = new List<string>();
        l.Add(null);
        l.AddRange(UsedTags());
        int i = 0;
        for (int k = 0; k < l.Count; k++)
        {
            bool same = l[k] == null ? tagF == null : string.Equals(l[k], tagF, StringComparison.OrdinalIgnoreCase);
            if (same) { i = k; break; }
        }
        tagF = l[(i + dir + l.Count) % l.Count];
        Relayout();
    }

    void DrawCount(Graphics g)
    {
        string s1 = visCount + (visCount > 1 ? " éléments" : " élément") + (Filtering() ? " · roulette filtrée" : "");
        string s2 = visCount + (visCount > 1 ? " éléments" : " élément");
        int left = rPlatF.Right;
        if (!rTagF.IsEmpty && rTagF.Y == rPlatF.Y) left = rTagF.Right;
        float x1 = rFilter.Right - 50f;
        string s = null;
        if (x1 - MeasW(s1, fS) - 6f > left + 8) s = s1;
        else if (x1 - MeasW(s2, fS) - 6f > left + 8) s = s2;
        if (s != null) Txt(g, s, fS, cSub, new RectangleF(x1 - 260f, rFavF.Y, 260f, rFavF.Height), sfRM);
    }

    int HomeCollections(int y, int cw, int gap, int perRow)
    {
        var tags = UsedTags();
        if (tags.Count == 0) return y;
        var hs = new HomeSec();
        hs.Title = "Collections"; hs.Y = y;
        homeSecs.Add(hs);
        y += 44;
        var list = new List<PlatCard>();
        foreach (var t in tags)
        {
            var c = new PlatCard();
            c.Name = t; c.IsTag = true;
            foreach (var a in apps) if (HasTag(a, t)) c.Apps.Add(a);
            StatCard(c);
            list.Add(c);
        }
        for (int i = 0; i < list.Count; i++)
        {
            list[i].R = new Rectangle(ML + (i % perRow) * (cw + gap), y + (i / perRow) * (cw + 62), cw, cw + 52);
            homePlats.Add(list[i]);
        }
        int prow = (list.Count + perRow - 1) / perRow;
        return y + prow * (cw + 62) + 14;
    }

    void ClearFilters()
    {
        favOnly = false; platF = null; tagF = null;
        if (srchBox != null && srchBox.Text.Length > 0) srchBox.Text = "";
        Relayout();
    }

    // ================= keyboard + gamepad =================
    [StructLayout(LayoutKind.Sequential)]
    struct XPAD
    {
        public uint Packet;
        public ushort Buttons;
        public byte LT, RT;
        public short LX, LY, RX, RY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    static extern int XGet14(int i, out XPAD s);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    static extern int XGet91(int i, out XPAD s);

    Timer padTimer;
    int xMode, padSlot = -1, padIdle = 25, padPrev, padDirPrev;
    int[] padRep = new int[4];
    object padObj;
    bool padActive, padFromPad;
    Point padMouse;

    int XGetState(int i, out XPAD st)
    {
        st = new XPAD();
        if (xMode < 0) return -1;
        try
        {
            if (xMode == 2) return XGet91(i, out st);
            return XGet14(i, out st);
        }
        catch (DllNotFoundException)
        {
            if (xMode == 0) { xMode = 2; return XGetState(i, out st); }
            xMode = -1;
            return -1;
        }
        catch (EntryPointNotFoundException) { xMode = -1; return -1; }
        catch { xMode = -1; return -1; }
    }

    void PadTick(object sender, EventArgs ev)
    {
        if (!padOn || xMode < 0) return;
        var f = FindForm();
        if (f == null || Form.ActiveForm != f || f.WindowState == FormWindowState.Minimized) return;
        XPAD st;
        if (padSlot < 0)
        {
            if (++padIdle < 25) return;               // look for a pad about every 1.5 s only
            padIdle = 0;
            for (int i = 0; i < 4; i++)
                if (XGetState(i, out st) == 0) { padSlot = i; break; }
            if (padSlot < 0) return;
            padPrev = 0; padDirPrev = 0;
            Toast("Manette détectée", "Croix : naviguer  •  A : lancer  •  B : retour");
        }
        if (XGetState(padSlot, out st) != 0) { padSlot = -1; padIdle = 25; return; }
        int b = st.Buttons;
        int dirs = 0;
        if ((b & 1) != 0 || st.LY > 16000) dirs |= 1;
        if ((b & 2) != 0 || st.LY < -16000) dirs |= 2;
        if ((b & 4) != 0 || st.LX < -16000) dirs |= 4;
        if ((b & 8) != 0 || st.LX > 16000) dirs |= 8;
        int now = Environment.TickCount;
        padFromPad = true;
        for (int k = 0; k < 4; k++)
        {
            int bit = 1 << k;
            if ((dirs & bit) == 0) { padRep[k] = 0; continue; }
            bool fire = false;
            if ((padDirPrev & bit) == 0) { fire = true; padRep[k] = now + 380; }
            else if (now - padRep[k] >= 0) { fire = true; padRep[k] = now + 130; }
            if (fire) PadKey(k);
        }
        padDirPrev = dirs;
        int pressed = b & ~padPrev;
        padPrev = b;
        if ((pressed & 0x1000) != 0) PadKey(4);       // A
        if ((pressed & 0x2000) != 0) PadKey(5);       // B
        if ((pressed & 0x4000) != 0) PadKey(6);       // X
        if ((pressed & 0x8000) != 0) PadKey(7);       // Y
        if ((pressed & 0x0100) != 0) PadKey(8);       // LB
        if ((pressed & 0x0200) != 0) PadKey(9);       // RB
        if ((pressed & 0x0010) != 0) PadKey(10);      // Start
        if ((pressed & 0x0020) != 0) PadKey(11);      // Back
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (perfPick != 0)
        {
            if (keyData == Keys.Escape) { PerfCancel(); return true; }
            if (srchBox == null || !srchBox.Focused) return true;
        }
        try
        {
            if (srchBox != null && srchBox.Focused)
            {
                if (keyData == Keys.Down) { padFromPad = false; Focus(); PadKey(1); return true; }
            }
            else if (!TextFocus())
            {
                int k = -1;
                switch (keyData)
                {
                    case Keys.Up: k = 0; break;
                    case Keys.Down: k = 1; break;
                    case Keys.Left: k = 2; break;
                    case Keys.Right: k = 3; break;
                    case Keys.Enter: k = 4; break;
                    case Keys.Escape: k = 5; break;
                }
                if (k >= 0)
                {
                    padFromPad = false;
                    if (PadKey(k)) return true;
                }
            }
        }
        catch { }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void CloseAllPop()
    {
        CloseLink();
        setOpen = false; rSet = Rectangle.Empty;
        binOpen = false; LayoutBinPop();
        palGrp = null;
        Invalidate();
    }

    // 0 up, 1 down, 2 left, 3 right, 4 accept, 5 back, 6 favourite, 7 roulette, 8 / 9 tabs, 10 settings, 11 recap
    bool PadKey(int k)
    {
        if (edTb != null) return false;
        padActive = true; padMouse = mouse;
        if (hubOpen)
        {
            if (k == 5 || k == 11) CloseHub();
            else if (k == 2 || k == 8) SetHubPage((hubPage + 2) % 3);
            else if (k == 3 || k == 9) SetHubPage((hubPage + 1) % 3);
            else if (k == 0 || k == 1)
            {
                if (hubPage == 1) { hubSy = Math.Max(0, Math.Min(hubMax, hubSy + (k == 1 ? 60 : -60))); Invalidate(rHubP); }
            }
            else if (k == 4 && hubPage == 2) CopyCard();
            return true;
        }
        if (scanOpen)
        {
            if (k == 5) { scanOpen = false; Invalidate(); }
            else if (k == 4 && CheckedCount() > 0) AddCands();
            return true;
        }
        if (setOpen || linkOpen || profOpen || binOpen || palGrp != null)
        {
            if (k == 5 || k == 10) CloseAllPop();
            return true;
        }
        if (tab >= 2) { if (k == 5) SetTab(0); return true; }
        switch (k)
        {
            case 0: MovePad(0, -1); break;
            case 1: MovePad(0, 1); break;
            case 2: MovePad(-1, 0); break;
            case 3: MovePad(1, 0); break;
            case 4: PadAccept(); break;
            case 5:
                if (Filtering()) ClearFilters();
                else if (tab == 1) SetTab(0);
                else return false;
                break;
            case 6:
                {
                    var fa = padObj as App;
                    if (fa == null) fa = detailApp;
                    if (fa != null) { fa.Fav = !fa.Fav; Relayout(); Save(); }
                }
                break;
            case 7: Spin(); break;
            case 8: SetTab(0); break;
            case 9: SetTab(1); break;
            case 10: ToggleSettings(); break;
            case 11: ToggleHub(); break;
        }
        Invalidate();
        return true;
    }

    void PadAccept()
    {
        var a = padObj as App;
        if (a != null && apps.Contains(a)) { Launch(a); return; }
        var c = padObj as PlatCard;
        if (c != null && homePlats.Contains(c)) { padObj = null; OpenPlat(c); }
    }

    void MovePad(int dx, int dy)
    {
        var cand = new List<KeyValuePair<Rectangle, object>>();
        if (tab == 0) foreach (var c in homePlats) cand.Add(new KeyValuePair<Rectangle, object>(c.R, c));
        foreach (var a in apps) if (!a.Rect.IsEmpty && !a.Lift) cand.Add(new KeyValuePair<Rectangle, object>(a.Rect, a));
        if (cand.Count == 0) return;
        int ci = -1;
        for (int i = 0; i < cand.Count; i++) if (cand[i].Value == padObj) { ci = i; break; }
        if (ci < 0)
        {
            int best = 0;
            bool found = false;
            for (int i = 0; i < cand.Count; i++)
                if (cand[i].Value == detailApp) { best = i; found = true; break; }
            if (!found)
                for (int i = 1; i < cand.Count; i++)
                {
                    var r = cand[i].Key; var b0 = cand[best].Key;
                    if (r.Y < b0.Y || (r.Y == b0.Y && r.X < b0.X)) best = i;
                }
            padObj = cand[best].Value;
            PadFocusChanged();
            return;
        }
        var cr = cand[ci].Key;
        float cx = cr.X + cr.Width / 2f, cy = cr.Y + cr.Height / 2f;
        int bi = -1;
        float bs = float.MaxValue;
        for (int i = 0; i < cand.Count; i++)
        {
            if (i == ci) continue;
            var r = cand[i].Key;
            float px = r.X + r.Width / 2f - cx, py = r.Y + r.Height / 2f - cy;
            float along = dx != 0 ? px * dx : py * dy;
            float across = dx != 0 ? Math.Abs(py) : Math.Abs(px);
            if (along < 8f) continue;
            float sc = along + across * 2.5f;
            if (sc < bs) { bs = sc; bi = i; }
        }
        if (bi < 0) return;
        padObj = cand[bi].Value;
        PadFocusChanged();
    }

    void PadFocusChanged()
    {
        var a = padObj as App;
        if (a != null) { SetSel(a); EnsureVisible(a); }
        else
        {
            var c = padObj as PlatCard;
            if (c != null && scroll)
            {
                if (c.R.Y - sy < rView.Y) sy = c.R.Y - rView.Y - 8;
                else if (c.R.Bottom - sy > rView.Bottom) sy = c.R.Bottom - rView.Bottom + 8;
                sy = Math.Max(0, Math.Min(maxSy, sy));
            }
        }
        Invalidate();
    }

    void DrawPadRing(Graphics g)
    {
        if (!padActive || padObj == null || hubOpen) return;
        Rectangle r;
        var a = padObj as App;
        if (a != null)
        {
            if (a.Rect.IsEmpty || !apps.Contains(a)) return;
            r = Rectangle.Inflate(a.Rect, -3, -3);
        }
        else
        {
            var c = padObj as PlatCard;
            if (c == null || tab != 0 || !homePlats.Contains(c)) return;
            r = Rectangle.Inflate(c.R, 4, 4);
        }
        var st = g.Save();
        if (scroll) g.SetClip(rView, CombineMode.Intersect);
        g.TranslateTransform(0, -sy);
        using (var p = RA(r, 5))
        {
            using (var b = new SolidBrush(Color.FromArgb(22, Gold))) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 2.5f)) g.DrawPath(pen, p);
        }
        g.Restore(st);
        if (padFromPad)
        {
            string h = "A Lancer    B Retour    X Favori    Y Roulette    LB / RB Onglets    Début Réglages";
            float hw = MeasW(h, fS) + 24f;
            int mainW = Math.Max(200, VW - sideW);
            if (hw < mainW - 2 * M)
            {
                var hr = new Rectangle((int)((mainW - hw) / 2f), VH - 34, (int)hw, 24);
                using (var p = RA(hr, 5))
                {
                    using (var b = new SolidBrush(Color.FromArgb(235, cBar))) g.FillPath(b, p);
                    using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
                }
                Txt(g, h, fS, cSub, hr, sfCM);
            }
        }
    }

    // ================= profile export / import =================
    Rectangle rExp, rImp, rSwPad;

    static bool IsPlp(string f)
    {
        return string.Equals(Path.GetExtension(f), ".plp", StringComparison.OrdinalIgnoreCase);
    }

    void LayoutSetV4(int x, int w, int y0)
    {
        int ix = x + 16, iw = w - 32, bw = (iw - 8) / 2;
        rExp = new Rectangle(ix, y0 + 800, bw, 34);
        rImp = new Rectangle(ix + bw + 8, y0 + 800, iw - bw - 8, 34);
        rSwPad = new Rectangle(x + w - 16 - 44, y0 + 434, 44, 26);
        rSwHide = new Rectangle(x + w - 16 - 44, y0 + 472, 44, 26);
        rSwLite = new Rectangle(x + w - 16 - 44, y0 + 510, 44, 26);
        rPhoneBtn = new Rectangle(ix, y0 + 880, iw, 34);
    }

    void DrawSetBtn(Graphics g, Rectangle r, string t)
    {
        using (var p = RA(r, 10))
        {
            using (var b = new SolidBrush(Mix(cBar, tint, 0.08f))) g.FillPath(b, p);
            using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, t, fN, cText, r, sfCM);
    }

    void DrawSetV4(Graphics g, int ix, int iw, int y0)
    {
        Txt(g, "Profil et sauvegarde", fB, cText, new RectangleF(ix, y0 + 776, iw, 20), sfLM);
        DrawSetBtn(g, rExp, "Exporter mon profil");
        DrawSetBtn(g, rImp, "Importer un profil");
        Txt(g, profMsg ?? "Changer de PC : exporte ici, importe là-bas.", fS, cSub, new RectangleF(ix, y0 + 838, iw, 34), sfLW);
        Txt(g, "Mode manette / clavier", fN, cText, new RectangleF(ix, y0 + 434, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwPad, padOn);
        Txt(g, "Masquer les codes de groupe", fN, cText, new RectangleF(ix, y0 + 472, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwHide, hideCodes);
        Txt(g, "Mode simplifié (redémarre)", fN, cText, new RectangleF(ix, y0 + 510, iw - 56, 26), sfLM);
        DrawMiniSw(g, rSwLite, false);
        DrawSetBtn(g, rPhoneBtn, "Lier un téléphone (QR code)");
    }

    bool SetV4Click(Point pt)
    {
        if (rSwHide.Contains(pt)) { hideCodes = !hideCodes; SaveInput(); return true; }
        if (rSwLite.Contains(pt)) { SetLite(true); return true; }
        if (rPhoneBtn.Contains(pt)) { setOpen = false; rSet = Rectangle.Empty; PhoneOpen(); return true; }
        if (rExp.Contains(pt)) { ExportProfile(); return true; }
        if (rImp.Contains(pt)) { ImportDialog(); return true; }
        if (rSwPad.Contains(pt))
        {
            padOn = !padOn;
            if (padOn) padTimer.Start(); else padTimer.Stop();
            return true;
        }
        return false;
    }

    void ExportProfile()
    {
        string f;
        using (var d = new SaveFileDialog())
        {
            d.Filter = Lang.T("Profil PLauncher|*.plp");
            d.FileName = "PLauncher-profil-" + DateTime.Now.ToString("yyyyMMdd") + ".plp";
            d.Title = Lang.T("Exporter mon profil");
            if (d.ShowDialog() != DialogResult.OK) return;
            f = d.FileName;
        }
        try
        {
            var o = new List<string>();
            o.Add("PLP1|" + Ver + "|" + Environment.UserName.Replace('|', ' ') + "|" + created);
            foreach (var a in apps)
            {
                o.Add("A|" + a.Exe + "|" + (a.Png ?? "") + "|" + (a.Title ?? "") + "|" + a.Launches + "|" + a.LastRun + "|" +
                      a.PlaySec + "|" + a.Added + "|0|0|" + (a.Fav ? "1" : "0") + "|" + (a.Plat ?? "") + "|" + a.FirstRun);
                if (a.Png != null && File.Exists(a.Png))
                    o.Add("I|" + a.Exe + "|" + Convert.ToBase64String(File.ReadAllBytes(a.Png)));
            }
            foreach (var kv in metas)
            {
                var m = kv.Value;
                o.Add("M|" + kv.Key.Replace('|', ' ') + "|" + string.Join(";", m.Tags.ToArray()) + "|" + (m.Done ? "1" : "0") + "|" +
                      m.Goal.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ') + "|" +
                      m.Note.Replace('|', '/').Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', '¶'));
            }
            foreach (var dk in dayLog)
                foreach (var kv in dk.Value) o.Add("D|" + dk.Key + "|" + kv.Key.Replace('|', ' ') + "|" + kv.Value);
            foreach (var kv in achDone) o.Add("K|" + kv.Key + "|" + kv.Value);
            if (File.Exists(perfFile)) foreach (var l in File.ReadAllLines(perfFile)) if (l.Length > 0) o.Add("P|" + l);
            if (File.Exists(avatarPath)) o.Add("V|" + Convert.ToBase64String(File.ReadAllBytes(avatarPath)));
            if (File.Exists(bgPath)) o.Add("B|" + Convert.ToBase64String(File.ReadAllBytes(bgPath)));
            File.WriteAllLines(f, o.ToArray(), new UTF8Encoding(false));
            profMsg = "Profil exporté : " + Path.GetFileName(f);
            Toast("Profil exporté", Path.GetFileName(f));
        }
        catch
        {
            profMsg = "Export impossible.";
            Toast("Export impossible", "Vérifie l'emplacement choisi");
        }
        Invalidate();
    }

    void ImportDialog()
    {
        using (var d = new OpenFileDialog())
        {
            d.Filter = Lang.T("Profil PLauncher|*.plp|Tous les fichiers|*.*");
            d.Title = Lang.T("Importer un profil");
            if (d.ShowDialog() == DialogResult.OK) ImportProfile(d.FileName);
        }
    }

    static void MergeApp(App loc, string[] p)
    {
        long v;
        int li;
        if (int.TryParse(p[3], out li) && li > loc.Launches) loc.Launches = li;
        if (long.TryParse(p[4], out v) && v > loc.LastRun) loc.LastRun = v;
        if (long.TryParse(p[5], out v) && v > loc.PlaySec) loc.PlaySec = v;
        if (p.Length > 11 && long.TryParse(p[11], out v) && v > 0 && (loc.FirstRun == 0 || v < loc.FirstRun)) loc.FirstRun = v;
        if (p.Length > 9 && p[9] == "1") loc.Fav = true;
        if (p.Length > 10 && p[10] != "" && loc.Plat == null) loc.Plat = p[10];
        if (loc.Title == null && p.Length > 2 && p[2] != "") loc.Title = p[2];
    }

    // merge (never overwrite): importing the same file twice changes nothing
    void ImportProfile(string file)
    {
        string[] lines;
        try { lines = File.ReadAllLines(file, Encoding.UTF8); }
        catch
        {
            profMsg = "Fichier illisible.";
            Toast("Import impossible", "Fichier illisible");
            return;
        }
        if (lines.Length == 0 || !lines[0].StartsWith("PLP1|"))
        {
            profMsg = "Ce fichier n'est pas un profil PLauncher.";
            Toast("Import impossible", "Ce n'est pas un profil PLauncher");
            return;
        }
        var byExe = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, App>();
        foreach (var a in apps)
        {
            byExe[a.Exe] = a;
            string k = Norm(a.Label);
            if (k.Length > 0 && !byName.ContainsKey(k)) byName[k] = a;
        }
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines)
            if (l.StartsWith("I|"))
            {
                var q = l.Substring(2).Split('|');
                if (q.Length >= 2) icons[q[0]] = q[1];
            }
        var map = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        int merged = 0, added = 0, missing = 0;
        foreach (var l in lines)
        {
            if (!l.StartsWith("A|")) continue;
            try
            {
                var p = l.Substring(2).Split('|');
                if (p.Length < 7 || p[0].Length == 0) continue;
                string title = p.Length > 2 && p[2] != "" ? p[2] : Path.GetFileNameWithoutExtension(p[0]);
                App loc;
                if (!byExe.TryGetValue(p[0], out loc))
                {
                    if (!byName.TryGetValue(Norm(title), out loc)) loc = null;
                }
                bool isNew = false;
                if (loc == null)
                {
                    if (!File.Exists(p[0])) { missing++; continue; }
                    loc = new App();
                    loc.Exe = p[0]; loc.Added = DateTime.UtcNow.Ticks; loc.Plat = GuessPlat(p[0]);
                    apps.Add(loc);
                    byExe[loc.Exe] = loc;
                    isNew = true; added++;
                }
                else merged++;
                map[p[0]] = loc;
                MergeApp(loc, p);
                bool newIcon = false;
                string b64;
                if (loc.Png == null && icons.TryGetValue(p[0], out b64) && b64.Length > 0)
                {
                    try
                    {
                        string dest = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".png");
                        File.WriteAllBytes(dest, Convert.FromBase64String(b64));
                        loc.Png = dest;
                        newIcon = true;
                    }
                    catch { }
                }
                if (isNew || newIcon) LoadImg(loc);
            }
            catch { }
        }
        var perfKeys = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(perfFile))
                foreach (var l in File.ReadAllLines(perfFile))
                {
                    var q = l.Split('|');
                    if (q.Length > 1) perfKeys[q[0] + "|" + q[1]] = true;
                }
        }
        catch { }
        var perfAdd = new List<string>();
        foreach (var l in lines)
        {
            try
            {
                if (l.StartsWith("M|"))
                {
                    var p = l.Substring(2).Split('|');
                    App loc;
                    if (p.Length < 5 || !map.TryGetValue(p[0], out loc)) continue;
                    var m = GetMeta(loc, true);
                    foreach (var t in p[1].Split(';'))
                    {
                        string ct = CleanTag(t);
                        if (ct.Length > 0 && !m.Has(ct)) m.Tags.Add(ct);
                    }
                    if (p[2] == "1") m.Done = true;
                    if (m.Goal.Length == 0) m.Goal = p[3];
                    if (m.Note.Length == 0) m.Note = p[4].Replace('¶', '\n');
                }
                else if (l.StartsWith("D|"))
                {
                    var p = l.Substring(2).Split('|');
                    int day; long sec; App loc;
                    if (p.Length >= 3 && int.TryParse(p[0], out day) && long.TryParse(p[2], out sec) && map.TryGetValue(p[1], out loc))
                        MaxDay(day, loc.Exe, sec);
                }
                else if (l.StartsWith("K|"))
                {
                    var p = l.Substring(2).Split('|');
                    long tk;
                    if (p.Length >= 2 && long.TryParse(p[1], out tk) && !achDone.ContainsKey(p[0])) achDone[p[0]] = tk;
                }
                else if (l.StartsWith("P|"))
                {
                    var p = l.Substring(2).Split('|');
                    App loc;
                    if (p.Length < 8 || !map.TryGetValue(p[0], out loc)) continue;
                    string key = loc.Exe.Replace('|', ' ') + "|" + p[1];
                    if (perfKeys.ContainsKey(key)) continue;
                    perfKeys[key] = true;
                    p[0] = loc.Exe.Replace('|', ' ');
                    perfAdd.Add(string.Join("|", p));
                }
                else if (l.StartsWith("V|") && avatar == null)
                {
                    File.WriteAllBytes(avatarPath, Convert.FromBase64String(l.Substring(2)));
                    using (var s = File.OpenRead(avatarPath))
                    using (var t = new Bitmap(s)) avatar = new Bitmap(t);
                }
                else if (l.StartsWith("B|") && bgSrc == null)
                {
                    string tmp = Path.Combine(dir, "bgimp.tmp");
                    File.WriteAllBytes(tmp, Convert.FromBase64String(l.Substring(2)));
                    SetBg(tmp);
                    try { File.Delete(tmp); } catch { }
                }
            }
            catch { }
        }
        try
        {
            if (perfAdd.Count > 0)
                File.AppendAllText(perfFile, string.Join(Environment.NewLine, perfAdd.ToArray()) + Environment.NewLine);
        }
        catch { }
        tagCache = null;
        SaveDays(); SaveMeta(); SaveAch();
        RankAll(); Relayout(); Save();
        CheckAch();
        profMsg = merged + " fusionné(s), " + added + " ajouté(s)" +
                  (missing > 0 ? ", " + missing + " introuvable(s) : lance la recherche des jeux puis réimporte le même fichier." : ".");
        Toast("Profil importé", merged + " fusionnés  •  " + added + " ajoutés" + (missing > 0 ? "  •  " + missing + " introuvables" : ""));
        Invalidate();
    }
}

// ======================= v0.0.5 : online update check =======================
partial class Canvas
{
    // Direct link to the published PLauncher.cs (GitHub "raw" link, Dropbox ?dl=1 link, ...). Edit this one line.
    const string UpdUrl = "https://raw.githubusercontent.com/caylloux-ux/plauncher/main/PLauncher.cs";
    static readonly string updDir = Path.Combine(dir, "upd");
    static readonly string updUrlFile = Path.Combine(dir, "update_url.txt");

    string remVer, remErr, remAsked, remHash, updSrcHash;
    bool remRev, remFirst = true;
    bool remBusy, updAuto, chkBusy;
    string remInfo, chkErr, dlErr;
    Timer chkTimer;
    Rectangle rUpdB, rUpdBtn;
    long remLast;

    static string EffUrl()
    {
        try
        {
            if (File.Exists(updUrlFile))
            {
                string u = File.ReadAllText(updUrlFile).Trim();
                if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return u;
            }
        }
        catch { }
        return UpdUrl;
    }

    void InitV5()
    {
        try { if (Directory.Exists(updDir)) foreach (var f in Directory.GetFiles(updDir)) File.Delete(f); } catch { }
        chkTimer = new Timer();
        chkTimer.Interval = 6000;
        chkTimer.Tick += (s, e) =>
        {
            chkTimer.Interval = 20 * 60 * 1000;
            CheckRemote();
        };
        if (lite) return;
        chkTimer.Start();
        HandleCreated += (s, e) =>
        {
            try
            {
                var f = FindForm();
                if (f != null) f.Activated += (s2, e2) =>
                {
                    if (DateTime.UtcNow.Ticks - remLast > 2L * 60 * TimeSpan.TicksPerSecond) CheckRemote();
                };
                if (f != null) f.Deactivate += (s3, e3) =>
                {
                    try { if (remVer != null && !updBusy && !remBusy && !AnyRunning()) InstallRemote(); } catch { }
                };
            }
            catch { }
        };
    }

    static byte[] FetchBytes(string url)
    {
        try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; } catch { }
        var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url + (url.IndexOf('?') < 0 ? "?" : "&") + "t=" + DateTime.UtcNow.Ticks);
        rq.Timeout = 15000;
        rq.ReadWriteTimeout = 30000;
        rq.UserAgent = "PLauncher/" + Ver;
        using (var rs = rq.GetResponse())
        using (var st = rs.GetResponseStream())
        using (var ms = new MemoryStream())
        {
            var buf = new byte[65536];
            int n;
            while ((n = st.Read(buf, 0, buf.Length)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > 8000000) return null;
            }
            return ms.ToArray();
        }
    }

    // returns the version found in a downloaded PLauncher.cs, or null if it does not look like one
    static string VerOf(byte[] data)
    {
        if (data == null || data.Length < 1000) return null;
        string text = Encoding.UTF8.GetString(data);
        if (text.IndexOf("class Canvas", StringComparison.Ordinal) < 0 || text.IndexOf("PLauncher", StringComparison.Ordinal) < 0) return null;
        return Rx1(text, "const string Ver = \"([^\"]+)\"");
    }

    static string HashOf(byte[] d)
    {
        if (d == null) return null;
        try
        {
            using (var h = System.Security.Cryptography.SHA1.Create())
            {
                var t = new byte[d.Length];
                int n = 0;
                for (int i = 0; i < d.Length; i++) if (d[i] != 13) t[n++] = d[i];
                var r = h.ComputeHash(t, 0, n);
                var sb = new StringBuilder();
                foreach (byte b in r) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
        catch { return null; }
    }

    static string LocalHash()
    {
        try { string f = Path.Combine(dir, "updhash.txt"); if (File.Exists(f)) return File.ReadAllText(f).Trim(); } catch { }
        return null;
    }

    void CheckRemote()
    {
        string url = EffUrl();
        if (remBusy || updBusy || chkBusy || url.IndexOf("VOTRE_", StringComparison.Ordinal) >= 0) return;
        chkBusy = true; chkErr = null;
        remLast = DateTime.UtcNow.Ticks;
        var th = new System.Threading.Thread(() =>
        {
            string nv = null, hh = null;
            try { var d = FetchBytes(url); nv = VerOf(d); if (nv != null) hh = HashOf(d); else chkErr = d == null ? "réponse vide" : "fichier distant invalide"; } catch (Exception ex) { chkErr = ex.Message; }
            try { BeginInvoke((Action)(() => RemoteChecked(nv, hh))); } catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.Start();
    }

    static void UpdLog(string s)
    {
        try
        {
            string f = Path.Combine(dir, "update.log");
            Directory.CreateDirectory(dir);
            if (File.Exists(f) && new FileInfo(f).Length > 60000) File.Delete(f);
            File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine);
        }
        catch { }
    }

    bool AnyRunning()
    {
        foreach (var a in apps) if (a.Runs > 0) return true;
        return false;
    }

    void RemoteChecked(string nv, string hh)
    {
        chkBusy = false;
        Version vn, vc;
        bool newer = false, rev = false;
        if (nv != null && Version.TryParse(nv, out vn) && Version.TryParse(Ver, out vc))
        {
            if (vn > vc) newer = true;
            else if (vn == vc && hh != null)
            {
                string lh = LocalHash();
                if (lh == null)
                {
                    // first time we see this install: take the published file as the baseline
                    try { File.WriteAllText(Path.Combine(dir, "updhash.txt"), hh); } catch { }
                }
                else if (!string.Equals(lh, hh, StringComparison.OrdinalIgnoreCase)) { newer = true; rev = true; }
            }
        }
        remInfo = nv == null ? "Vérification impossible : " + (chkErr ?? "erreur réseau")
            : (newer ? "Nouvelle version trouvée : v" + nv : "À jour (v" + Ver + ", GitHub : v" + nv + ")");
        Invalidate(Rectangle.Inflate(rSet, 6, 6));
        bool first = remFirst;
        if (nv != null) remFirst = false;
        try { chkTimer.Interval = nv == null ? 45000 : 20 * 60 * 1000; } catch { }
        UpdLog("check local=" + Ver + " remote=" + (nv ?? "?") + " newer=" + newer + " rev=" + rev + " first=" + first + " focus=" + ContainsFocus + " running=" + AnyRunning() + (chkErr != null ? " err=" + chkErr : ""));
        if (newer)
        {
            remVer = nv; remHash = hh; remRev = rev; updErr = false;
            string key = nv + "|" + hh;
            if (remAsked != key)
            {
                remAsked = key;
                Toast("Mise à jour disponible", "v" + nv + (rev ? " (révision)" : "") + " : installation automatique");
                // installs by itself at startup, or when the launcher is in the background
                if (!updBusy && (first || !ContainsFocus) && !AnyRunning()) { InstallRemote(); return; }
            }
        }
        else { remVer = null; remHash = null; remRev = false; }
        Relayout();
    }

    void InstallRemote()
    {
        if (remBusy || updBusy) return;
        string url = EffUrl();
        remBusy = true; remErr = null; updErr = false; updMsg = null;
        UpdLog("install: download " + url);
        Invalidate(rSide);
        var th = new System.Threading.Thread(() =>
        {
            byte[] data = null;
            dlErr = null;
            try { data = FetchBytes(url); } catch (Exception ex) { dlErr = ex.Message; }
            try { BeginInvoke((Action)(() => RemoteDownloaded(data))); } catch { }
        });
        th.IsBackground = true;
        th.Start();
    }

    void RemoteDownloaded(byte[] data)
    {
        remBusy = false;
        if (VerOf(data) == null) { UpdLog("download failed: " + (dlErr ?? "invalid file")); remErr = "Téléchargement impossible" + (dlErr != null ? " : " + dlErr : ". Réessaie plus tard."); Invalidate(rSide); return; }
        // exe déjà compilé (même fichier pour tout le monde, vérifié par SHA-256) : évite la compilation locale que les antivirus n'aiment pas
        string nvr = VerOf(data), eu = EffUrl();
        if (DevSrcFind() == null && !IsDevBuild() && nvr != null && eu.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            remBusy = true; Invalidate(rSide);
            string baseUrl = eu.Substring(0, eu.Length - 3);
            var th = new System.Threading.Thread(() =>
            {
                string tmp = null;
                try { tmp = FetchPrebuilt(baseUrl, nvr); } catch (Exception ex) { UpdLog("prebuilt error " + ex.Message); }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        remBusy = false;
                        if (tmp != null) { UpdLog("prebuilt ok " + nvr); updTo = nvr; updSrcHash = HashOf(data); BackupData(); InstallUpdate(tmp); }
                        else CompileRemote(data);
                    }));
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
            return;
        }
        CompileRemote(data);
    }

    // télécharge PLauncher.exe + PLauncher.exe.sha256 (« empreinte » sur la première ligne), vérifie l'empreinte et la version ; null si indisponible
    static string FetchPrebuilt(string baseUrl, string ver)
    {
        byte[] exe = FetchBytes(baseUrl + "exe");
        byte[] sh = FetchBytes(baseUrl + "exe.sha256");
        if (exe == null || sh == null || exe.Length < 100000 || exe[0] != (byte)'M' || exe[1] != (byte)'Z') return null;
        string want = Encoding.ASCII.GetString(sh).Trim().Split(new char[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
        string got;
        using (var h = System.Security.Cryptography.SHA256.Create())
        {
            var hb = h.ComputeHash(exe);
            var sbh = new StringBuilder();
            foreach (byte b in hb) sbh.Append(b.ToString("x2"));
            got = sbh.ToString();
        }
        if (got != want) return null;
        Directory.CreateDirectory(updDir);
        string f = Path.Combine(updDir, "PLauncher_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(f, exe);
        string fv = null;
        try { fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileVersion; } catch { }
        if (fv != ver + ".0") { try { File.Delete(f); } catch { } return null; }
        return f;
    }

    // copie de sécurité des données (petits fichiers du dossier de données) avant toute installation ; on garde les 3 dernières
    void BackupData()
    {
        try
        {
            string root = Path.Combine(dir, "backup");
            string bd = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-v" + Ver);
            Directory.CreateDirectory(bd);
            foreach (string f in Directory.GetFiles(dir))
            {
                try { if (new FileInfo(f).Length < 20 * 1024 * 1024) File.Copy(f, Path.Combine(bd, Path.GetFileName(f)), true); } catch { }
            }
            var olds = new List<string>(Directory.GetDirectories(root));
            olds.Sort();
            for (int i = 0; i < olds.Count - 3; i++) try { Directory.Delete(olds[i], true); } catch { }
        }
        catch { }
    }

    void CompileRemote(byte[] data)
    {
        try
        {
            Directory.CreateDirectory(updDir);
            string f = Path.Combine(updDir, "PLauncher_" + Guid.NewGuid().ToString("N") + ".cs");
            File.WriteAllBytes(f, data);
            updAuto = true;
            StartUpdate(f);
            if (updBusy) updSrcHash = HashOf(data);
        }
        catch { remErr = "Impossible d'enregistrer la mise à jour."; }
        Invalidate(rSide);
    }

    bool UpdShown() { return remVer != null || remBusy || updBusy || remErr != null; }

    Rectangle UpdBannerRect()
    {
        var S = rSide;
        if (S.Width <= 0 || !UpdShown()) return Rectangle.Empty;
        return new Rectangle(S.X + 12, S.Bottom - 104, S.Width - 24, 92);
    }

    bool UpdHot(Point pt)
    {
        var r = UpdBannerRect();
        return !r.IsEmpty && !remBusy && !updBusy && rUpdBtn.Contains(pt);
    }

    bool UpdBannerClick(Point pt)
    {
        var r = UpdBannerRect();
        if (r.IsEmpty || !r.Contains(pt)) return false;
        if (rUpdBtn.Contains(pt) && !remBusy && !updBusy) InstallRemote();
        return true;
    }

    void DrawUpdBanner(Graphics g)
    {
        var r = UpdBannerRect();
        rUpdB = r;
        if (r.IsEmpty) { rUpdBtn = Rectangle.Empty; return; }
        string err = remErr ?? (updErr ? updMsg : null);
        bool busy = remBusy || updBusy;
        using (var p = RA(r, 5))
        {
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var b = new SolidBrush(Color.FromArgb(40, Gold))) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p);
        }
        string title = err != null ? "Mise à jour échouée" : (busy ? (remBusy ? "Téléchargement…" : "Compilation en cours…") : "Mise à jour disponible");
        Txt(g, title, fB, err != null ? Color.FromArgb(226, 100, 100) : Gold, new RectangleF(r.X + 12, r.Y + 8, r.Width - 24, 18), sfLM);
        string sub = err != null ? err : (busy ? "Ne ferme pas PLauncher" : "v" + Ver + "  →  v" + remVer + (remRev ? " (révision)" : ""));
        Txt(g, sub, fS, cSub, new RectangleF(r.X + 12, r.Y + 28, r.Width - 24, 30), sfLW);
        if (busy) { rUpdBtn = Rectangle.Empty; return; }
        rUpdBtn = new Rectangle(r.X + 12, r.Bottom - 38, r.Width - 24, 28);
        using (var p = RA(rUpdBtn, 5))
        using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, err != null ? "Réessayer" : "Télécharger et installer", fB, Color.FromArgb(40, 30, 0), rUpdBtn, sfCM);
    }
}

// ======================= v0.0.6 : editable profile name =======================
partial class Canvas
{
    static readonly string namePath = Path.Combine(dir, "name.txt");
    string nick;
    bool nameLoaded, nameHot;

    // display name: the custom one if set, else the Windows user name
    string ProfName()
    {
        if (OlOn && OlLogged && !string.IsNullOrEmpty(OlPseudo)) return OlPseudo;   // un seul profil : celui du compte Online
        if (!nameLoaded)
        {
            nameLoaded = true;
            try
            {
                if (File.Exists(namePath))
                {
                    string l = File.ReadAllText(namePath).Trim();
                    int i = l.IndexOf('|');
                    if (i > 0 && string.Equals(l.Substring(0, i), Environment.UserName, StringComparison.OrdinalIgnoreCase))
                    {
                        string n = l.Substring(i + 1).Trim();
                        if (n.Length > 0) nick = n;
                    }
                }
            }
            catch { }
        }
        return string.IsNullOrEmpty(nick) ? Environment.UserName : nick;
    }

    Color cCol(bool hot) { return hot ? Gold : cText; }

    Rectangle ProfNameRect()
    {
        if (!profOpen || rProf.IsEmpty) return Rectangle.Empty;
        return new Rectangle(rProf.X + 104, rProf.Y + 20, rProf.Width - 120, 28);
    }

    void EditName()
    {
        if (OlOn && OlLogged) return;   // le pseudo est celui du compte Online (changement via demande au développeur)
        EditText(ProfNameRect(), ProfName(), false, v =>
        {
            v = (v ?? "").Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (v.Length > 24) v = v.Substring(0, 24).Trim();
            nick = v.Length == 0 || v == Environment.UserName ? null : v;
            nameLoaded = true;
            try
            {
                Directory.CreateDirectory(dir);
                if (nick == null) { if (File.Exists(namePath)) File.Delete(namePath); }
                else File.WriteAllText(namePath, Environment.UserName + "|" + nick);
                BotEvent("custom", 1);
            }
            catch { }
            Invalidate();
        });
    }
}

// ======================= v0.0.10 : onglet Messages (groupes chiffrés, relais Google Apps Script) =======================
class ChatMsg
{
    public string Id, Cid, Name, Text;
    public long Ts, Seq;
    public bool Pending, Failed;
}

class ChatRoom
{
    public string Code, Label, Rid;
    public byte[] Enc, Mac;
    public long After;
    public int Unread;
    public bool Synced;
    public List<ChatMsg> Msgs = new List<ChatMsg>();
}

class ChatTop { public string Title; public long Sec; public int Ram, Cpu, Gpu, Lvl; }

class ChatStat
{
    public long Total, Week;
    public int Games, Favs, Streak, Ach, AchTot;
    public double RamTot;
    public List<ChatTop> Tops = new List<ChatTop>();
}

class ChatItem { public ChatMsg M; public ChatStat St; public int Y, H, W; public bool Name, Perf; public string Txt; }
class PerfInfo { public int N; public double Ram, Peak, Cpu, Gpu = -1; }
class ChatOut { public ChatMsg M; public string Data; public bool Ok; }
class ChatIn { public long Seq; public string Data; }
class ChatJob
{
    public ChatRoom R;
    public long After;
    public bool Err;
    public List<ChatOut> Out = new List<ChatOut>();
    public List<ChatIn> In = new List<ChatIn>();
}

partial class Canvas
{
    static readonly string roomsFile = Path.Combine(dir, "rooms.txt");
    static readonly string chatFile = Path.Combine(dir, "chatlog.txt");
    static readonly string chatUrlFile = Path.Combine(dir, "chat_url.txt");
    const string CodeAlpha = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    static readonly Color[] AvCols =
    {
        Color.FromArgb(222, 84, 104), Color.FromArgb(240, 150, 50), Color.FromArgb(80, 160, 230),
        Color.FromArgb(100, 190, 120), Color.FromArgb(170, 110, 220), Color.FromArgb(50, 190, 190)
    };

    List<ChatRoom> rooms = new List<ChatRoom>();
    int roomIdx, chatSy, chatMax, chatLayW;
    string chatCid, chatUrl, chatStatus, chatProf, joinErr;
    long chatUrlTry;
    bool chatBusy, chatLoaded, chatDirty = true, chatStick = true, chatUnread, chatResolved;
    ChatRoom chatLayRoom;
    Timer chatTimer, caretTimer;
    List<ChatItem> chatLay = new List<ChatItem>();

    // custom text field (drawn by us, so it matches the UI)
    int tbMode, tbPos;      // 0 none, 1 message, 2 join code, 3 rename
    string tbText = "";
    bool caretOn = true;
    int copiedTick, leaveTick, clearTick;

    Rectangle rTabMsg, rMsgList, rMsgHead, rMsgBody, rMsgIn, rMsgSend, rMsgStats, rMsgNew, rMsgJoin, rJoinIn, rJoinOk, rBigNew, rBigJoin;
    Rectangle rSideName, rSideCopy, rSideClear, rSideLeave, rSideBack;
    List<KeyValuePair<Rectangle, ChatRoom>> rowHits = new List<KeyValuePair<Rectangle, ChatRoom>>();
    List<KeyValuePair<Rectangle, string>> memHits = new List<KeyValuePair<Rectangle, string>>();
    List<KeyValuePair<Rectangle, string>> statHits = new List<KeyValuePair<Rectangle, string>>();

    void InitV6()
    {
        chatTimer = new Timer();
        chatTimer.Interval = 10000;
        chatTimer.Tick += (s, e) =>
        {
            chatTimer.Interval = tab == 2 ? 4000 : 90000;
            if (rooms.Count > 0) ChatSync();
        };
        caretTimer = new Timer();
        caretTimer.Interval = 530;
        caretTimer.Tick += (s, e) =>
        {
            if (tab != 2) return;
            bool redraw = false;
            if (tbMode != 0) { caretOn = !caretOn; redraw = true; }
            if (copiedTick != 0 && Environment.TickCount - copiedTick > 2500) { copiedTick = 0; redraw = true; }
            if (leaveTick != 0 && Environment.TickCount - leaveTick > 4000) { leaveTick = 0; redraw = true; }
            if (clearTick != 0 && Environment.TickCount - clearTick > 2500) { clearTick = 0; redraw = true; }
            if (redraw) Invalidate();
        };
        LoadChat();
        chatTimer.Start();
        caretTimer.Start();
    }

    // ---------- helpers ----------
    static string RandHex(int n)
    {
        var b = new byte[n];
        using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider()) rng.GetBytes(b);
        var sb = new StringBuilder();
        foreach (byte x in b) sb.Append(x.ToString("x2"));
        return sb.ToString();
    }

    static string NewCode()
    {
        var b = new byte[16];
        using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider()) rng.GetBytes(b);
        var sb = new StringBuilder();
        foreach (byte x in b) sb.Append(CodeAlpha[x & 31]);
        return sb.ToString();
    }

    static string NormCode(string s)
    {
        if (s == null) return null;
        var sb = new StringBuilder();
        foreach (char c in s.ToUpperInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        string n = sb.ToString();
        if (n.Length == 18 && n.StartsWith("PL", StringComparison.Ordinal)) n = n.Substring(2);
        if (n.Length != 16) return null;
        foreach (char c in n) if (CodeAlpha.IndexOf(c) < 0) return null;
        return n;
    }

    static string FmtCode(string n)
    {
        return "PL-" + n.Substring(0, 4) + "-" + n.Substring(4, 4) + "-" + n.Substring(8, 4) + "-" + n.Substring(12, 4);
    }

    static long NowSec()
    {
        return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    }

    static string B64u(byte[] b)
    {
        return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    static byte[] UnB64u(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        while (s.Length % 4 != 0) s += "=";
        return Convert.FromBase64String(s);
    }

    static string SizeTxt(long b)
    {
        if (b < 1024) return b + " o";
        if (b < 1048576) return (b / 1024.0).ToString("0.#") + " Ko";
        return (b / 1048576.0).ToString("0.#") + " Mo";
    }

    long ChatBytes()
    {
        try { return File.Exists(chatFile) ? new FileInfo(chatFile).Length : 0; } catch { return 0; }
    }

    ChatRoom CurRoom()
    {
        if (botRoom != null && (botSel || rooms.Count == 0)) return botRoom;
        if (rooms.Count == 0) return null;
        if (roomIdx >= rooms.Count) roomIdx = rooms.Count - 1;
        if (roomIdx < 0) roomIdx = 0;
        return rooms[roomIdx];
    }

    ChatRoom RoomById(string rid)
    {
        foreach (var r in rooms) if (r.Rid == rid) return r;
        return null;
    }

    // keys: 32 bytes encryption + 32 bytes MAC + 10 bytes for the public room id, all derived from the secret code
    ChatRoom MakeRoom(string code, string label)
    {
        string n = NormCode(code);
        if (n == null) return null;
        var r = new ChatRoom();
        r.Code = FmtCode(n);
        r.Label = string.IsNullOrEmpty(label) ? "Groupe" : label;
        byte[] k;
        using (var kd = new System.Security.Cryptography.Rfc2898DeriveBytes(n, Encoding.UTF8.GetBytes("PLauncher chat v1"), 20000))
            k = kd.GetBytes(96);
        r.Enc = new byte[32]; r.Mac = new byte[32];
        Buffer.BlockCopy(k, 0, r.Enc, 0, 32);
        Buffer.BlockCopy(k, 32, r.Mac, 0, 32);
        var sb = new StringBuilder("r");
        for (int i = 64; i < 74; i++) sb.Append(k[i].ToString("x2"));
        r.Rid = sb.ToString();
        return r;
    }

    // AES-CBC + HMAC-SHA256 (encrypt then MAC)
    static string Seal(ChatRoom r, string plain)
    {
        byte[] pt = Encoding.UTF8.GetBytes(plain);
        using (var aes = new System.Security.Cryptography.RijndaelManaged())
        {
            aes.Key = r.Enc;
            aes.Mode = System.Security.Cryptography.CipherMode.CBC;
            aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
            aes.GenerateIV();
            byte[] ct;
            using (var t = aes.CreateEncryptor()) ct = t.TransformFinalBlock(pt, 0, pt.Length);
            var body = new byte[16 + ct.Length];
            Buffer.BlockCopy(aes.IV, 0, body, 0, 16);
            Buffer.BlockCopy(ct, 0, body, 16, ct.Length);
            byte[] tag;
            using (var h = new System.Security.Cryptography.HMACSHA256(r.Mac)) tag = h.ComputeHash(body);
            var all = new byte[body.Length + 16];
            Buffer.BlockCopy(body, 0, all, 0, body.Length);
            Buffer.BlockCopy(tag, 0, all, body.Length, 16);
            return "m" + B64u(all);
        }
    }

    static string Unseal(ChatRoom r, string data)
    {
        try
        {
            if (data == null || data.Length < 10 || data[0] != 'm') return null;
            byte[] all = UnB64u(data.Substring(1));
            if (all.Length < 16 + 16 + 16) return null;
            int bl = all.Length - 16;
            var body = new byte[bl];
            Buffer.BlockCopy(all, 0, body, 0, bl);
            byte[] tag;
            using (var h = new System.Security.Cryptography.HMACSHA256(r.Mac)) tag = h.ComputeHash(body);
            int diff = 0;
            for (int i = 0; i < 16; i++) diff |= tag[i] ^ all[bl + i];
            if (diff != 0) return null;
            var iv = new byte[16];
            Buffer.BlockCopy(body, 0, iv, 0, 16);
            using (var aes = new System.Security.Cryptography.RijndaelManaged())
            {
                aes.Key = r.Enc; aes.IV = iv;
                aes.Mode = System.Security.Cryptography.CipherMode.CBC;
                aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
                using (var t = aes.CreateDecryptor())
                {
                    byte[] pt = t.TransformFinalBlock(body, 16, body.Length - 16);
                    return Encoding.UTF8.GetString(pt);
                }
            }
        }
        catch { return null; }
    }

    // ---------- storage ----------
    void LoadChat()
    {
        if (chatLoaded) return;
        chatLoaded = true;
        try
        {
            if (File.Exists(roomsFile))
                foreach (var l in File.ReadAllLines(roomsFile))
                {
                    if (l.StartsWith("@")) { chatCid = l.Substring(1).Trim(); continue; }
                    var p = l.Split('|');
                    if (p.Length < 3) continue;
                    var r = MakeRoom(p[0], p[1]);
                    if (r == null || RoomById(r.Rid) != null) continue;
                    long.TryParse(p[2], out r.After);
                    r.Synced = r.After > 0;
                    rooms.Add(r);
                }
            if (string.IsNullOrEmpty(chatCid)) { chatCid = RandHex(8); SaveRooms(); }
            if (File.Exists(chatFile))
                foreach (var l in File.ReadAllLines(chatFile))
                {
                    try
                    {
                        var p = l.Split('|');
                        if (p.Length < 7) continue;
                        var r = RoomById(p[0]);
                        if (r == null) continue;
                        var m = new ChatMsg();
                        long.TryParse(p[1], out m.Seq);
                        long.TryParse(p[2], out m.Ts);
                        m.Id = p[3]; m.Cid = p[4]; m.Name = p[5];
                        m.Text = Encoding.UTF8.GetString(Convert.FromBase64String(p[6]));
                        m.Pending = m.Seq == 0 && m.Cid == chatCid;
                        r.Msgs.Add(m);
                    }
                    catch { }
                }
        }
        catch { }
        if (string.IsNullOrEmpty(chatCid)) chatCid = RandHex(8);
        try
        {
            if (File.Exists(chatUrlFile))
            {
                string u = File.ReadAllText(chatUrlFile).Trim();
                if (u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) chatUrl = u;
            }
        }
        catch { }
    }

    void SaveRooms()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("@" + chatCid);
            foreach (var r in rooms) sb.AppendLine(r.Code + "|" + r.Label.Replace('|', ' ') + "|" + r.After);
            Directory.CreateDirectory(dir);
            File.WriteAllText(roomsFile, sb.ToString());
        }
        catch { }
    }

    void SaveLog()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var r in rooms)
                foreach (var m in r.Msgs)
                    sb.AppendLine(r.Rid + "|" + m.Seq + "|" + m.Ts + "|" + m.Id + "|" + m.Cid + "|" + (m.Name ?? "").Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ') + "|" +
                                  Convert.ToBase64String(Encoding.UTF8.GetBytes(m.Text ?? "")));
            Directory.CreateDirectory(dir);
            File.WriteAllText(chatFile, sb.ToString());
        }
        catch { }
    }

    // ---------- network ----------
    void ChatSync()
    {
        LoadChat();
        if (chatBusy || rooms.Count == 0) return;
        if (!chatResolved) { ResolveChatUrl(); return; }
        if (chatUrl == null) { ResolveChatUrl(); return; }
        chatBusy = true;
        chatStatus = "Synchronisation…";
        if ((tab == 2)) Invalidate();
        var jobs = new List<ChatJob>();
        foreach (var r in rooms)
        {
            var j = new ChatJob();
            j.R = r; j.After = r.After;
            foreach (var m in r.Msgs)
                if (m.Pending && m.Cid == chatCid)
                {
                    var o = new ChatOut();
                    o.M = m;
                    o.Data = Seal(r, m.Id + "\n" + m.Cid + "\n" + m.Name + "\n" + m.Ts + "\n" + m.Text);
                    j.Out.Add(o);
                }
            jobs.Add(j);
        }
        string url = chatUrl;
        var th = new System.Threading.Thread(() =>
        {
            foreach (var j in jobs)
            {
                try
                {
                    string rid = j.R.Rid;
                    foreach (var o in j.Out)
                    {
                        try
                        {
                            byte[] b = FetchBytes(url + "?act=send&room=" + rid + "&data=" + Uri.EscapeDataString(o.Data));
                            o.Ok = b != null && Encoding.UTF8.GetString(b).StartsWith("OK");
                        }
                        catch { o.Ok = false; }
                    }
                    long after = j.After;
                    for (int round = 0; round < 6; round++)
                    {
                        byte[] b = FetchBytes(url + "?room=" + rid + "&after=" + after);
                        if (b == null) { j.Err = true; break; }
                        string[] lines = Encoding.UTF8.GetString(b).Split('\n');
                        if (lines.Length == 0 || !lines[0].StartsWith("OK")) { j.Err = true; break; }
                        int got = 0;
                        for (int i = 1; i < lines.Length; i++)
                        {
                            var f = lines[i].Trim().Split('\t');
                            long sq;
                            if (f.Length < 3 || !long.TryParse(f[0], out sq)) continue;
                            var ci = new ChatIn();
                            ci.Seq = sq; ci.Data = f[2];
                            j.In.Add(ci);
                            if (sq > after) after = sq;
                            got++;
                        }
                        if (got < 150) break;
                    }
                }
                catch { j.Err = true; }
            }
            try { BeginInvoke((Action)(() => ChatDone(jobs))); } catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.Start();
    }

    void ResolveChatUrl()
    {
        if (chatBusy) return;
        string up = EffUrl();
        if (up.IndexOf("VOTRE_", StringComparison.Ordinal) >= 0)
        {
            chatResolved = true;
            if (chatUrl == null) { chatStatus = "Messagerie non configurée"; if ((tab == 2)) Invalidate(); }
            else ChatSync();
            return;
        }
        if (DateTime.UtcNow.Ticks - chatUrlTry < 3L * 60 * TimeSpan.TicksPerSecond) return;
        chatUrlTry = DateTime.UtcNow.Ticks;
        chatBusy = true;
        chatStatus = "Recherche du relais…";
        if ((tab == 2)) Invalidate();
        string cu = up.Substring(0, up.LastIndexOf('/') + 1) + "chat.txt";
        var th = new System.Threading.Thread(() =>
        {
            string u = null;
            try
            {
                byte[] b = FetchBytes(cu);
                if (b != null)
                {
                    string t = Encoding.UTF8.GetString(b).Trim();
                    int i = t.IndexOfAny(new char[] { '\r', '\n', ' ' });
                    if (i > 0) t = t.Substring(0, i);
                    if (t.StartsWith("https://script.google.com/", StringComparison.OrdinalIgnoreCase)) u = t;
                }
            }
            catch { }
            try { BeginInvoke((Action)(() => ChatUrlFound(u))); } catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.Start();
    }

    void ChatUrlFound(string u)
    {
        chatBusy = false;
        chatResolved = true;
        if (u != null)
        {
            chatUrl = u;
            try { File.WriteAllText(chatUrlFile, u); } catch { }
        }
        if (chatUrl != null) { chatStatus = null; ChatSync(); }
        else
        {
            chatStatus = "Relais introuvable (chat.txt manquant sur GitHub)";
            if ((tab == 2)) Invalidate();
        }
    }

    void ChatDone(List<ChatJob> jobs)
    {
        chatBusy = false;
        int fresh = 0;
        string who = null, what = null;
        bool anyErr = false;
        foreach (var j in jobs)
        {
            var r = j.R;
            if (!rooms.Contains(r)) continue;
            if (j.Err) anyErr = true;
            foreach (var o in j.Out) { o.M.Failed = !o.Ok; if (o.Ok) o.M.Pending = false; }
            foreach (var ci in j.In)
            {
                if (ci.Seq > r.After) r.After = ci.Seq;
                string pl = Unseal(r, ci.Data);
                if (pl == null) continue;
                var p = pl.Split(new char[] { '\n' }, 5);
                if (p.Length < 5) continue;
                ChatMsg ex = null;
                foreach (var m in r.Msgs) if (m.Id == p[0]) { ex = m; break; }
                if (ex != null) { ex.Seq = ci.Seq; ex.Pending = false; ex.Failed = false; continue; }
                var nm = new ChatMsg();
                nm.Id = p[0]; nm.Cid = p[1]; nm.Name = p[2];
                long.TryParse(p[3], out nm.Ts);
                nm.Text = p[4]; nm.Seq = ci.Seq;
                r.Msgs.Add(nm);
                if (nm.Cid != chatCid && r.Synced)
                {
                    fresh++; who = nm.Name; what = nm.Text;
                    if (!((tab == 2) && CurRoom() == r)) r.Unread++;
                }
            }
            if (!j.Err) r.Synced = true;
            r.Msgs.Sort((x, y) =>
            {
                int c = x.Ts.CompareTo(y.Ts);
                if (c == 0) c = x.Seq.CompareTo(y.Seq);
                if (c == 0) c = string.CompareOrdinal(x.Id, y.Id);
                return c;
            });
            if (r.Msgs.Count > 500) r.Msgs.RemoveRange(0, r.Msgs.Count - 500);
        }
        chatUnread = false;
        foreach (var r in rooms) if (r.Unread > 0) chatUnread = true;
        chatStatus = anyErr ? "Hors ligne : nouvel essai bientôt" : "À jour";
        chatDirty = true;
        SaveRooms(); SaveLog();
        if (fresh > 0 && !(tab == 2))
        {
            if (what != null && what.Length > 60) what = what.Substring(0, 60) + "…";
            Toast(who ?? "Nouveau message", what ?? "");
        }
        Invalidate(Rectangle.Inflate(rTabMsg, 8, 8));
        if ((tab == 2)) Invalidate();
    }

    // ---------- stats sharing ----------
    static string CleanT(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in (s ?? ""))
            if (c != '|' && c != '~' && c != ';' && !char.IsControl(c)) sb.Append(c);
        string r = sb.ToString().Trim();
        return r.Length > 22 ? r.Substring(0, 22) : r;
    }

    void PerfOf(string exe, out double ram, out double cpu, out double gpu, out int sess)
    {
        ram = 0; cpu = 0; gpu = -1; sess = 0;
        double sg = 0; int ng = 0;
        try
        {
            if (!File.Exists(perfFile)) return;
            string key = exe.Replace('|', ' ');
            foreach (var l in File.ReadAllLines(perfFile))
            {
                var p = l.Split('|');
                if (p.Length < 8 || !string.Equals(p[0], key, StringComparison.OrdinalIgnoreCase)) continue;
                long ra, cp, gp;
                long.TryParse(p[3], out ra); long.TryParse(p[5], out cp);
                ram += ra; cpu += cp;
                if (long.TryParse(p[6], out gp)) { sg += gp; ng++; }
                sess++;
            }
        }
        catch { }
        if (sess > 0) { ram /= sess; cpu /= sess; if (ng > 0) gpu = sg / ng; }
    }

    string BuildStatsText()
    {
        double tot = TotalSec();
        int cur, best;
        StreakInfo(out cur, out best);
        long week = 0;
        var today = DateTime.Now.Date;
        for (int i = 0; i < 7; i++)
        {
            Dictionary<string, long> dm;
            if (dayLog.TryGetValue(DayKey(today.AddDays(-i)), out dm))
                foreach (var kv in dm) week += kv.Value;
        }
        var byPlay = new List<App>(apps);
        byPlay.Sort((x, y) => y.PlaySec.CompareTo(x.PlaySec));
        double totRam = TotalRamMb();
        var sb = new StringBuilder();
        sb.Append("\u0001STAT|1|").Append((long)tot).Append('|').Append(apps.Count).Append('|').Append((int)FavCount()).Append('|')
          .Append(week).Append('|').Append(best).Append('|').Append(UnlockedCount()).Append('|').Append(achs.Count).Append('|')
          .Append((int)totRam).Append('|');
        int n = 0;
        foreach (var a in byPlay)
        {
            if (n >= 3 || a.PlaySec <= 0) break;
            double ram, cpu, gpu; int sess;
            PerfOf(a.Exe, out ram, out cpu, out gpu, out sess);
            int lvl = -1;
            if (sess > 0) { int l; Verdict(totRam > 0 ? ram / totRam * 100.0 : 0, ram, cpu, gpu, out l); lvl = l; }
            if (n > 0) sb.Append(';');
            sb.Append(CleanT(a.Label)).Append('~').Append(a.PlaySec).Append('~').Append((int)ram).Append('~').Append((int)cpu).Append('~')
              .Append((int)gpu).Append('~').Append(lvl);
            n++;
        }
        return sb.ToString();
    }

    static ChatStat ParseStat(string t)
    {
        if (t == null || !t.StartsWith("\u0001STAT|", StringComparison.Ordinal)) return null;
        try
        {
            var p = t.Split('|');
            if (p.Length < 10) return null;
            var s = new ChatStat();
            long.TryParse(p[2], out s.Total); int.TryParse(p[3], out s.Games); int.TryParse(p[4], out s.Favs);
            long.TryParse(p[5], out s.Week); int.TryParse(p[6], out s.Streak); int.TryParse(p[7], out s.Ach);
            int.TryParse(p[8], out s.AchTot); double.TryParse(p[9], out s.RamTot);
            if (p.Length > 10 && p[10].Length > 0)
                foreach (var en in p[10].Split(';'))
                {
                    var f = en.Split('~');
                    if (f.Length < 6) continue;
                    var tp = new ChatTop();
                    tp.Title = f[0];
                    long.TryParse(f[1], out tp.Sec); int.TryParse(f[2], out tp.Ram); int.TryParse(f[3], out tp.Cpu);
                    int.TryParse(f[4], out tp.Gpu); int.TryParse(f[5], out tp.Lvl);
                    s.Tops.Add(tp);
                }
            return s;
        }
        catch { return null; }
    }

    static string VerdTxt(int lvl)
    {
        return lvl == 2 ? "Consommation trop élevée" : (lvl == 0 ? "Logiciel léger" : (lvl == 1 ? "Consommation bonne" : "Consommation non mesurée"));
    }

    static Color VerdCol(int lvl)
    {
        return lvl == 2 ? Color.FromArgb(226, 100, 100) : (lvl == 0 ? Color.FromArgb(90, 200, 230) : (lvl == 1 ? Color.FromArgb(60, 200, 110) : Color.FromArgb(150, 150, 150)));
    }

    static string ConsTxt(ChatTop t)
    {
        if (t.Lvl < 0) return "Consommation non mesurée";
        return "RAM " + Mb(t.Ram) + "  ·  CPU " + t.Cpu + " %" + (t.Gpu >= 0 ? "  ·  GPU " + t.Gpu + " %" : "");
    }

    ChatStat LastStat(ChatRoom r, string cid, out long ts)
    {
        ts = 0;
        for (int i = r.Msgs.Count - 1; i >= 0; i--)
        {
            var m = r.Msgs[i];
            if (m.Cid != cid) continue;
            var s = ParseStat(m.Text);
            if (s != null) { ts = m.Ts; return s; }
        }
        return null;
    }

    void ShareStats()
    {
        if (CurRoom() == null) return;
        if (CurRoom() == botRoom) { BotInput("mes stats"); return; }
        if (!ChatPost(BuildStatsText(), true)) return;
        Unlock("share");
    }

    void ShareToChat()
    {
        if (botRoom != null && CurRoom() == botRoom && rooms.Count > 0) botSel = false;
        if (CurRoom() == null || CurRoom() == botRoom)
        {
            shareMsg = "Crée ou rejoins d'abord un groupe dans l'onglet Messages.";
            Invalidate(rHubP);
            return;
        }
        if (!ChatPost(BuildStatsText(), true)) { Invalidate(rHubP); return; }
        Unlock("share");
        CloseHub();
        SetTab(2);
    }

    // ---------- actions ----------
    bool ChatPost(string text, bool stat)
    {
        var r = CurRoom();
        if (r == null) return false;
        if (r == botRoom) { BotInput(stat ? "mes stats" : text); return true; }
        text = (text ?? "").Trim();
        if (text.Length == 0) return false;
        if (stat)
        {
            long left = StatLeftSec();
            if (left > 0)
            {
                shareMsg = "Carte de stats déjà envoyée : réessaie dans " + FmtLeft(left) + ".";
                chatStatus = shareMsg;
                Invalidate();
                return false;
            }
            statLast = DateTime.UtcNow.Ticks;
            SaveInput();
        }
        if (!stat && text.Length > 300) text = text.Substring(0, 300);
        var m = new ChatMsg();
        m.Id = RandHex(4); m.Cid = chatCid;
        m.Name = ProfName().Replace('\n', ' ').Replace('\r', ' ');
        m.Ts = NowSec(); m.Text = text; m.Pending = true;
        r.Msgs.Add(m);
        chatDirty = true; chatStick = true;
        SaveLog();
        Invalidate();
        ChatSync();
        return true;
    }

    void NewRoom()
    {
        var r = MakeRoom(NewCode(), "Groupe " + (rooms.Count + 1));
        if (r == null) return;
        r.Synced = true;
        rooms.Add(r);
        SelectRoom(r);
        SaveRooms();
        try { Clipboard.SetText(r.Code); chatStatus = "Code copié : envoie-le à tes amis"; copiedTick = Environment.TickCount; }
        catch { chatStatus = hideCodes ? "Copie impossible (code masqué dans les Réglages)" : "Code du groupe : " + r.Code; }
        Invalidate();
        ChatSync();
    }

    void JoinCommit()
    {
        var r = MakeRoom(tbText, "Groupe " + (rooms.Count + 1));
        if (r == null) { joinErr = "Code invalide. Il ressemble à PL-XXXX-XXXX-XXXX-XXXX"; Invalidate(); return; }
        joinErr = null;
        var ex = RoomById(r.Rid);
        if (ex != null) SelectRoom(ex);
        else { rooms.Add(r); SelectRoom(r); SaveRooms(); }
        Invalidate();
        ChatSync();
    }

    void RenameCommit()
    {
        var r = CurRoom();
        string v = (tbText ?? "").Replace('|', ' ').Trim();
        if (v.Length > 24) v = v.Substring(0, 24);
        if (r != null && v.Length > 0) { r.Label = v; SaveRooms(); }
        TbMode(r != null ? 1 : 0, "");
    }

    void SelectRoom(ChatRoom r)
    {
        if (botRoom != null && r == botRoom)
        {
            botSel = true; chatProf = null; joinErr = null; leaveTick = 0;
            chatDirty = true; chatStick = true;
            TbMode(1, "");
            BotOpened();
            return;
        }
        int i = rooms.IndexOf(r);
        if (i < 0) return;
        botSel = false;
        roomIdx = i;
        r.Unread = 0;
        chatProf = null; joinErr = null; leaveTick = 0;
        chatDirty = true; chatStick = true;
        chatUnread = false;
        foreach (var x in rooms) if (x.Unread > 0) chatUnread = true;
        TbMode(1, "");
    }

    void TabChanged()
    {
        if (srchBox != null) srchBox.Visible = tab < 2;
        if (tab == 2)
        {
            LoadChat();
            var r = CurRoom();
            if (r != null) r.Unread = 0;
            chatUnread = false;
            foreach (var x in rooms) if (x.Unread > 0) chatUnread = true;
            chatStick = true; chatDirty = true; chatProf = null; joinErr = null;
            TbMode(r != null ? 1 : 0, "");
            ChatSync();
            if (chatTimer != null) chatTimer.Interval = 4000;
            if (r != null && r == botRoom) BotOpened();
            OlOpened();
        }
        else tbMode = 0;
        PollCtl();
    }

    void LeaveRoom()
    {
        var r = CurRoom();
        if (r == null) return;
        rooms.Remove(r);
        if (roomIdx >= rooms.Count) roomIdx = Math.Max(0, rooms.Count - 1);
        SaveRooms(); SaveLog();
        chatProf = null; leaveTick = 0; chatDirty = true;
        TbMode(CurRoom() != null ? 1 : 0, "");
        Invalidate();
    }

    // ---------- text field ----------
    void TbMode(int m, string init)
    {
        tbMode = m; tbText = init ?? ""; tbPos = tbText.Length; caretOn = true;
        if (m != 0) Focus();
        Invalidate();
    }

    void TbInsert(string s)
    {
        if (tbMode == 0 || string.IsNullOrEmpty(s)) return;
        int max = tbMode == 1 ? 300 : (tbMode == 2 ? 40 : (tbMode == 10 ? 2000 : 24));
        var sb = new StringBuilder();
        foreach (char c in s) if (!char.IsControl(c)) sb.Append(c);
        string add = sb.ToString();
        if (add.Length == 0) return;
        if (tbText.Length + add.Length > max) add = add.Substring(0, Math.Max(0, max - tbText.Length));
        if (add.Length == 0) return;
        tbText = tbText.Insert(tbPos, add);
        tbPos += add.Length;
        caretOn = true;
        Invalidate();
    }

    void TbEnter()
    {
        if (tbMode == 1)
        {
            string t = tbText;
            tbText = ""; tbPos = 0;
            ChatPost(t, false);
        }
        else if (tbMode == 2) JoinCommit();
        else if (tbMode == 3) RenameCommit();
        else if (tbMode == 10) OlEnter();
    }

    void TbEsc()
    {
        if (tbMode == 2) { joinErr = null; TbMode(CurRoom() != null ? 1 : 0, ""); }
        else if (tbMode == 3) TbMode(1, "");
        else if (tbMode == 10) { olF[olFocus] = tbText; TbMode(0, ""); }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        if (tbMode != 0)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End:
                case Keys.Delete: case Keys.Back: case Keys.Enter: case Keys.Escape:
                    return true;
            }
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (tab != 2 || tbMode == 0) return;
        bool used = true;
        switch (e.KeyCode)
        {
            case Keys.Left: if (tbPos > 0) tbPos--; break;
            case Keys.Right: if (tbPos < tbText.Length) tbPos++; break;
            case Keys.Home: tbPos = 0; break;
            case Keys.End: tbPos = tbText.Length; break;
            case Keys.Back: if (tbPos > 0) { tbText = tbText.Remove(tbPos - 1, 1); tbPos--; } break;
            case Keys.Delete: if (tbPos < tbText.Length) tbText = tbText.Remove(tbPos, 1); break;
            case Keys.Enter: TbEnter(); break;
            case Keys.Escape: TbEsc(); break;
            case Keys.V:
                if (e.Control)
                {
                    try { if (Clipboard.ContainsText()) TbInsert(Clipboard.GetText().Replace('\r', ' ').Replace('\n', ' ')); } catch { }
                }
                else used = false;
                break;
            default: used = false; break;
        }
        if (used) { e.Handled = true; e.SuppressKeyPress = true; caretOn = true; Invalidate(); }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (tab != 2 || tbMode == 0) return;
        if (!char.IsControl(e.KeyChar)) TbInsert(e.KeyChar.ToString());
        e.Handled = true;
    }

    static float TbW(Graphics g, string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        using (var sf = new StringFormat(StringFormat.GenericTypographic))
        {
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return Lang.MS(g, s, f, 100000, sf).Width;
        }
    }

    void DrawField(Graphics g, Rectangle r, bool active, string text, int pos, string hint)
    {
        using (var p = RA(r, 4))
        {
            using (var b = new SolidBrush(cField)) g.FillPath(b, p);
            using (var pen = new Pen(active ? Gold : cBorder, 1f)) g.DrawPath(pen, p);
        }
        float ty = r.Y + (r.Height - fN.Height) / 2f;
        if (string.IsNullOrEmpty(text))
        {
            if (!active || hint != null) Txt(g, hint ?? "", fN, cSub, new RectangleF(r.X + 12, r.Y, r.Width - 24, r.Height), sfLM);
            if (active && caretOn)
                using (var b = new SolidBrush(cText)) g.FillRectangle(b, r.X + 12, ty, 1.5f, fN.Height);
            return;
        }
        float cx = active ? TbW(g, text.Substring(0, Math.Min(pos, text.Length)), fN) : 0f;
        float avail = r.Width - 24;
        float off = cx > avail ? cx - avail : 0f;
        var st = g.Save();
        g.SetClip(new Rectangle(r.X + 6, r.Y, r.Width - 12, r.Height), CombineMode.Intersect);
        using (var sf = new StringFormat(StringFormat.GenericTypographic))
        {
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            using (var b = new SolidBrush(cText)) g.DrawString(text, fN, b, r.X + 12 - off, ty, sf);
        }
        if (active && caretOn)
            using (var b = new SolidBrush(cText)) g.FillRectangle(b, r.X + 12 + cx - off, ty, 1.5f, fN.Height);
        g.Restore(st);
    }

    // ---------- layout / input ----------
    void LayoutChat()
    {
        if (tab != 2) return;
        int mainW = VW - sideW;
        int listW = Math.Max(200, Math.Min(300, (int)(mainW * 0.34f)));
        int convW = Math.Max(100, mainW - listW);
        int H = VH;
        rMsgList = new Rectangle(0, navH, listW, H - navH);
        rMsgHead = new Rectangle(listW, navH, convW, 60);
        rMsgBody = new Rectangle(listW, navH + 60, convW, Math.Max(40, H - navH - 60 - 68));
        rMsgStats = new Rectangle(listW + 16, H - 52, 36, 36);
        rMsgSend = new Rectangle(mainW - 16 - 84, H - 52, 84, 36);
        rMsgIn = new Rectangle(rMsgStats.Right + 8, H - 52, Math.Max(40, rMsgSend.X - 8 - rMsgStats.Right - 8), 36);
        int bw = (listW - 24 - 8) / 2;
        rMsgNew = new Rectangle(12, navH + 56, bw, 34);
        rMsgJoin = new Rectangle(rMsgNew.Right + 8, navH + 56, bw, 34);
        rJoinIn = new Rectangle(12, navH + 98, listW - 24 - 56, 34);
        rJoinOk = new Rectangle(rJoinIn.Right + 6, navH + 98, 50, 34);
        rBigNew = new Rectangle(listW + convW / 2 - 100, navH + 200, 200, 38);
        rBigJoin = new Rectangle(listW + convW / 2 - 100, navH + 248, 200, 38);
        chatDirty = true;
    }

    bool ChatHot(Point pt)
    {
        if (tab != 2) return false;
        if (olSub != 0) return false;
        if (rMsgNew.Contains(pt) || rMsgJoin.Contains(pt)) return true;
        foreach (var kv in rowHits) if (kv.Key.Contains(pt)) return true;
        if (BotHot(pt)) return true;
        if (CurRoom() == null) return rBigNew.Contains(pt) || rBigJoin.Contains(pt);
        if (rMsgSend.Contains(pt) || rMsgStats.Contains(pt) || rMsgIn.Contains(pt)) return true;
        foreach (var kv in statHits) if (kv.Key.Contains(pt)) return true;
        foreach (var kv in memHits) if (kv.Key.Contains(pt)) return true;
        return rSideName.Contains(pt) || rSideCopy.Contains(pt) || rSideClear.Contains(pt) || rSideLeave.Contains(pt) || rSideBack.Contains(pt) || (tbMode == 2 && rJoinOk.Contains(pt));
    }

    void ChatClick(Point pt)
    {
        Focus();
        if (tbMode == 2 && !rJoinIn.Contains(pt) && !rJoinOk.Contains(pt)) { joinErr = null; TbMode(CurRoom() != null ? 1 : 0, ""); }
        if (tbMode == 3 && !rSideName.Contains(pt)) RenameCommit();
        if (rMsgNew.Contains(pt)) { NewRoom(); return; }
        if (rMsgJoin.Contains(pt)) { joinErr = null; TbMode(2, ""); return; }
        if (tbMode == 2)
        {
            if (rJoinOk.Contains(pt)) { JoinCommit(); return; }
            if (rJoinIn.Contains(pt)) { tbPos = tbText.Length; Invalidate(); return; }
        }
        foreach (var kv in rowHits) if (kv.Key.Contains(pt)) { SelectRoom(kv.Value); return; }
        var r = CurRoom();
        if (r != null && r == botRoom && BotClick(pt)) return;
        if (r == null)
        {
            if (rBigNew.Contains(pt)) NewRoom();
            else if (rBigJoin.Contains(pt)) { joinErr = null; TbMode(2, ""); }
            return;
        }
        if (rMsgSend.Contains(pt)) { if (tbMode != 1) TbMode(1, ""); TbEnter(); return; }
        if (rMsgStats.Contains(pt)) { ShareStats(); return; }
        if (rMsgIn.Contains(pt)) { if (tbMode != 1) TbMode(1, ""); else { tbPos = tbText.Length; Invalidate(); } return; }
        foreach (var kv in statHits) if (kv.Key.Contains(pt)) { chatProf = kv.Value; Invalidate(); return; }
        foreach (var kv in memHits) if (kv.Key.Contains(pt)) { chatProf = kv.Value; Invalidate(); return; }
        if (rSideBack.Contains(pt)) { chatProf = null; Invalidate(); return; }
        if (rSideName.Contains(pt) && chatProf == null) { TbMode(3, r.Label); return; }
        if (rSideCopy.Contains(pt))
        {
            try { Clipboard.SetText(r.Code); copiedTick = Environment.TickCount; } catch { }
            Invalidate();
            return;
        }
        if (rSideClear.Contains(pt))
        {
            r.Msgs.Clear(); chatDirty = true; SaveLog(); clearTick = Environment.TickCount;
            Invalidate();
            return;
        }
        if (rSideLeave.Contains(pt))
        {
            if (leaveTick != 0 && Environment.TickCount - leaveTick <= 4000) LeaveRoom();
            else { leaveTick = Environment.TickCount; Invalidate(); }
            return;
        }
    }

    void ChatWheel(Point pt, int delta)
    {
        if (CurRoom() == null) return;
        if (pt.X >= rMsgBody.X && pt.X < rMsgBody.Right && pt.Y >= rMsgBody.Y && pt.Y < rMsgBody.Bottom)
        {
            chatSy = Math.Max(0, Math.Min(chatMax, chatSy - delta / 3));
            chatStick = chatSy >= chatMax - 2;
            Invalidate();
        }
    }

    // ---------- drawing ----------
    void DrawMsgBadge(Graphics g)
    {
        if (!(chatUnread || olUnread > 0 || olReq > 0) || rTabMsg.IsEmpty) return;
        using (var b = new SolidBrush(Color.FromArgb(226, 100, 100))) g.FillEllipse(b, rTabMsg.Right - 22, rTabMsg.Y + 12, 9, 9);
    }

    void DrawInit(Graphics g, Rectangle r, string name, string seed)
    {
        int h = 17;
        foreach (char c in (seed ?? "?")) h = unchecked(h * 31 + c);
        Color col = AvCols[(h & 0x7fffffff) % AvCols.Length];
        using (var b = new SolidBrush(col)) g.FillEllipse(b, r);
        string t = string.IsNullOrEmpty(name) ? "?" : name.Trim().Substring(0, 1).ToUpperInvariant();
        Font f = r.Width >= 56 ? fM : (r.Width >= 36 ? fT : fB);
        Txt(g, t, f, Color.White, r, sfCM);
    }

    void RebuildChatLay()
    {
        chatDirty = false;
        chatLay.Clear();
        var r = CurRoom();
        chatLayRoom = r; chatLayW = rMsgBody.Width;
        if (r == null || rMsgBody.IsEmpty) { chatMax = 0; chatSy = 0; return; }
        int bw = (int)((rMsgBody.Width - 32) * 0.72f);
        int y = 10;
        string prev = null;
        ChatMsg lastPerf = null;
        foreach (var mm in r.Msgs) if (mm.Text == PerfTok) lastPerf = mm;
        using (var g = CreateGraphics())
        {
            foreach (var m in r.Msgs)
            {
                var it = new ChatItem();
                it.M = m;
                bool mine = m.Cid == chatCid;
                it.St = ParseStat(m.Text);
                it.Txt = m.Text;
                if (m.Text == PerfTok) { if (m == lastPerf && r == botRoom) it.Perf = true; else it.Txt = "Comparaison de performances"; }
                it.Name = !mine && (m.Cid != prev || it.St != null);
                prev = m.Cid;
                if (it.Perf)
                {
                    it.W = Math.Max(260, Math.Min(bw, 400));
                    it.H = PerfH(it.Name);
                }
                else if (it.St != null)
                {
                    it.W = Math.Max(220, Math.Min(bw, 330));
                    it.H = 8 + (it.Name ? 16 : 0) + 24 + 20 + 16 * 0 + it.St.Tops.Count * 36 + 22;
                }
                else
                {
                    SizeF sz = Lang.MS(g, it.Txt, fN, bw - 24, sfLW);
                    int th = (int)Math.Ceiling(sz.Height);
                    int wd = (int)Math.Ceiling(sz.Width) + 24;
                    if (it.Name) wd = Math.Max(wd, (int)Math.Ceiling(Lang.MS(g, m.Name ?? "", fS).Width) + 24);
                    it.W = Math.Max(64, Math.Min(bw, wd));
                    it.H = 8 + (it.Name ? 16 : 0) + th + 18;
                }
                it.Y = y;
                y += it.H + 6;
                chatLay.Add(it);
            }
        }
        chatMax = Math.Max(0, y + 4 - rMsgBody.Height);
        chatSy = chatStick ? chatMax : Math.Max(0, Math.Min(chatMax, chatSy));
    }

    string ChatTime(long ts)
    {
        try
        {
            var d = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime();
            return d.Date == DateTime.Now.Date ? d.ToString("HH:mm") : d.ToString("dd/MM HH:mm");
        }
        catch { return ""; }
    }

    static string Preview(ChatRoom r, string myCid)
    {
        if (r.Msgs.Count == 0) return "Aucun message";
        var m = r.Msgs[r.Msgs.Count - 1];
        string t = m.Text ?? "";
        if (t.StartsWith("\u0001STAT|", StringComparison.Ordinal)) t = "Statistiques partagées";
        if (t == "\u0002PERF") t = "Comparaison de performances";
        t = t.Replace('\n', ' ');
        return (m.Cid == myCid ? "Toi : " : (m.Name ?? "") + " : ") + t;
    }

    void DrawChatTab(Graphics g)
    {
        if (tab != 2) return;
        if (olSub != 0) { OlDraw(g); return; }
        rowHits.Clear(); memHits.Clear(); statHits.Clear();
        botHits.Clear(); perfHits.Clear(); rBotClear = Rectangle.Empty; rBotReset = Rectangle.Empty;
        rSideName = Rectangle.Empty; rSideCopy = Rectangle.Empty; rSideClear = Rectangle.Empty; rSideLeave = Rectangle.Empty; rSideBack = Rectangle.Empty;
        var cur = CurRoom();
        DrawChatList(g, cur);
        DrawChatConv(g, cur);
        DrawChatSide(g, cur);
        if (hideCodes) DrawHideNote(g);
    }

    void DrawChatList(Graphics g, ChatRoom cur)
    {
        var L = rMsgList;
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, L);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, L.Right - 1, L.Y, L.Right - 1, L.Bottom);
        var st = g.Save();
        g.SetClip(L, CombineMode.Intersect);
        Txt(g, "Messages", fT, cText, new RectangleF(L.X + 16, L.Y + 14, L.Width - 32, 30), sfLM);
        Color dk = Color.FromArgb(40, 30, 0);
        using (var p = RA(rMsgNew, 4)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, "Nouveau groupe", fB, dk, rMsgNew, sfCM);
        using (var p = RA(rMsgJoin, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Rejoindre", fB, cText, rMsgJoin, sfCM);
        int top = L.Y + 102;
        if (tbMode == 2)
        {
            DrawField(g, rJoinIn, true, tbText, tbPos, "Colle le code du groupe");
            using (var p = RA(rJoinOk, 4)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
            Txt(g, "OK", fB, dk, rJoinOk, sfCM);
            top = rJoinIn.Bottom + 10;
            if (joinErr != null)
            {
                Txt(g, joinErr, fS, Color.FromArgb(226, 100, 100), new RectangleF(L.X + 14, top, L.Width - 28, 30), sfLW);
                top += 34;
            }
        }
        var order = new List<ChatRoom>(rooms);
        order.Sort((a, b2) =>
        {
            long ta = a.Msgs.Count > 0 ? a.Msgs[a.Msgs.Count - 1].Ts : 0;
            long tb = b2.Msgs.Count > 0 ? b2.Msgs[b2.Msgs.Count - 1].Ts : 0;
            return tb.CompareTo(ta);
        });
        int y = top;
        if (botRoom != null)
        {
            var brow = new Rectangle(L.X + 6, y, L.Width - 12, 62);
            rowHits.Add(new KeyValuePair<Rectangle, ChatRoom>(brow, botRoom));
            if (botRoom == cur)
                using (var p = RA(brow, 5)) using (var b = new SolidBrush(Mix(cBar, tint, 0.09f))) g.FillPath(b, p);
            DrawBotAv(g, new Rectangle(brow.X + 8, brow.Y + 9, 44, 44));
            Txt(g, botRoom.Label, fB, cText, new RectangleF(brow.X + 62, brow.Y + 10, brow.Width - 62 - 54, 20), sfLM);
            Txt(g, botTyping ? "écrit…" : Preview(botRoom, chatCid), fS, cSub, new RectangleF(brow.X + 62, brow.Y + 32, brow.Width - 62 - 10, 18), sfLM);
            if (botRoom.Msgs.Count > 0)
                Txt(g, ChatTime(botRoom.Msgs[botRoom.Msgs.Count - 1].Ts), fS, cSub, new RectangleF(brow.Right - 56, brow.Y + 10, 48, 20), sfRM);
            y += 66;
        }
        foreach (var r in order)
        {
            if (y + 66 > L.Bottom - 30) break;
            var row = new Rectangle(L.X + 6, y, L.Width - 12, 62);
            rowHits.Add(new KeyValuePair<Rectangle, ChatRoom>(row, r));
            if (r == cur)
                using (var p = RA(row, 5)) using (var b = new SolidBrush(Mix(cBar, tint, 0.09f))) g.FillPath(b, p);
            DrawInit(g, new Rectangle(row.X + 8, row.Y + 9, 44, 44), r.Label, r.Rid);
            Txt(g, r.Label, fB, cText, new RectangleF(row.X + 62, row.Y + 10, row.Width - 62 - 54, 20), sfLM);
            Txt(g, Preview(r, chatCid), fS, r.Unread > 0 ? cText : cSub, new RectangleF(row.X + 62, row.Y + 32, row.Width - 62 - 34, 18), sfLM);
            if (r.Msgs.Count > 0)
                Txt(g, ChatTime(r.Msgs[r.Msgs.Count - 1].Ts), fS, cSub, new RectangleF(row.Right - 56, row.Y + 10, 48, 20), sfRM);
            if (r.Unread > 0)
            {
                var ub = new Rectangle(row.Right - 28, row.Y + 33, 20, 20);
                using (var b = new SolidBrush(Gold)) g.FillEllipse(b, ub);
                Txt(g, r.Unread > 9 ? "9+" : r.Unread.ToString(), fS, dk, ub, sfCM);
            }
            y += 66;
        }
        if (rooms.Count == 0)
            Txt(g, "Aucune conversation.\nCrée un groupe ou rejoins celui d'un ami avec son code.", fS, cSub, new RectangleF(L.X + 16, top + 6 + (botRoom != null ? 66 : 0), L.Width - 32, 60), sfCW);
        Txt(g, "Historique local : " + SizeTxt(ChatBytes()), fS, cSub, new RectangleF(L.X + 16, L.Bottom - 28, L.Width - 32, 18), sfLM);
        g.Restore(st);
    }

    void DrawChatConv(Graphics g, ChatRoom r)
    {
        var C = new Rectangle(rMsgHead.X, navH, rMsgHead.Width, VH - navH);
        using (var b = new SolidBrush(Color.FromArgb(bgSrc != null ? 205 : 255, cBack))) g.FillRectangle(b, C);
        var st = g.Save();
        g.SetClip(C, CombineMode.Intersect);
        if (r == null)
        {
            Txt(g, "Parle avec tes amis, sans compte.", fT, cText, new RectangleF(C.X + 20, navH + 70, C.Width - 40, 28), sfCW);
            Txt(g, "Les messages sont chiffrés avec le code du groupe.\nCrée un groupe et envoie son code à tes amis,\nou rejoins celui d'un ami.", fN, cSub,
                new RectangleF(C.X + 20, navH + 104, C.Width - 40, 70), sfCW);
            Color dk0 = Color.FromArgb(40, 30, 0);
            using (var p = RA(rBigNew, 4)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
            Txt(g, "Nouveau groupe", fB, dk0, rBigNew, sfCM);
            using (var p = RA(rBigJoin, 4))
            {
                using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
                using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, "Rejoindre avec un code", fB, cText, rBigJoin, sfCM);
            if (chatStatus != null)
                Txt(g, chatStatus, fS, Color.FromArgb(226, 100, 100), new RectangleF(C.X + 20, navH + 300, C.Width - 40, 40), sfCW);
            g.Restore(st);
            return;
        }
        // header
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, rMsgHead);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, rMsgHead.X, rMsgHead.Bottom, rMsgHead.Right, rMsgHead.Bottom);
        if (r == botRoom) DrawBotAv(g, new Rectangle(rMsgHead.X + 16, rMsgHead.Y + 11, 38, 38));
        else DrawInit(g, new Rectangle(rMsgHead.X + 16, rMsgHead.Y + 11, 38, 38), r.Label, r.Rid);
        Txt(g, r.Label, fB, cText, new RectangleF(rMsgHead.X + 64, rMsgHead.Y + 11, rMsgHead.Width - 80, 20), sfLM);
        if (r == botRoom) chatStatus = null;
        bool bad = chatStatus != null && (chatStatus.StartsWith("Hors") || chatStatus.StartsWith("Relais") || chatStatus.StartsWith("Messagerie non"));
        Txt(g, r == botRoom ? (botTyping ? "écrit…" : "Assistant local  ·  relation : " + BotLevel()) : (chatStatus ?? ""), fS, bad ? Color.FromArgb(226, 100, 100) : cSub, new RectangleF(rMsgHead.X + 64, rMsgHead.Y + 32, rMsgHead.Width - 80, 18), sfLM);
        if (r == botRoom) DrawBotRelBar(g, new Rectangle(rMsgHead.Right - 200, rMsgHead.Y + 22, 180, 8));

        // messages
        if (chatDirty || chatLayRoom != r || chatLayW != rMsgBody.Width || chatLay.Count != r.Msgs.Count) RebuildChatLay();
        var st2 = g.Save();
        g.SetClip(rMsgBody, CombineMode.Intersect);
        if (r.Msgs.Count == 0)
            Txt(g, "Aucun message. Écris le premier !", fN, cSub, new RectangleF(rMsgBody.X, rMsgBody.Y + 24, rMsgBody.Width, 24), sfCM);
        foreach (var it in chatLay)
        {
            int y = rMsgBody.Y + it.Y - chatSy;
            if (y + it.H < rMsgBody.Y || y > rMsgBody.Bottom) continue;
            var m = it.M;
            bool mine = m.Cid == chatCid;
            int bx = mine ? rMsgBody.Right - 16 - it.W : rMsgBody.X + 16;
            var br = new Rectangle(bx, y, it.W, it.H);
            using (var p = RA(br, 5))
            {
                using (var b = new SolidBrush(mine ? Color.FromArgb(46, Gold) : cBub)) g.FillPath(b, p);
                using (var pen = new Pen(mine ? Color.FromArgb(150, Gold) : cBorder, 1f)) g.DrawPath(pen, p);
            }
            int ty = y + 8;
            if (it.Name) { Txt(g, m.Name ?? "", fS, Gold, new RectangleF(bx + 10, ty, it.W - 20, 16), sfLM); ty += 16; }
            string tm = m.Failed ? "non envoyé, nouvel essai…" : (m.Pending ? "envoi…" : ChatTime(m.Ts));
            if (it.Perf) DrawPerfCard(g, bx, ty, it);
            else if (it.St != null)
            {
                var s = it.St;
                statHits.Add(new KeyValuePair<Rectangle, string>(br, m.Cid));
                Txt(g, "Statistiques de jeu", fB, Gold, new RectangleF(bx + 10, ty, it.W - 20, 20), sfLM);
                Txt(g, Hours(s.Total) + " jouées  ·  " + s.Games + " jeux", fN, cText, new RectangleF(bx + 10, ty + 22, it.W - 20, 18), sfLM);
                int ty2 = ty + 24 + 20;
                for (int k = 0; k < s.Tops.Count; k++)
                {
                    var tp = s.Tops[k];
                    Txt(g, (k + 1) + ". " + tp.Title, fN, cText, new RectangleF(bx + 10, ty2, it.W - 80, 18), sfLM);
                    Txt(g, Hours(tp.Sec), fS, cSub, new RectangleF(bx + it.W - 70, ty2, 60, 18), sfRM);
                    Txt(g, tp.Lvl >= 0 ? ConsTxt(tp) : VerdTxt(-1), fS, VerdCol(tp.Lvl), new RectangleF(bx + 10, ty2 + 18, it.W - 20, 14), sfLM);
                    ty2 += 36;
                }
                Txt(g, "Cliquer pour voir le profil  ·  " + tm, fS, cSub, new RectangleF(bx + 10, y + it.H - 20, it.W - 20, 14), sfRM);
            }
            else
            {
                Txt(g, it.Txt ?? m.Text, fN, m.Pending ? cSub : cText, new RectangleF(bx + 10, ty, it.W - 14, it.H - (ty - y) - 16), sfLW);
                Txt(g, tm, fS, m.Failed ? Color.FromArgb(226, 100, 100) : cSub, new RectangleF(bx + 10, y + it.H - 20, it.W - 20, 14), sfRM);
            }
        }
        if (chatMax > 0)
        {
            int th = Math.Max(24, rMsgBody.Height * rMsgBody.Height / (rMsgBody.Height + chatMax));
            int ty3 = rMsgBody.Y + (int)((rMsgBody.Height - th) * (float)chatSy / chatMax);
            using (var p = RA(new Rectangle(rMsgBody.Right - 6, ty3, 3, th), 1))
            using (var b = new SolidBrush(Mix(cBar, tint, 0.3f))) g.FillPath(b, p);
        }
        g.Restore(st2);

        // input bar
        var bar = new Rectangle(rMsgHead.X, VH - 68, rMsgHead.Width, 68);
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, bar);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, bar.X, bar.Y, bar.Right, bar.Y);
        using (var p = RA(rMsgStats, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        float sx = rMsgStats.X + rMsgStats.Width / 2f, sy2 = rMsgStats.Y + rMsgStats.Height / 2f + 5f;
        using (var b = new SolidBrush(Gold))
        {
            g.FillRectangle(b, sx - 8f, sy2 - 4f, 4f, 9f);
            g.FillRectangle(b, sx - 2f, sy2 - 10f, 4f, 15f);
            g.FillRectangle(b, sx + 4f, sy2 - 7f, 4f, 12f);
        }
        DrawField(g, rMsgIn, tbMode == 1, tbMode == 1 ? tbText : "", tbPos, tbMode == 1 ? "Écrire un message…" : "Écrire un message…");
        using (var p = RA(rMsgSend, 4)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, "Envoyer", fB, Color.FromArgb(40, 30, 0), rMsgSend, sfCM);
        g.Restore(st);
    }

    void DrawChatSide(Graphics g, ChatRoom r)
    {
        var S = rSide;
        if (S.Width <= 0) return;
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, S);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, S.X, S.Y, S.X, S.Bottom);
        var st = g.Save();
        g.SetClip(S, CombineMode.Intersect);
        if (r == null)
        {
            Txt(g, "Aucun groupe sélectionné", fN, cSub, S, sfCM);
            g.Restore(st);
            return;
        }
        if (r == botRoom && botRoom != null) { DrawBotSide(g, S); g.Restore(st); return; }
        int pad = 16;
        int reserve = UpdShown() ? 112 : 12;
        Color dk = Color.FromArgb(40, 30, 0);
        if (chatProf != null) { DrawProfile(g, S, r, pad); g.Restore(st); return; }

        int y = S.Y + 18;
        DrawInit(g, new Rectangle(S.X + pad, y, 56, 56), r.Label, r.Rid);
        rSideName = new Rectangle(S.X + pad + 66, y + 4, S.Width - pad * 2 - 66, 26);
        if (tbMode == 3) DrawField(g, rSideName, true, tbText, tbPos, null);
        else Txt(g, r.Label, fT, cText, rSideName, sfLM);
        int members = MemberList(r).Count;
        Txt(g, members + (members > 1 ? " membres" : " membre") + (tbMode == 3 ? "" : "  ·  clique le nom pour le changer"), fS, cSub,
            new RectangleF(S.X + pad + 66, y + 32, S.Width - pad * 2 - 66, 18), sfLM);
        y += 74;

        Txt(g, "Code du groupe", fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 16), sfLM);
        y += 20;
        var codeR = new Rectangle(S.X + pad, y, S.Width - pad * 2 - 84, 34);
        using (var p = RA(codeR, 4))
        {
            using (var b = new SolidBrush(cField)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, hideCodes ? "PL-••••-••••-••••-••••" : r.Code, fN, cText, new RectangleF(codeR.X + 10, codeR.Y, codeR.Width - 14, codeR.Height), sfLM);
        rSideCopy = new Rectangle(codeR.Right + 6, y, 78, 34);
        bool cop = copiedTick != 0 && Environment.TickCount - copiedTick <= 2500;
        using (var p = RA(rSideCopy, 4)) using (var b = new SolidBrush(cop ? Color.FromArgb(60, 200, 110) : Gold)) g.FillPath(b, p);
        Txt(g, cop ? "Copié ✓" : "Copier", fB, dk, rSideCopy, sfCM);
        if (hideCodes)
        {
            Txt(g, "Masqué dans les Réglages", fS, cSub, new RectangleF(S.X + pad, codeR.Bottom + 3, S.Width - pad * 2, 16), sfLM);
            y += 62;
        }
        else y += 46;

        Txt(g, "Membres", fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 16), sfLM);
        y += 22;
        int limitY = S.Bottom - reserve - 88;
        var mem = MemberList(r);
        foreach (var kv in mem)
        {
            if (y + 40 > limitY) break;
            var row = new Rectangle(S.X + 8, y, S.Width - 16, 38);
            memHits.Add(new KeyValuePair<Rectangle, string>(row, kv.Key));
            DrawInit(g, new Rectangle(row.X + 8, row.Y + 5, 28, 28), kv.Value, kv.Key);
            long ts0;
            bool has = LastStat(r, kv.Key, out ts0) != null;
            Txt(g, kv.Value + (kv.Key == chatCid ? " (toi)" : ""), fN, cText, new RectangleF(row.X + 46, row.Y, row.Width - 46 - 100, row.Height), sfLM);
            Txt(g, has ? "voir le profil" : "pas de stats", fS, has ? Gold : cSub, new RectangleF(row.Right - 100, row.Y, 92, row.Height), sfRM);
            y += 40;
        }

        // actions, always visible at the bottom
        rSideLeave = new Rectangle(S.X + pad, S.Bottom - reserve - 40, S.Width - pad * 2, 36);
        rSideClear = new Rectangle(S.X + pad, rSideLeave.Y - 44, S.Width - pad * 2, 36);
        bool cleared = clearTick != 0 && Environment.TickCount - clearTick <= 2500;
        using (var p = RA(rSideClear, 4))
        {
            using (var b = new SolidBrush(cleared ? Color.FromArgb(60, 200, 110) : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cleared ? Color.FromArgb(60, 200, 110) : Gold, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, cleared ? "Historique vidé ✓" : "Vider l'historique local  ·  " + SizeTxt(ChatBytes()), fB, cleared ? dk : cText, rSideClear, sfCM);
        bool conf = leaveTick != 0 && Environment.TickCount - leaveTick <= 4000;
        Color red = Color.FromArgb(226, 100, 100);
        using (var p = RA(rSideLeave, 4))
        {
            using (var b = new SolidBrush(conf ? red : cBub)) g.FillPath(b, p);
            using (var pen = new Pen(red, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, conf ? "Confirmer : quitter le groupe ?" : "Quitter le groupe", fB, conf ? Color.White : red, rSideLeave, sfCM);
        g.Restore(st);
    }

    // members: cid -> latest name, me first
    List<KeyValuePair<string, string>> MemberList(ChatRoom r)
    {
        var res = new List<KeyValuePair<string, string>>();
        var names = new Dictionary<string, string>();
        var order = new List<string>();
        foreach (var m in r.Msgs)
        {
            if (m.Cid == null) continue;
            if (!names.ContainsKey(m.Cid)) order.Add(m.Cid);
            names[m.Cid] = m.Name ?? "?";
        }
        if (!names.ContainsKey(chatCid)) { names[chatCid] = ProfName(); order.Insert(0, chatCid); }
        else names[chatCid] = ProfName();
        res.Add(new KeyValuePair<string, string>(chatCid, names[chatCid]));
        foreach (var c in order) if (c != chatCid) res.Add(new KeyValuePair<string, string>(c, names[c]));
        return res;
    }

    void DrawProfile(Graphics g, Rectangle S, ChatRoom r, int pad)
    {
        rSideBack = new Rectangle(S.X + pad, S.Y + 14, 90, 28);
        using (var p = RA(rSideBack, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "‹  Retour", fB, cText, rSideBack, sfCM);
        string name = "?";
        foreach (var kv in MemberList(r)) if (kv.Key == chatProf) name = kv.Value;
        long ts;
        var s = LastStat(r, chatProf, out ts);
        int y = S.Y + 56;
        DrawInit(g, new Rectangle(S.X + pad, y, 56, 56), name, chatProf);
        Txt(g, name + (chatProf == chatCid ? " (toi)" : ""), fT, cText, new RectangleF(S.X + pad + 66, y + 4, S.Width - pad * 2 - 66, 26), sfLM);
        Txt(g, s != null ? "Stats partagées le " + ChatTime(ts) : "Aucune stat partagée", fS, cSub, new RectangleF(S.X + pad + 66, y + 32, S.Width - pad * 2 - 66, 18), sfLM);
        y += 72;
        if (s == null)
        {
            Txt(g, chatProf == chatCid ? "Partage tes stats avec le bouton graphique à gauche de la zone de texte."
                                       : "Cette personne n'a pas encore partagé ses statistiques dans ce groupe.", fN, cSub,
                new RectangleF(S.X + pad, y, S.Width - pad * 2, 60), sfCW);
            return;
        }
        string[] lab = { "Heures jouées", "Cette semaine", "Jeux", "Favoris", "Série record", "Succès" };
        string[] val = { Hours(s.Total), Hours(s.Week), s.Games.ToString(), s.Favs.ToString(), s.Streak + " j", s.Ach + " / " + s.AchTot };
        int cw = (S.Width - pad * 2) / 2;
        for (int i = 0; i < 6; i++)
        {
            int cx = S.X + pad + (i % 2) * cw, cy = y + (i / 2) * 46;
            Txt(g, lab[i], fS, cSub, new RectangleF(cx, cy, cw, 14), sfLM);
            Txt(g, val[i], fT, cText, new RectangleF(cx, cy + 14, cw, 22), sfLM);
        }
        y += 3 * 46 + 8;
        Txt(g, "Jeux les plus joués et consommation", fB, Gold, new RectangleF(S.X + pad, y, S.Width - pad * 2, 18), sfLM);
        y += 26;
        if (s.RamTot > 0)
        {
            Txt(g, "RAM de son PC : " + Mb(s.RamTot), fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 14), sfLM);
            y += 20;
        }
        if (s.Tops.Count == 0)
            Txt(g, "Aucun jeu mesuré pour l'instant.", fN, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 20), sfLM);
        foreach (var tp in s.Tops)
        {
            if (y + 64 > S.Bottom - 8) break;
            var card = new Rectangle(S.X + pad, y, S.Width - pad * 2, 60);
            using (var p = RA(card, 5))
            {
                using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
                using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
            }
            using (var b = new SolidBrush(VerdCol(tp.Lvl))) g.FillRectangle(b, card.X, card.Y + 6, 3, card.Height - 12);
            Txt(g, tp.Title, fB, cText, new RectangleF(card.X + 12, card.Y + 6, card.Width - 90, 18), sfLM);
            Txt(g, Hours(tp.Sec), fS, cSub, new RectangleF(card.Right - 76, card.Y + 6, 68, 18), sfRM);
            Txt(g, tp.Lvl >= 0 ? ConsTxt(tp) : "Consommation non mesurée", fS, cSub, new RectangleF(card.X + 12, card.Y + 24, card.Width - 20, 16), sfLM);
            Txt(g, VerdTxt(tp.Lvl), fS, VerdCol(tp.Lvl), new RectangleF(card.X + 12, card.Y + 40, card.Width - 20, 16), sfLM);
            y += 66;
        }
    }
}


// ================= language (FR / EN) : every visible text goes through Lang.T =================
static class Lang
{
    public static bool En;
    static readonly object lk = new object();
    static readonly Dictionary<string, string> map = new Dictionary<string, string>();
    static readonly List<KeyValuePair<string, string>> frags = new List<KeyValuePair<string, string>>();
    static readonly HashSet<string> anch = new HashSet<string>();
    static readonly Dictionary<string, string> cache = new Dictionary<string, string>();
    static string FileP { get { return Path.Combine(SimMode.DataDir, "lang.txt"); } }

    static readonly string[] Pairs = {
        "Launcher de jeux et d'applications", "Game and app launcher",
        "Jamais", "Never",
        "À l'instant", "Just now",
        "+ Nouvelle bulle", "+ New bubble",
        "Clair", "Light",
        "Sombre", "Dark",
        "Supprimer", "Delete",
        "Aucun résultat", "No results",
        "Glisse des fichiers ici (exe, raccourcis…)", "Drop files here (exe, shortcuts…)",
        "Corbeille", "Trash",
        "Clique pour sélectionner, glisse sur le launcher pour restaurer. Suppression auto après 1 h.", "Click to select, drag onto the launcher to restore. Auto-deleted after 1 h.",
        " autres", " others",
        "Vider la corbeille", "Empty trash",
        "Taille des icônes", "Icon size",
        "Pleine (défaut)", "Full (default)",
        "Rapetissée", "Shrunk",
        "Barre de la corbeille", "Trash bar",
        "Palette transparente", "Transparent palette",
        "Durée des animations", "Animation length",
        "Mise à jour", "Update",
        "Vérifier maintenant", "Check now",
        "Compilation en cours…", "Compiling…",
        "Glisse ici le nouveau PLauncher.cs", "Drop the new PLauncher.cs here",
        "ou clique pour le choisir", "or click to choose it",
        "Vérif", "Check",
        "Choisis le nouveau PLauncher.cs", "Choose the new PLauncher.cs",
        "Code C# (*.cs)|*.cs", "C# code (*.cs)|*.cs",
        "Impossible de lire ce fichier.", "Can't read this file.",
        "Ce fichier ne ressemble pas à PLauncher.cs.", "This file doesn't look like PLauncher.cs.",
        ", plus ancienne que ta v", ", older than your v",
        ".\nInstaller quand même ?", ".\nInstall anyway?",
        "Ce fichier est la v", "This file is v",
        "Mise à jour annulée.", "Update cancelled.",
        "Compilateur .NET introuvable.", ".NET compiler not found.",
        "Version développeur : indique ton fichier PLauncherDev.cs (sinon la mise à jour est annulée)", "Developer version: pick your PLauncherDev.cs file (otherwise the update is cancelled)",
        "Mise à jour annulée : PLauncherDev.cs introuvable (ta version développeur est conservée).", "Update cancelled: PLauncherDev.cs not found (your developer version is kept).",
        "Impossible de lancer le compilateur.", "Can't start the compiler.",
        "Échec de la compilation, rien n'a été modifié.", "Compilation failed, nothing was changed.",
        "La compilation a échoué. Ton launcher actuel n'a pas été modifié.\n\n", "Compilation failed. Your current launcher was not changed.\n\n",
        ".\nInstaller la mise à jour et redémarrer PLauncher ?", ".\nInstall the update and restart PLauncher?",
        "Compilation réussie", "Compilation succeeded",
        "Installation impossible (dossier protégé ?).", "Can't install (protected folder?).",
        "Impossible de remplacer PLauncher.exe. Vérifie qu'il est dans un dossier où tu peux écrire ", "Can't replace PLauncher.exe. Make sure it is in a folder you can write to ",
        "(pas Program Files). Ton launcher actuel est intact.", "(not Program Files). Your current launcher is intact.",
        "Colle un lien ici (https://…)", "Paste a link here (https://…)",
        "Ajouter un lien", "Add a link",
        "Envoyer", "Send",
        "Lien invalide", "Invalid link",
        "Entrée pour ajouter  ·  s'ouvre dans ton navigateur", "Enter to add  ·  opens in your browser",
        "Vérification en cours…", "Checking…",
        "Lancer", "Launch",
        "Renommer", "Rename",
        "Icône par défaut", "Default icon",
        "Ouvrir l'emplacement", "Open location",
        "Jeter à la corbeille", "Move to trash",
        "Ajouter aux favoris", "Add to favorites",
        "Retirer des favoris", "Remove from favorites",
        "Plateforme", "Platform",
        "Aucune", "None",
        "Historique de performance", "Performance history",
        "Remettre les stats à zéro", "Reset stats",
        "Remettre dans la bulle principale", "Put back in the main bubble",
        "Aucun jeu ne correspond au filtre", "No game matches the filter",
        "Roulette impossible", "Roulette unavailable",
        " jeu en lice", " game in the running",
        " jeux en lice", " games in the running",
        "Roulette filtrée", "Filtered roulette",
        "Autre", "Other",
        "Rechercher un jeu ou logiciel…", "Search a game or app…",
        "Toutes", "All",
        "Mode classique (sans pouvoirs admin)", "Classic mode (no admin powers)",
        "Mode sombre", "Dark mode",
        "Trier par temps de jeu", "Sort by play time",
        "Lancer avec Windows", "Start with Windows",
        "Ouvrir au branchement d'une clé USB", "Open when a USB drive is plugged in",
        "Suivi des performances", "Performance tracking",
        "Plateformes du défilement", "Scrolling platforms",
        "Recherche en cours…", "Searching…",
        "Rechercher les jeux", "Scan for games",
        " jeu(x) trouvé(s)", " game(s) found",
        "Aucun nouveau jeu trouvé", "No new games found",
        " jeu(x) ajouté(s)", " game(s) added",
        "Détection des jeux", "Game detection",
        "Jeux détectés (", "Games found (",
        "Aucun nouveau jeu trouvé.", "No new games found.",
        "Coche ceux à ajouter au launcher.", "Tick the ones to add to the launcher.",
        "Tout cocher", "Tick all",
        "Tout décocher", "Untick all",
        "Ajouter (", "Add (",
        "Fermer", "Close",
        "Consommation trop élevée", "Usage too high",
        "Logiciel léger", "Lightweight software",
        "Consommation bonne", "Good usage",
        "  •  session terminée", "  •  session ended",
        "Mesure en cours…", "Measuring…",
        "CPU moy.", "CPU avg.",
        "GPU moy.", "GPU avg.",
        "RAM moy.", "RAM avg.",
        " ».\n\nLe suivi (paramètres → Suivi des performances) mesure les programmes lancés depuis PLauncher. ", " ».\n\nTracking (settings → Performance tracking) measures programs launched from PLauncher. ",
        "Aucune session enregistrée pour « ", "No session recorded for « ",
        "Les jeux lancés via Steam ou Epic ne sont pas suivis.", "Games launched through Steam or Epic are not tracked.",
        "Historique — ", "History — ",
        "Durée", "Duration",
        "RAM max", "Max RAM",
        "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tous les fichiers|*.*", "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*",
        "Image de fond", "Background image",
        "Choisir une image de fond…", "Choose a background image…",
        "Retirer l'image de fond", "Remove background image",
        "Tous les jeux", "All games",
        "Sans plateforme", "No platform",
        "Communauté", "Community",
        "Plateformes", "Platforms",
        "Favoris", "Favorites",
        "Les plus joués", "Most played",
        "Récemment joués", "Recently played",
        "Accueil", "Home",
        "Bibliothèque", "Library",
        "Ta bibliothèque est vide", "Your library is empty",
        "Glisse des jeux ou des raccourcis ici, ou lance la recherche automatique dans les paramètres.", "Drop games or shortcuts here, or run the automatic scan in settings.",
        " jeu", " game",
        " jeux", " games",
        "Aucun jeu sélectionné", "No game selected",
        "● En cours", "● Running",
        "EN COURS", "RUNNING",
        "rang sur ", "rank out of ",
        "Favori", "Favorite",
        "Aucune plateforme", "No platform",
        "CPU moyen", "Avg CPU",
        "Dernier lancement", "Last launch",
        "GPU moyen", "Avg GPU",
        "Lancements", "Launches",
        "Modifié le", "Modified on",
        "Premier lancement", "First launch",
        "RAM moyenne", "Avg RAM",
        "Taille", "Size",
        "Temps de jeu", "Play time",
        "Lance le programme depuis PLauncher pour mesurer ses performances.", "Launch the program from PLauncher to measure its performance.",
        " session mesurée", " measured session",
        " sessions mesurées", " measured sessions",
        "bêta v", "beta v",
        "Clique sur le nom pour le changer, glisse une image sur la photo.", "Click the name to change it, drop an image on the photo.",
        "Heures jouées", "Hours played",
        "Moyenne par jour", "Daily average",
        "Sessions mesurées", "Measured sessions",
        "Pas encore de temps de jeu", "No play time yet",
        "Aucun favori", "No favorites",
        "Compétitif", "Competitive",
        "À finir", "To finish",
        "Lancer un jeu", "Launch a game",
        "10 h de jeu au total", "10 h of play in total",
        "Échauffement", "Warm-up",
        "100 h de jeu au total", "100 h of play in total",
        "Joueur assidu", "Dedicated player",
        "500 h de jeu au total", "500 h of play in total",
        "Légende", "Legend",
        "10 h sur un même jeu", "10 h on a single game",
        "Accro", "Hooked",
        "50 h sur un même jeu", "50 h on a single game",
        "Fidèle", "Loyal",
        "100 h sur un même jeu", "100 h on a single game",
        "Centenaire", "Centurion",
        "3 jours de jeu d'affilée", "3 days of play in a row",
        "Régulier", "Regular",
        "7 jours d'affilée", "7 days in a row",
        "Semaine parfaite", "Perfect week",
        "30 jours d'affilée", "30 days in a row",
        "Mois de feu", "Month on fire",
        "10 jeux dans la bibliothèque", "10 games in the library",
        "Collectionneur", "Collector",
        "50 jeux dans la bibliothèque", "50 games in the library",
        "Ludothèque", "Game library",
        "5 jeux en favoris", "5 favorite games",
        "Coups de cœur", "Favorite picks",
        "Des jeux sur 3 plateformes", "Games on 3 platforms",
        "Curieux", "Curious",
        "Lancer 10 jeux différents", "Launch 10 different games",
        "Organisé", "Organized",
        "Taguer 5 jeux", "Tag 5 games",
        "Objectif atteint", "Goal reached",
        "Terminer 3 objectifs", "Complete 3 goals",
        "Lancer un jeu entre minuit et 5 h", "Launch a game between midnight and 5 am",
        "Oiseau de nuit", "Night owl",
        "Une session de 4 h d'affilée", "A 4 h session in a row",
        "Fier de soi", "Proud",
        "Partager ta carte de stats", "Share your stats card",
        "Succès débloqué", "Achievement unlocked",
        " succès débloqués", " achievements unlocked",
        "Partager", "Share",
        "Récap", "Recap",
        "Succès", "Achievements",
        "7 derniers jours", "Last 7 days",
        " % vs semaine précédente", " % vs previous week",
        "Première semaine enregistrée", "First week recorded",
        "Rien d'enregistré pour l'instant", "Nothing recorded yet",
        "Jeu le plus joué", "Most played game",
        "Jours actifs", "Active days",
        "Meilleur jour", "Best day",
        "Meilleure série", "Best streak",
        "Moyenne par jour actif", "Average per active day",
        "Série en cours", "Current streak",
        " jour", " day",
        " jours", " days",
        "Le temps de jeu est compté pour les jeux lancés depuis PLauncher.", "Play time is counted for games launched from PLauncher.",
        "Ta carte de stats à partager", "Your stats card to share",
        "Carte indisponible", "Card unavailable",
        "Copier l'image", "Copy image",
        "Enregistrer en PNG…", "Save as PNG…",
        "Envoyer mes stats dans la messagerie", "Send my stats to messages",
        "Copie l'image pour Discord, ou envoie tes stats (avec ta consommation) à tes amis dans un groupe.", "Copy the image for Discord, or send your stats (with your usage) to friends in a group.",
        "Image copiée : colle-la dans Discord avec Ctrl+V.", "Image copied: paste it in Discord with Ctrl+V.",
        "Copie impossible (presse-papiers occupé). Réessaie.", "Can't copy (clipboard busy). Try again.",
        "Image PNG|*.png", "PNG image|*.png",
        "Enregistrer ma carte de stats", "Save my stats card",
        "Image enregistrée : ", "Image saved: ",
        "Enregistrement impossible.", "Can't save.",
        "Mes stats de jeu", "My game stats",
        "CETTE SEMAINE", "THIS WEEK",
        "HEURES JOUÉES", "HOURS PLAYED",
        "SUCCÈS", "ACHIEVEMENTS",
        "SÉRIE EN COURS", "CURRENT STREAK",
        "LES PLUS JOUÉS", "MOST PLAYED",
        "Objectif", "Goal",
        "Ex. : finir le chapitre 3", "E.g. finish chapter 3",
        "Clique pour écrire une note…", "Click to write a note…",
        "Tag : tous", "Tag: all",
        " · roulette filtrée", " · filtered roulette",
        " élément", " item",
        " éléments", " items",
        "Croix : naviguer  •  A : lancer  •  B : retour", "D-pad: navigate  •  A: launch  •  B: back",
        "Manette détectée", "Controller detected",
        "A Lancer    B Retour    X Favori    Y Roulette    LB / RB Onglets    Début Réglages", "A Launch    B Back    X Favorite    Y Roulette    LB / RB Tabs    Start Settings",
        "Profil et sauvegarde", "Profile and backup",
        "Exporter mon profil", "Export my profile",
        "Importer un profil", "Import a profile",
        "Changer de PC : exporte ici, importe là-bas.", "Switching PC: export here, import there.",
        "Mode manette / clavier", "Controller / keyboard mode",
        "Masquer les codes de groupe", "Hide group codes",
        "Mode simplifié (redémarre)", "Simple mode (restarts)",
        "Lier un téléphone (QR code)", "Link a phone (QR code)",
        "Profil PLauncher|*.plp", "PLauncher profile|*.plp",
        "Profil exporté : ", "Profile exported: ",
        "Profil exporté", "Profile exported",
        "Export impossible.", "Export failed.",
        "Export impossible", "Export failed",
        "Vérifie l'emplacement choisi", "Check the chosen location",
        "Profil PLauncher|*.plp|Tous les fichiers|*.*", "PLauncher profile|*.plp|All files|*.*",
        "Fichier illisible.", "Unreadable file.",
        "Fichier illisible", "Unreadable file",
        "Import impossible", "Import failed",
        "Ce fichier n'est pas un profil PLauncher.", "This file is not a PLauncher profile.",
        "Ce n'est pas un profil PLauncher", "Not a PLauncher profile",
        " ajouté(s)", " added",
        " fusionné(s), ", " merged, ",
        " introuvable(s) : lance la recherche des jeux puis réimporte le même fichier.", " not found: scan for games, then import the same file again.",
        " ajoutés", " added",
        " fusionnés  •  ", " merged  •  ",
        " introuvables", " not found",
        "Profil importé", "Profile imported",
        "fichier distant invalide", "invalid remote file",
        "réponse vide", "empty response",
        "Vérification impossible : ", "Check failed: ",
        "erreur réseau", "network error",
        ", GitHub : v", ", GitHub: v",
        "Nouvelle version trouvée : v", "New version found: v",
        "À jour (v", "Up to date (v",
        " (révision)", " (revision)",
        " : installation automatique", " : automatic install",
        "Mise à jour disponible", "Update available",
        ". Réessaie plus tard.", ". Try again later.",
        "Téléchargement impossible", "Download failed",
        "Impossible d'enregistrer la mise à jour.", "Can't save the update.",
        "Mise à jour échouée", "Update failed",
        "Téléchargement…", "Downloading…",
        "Ne ferme pas PLauncher", "Don't close PLauncher",
        "Réessayer", "Retry",
        "Télécharger et installer", "Download and install",
        "Groupe", "Group",
        "Synchronisation…", "Syncing…",
        "Messagerie non configurée", "Messaging not configured",
        "Recherche du relais…", "Looking for the relay…",
        "Relais introuvable (chat.txt manquant sur GitHub)", "Relay not found (chat.txt missing on GitHub)",
        "Hors ligne : nouvel essai bientôt", "Offline: retrying soon",
        "À jour", "Up to date",
        "Nouveau message", "New message",
        "Consommation non mesurée", "Usage not measured",
        "mes stats", "my stats",
        "Crée ou rejoins d'abord un groupe dans l'onglet Messages.", "First create or join a group in the Messages tab.",
        "Carte de stats déjà envoyée : réessaie dans ", "Stats card already sent: try again in ",
        "Groupe ", "Group ",
        "Code copié : envoie-le à tes amis", "Code copied: send it to your friends",
        "Code du groupe : ", "Group code: ",
        "Copie impossible (code masqué dans les Réglages)", "Can't copy (code hidden in Settings)",
        "Code invalide. Il ressemble à PL-XXXX-XXXX-XXXX-XXXX", "Invalid code. It looks like PL-XXXX-XXXX-XXXX-XXXX",
        "Comparaison de performances", "Performance comparison",
        "Aucun message", "No messages",
        "Statistiques partagées", "Shared stats",
        "Toi : ", "You: ",
        "Nouveau groupe", "New group",
        "Rejoindre", "Join",
        "Colle le code du groupe", "Paste the group code",
        "écrit…", "typing…",
        "Aucune conversation.\nCrée un groupe ou rejoins celui d'un ami avec son code.", "No conversations.\nCreate a group or join a friend's with their code.",
        "Historique local : ", "Local history: ",
        "Parle avec tes amis, sans compte.", "Chat with your friends, no account.",
        "Les messages sont chiffrés avec le code du groupe.\nCrée un groupe et envoie son code à tes amis,\nou rejoins celui d'un ami.", "Messages are encrypted with the group code.\nCreate a group and send its code to your friends,\nor join a friend's.",
        "Rejoindre avec un code", "Join with a code",
        "Hors", "Offline",
        "Messagerie non", "Messaging not",
        "Relais", "Relay",
        "Assistant local  ·  relation : ", "Local assistant  ·  relationship: ",
        "Aucun message. Écris le premier !", "No messages. Write the first one!",
        "non envoyé, nouvel essai…", "not sent, retrying…",
        "Statistiques de jeu", "Game stats",
        " jouées  ·  ", " played  ·  ",
        "Cliquer pour voir le profil  ·  ", "Click to see the profile  ·  ",
        "Écrire un message…", "Write a message…",
        "Aucun groupe sélectionné", "No group selected",
        "  ·  clique le nom pour le changer", "  ·  click the name to change it",
        " membre", " member",
        " membres", " members",
        "Code du groupe", "Group code",
        "Copier", "Copy",
        "Copié ✓", "Copied ✓",
        "Masqué dans les Réglages", "Hidden in Settings",
        "Membres", "Members",
        " (toi)", " (you)",
        "pas de stats", "no stats",
        "voir le profil", "see profile",
        "Historique vidé ✓", "History cleared ✓",
        "Vider l'historique local  ·  ", "Clear local history  ·  ",
        "Confirmer : quitter le groupe ?", "Confirm: leave the group?",
        "Quitter le groupe", "Leave the group",
        "‹  Retour", "‹  Back",
        "Aucune stat partagée", "No shared stats",
        "Stats partagées le ", "Stats shared on ",
        "Partage tes stats avec le bouton graphique à gauche de la zone de texte.", "Share your stats with the chart button to the left of the text box.",
        "Cette personne n'a pas encore partagé ses statistiques dans ce groupe.", "This person hasn't shared their stats in this group yet.",
        "Cette semaine", "This week",
        "Série record", "Record streak",
        "Jeux les plus joués et consommation", "Most played games and usage",
        "RAM de son PC : ", "PC RAM: ",
        "Aucun jeu mesuré pour l'instant.", "No game measured yet.",
        "Aucun périphérique sélectionné", "No device selected",
        "Montre tes touches en direct par-dessus le jeu.  Raccourci : Ctrl + Maj + F8", "Show your keys live over the game.  Shortcut: Ctrl + Shift + F8",
        "Clavier", "Keyboard",
        "Portable", "Laptop",
        "Sans pavé", "No numpad",
        "Boutons latéraux", "Side buttons",
        "Souris", "Mouse",
        "Compacte (stick C)", "Compact (C-stick)",
        "Décalée", "Offset",
        "Décalée + palettes", "Offset + paddles",
        "Hybride", "Hybrid",
        "Manette", "Controller",
        "Rétro filaire", "Retro wired",
        "Symétrique", "Symmetric",
        "Symétrique + tactile", "Symmetric + touch",
        "Afficher", "Show",
        "Activé", "Enabled",
        "Seulement pendant un jeu", "Only during a game",
        "Bas droite", "Bottom right",
        "Bas gauche", "Bottom left",
        "Haut droite", "Top right",
        "Haut gauche", "Top left",
        "Grand", "Large",
        "Moyen", "Medium",
        "Petit", "Small",
        "Très grand", "Very large",
        "Énorme", "Huge",
        "Opacité", "Opacity",
        "Couleur des touches actives", "Active key color",
        "Couleur des touches au repos", "Idle key color",
        "Couleurs de l'overlay : verrouillé. Demande à l'assistant « à quoi tu sers ? » pour le débloquer.", "Overlay colors: locked. Ask the assistant \"what are you for?\" to unlock.",
        "Aperçu en direct : appuie sur tes touches, même quand PLauncher n'est pas au premier plan.", "Live preview: press your keys, even when PLauncher is not in front.",
        "\nAucune manette détectée (seules les manettes compatibles XInput sont lues).", "\nNo controller detected (only XInput-compatible controllers are read).",
        "\nLes palettes arrière ne sont pas détectables : elles sont dessinées à titre indicatif.", "\nRear paddles can't be detected: they are drawn for reference only.",
        "\nEn plein écran exclusif l'overlay peut rester caché : choisis le mode fenêtré sans bordure.", "\nIn exclusive fullscreen the overlay may stay hidden: choose borderless windowed mode.",
        "Codes de groupe masqués (désactivés dans les Réglages)", "Group codes hidden (disabled in Settings)",
        "Réglages", "Settings",
        "Thème sombre", "Dark theme",
        "Mode simplifié", "Simple mode",
        "Désactive-le pour retrouver toutes les fonctions (le launcher redémarre).", "Turn it off to get all features back (the launcher restarts).",
        "Aucun port libre pour la synchro.", "No free port for syncing.",
        "aucun réseau détecté", "no network detected",
        "Lier un téléphone", "Link a phone",
        "Ouvre PLauncher sur ton téléphone, Réglages, puis scanne ce code. Même Wi-Fi, ou internet en secours.", "Open PLauncher on your phone, Settings, then scan this code. Same Wi-Fi, or internet as a fallback.",
        "Aucun réseau détecté", "No network detected",
        "Synchro désactivée", "Sync off",
        "Téléphone synchronisé : il y a ", "Phone synced: ",
        "En attente du téléphone…", "Waiting for the phone…",
        "Adresse : ", "Address: ",
        "Si rien ne se passe, autorise PLauncher dans le pare-feu Windows (réseau privé).", "If nothing happens, allow PLauncher in the Windows firewall (private network).",
        "Secours par internet", "Internet fallback",
        "Synchro active", "Sync on",
        "Nouveau code", "New code",
        "Serveur injoignable. Vérifie ta connexion.", "Server unreachable. Check your connection.",
        "erreur ", "error ",
        "Pseudo speedrun.com invalide.", "Invalid speedrun.com username.",
        "Aucun compte speedrun.com avec ce pseudo.", "No speedrun.com account with that username.",
        "Aucun compte speedrun.com lié.", "No speedrun.com account linked.",
        "speedrun.com est injoignable, réessaie plus tard.", "speedrun.com is unreachable, try again later.",
        "Ce compte speedrun.com est déjà lié à un autre membre.", "This speedrun.com account is already linked to another member.",
        "Réservé aux moddeurs.", "Modders only.",
        "Lien refusé (https uniquement, pas de raccourcisseur).", "Link refused (https only, no link shorteners).",
        "Tu dois accepter l'avertissement avant d'envoyer un lien.", "You must accept the warning before sending a link.",
        "Pas assez de points.", "Not enough points.",
        "Publie au moins un post pour débloquer ça.", "Publish at least one post to unlock this.",
        "Tu possèdes déjà cet objet.", "You already own this item.",
        "Achète-le d'abord dans la boutique.", "Buy it in the shop first.",
        "Cette personne possède déjà un de ces objets.", "This person already owns one of these items.",
        "Aucun échange en cours.", "No trade in progress.",
        "Un échange est déjà en cours.", "A trade is already in progress.",
        "Action impossible pour le moment.", "Action not possible right now.",
        "Échange impossible (solde ou objet modifié).", "Trade not possible (balance or item changed).",
        "Montant invalide (de 1 à 1 000 000).", "Invalid amount (1 to 1,000,000).",
        "Coffre inconnu.", "Unknown chest.",
        "Quête d'invitation déjà terminée 3 fois.", "Invite quest already completed 3 times.",
        "Trop de requêtes, patiente quelques secondes.", "Too many requests, wait a few seconds.",
        "Pseudo ou mot de passe incorrect.", "Wrong username or password.",
        "Ce compte est banni de l'Online.", "This account is banned from Online.",
        "Ce pseudo est déjà utilisé.", "This username is already taken.",
        "Ce pseudo est réservé.", "This username is reserved.",
        "Pseudo invalide (3 à 20 caractères : lettres, chiffres, . _ -).", "Invalid username (3 to 20 characters: letters, digits, . _ -).",
        "Mot de passe trop court (8 caractères minimum).", "Password too short (8 characters minimum).",
        "Un seul compte est autorisé sur cet appareil.", "Only one account is allowed on this device.",
        "Appareil non reconnu.", "Device not recognized.",
        "Trop de tentatives, réessaie plus tard.", "Too many attempts, try again later.",
        "Une publication toutes les 5 minutes.", "One post every 5 minutes.",
        "Session expirée : reconnecte-toi.", "Session expired: log in again.",
        "Tu ne peux pas écrire à cette personne.", "You can't message this person.",
        "Commentaire refusé.", "Comment refused.",
        "Image trop lourde (400 Ko maximum, elle est normalement réduite automatiquement).", "Image too large (400 KB maximum, it is normally shrunk automatically).",
        "3 photos par jour maximum : réessaie demain.", "3 photos per day maximum: try again tomorrow.",
        "Une photo par heure maximum : réessaie plus tard (tu peux publier du texte seul).", "One photo per hour maximum: try again later (you can still post text only).",
        "Bannière refusée (format ou taille).", "Banner refused (format or size).",
        "3 changements de bannière par jour maximum.", "3 banner changes per day maximum.",
        "Une seule photo de profil par jour.", "One profile photo per day.",
        "Les images sont désactivées dans les messages privés.", "Images are disabled in private messages.",
        "Format d'image non pris en charge.", "Image format not supported.",
        "Les images ne sont pas activées sur le serveur.", "Images are not enabled on the server.",
        "Mets à jour PLauncher pour utiliser l'Online.", "Update PLauncher to use Online.",
        "Action non autorisée.", "Action not allowed.",
        "Erreur : ", "Error: ",
        "Connexion", "Login",
        "Publications", "Posts",
        "Profil", "Profile",
        "Boutique", "Shop",
        "Validation", "Review",
        "Groupes", "Groups",
        "Privés", "Private",
        "à l'instant", "just now",
        "Le serveur Online n'est pas encore configuré dans cette version.", "The Online server is not configured in this version yet.",
        "Connecte-toi pour utiliser cette section.", "Log in to use this section.",
        "Aller à la connexion", "Go to login",
        "Pseudo et mot de passe requis.", "Username and password required.",
        "Politique de modération Online\n\n", "Online moderation policy\n\n",
        "• Les publications sont analysées par Plume avant d'être affichées ; celles jugées problématiques sont examinées par l'équipe.\n", "• Posts are analyzed by Plume before being shown; those judged problematic are reviewed by the team.\n",
        "• Les messages privés sont analysés sur ton PC. Seuls les contenus manifestement illégaux sont retirés et signalés à l'administrateur (extrait minimal, conservé 30 jours).\n", "• Private messages are analyzed on your PC. Only clearly illegal content is removed and reported to the administrator (minimal excerpt, kept for 30 days).\n",
        "• Un appareil = un compte. Un compte banni perd l'accès à l'Online et son pseudo est réservé.\n\nAccepter pour créer le compte ?", "• One device = one account. A banned account loses access to Online and its username is reserved.\n\nAccept to create the account?",
        "Connexion…", "Logging in…",
        "Indique le pseudo, le code de secours et un nouveau mot de passe (8 caractères minimum).", "Enter the username, the recovery code and a new password (8 characters minimum).",
        "Récupération…", "Recovering…",
        "Récupération impossible : pseudo ou code incorrect.", "Recovery failed: wrong username or code.",
        "Indique le pseudo concerné.", "Enter the username concerned.",
        "Demande envoyée. L'administrateur l'examinera.", "Request sent. The administrator will review it.",
        "Profil enregistré.", "Profile saved.",
        "Choisis ta photo de profil", "Choose your profile photo",
        "Photo prête : clique sur « Valider les modifications ».", "Photo ready: click \"Apply changes\".",
        "Image illisible.", "Unreadable image.",
        "Saisis ton mot de passe dans le champ avant de supprimer le compte.", "Enter your password in the field before deleting the account.",
        "Supprimer définitivement ton compte Online ? Tes publications seront retirées.", "Permanently delete your Online account? Your posts will be removed.",
        "Compte supprimé.", "Account deleted.",
        "Photo et confidentialité", "Photo and privacy",
        "Changer la photo", "Change photo",
        "Privé", "Private",
        "En attente : ", "Pending: ",
        "bannière", "banner",
        "Valider les modifications", "Apply changes",
        "Quelques mots sur toi", "A few words about you",
        "Enregistrer", "Save",
        "Comptes sur cet appareil", "Accounts on this device",
        "  (actif)", "  (active)",
        "Ajouter un compte", "Add an account",
        "Plus d'un compte demande l'accord de l'administrateur.", "More than one account needs the administrator's approval.",
        "Zone sensible", "Sensitive area",
        "Mot de passe (pour supprimer le compte)", "Password (to delete the account)",
        "Se déconnecter", "Log out",
        "Compte Online", "Online account",
        "Un compte par appareil.", "One account per device.",
        "Pseudo", "Username",
        "Mot de passe (8 caractères minimum)", "Password (8 characters minimum)",
        "Code de secours (seulement si mot de passe oublié)", "Recovery code (only if password forgotten)",
        "Type du nouveau compte :", "New account type:",
        "Créer le compte", "Create account",
        "Récupérer", "Recover",
        "Demande de réattribution de pseudo (examinée par l'administrateur) :", "Username reassignment request (reviewed by the administrator):",
        "Ton message à l'administrateur", "Your message to the administrator",
        "Envoyer la demande", "Send request",
        "Ton code de secours (note-le, il ne sera plus affiché) :", "Your recovery code (write it down, it won't be shown again):",
        "J'ai noté le code", "I wrote the code down",
        "Ajouter une photo (3 par jour, 1 par heure)", "Add a photo (3 per day, 1 per hour)",
        "Image trop lourde même après réduction.", "Image too large even after shrinking.",
        "Enregistrement…", "Saving…",
        "Modification en cours de vérification avant d'être affichée.", "Edit is being checked before being shown.",
        "Publication modifiée.", "Post edited.",
        "Trop tard : on ne peut modifier un post que pendant 3 h.", "Too late: a post can only be edited for 3 h.",
        "Prochaine publication possible dans ", "Next post possible in ",
        "Avant d'envoyer ce lien :\n\n- PLauncher n'héberge, ne vérifie et ne distribue aucun mod ni fichier.\n- Tu es seul responsable du contenu et du lien (droits d'auteur, conditions des jeux concernés).\n- N'envoie jamais de fichiers piratés ou protégés.\n\nTu confirmes ?", "Before sending this link:\n\n- PLauncher does not host, check or distribute any mod or file.\n- You are solely responsible for the content and the link (copyright, terms of the games concerned).\n- Never send pirated or protected files.\n\nDo you confirm?",
        "Avertissement - Mods", "Warning - Mods",
        "Publication…", "Posting…",
        "Ta publication est en cours de vérification avant d'être affichée.", "Your post is being checked before being shown.",
        "Épinglé", "Pinned",
        "Photo (chargement ou expirée)", "Photo (loading or expired)",
        "Lien : ", "Link: ",
        "Lien externe non vérifié.", "Unverified external link.",
        "J'aime  ", "Like  ",
        "Commentaires  ", "Comments  ",
        "Modifier", "Edit",
        "Désépingler", "Unpin",
        "Épingler", "Pin",
        "Écris une publication (2000 caractères maximum)", "Write a post (2000 characters maximum)",
        "Prochaine publication dans ", "Next post in ",
        "Modification d'une publication (possible jusqu'à 3 h après l'envoi).", "Editing a post (possible up to 3 h after posting).",
        "Photo (ajoutée)", "Photo (added)",
        "Retirer", "Remove",
        "Lien du mod (https://...) - facultatif", "Mod link (https://...) - optional",
        "Publier", "Post",
        "# Section (facultatif)", "# Section (optional)",
        "Sections :", "Sections:",
        " (nouvelle)", " (new)",
        "Vérifié par Plume avant affichage.", "Checked by Plume before display.",
        "Principal", "Main",
        "Épinglés", "Pinned",
        "Cherche une section : tape pour voir la plus proche (Entrée = ouvrir)", "Find a section: type to see the closest one (Enter = open)",
        "Aucune section. Publie avec « # Section » pour en créer une.", "No sections. Post with \"# Section\" to create one.",
        "Aucune publication épinglée.", "No pinned posts.",
        "Charger plus", "Load more",
        "Aucune publication pour l'instant.", "No posts yet.",
        "Chargement…", "Loading…",
        "Écrire un commentaire", "Write a comment",
        "Supprimer définitivement cette publication ?", "Permanently delete this post?",
        "Publications en attente de validation", "Posts waiting for review",
        "Retenues par Plume. Croix verte : autoriser, rouge : supprimer.", "Held by Plume. Green check: allow, red cross: delete.",
        "Rien à valider.", "Nothing to review.",
        " (risque ", " (risk ",
        "Bloquer ", "Block ",
        "Utilisateur introuvable.", "User not found.",
        "Message retiré par Plume (contenu manifestement illégal).", "Message removed by Plume (clearly illegal content).",
        "Message bloqué par Plume : contenu manifestement illégal. Un rapport a été envoyé.", "Message blocked by Plume: clearly illegal content. A report was sent.",
        "Image trop lourde (5 Mo maximum).", "Image too large (5 MB maximum).",
        "Envoi de l'image…", "Sending the image…",
        "Envoyer une image ou un GIF (5 Mo maximum)", "Send an image or a GIF (5 MB maximum)",
        "Images et GIF|*.gif;*.png;*.jpg;*.jpeg;*.webp", "Images and GIFs|*.gif;*.png;*.jpg;*.jpeg;*.webp",
        "Résultats", "Results",
        "Compte privé", "Private account",
        "Compte public", "Public account",
        "Aucun résultat.", "No results.",
        "Demandes d'abonnement", "Follow requests",
        "veut te suivre", "wants to follow you",
        "Assistant local · parle-lui", "Local assistant · talk to it",
        "Aucune conversation.", "No conversations.",
        "Amis (abonnement mutuel)", "Friends (mutual follow)",
        "En ligne", "Online",
        "Abonne-toi à quelqu'un qui te suit aussi pour devenir amis.", "Follow someone who follows you back to become friends.",
        "Abonnements", "Following",
        "Abonnés", "Followers",
        "Rechercher un pseudo (Entrée)", "Search a username (Enter)",
        "Choisis une personne pour voir son profil et lui écrire.", "Pick a person to see their profile and message them.",
        "  ·  en ligne", "  ·  online",
        " abonnements  ·  ", " following  ·  ",
        " abonnés  ·  ", " followers  ·  ",
        " publications", " posts",
        "Demander à suivre", "Request to follow",
        "Suivre", "Follow",
        "Annuler la demande", "Cancel request",
        "Ne plus suivre", "Unfollow",
        "Bloquer", "Block",
        "Échanger", "Trade",
        "Image (expirée ou en chargement)", "Image (expired or loading)",
        "Aucun message.", "No messages.",
        "Aucun GIF enregistré pour l'instant : ceux que tu reçois ou envoies sont gardés ici.", "No saved GIFs yet: the ones you receive or send are kept here.",
        "Mes GIF (clic pour envoyer)", "My GIFs (click to send)",
        "Tu ne peux pas écrire à cette personne (compte privé : abonne-toi, ou elle doit t'accepter).", "You can't message this person (private account: follow them, or they must accept you).",
        "Message… (/trade pour échanger, /give 100 pour donner)", "Message… (/trade to trade, /give 100 to give)",
        "Publication désépinglée.", "Post unpinned.",
        "Publication épinglée.", "Post pinned.",
        "Changer la bannière", "Change banner",
        "Chargement du profil…", "Loading profile…",
        "Ajoute une description dans l'onglet Compte.", "Add a description in the Account tab.",
        "abonnés", "followers",
        "Modifier mon profil", "Edit my profile",
        "Écrire", "Message",
        "en ligne", "online",
        "Aucun pour l'instant.", "None yet.",
        "Compte privé : abonne-toi pour voir son contenu.", "Private account: follow to see their content.",
        "Aucune donnée de jeu pour l'instant.", "No game data yet.",
        "Joue à quelques jeux depuis ta bibliothèque : tes statistiques apparaîtront ici.", "Play a few games from your library: your stats will appear here.",
        " de jeu  ·  ", " of play  ·  ",
        " jeux dans la bibliothèque", " games in the library",
        "Dernier jeu lancé : ", "Last game launched: ",
        "Réglages du compte", "Account settings",
        "Choisis ta bannière de profil", "Choose your profile banner",
        "Bannière trop lourde.", "Banner too large.",
        "Bannière prête : clique sur « Valider les modifications » (page Profil, en bas).", "Banner ready: click \"Apply changes\" (Profile page, at the bottom).",
        "Ouvrir ce lien dans ton navigateur ?\n\n", "Open this link in your browser?\n\n",
        "Argent", "Silver",
        "Galactique", "Galactic",
        "Galactique Red", "Galactic Red",
        "Galactique White", "Galactic White",
        "Explorateur", "Explorer",
        "Maître des sections", "Section master",
        "Noctambule", "Night owl",
        "Stratège", "Strategist",
        "Anneaux de photo", "Photo rings",
        "Bulles de messages", "Message bubbles",
        "Cadres d'applications", "App frames",
        "Cadres de profil", "Profile frames",
        "Coffres", "Chests",
        "Couleurs de texte", "Text colors",
        "Icônes de jeux", "Game icons",
        "Titres", "Titles",
        " points !", " points!",
        "Quête terminée : +", "Quest complete: +",
        "Acheté ! Clique sur « Équiper ».", "Bought! Click \"Equip\".",
        "Salut !", "Hi!",
        "Chargement de la boutique…", "Loading the shop…",
        "Admin : points infinis.", "Admin: unlimited points.",
        "Ton rôle multiplie tes gains de points par ", "Your role multiplies your point gains by ",
        "Invite des amis", "Invite friends",
        "3 nouveaux amis = +", "3 new friends = +",
        " fois.", " times.",
        "Quête terminée ", "Quest completed ",
        "Activer la quête", "Start the quest",
        " fois (max ", " times (max ",
        "Déjà terminée ", "Already completed ",
        "Publier +5  ·  J'aime +1  ·  Commentaire +2", "Post +5  ·  Like +1  ·  Comment +2",
        "Équipé ✓", "Equipped ✓",
        "Équiper", "Equip",
        "Acheter", "Buy",
        "Coffre cosmique", "Cosmic chest",
        "Coffre de cristal", "Crystal chest",
        "Coffre de fer", "Iron chest",
        "Coffre doré", "Golden chest",
        "Coffre en bois", "Wooden chest",
        "Anneau de photo", "Photo ring",
        "Bulle de messages", "Message bubble",
        "Cadre d'application", "App frame",
        "Cadre de profil", "Profile frame",
        "Couleur de texte", "Text color",
        "Titre", "Title",
        "Anneau", "Ring",
        "Bulle", "Bubble",
        "Cadre app", "App frame",
        "Cadre profil", "Profile frame",
        "Texte", "Text",
        "Utilisation : /give 100  (donne 100 points)", "Usage: /give 100  (gives 100 points)",
        "Échange avec ", "Trade with ",
        " (il doit écrire /accept ou cliquer sur Accepter).", " (they must type /accept or click Accept).",
        "En attente de ", "Waiting for ",
        " te propose un échange (1 minute pour répondre).", " offers you a trade (1 minute to answer).",
        "Accepter", "Accept",
        "Refuser", "Decline",
        "  ✓ validé", "  ✓ confirmed",
        "Points : ", "Points: ",
        "Chargement de tes objets…", "Loading your items…",
        "Tu n'as aucun cosmétique à échanger.", "You have no cosmetics to trade.",
        "Aucun objet proposé.", "No item offered.",
        "Tu as validé. En attente de ", "You confirmed. Waiting for ",
        "Vérifie les deux offres, puis valide. Toute modification annule les validations.", "Check both offers, then confirm. Any change cancels the confirmations.",
        "Valider l'échange", "Confirm trade",
        "Validé ✓", "Confirmed ✓",
        "1 objet au hasard. Doublon : 40 % rendus.", "1 random item. Duplicate: 40% refunded.",
        "Ouvrir", "Open",
        "Ouverture…", "Opening…",
        "Passer", "Skip",
        "Tu as obtenu", "You got",
        " points rendus.", " points refunded.",
        "Ajouté à ta collection.", "Added to your collection.",
        "Tu l'avais déjà : +", "You already had it: +",
        "Rouvrir (", "Open again (",
        "Déjà à jour (mise à jour possible toutes les 30 minutes).", "Already up to date (updates possible every 30 minutes).",
        "Tes temps ont été mis à jour.", "Your times were updated.",
        "Compte délié.", "Account unlinked.",
        "Compte validé !", "Account approved!",
        "Demande envoyée : elle doit être validée avant que tu apparaisses au classement.", "Request sent: it must be approved before you appear on the leaderboard.",
        "Classement de la communauté", "Community leaderboard",
        "Créations des moddeurs", "Modders' creations",
        "TOP COMMUNAUTÉ", "COMMUNITY TOP",
        "Le classement de la communauté, avec les temps de speedrun.com.", "The community leaderboard, with speedrun.com times.",
        "Classement", "Leaderboard",
        "Mon compte", "My account",
        "Par jeu", "By game",
        "Actualiser", "Refresh",
        "Aucun speedrunner validé pour l'instant. Sois le premier : lie ton compte speedrun.com dans « Mon compte ».", "No approved speedrunner yet. Be the first: link your speedrun.com account in \"My account\".",
        "Chargement du classement…", "Loading the leaderboard…",
        "Score : 100 pts pour une 1re place mondiale, moins ensuite.", "Score: 100 pts for a world #1, less after that.",
        " sur speedrun.com", " on speedrun.com",
        "Aucun temps pour ce jeu.", "No time for this game.",
        "Meilleurs temps des membres validés.", "Best times of approved members.",
        "Ton compte speedrun.com", "Your speedrun.com account",
        "Entre ton pseudo speedrun.com. Après validation, tes records apparaissent ici.", "Enter your speedrun.com username. After approval, your records appear here.",
        "Pseudo speedrun.com", "speedrun.com username",
        " ». Elle est en attente de validation : tu apparaîtras au classement dès qu'elle sera acceptée.", " ». It is waiting for approval: you will appear on the leaderboard once it is accepted.",
        "Demande envoyée pour « ", "Request sent for « ",
        "Compte validé : ", "Account approved: ",
        ". Les temps se mettent à jour automatiquement (au plus toutes les 6 h) ; tu peux forcer la mise à jour.", ". Times update automatically (at most every 6 h); you can force an update.",
        "Dernière mise à jour : ", "Last update: ",
        "Actualiser mes temps", "Refresh my times",
        "Délier", "Unlink",
        "Demande speedrun.com en attente de validation.", "speedrun.com request waiting for approval.",
        "Speedrunner ? Lie ton compte speedrun.com pour afficher tes records ici.", "Speedrunner? Link your speedrun.com account to show your records here.",
        "Avertissement : PLauncher n'héberge, ne distribue et ne vérifie aucun mod ni aucun fichier. Les publications, images et liens appartiennent à leurs auteurs, seuls responsables de leur contenu et du respect des droits d'auteur et des conditions d'utilisation des jeux concernés. PLauncher n'est affilié à aucun éditeur de jeux. Télécharge et installe un mod à tes propres risques : il peut être contraire aux règles d'un jeu (sanctions possibles, bannissement en ligne) ou contenir des programmes dangereux. Ne partage jamais de fichiers piratés ou protégés. Pour signaler un contenu, contacte l'administrateur.", "Warning: PLauncher does not host, distribute or check any mod or file. Posts, images and links belong to their authors, who are solely responsible for their content and for respecting copyright and the terms of use of the games concerned. PLauncher is not affiliated with any game publisher. Download and install a mod at your own risk: it may go against a game's rules (possible penalties, online ban) or contain dangerous programs. Never share pirated or protected files. To report content, contact the administrator.",
        "Mods de la communauté", "Community mods",
        "Créations, captures et liens des moddeurs.", "Creations, screenshots and links from modders.",
        "3 images au maximum par publication.", "3 images maximum per post.",
        "Ajouter une image (3 maximum)", "Add an image (3 maximum)",
        "Tu vas quitter PLauncher pour ouvrir un lien externe :\n\n", "You are about to leave PLauncher to open an external link:\n\n",
        "PLauncher ne vérifie pas ce lien ni les fichiers qu'il contient et n'est pas responsable de son contenu. Un mod peut être contraire aux règles d'un jeu ou contenir des programmes dangereux : continue à tes propres risques.\n\nOuvrir le lien ?", "PLauncher does not check this link or the files it contains and is not responsible for its content. A mod may go against a game's rules or contain dangerous programs: continue at your own risk.\n\nOpen the link?",
        "Lien externe - PLauncher", "External link - PLauncher",
        " € ce mois-ci", " € this month",
        "Envoi…", "Sending…",
        "Modifications appliquées.", "Changes applied.",
        "Bannière refusée (code ", "Banner refused (code ",
        "Photo refusée (code ", "Photo refused (code ",
        "Une seule photo de profil par jour : réessaie demain.", "One profile photo per day: try again tomorrow.",
        "JOUER", "PLAY",
        "Ouvrir...", "Open...",
        "COFFRES", "CHESTS",
        "NOUVEAU", "NEW",
        "Multi-plateformes", "Multi-platform",
        "PERFORMANCES", "PERFORMANCE",
        "MODDEUR", "MODDER",
        "Toi", "You",
        "Plume : ", "Plume: ",
        "Infos", "Info",
        "n/d", "n/a",
        "Modifications non validées : ", "Unsaved changes: ",
        "Rien n'est enregistré tant que tu ne valides pas.", "Nothing is saved until you confirm.",
        "photo", "photo",
        "Valider", "Confirm",
        "Records affichés sur ton profil", "Records shown on your profile",
        "Choisis 6 records au maximum. Tu peux changer ce choix quand tu veux.", "Choose 6 records at most. You can change this any time.",
        "Choisis les records à afficher sur ton profil.", "Choose the records to show on your profile.",
        "Choisis au moins un record.", "Choose at least one record.",
        "Records enregistrés.", "Records saved.",
        "6 records maximum : décoche-en un d'abord.", "6 records maximum: untick one first.",
    };
    static readonly string[] Anch = {
        " autres",
        " jeu",
        " jeux",
        " jour",
        " jours",
        " élément",
        " éléments",
        " ajouté(s)",
        " ajoutés",
        " membre",
        " membres",
        " (risque ",
        " points !",
        " fois.",
        " fois (max ",
    };

    static Lang()
    {
        for (int i = 0; i + 1 < Pairs.Length; i += 2) map[Pairs[i]] = Pairs[i + 1];
        foreach (var a in Anch) anch.Add(a);
        foreach (var kv in map)
        {
            string k = kv.Key;
            if (k.Trim().Length == 0) continue;
            if (k.Length >= 12 || k[0] == ' ' || k.EndsWith(" ") || k.EndsWith(":") || k.EndsWith("(")) frags.Add(kv);
        }
        frags.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
        try { if (File.Exists(FileP)) En = File.ReadAllText(FileP).Trim() == "en"; } catch { }
    }

    public static bool Chosen() { try { return File.Exists(FileP); } catch { return true; } }

    public static void Set(bool en)
    {
        En = en;
        lock (lk) cache.Clear();
        try { Directory.CreateDirectory(Path.GetDirectoryName(FileP)); File.WriteAllText(FileP, en ? "en" : "fr"); } catch { }
    }

    public static string T(string s)
    {
        if (!En || string.IsNullOrEmpty(s)) return s;
        lock (lk)
        {
            string r;
            if (cache.TryGetValue(s, out r)) return r;
            if (!map.TryGetValue(s, out r)) r = Fuzzy(s);
            if (cache.Count > 4000) cache.Clear();
            cache[s] = r;
            return r;
        }
    }

    static string Fuzzy(string s)
    {
        string r = s;
        foreach (var kv in frags)
        {
            if (r.IndexOf(kv.Key, StringComparison.Ordinal) < 0) continue;
            if (anch.Contains(kv.Key))
                r = System.Text.RegularExpressions.Regex.Replace(r, "(?<=[0-9)])" + System.Text.RegularExpressions.Regex.Escape(kv.Key), kv.Value.Replace("$", "$$"));
            else r = r.Replace(kv.Key, kv.Value);
        }
        r = System.Text.RegularExpressions.Regex.Replace(r, @"^Il y a (.+)$", "$1 ago");
        r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<=[0-9]) j\b", " d");
        r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<=[0-9]) Ko\b", " KB");
        r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<=[0-9]) Mo\b", " MB");
        r = System.Text.RegularExpressions.Regex.Replace(r, @"(?<=[0-9]) Go\b", " GB");
        return r;
    }

    public static SizeF MS(Graphics g, string s, Font f) { return g.MeasureString(T(s), f); }
    public static SizeF MS(Graphics g, string s, Font f, int w) { return g.MeasureString(T(s), f, w); }
    public static SizeF MS(Graphics g, string s, Font f, int w, StringFormat sf) { return g.MeasureString(T(s), f, w, sf); }

    public static DialogResult Show(string text, string caption) { return MessageBox.Show(T(text), T(caption)); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons b) { return MessageBox.Show(T(text), T(caption), b); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons b, MessageBoxIcon i) { return MessageBox.Show(T(text), T(caption), b, i); }

    // first launch: ask which language to use
    public static void Ask()
    {
        bool fr = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr";
        using (var f = new Form())
        {
            f.Text = "PLauncher";
            f.StartPosition = FormStartPosition.CenterScreen;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false; f.MinimizeBox = false;
            f.ClientSize = new Size(360, 150);
            f.BackColor = Color.FromArgb(24, 24, 28);
            var l = new Label();
            l.Text = "Choisis ta langue  /  Choose your language";
            l.ForeColor = Color.White; l.AutoSize = false; l.TextAlign = ContentAlignment.MiddleCenter;
            l.SetBounds(10, 14, 340, 40);
            f.Controls.Add(l);
            var b1 = new Button(); b1.Text = "Français"; b1.SetBounds(30, 74, 140, 44); b1.DialogResult = DialogResult.Yes;
            var b2 = new Button(); b2.Text = "English"; b2.SetBounds(190, 74, 140, 44); b2.DialogResult = DialogResult.No;
            foreach (var b in new[] { b1, b2 }) { b.FlatStyle = FlatStyle.Flat; b.ForeColor = Color.White; b.BackColor = Color.FromArgb(48, 50, 62); b.FlatAppearance.BorderColor = Color.FromArgb(222, 182, 72); f.Controls.Add(b); }
            f.AcceptButton = fr ? b1 : b2;
            var res = f.ShowDialog();
            Set(res == DialogResult.No || (res != DialogResult.Yes && !fr));
        }
    }
}

class KDef { public float X, Y, W, H; public int Vk; public string L; }

class InputOverlay : Form
{
    public Canvas C;

    public InputOverlay(Canvas c)
    {
        C = c;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(16, 17, 22);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000 | 0x20 | 0x80000;   // toolwindow, noactivate, transparent (click-through), layered
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; }   // HTTRANSPARENT
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (C != null) C.PaintInput(e.Graphics, ClientRectangle, true);
        using (var pen = new Pen(Color.FromArgb(60, 64, 78), 1f))
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

partial class Canvas
{
    // ================= v0.0.11 : settings stored in input.txt =================
    static readonly string inputFile = Path.Combine(dir, "input.txt");
    static readonly string avatarGifPath = Path.Combine(dir, "avatar.gif");
    const int StatCdSec = 30 * 60;

    bool hideCodes;
    long statLast;
    int inpKb = 4, inpMs = 1, inpPad = 1;
    bool inpShowKb = true, inpShowMs = true, inpShowPad = true, ovOn, ovAuto = true;
    int ovCorner = 3, ovSize = 1, ovAlpha = 1;

    Timer gifTimer, extTimer, inpTimer, ovWatch;
    InputOverlay ov;
    Rectangle rTabInp, rSwHide, rInpL;
    List<KeyValuePair<Rectangle, int>> inpHits = new List<KeyValuePair<Rectangle, int>>();
    int inpSy, inpMax;

    // GIF state
    Image[] avFr; int[] avDl; int avFi, avNext;
    bool gifLive;

    // live input state
    bool[] kd = new bool[256];
    ushort pBtn; byte pLT, pRT; short pLX, pLY, pRX, pRY;
    bool pHas;
    int pSlot = -1, pScan, inpSig;
    Dictionary<int, bool> extPids = new Dictionary<int, bool>();
    List<KDef>[] kbCache = new List<KDef>[5];
    Dictionary<int, Font> kfCache = new Dictionary<int, Font>();

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr hkl);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int acc, bool inh, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);

    static SolidBrush bKeyOff = new SolidBrush(Color.FromArgb(46, 49, 61));
    static SolidBrush bKeyOn = new SolidBrush(Color.FromArgb(222, 182, 72));
    static SolidBrush bBody = new SolidBrush(Color.FromArgb(30, 32, 41));
    static SolidBrush bTxtOff = new SolidBrush(Color.FromArgb(176, 180, 196));
    static SolidBrush bTxtOn = new SolidBrush(Color.FromArgb(40, 30, 0));
    static Pen pKeyEdge = new Pen(Color.FromArgb(72, 76, 92), 1f);

    void InitV7()
    {
        LoadInput();
        LoadAvatarGif();
        gifTimer = new Timer();
        gifTimer.Interval = 70;
        gifTimer.Tick += GifTick;
        gifTimer.Start();
        extTimer = new Timer();
        extTimer.Interval = 10000;
        extTimer.Tick += ExtTick;
        extTimer.Start();
        inpTimer = new Timer();
        inpTimer.Interval = 33;
        inpTimer.Tick += InpTick;
        ovWatch = new Timer();
        ovWatch.Interval = 2000;
        ovWatch.Tick += delegate { OvUpdate(); };
        ovWatch.Start();
        OvUpdate();
    }

    void LoadInput()
    {
        try
        {
            if (!File.Exists(inputFile)) return;
            var p = File.ReadAllText(inputFile).Trim().Split('|');
            long l; int v;
            if (p.Length > 0) hideCodes = p[0] == "1";
            if (p.Length > 1 && long.TryParse(p[1], out l)) statLast = l;
            if (p.Length > 2 && int.TryParse(p[2], out v)) inpKb = Math.Max(0, Math.Min(4, v));
            if (p.Length > 3 && int.TryParse(p[3], out v)) inpMs = Math.Max(0, Math.Min(1, v));
            if (p.Length > 4 && int.TryParse(p[4], out v)) inpPad = Math.Max(0, Math.Min(6, v));
            if (p.Length > 5) inpShowKb = p[5] != "0";
            if (p.Length > 6) inpShowMs = p[6] != "0";
            if (p.Length > 7) inpShowPad = p[7] != "0";
            if (p.Length > 8) ovOn = p[8] == "1";
            if (p.Length > 9) ovAuto = p[9] != "0";
            if (p.Length > 10 && int.TryParse(p[10], out v)) ovCorner = Math.Max(0, Math.Min(3, v));
            if (p.Length > 11 && int.TryParse(p[11], out v)) ovSize = Math.Max(0, Math.Min(4, v));
            if (p.Length > 12 && int.TryParse(p[12], out v)) ovAlpha = Math.Max(0, Math.Min(2, v));
            if (p.Length > 13 && int.TryParse(p[13], out v)) ovColOn = Math.Max(0, Math.Min(9, v));
            if (p.Length > 14 && int.TryParse(p[14], out v)) ovColOff = Math.Max(0, Math.Min(3, v));
        }
        catch { }
    }

    void SaveInput()
    {
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(inputFile, (hideCodes ? "1" : "0") + "|" + statLast + "|" + inpKb + "|" + inpMs + "|" + inpPad + "|" +
                (inpShowKb ? "1" : "0") + "|" + (inpShowMs ? "1" : "0") + "|" + (inpShowPad ? "1" : "0") + "|" +
                (ovOn ? "1" : "0") + "|" + (ovAuto ? "1" : "0") + "|" + ovCorner + "|" + ovSize + "|" + ovAlpha + "|" + ovColOn + "|" + ovColOff);
        }
        catch { }
    }

    // ================= stats-card cooldown =================
    long StatLeftSec()
    {
        if (statLast == 0) return 0;
        long el = (DateTime.UtcNow.Ticks - statLast) / TimeSpan.TicksPerSecond;
        if (el < 0) { statLast = 0; return 0; }
        long left = StatCdSec - el;
        return left > 0 ? left : 0;
    }

    static string FmtLeft(long s)
    {
        return s >= 60 ? ((s + 59) / 60) + " min" : s + " s";
    }

    // ================= performance of games started outside the launcher =================
    static string ProcPath(int pid)
    {
        IntPtr h = IntPtr.Zero;
        try
        {
            h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            var sb = new StringBuilder(1024);
            int n = sb.Capacity;
            if (QueryFullProcessImageName(h, 0, sb, ref n)) return sb.ToString();
        }
        catch { }
        finally { if (h != IntPtr.Zero) CloseHandle(h); }
        return null;
    }

    void ExtTick(object o, EventArgs e)
    {
        if (apps.Count == 0) return;    // détecte aussi les jeux lancés sans PLauncher (temps de jeu, lancements, performances)
        try
        {
            var want = new Dictionary<string, List<App>>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                if (a.Exe == null || !a.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || a.Runs > 0) continue;
                bool busy = false;
                foreach (var s in perfs) if (s.A == a && !s.Done) { busy = true; break; }
                if (busy) continue;
                string n = Path.GetFileNameWithoutExtension(a.Exe);
                List<App> l;
                if (!want.TryGetValue(n, out l)) { l = new List<App>(); want[n] = l; }
                l.Add(a);
            }
            if (want.Count == 0) return;
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                bool keep = false;
                try
                {
                    List<App> l;
                    if (p.Id != me && !extPids.ContainsKey(p.Id) && want.TryGetValue(p.ProcessName, out l))
                    {
                        string f = ProcPath(p.Id);
                        App hit = null;
                        if (f != null) foreach (var a in l) if (string.Equals(a.Exe, f, StringComparison.OrdinalIgnoreCase)) { hit = a; break; }
                        if (hit != null)
                        {
                            var ap = hit; var pp = p; int pid = p.Id;
                            p.EnableRaisingEvents = true;
                            p.SynchronizingObject = this;
                            extPids[pid] = true;
                            keep = true;
                            long t0 = DateTime.UtcNow.Ticks;
                            try { long st = p.StartTime.ToUniversalTime().Ticks; long me0 = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks; if (st < me0) st = me0; if (st > 0 && st < t0) t0 = st; } catch { }   // jamais avant le démarrage de PLauncher : pas de double comptage
                            long now0 = DateTime.UtcNow.Ticks;
                            if (now0 - ap.LastRun > 90L * TimeSpan.TicksPerSecond) { ap.Launches++; BotEvent("play", 1); }
                            if (ap.FirstRun == 0) ap.FirstRun = t0;
                            ap.LastRun = now0;
                            ap.Runs++;
                            MarkLaunch(ap);
                            if (perfOn) PerfStart(ap, p);
                            RankAll(); Save(); Invalidate();
                            p.Exited += (s2, ev2) =>
                            {
                                extPids.Remove(pid);
                                long t1 = DateTime.UtcNow.Ticks;
                                ap.PlaySec += Math.Max(0, (t1 - t0) / TimeSpan.TicksPerSecond);
                                LogPlay(ap, t0, t1);
                                BotEvent("session", (int)Math.Max(0, (t1 - t0) / TimeSpan.TicksPerSecond));
                                if (ap.Runs > 0) ap.Runs--;
                                if (perfOn) PerfEnd(ap);
                                RankAll(); Save();
                                Invalidate();
                                try { pp.Dispose(); } catch { }
                            };
                        }
                    }
                }
                catch { }
                if (!keep) { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
    }

    // ================= GIF (local file = several frames in one file) =================
    static bool LoadGif(string path, int size, int maxFrames, out Image[] fr, out int[] dl)
    {
        fr = null; dl = null;
        try
        {
            using (var s = File.OpenRead(path))
            using (var im = Image.FromStream(s, false, false))
            {
                var fd = new FrameDimension(im.FrameDimensionsList[0]);
                int total = im.GetFrameCount(fd);
                if (total < 2) return false;
                int n = Math.Min(total, maxFrames);
                var d = new int[n];
                byte[] raw = null;
                try { raw = im.GetPropertyItem(0x5100).Value; } catch { }
                for (int i = 0; i < n; i++)
                {
                    int v = 100;
                    if (raw != null && i * 4 + 4 <= raw.Length) v = BitConverter.ToInt32(raw, i * 4) * 10;
                    d[i] = v < 40 ? 100 : Math.Min(v, 2000);
                }
                var f = new Image[n];
                int m = Math.Min(im.Width, im.Height);
                for (int i = 0; i < n; i++)
                {
                    im.SelectActiveFrame(fd, i);
                    var b = new Bitmap(size, size);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(im, new Rectangle(0, 0, size, size),
                            new Rectangle((im.Width - m) / 2, (im.Height - m) / 2, m, m), GraphicsUnit.Pixel);
                    }
                    f[i] = b;
                }
                fr = f; dl = d;
                return true;
            }
        }
        catch { return false; }
    }

    static bool IsGifPath(string p)
    {
        return p != null && p.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
    }

    Image ImgOf(App a)
    {
        if (a.Fr != null && a.Fi < a.Fr.Length) return a.Fr[a.Fi];
        return a.Img;
    }

    void FreeGif(App a)
    {
        if (a.Fr == null) return;
        foreach (var i in a.Fr) if (i != null) { try { i.Dispose(); } catch { } }
        a.Fr = null; a.Dl = null; a.Fi = 0;
    }

    void FreeAv()
    {
        if (avFr == null) return;
        foreach (var i in avFr) if (i != null) { try { i.Dispose(); } catch { } }
        avFr = null; avDl = null; avFi = 0;
    }

    void LoadAvatarGif()
    {
        try
        {
            if (!File.Exists(avatarGifPath)) return;
            Image[] fr; int[] dl;
            if (LoadGif(avatarGifPath, 128, 48, out fr, out dl))
            {
                avFr = fr; avDl = dl; avFi = 0;
                avNext = Environment.TickCount + dl[0];
            }
        }
        catch { }
    }

    void AvatarGif(string f)
    {
        FreeAv();
        try
        {
            if (IsGifPath(f) && new FileInfo(f).Length <= 4194304) File.Copy(f, avatarGifPath, true);
            else if (File.Exists(avatarGifPath)) File.Delete(avatarGifPath);
        }
        catch { }
        LoadAvatarGif();
    }

    void GifTick(object o, EventArgs e)
    {
        int now = Environment.TickCount;
        var h = tab < 2 ? hov : null;
        if (avFr == null && !gifLive && (h == null || !IsGifPath(h.Png))) return;
        if (avFr != null && Visible)
        {
            var f = FindForm();
            if (f != null && f.WindowState != FormWindowState.Minimized && now - avNext >= 0)
            {
                avFi = (avFi + 1) % avFr.Length;
                avNext = now + avDl[avFi];
                Invalidate(Rectangle.Inflate(rAvatar, 4, 4));
                if (profOpen) Invalidate(Rectangle.Inflate(rProf, 4, 4));
            }
        }
        bool live = false;
        foreach (var a in apps)
        {
            if (a.Fr == null) continue;
            if (a != h) { FreeGif(a); Inv(a); }
            else live = true;
        }
        if (h != null && IsGifPath(h.Png))
        {
            if (h.Fr == null)
            {
                Image[] fr; int[] dl;
                if (LoadGif(h.Png, 96, 40, out fr, out dl)) { h.Fr = fr; h.Dl = dl; h.Fi = 0; h.FNext = now + dl[0]; live = true; }
            }
            else if (now - h.FNext >= 0)
            {
                h.Fi = (h.Fi + 1) % h.Fr.Length;
                h.FNext = now + h.Dl[h.Fi];
                Inv(h);
            }
        }
        gifLive = live;
    }

    // ================= input overlay =================
    public void OvToggle()
    {
        if (lite) return;
        ovOn = !ovOn;
        SaveInput();
        OvUpdate();
        Invalidate();
    }

    bool InpAnyDev() { return inpShowKb || inpShowMs || inpShowPad; }

    void OvUpdate()
    {
        try
        {
            bool want = ovOn && InpAnyDev() && (!ovAuto || perfs.Count > 0);
            if (want)
            {
                if (ov == null || ov.IsDisposed) ov = new InputOverlay(this);
                ApplyOverlay();
                if (!ov.Visible) ov.Show();
            }
            else if (ov != null && !ov.IsDisposed && ov.Visible) ov.Hide();
        }
        catch { }
        PollCtl();
    }

    void PollCtl()
    {
        if (inpTimer == null) return;
        bool need = (ov != null && !ov.IsDisposed && ov.Visible);
        if (!need && tab == 3 && Visible)
        {
            var fm = FindForm();
            need = fm != null && fm.WindowState != FormWindowState.Minimized;
        }
        if (need && !inpTimer.Enabled) inpTimer.Start();
        else if (!need && inpTimer.Enabled) inpTimer.Stop();
    }

    float OvUnit() { float[] s = { 10f, 14f, 19f, 26f, 34f }; return s[Math.Max(0, Math.Min(4, ovSize))] * ds; }

    void ApplyOverlay()
    {
        var dev = new List<int>();
        float tw, th;
        InpSizes(dev, out tw, out th);
        if (dev.Count == 0) return;
        float u = OvUnit();
        int w = (int)(tw * u) + 20, h = (int)(th * u) + 20;
        var sc = Screen.PrimaryScreen.Bounds;
        int x = (ovCorner == 0 || ovCorner == 2) ? sc.X + 16 : sc.Right - w - 16;
        int y = (ovCorner == 0 || ovCorner == 1) ? sc.Y + 16 : sc.Bottom - h - 56;
        ov.Bounds = new Rectangle(x, y, w, h);
        ov.Opacity = ovAlpha == 0 ? 0.6 : (ovAlpha == 1 ? 0.8 : 0.95);
        ov.Invalidate();
    }

    void InpTick(object o, EventArgs e)
    {
        if (!(ov != null && !ov.IsDisposed && ov.Visible) && !(tab == 3 && Visible)) { inpTimer.Stop(); return; }
        int sig = 17;
        if (inpShowKb || inpShowMs)
        {
            for (int v = 1; v < 255; v++)
            {
                if (v == 3 || v == 7 || v == 0x0A || v == 0x0B) continue;
                bool d = (GetAsyncKeyState(v) & 0x8000) != 0;
                kd[v] = d;
                if (d) sig = sig * 31 + v;
            }
        }
        if (inpShowPad)
        {
            XPAD st;
            bool got = false;
            if (pSlot >= 0)
            {
                if (XGetState(pSlot, out st) == 0) got = true;
                else { pSlot = -1; st = new XPAD(); }
            }
            else
            {
                st = new XPAD();
                if (++pScan >= 45)
                {
                    pScan = 0;
                    for (int i = 0; i < 4; i++) if (XGetState(i, out st) == 0) { pSlot = i; got = true; break; }
                }
            }
            if (got)
            {
                pBtn = st.Buttons; pLT = st.LT; pRT = st.RT; pLX = st.LX; pLY = st.LY; pRX = st.RX; pRY = st.RY;
                sig = sig * 31 + pBtn; sig = sig * 31 + pLT / 16; sig = sig * 31 + pRT / 16;
                sig = sig * 31 + pLX / 2048; sig = sig * 31 + pLY / 2048; sig = sig * 31 + pRX / 2048; sig = sig * 31 + pRY / 2048;
            }
            if (got != pHas) { pHas = got; sig++; }
            if (!got) { pBtn = 0; pLT = 0; pRT = 0; pLX = 0; pLY = 0; pRX = 0; pRY = 0; }
        }
        if (sig == inpSig) return;
        inpSig = sig;
        if (ov != null && !ov.IsDisposed && ov.Visible) ov.Invalidate();
        if (tab == 3 && Visible) Invalidate(rInpPrev);
    }

    Rectangle rInpPrev;

    // ----- layout of the devices (units: 1 = one key) -----
    static float KbW(int k) { return k == 0 ? 15f : (k == 4 ? 23f : 18.5f); }
    static float KbH(int k) { return k >= 2 ? 6.5f : 5f; }

    void InpSizes(List<int> dev, out float tw, out float th)
    {
        tw = 0; th = 0;
        if (inpShowKb) { dev.Add(0); tw += KbW(inpKb); th = Math.Max(th, KbH(inpKb)); }
        if (inpShowMs) { if (dev.Count > 0) tw += 1f; dev.Add(1); tw += 4f; th = Math.Max(th, 6f); }
        if (inpShowPad) { if (dev.Count > 0) tw += 1f; dev.Add(2); tw += 8f; th = Math.Max(th, 5.4f); }
    }

    static float PF(string s) { return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }

    static void KRow(List<KDef> l, float x, float y, string spec)
    {
        foreach (var tk0 in spec.Split(' '))
        {
            if (tk0.Length == 0) continue;
            if (tk0[0] == '_') { x += PF(tk0.Substring(1)); continue; }
            string t = tk0;
            float w = 1f, h = 1f;
            int hp = t.LastIndexOf('^');
            if (hp > 0) { h = PF(t.Substring(hp + 1)); t = t.Substring(0, hp); }
            int wp = t.LastIndexOf('*');
            if (wp > 0) { w = PF(t.Substring(wp + 1)); t = t.Substring(0, wp); }
            int cp = t.LastIndexOf(':');
            if (cp < 0) continue;
            var k = new KDef();
            k.L = t.Substring(0, cp);
            k.Vk = Convert.ToInt32(t.Substring(cp + 1), 16);
            k.X = x; k.Y = y; k.W = w; k.H = h;
            l.Add(k);
            x += w;
        }
    }

    // letters and punctuation follow the physical position, whatever the user's keyboard layout is
    static void KRemap(List<KDef> l)
    {
        try
        {
            IntPtr us = LoadKeyboardLayout("00000409", 0);
            if (us == IntPtr.Zero) return;
            foreach (var k in l)
            {
                bool pos = (k.Vk >= 0x41 && k.Vk <= 0x5A) || (k.Vk >= 0xBA && k.Vk <= 0xDF);
                if (!pos) continue;
                uint sc = MapVirtualKeyEx((uint)k.Vk, 0, us);
                if (sc == 0) continue;
                uint vk = MapVirtualKey(sc, 3);
                if (vk == 0) continue;
                k.Vk = (int)vk;
                uint ch = MapVirtualKey(vk, 2) & 0xFFFF;
                if (ch > 32 && ch < 0x2000) k.L = char.ToUpperInvariant((char)ch).ToString();
            }
        }
        catch { }
    }

    List<KDef> KbKeys(int kind)
    {
        if (kbCache[kind] != null) return kbCache[kind];
        var l = new List<KDef>();
        bool f = kind >= 2;
        float y0 = f ? 1.5f : 0f;
        if (f) KRow(l, 0, 0, @"Échap:1B _1 F1:70 F2:71 F3:72 F4:73 _0.5 F5:74 F6:75 F7:76 F8:77 _0.5 F9:78 F10:79 F11:7A F12:7B");
        KRow(l, 0, y0, @"`:C0 1:31 2:32 3:33 4:34 5:35 6:36 7:37 8:38 9:39 0:30 -:BD =:BB Retour:08*2");
        KRow(l, 0, y0 + 1, @"Tab:09*1.5 Q:51 W:57 E:45 R:52 T:54 Y:59 U:55 I:49 O:4F P:50 [:DB ]:DD \:DC*1.5");
        KRow(l, 0, y0 + 2, @"Maj:14*1.75 A:41 S:53 D:44 F:46 G:47 H:48 J:4A K:4B L:4C ;:BA ':DE Entrée:0D*2.25");
        KRow(l, 0, y0 + 3, @"Shift:A0*2.25 Z:5A X:58 C:43 V:56 B:42 N:4E M:4D ,:BC .:BE /:BF Shift:A1*2.75");
        KRow(l, 0, y0 + 4, @"Ctrl:A2*1.25 Win:5B*1.25 Alt:A4*1.25 :20*6.25 AltGr:A5*1.25 Win:5C*1.25 Menu:5D*1.25 Ctrl:A3*1.25");
        if (kind >= 1 && kind <= 4)
        {
            KRow(l, 16.5f, y0 + 3, "↑:26");
            KRow(l, 15.5f, y0 + 4, "←:25 ↓:28 →:27");
        }
        if (kind >= 3)
        {
            KRow(l, 15.5f, 0, "Imp:2C Déf:91 Pause:13");
            KRow(l, 15.5f, y0, "Ins:2D Début:24 PgUp:21");
            KRow(l, 15.5f, y0 + 1, "Sup:2E Fin:23 PgDn:22");
        }
        if (kind == 4)
        {
            KRow(l, 19f, y0, "Num:90 ÷:6F ×:6A -:6D");
            KRow(l, 19f, y0 + 1, "7:67 8:68 9:69 +:6B^2");
            KRow(l, 19f, y0 + 2, "4:64 5:65 6:66");
            KRow(l, 19f, y0 + 3, "1:61 2:62 3:63 Entrée:0D^2");
            KRow(l, 19f, y0 + 4, "0:60*2 .:6E");
        }
        KRemap(l);
        kbCache[kind] = l;
        return l;
    }

    Font KeyFont(float px)
    {
        int k = (int)(px * 2f);
        Font f;
        if (!kfCache.TryGetValue(k, out f))
        {
            if (kfCache.Count > 24) { foreach (var x in kfCache.Values) x.Dispose(); kfCache.Clear(); }
            f = new Font(fam, Math.Max(5f, k / 2f), FontStyle.Bold, GraphicsUnit.Pixel);
            kfCache[k] = f;
        }
        return f;
    }

    static GraphicsPath RRF(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = Math.Max(0.5f, Math.Min(r * 2f, Math.Min(w, h)));
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void InpBox(Graphics g, float x, float y, float w, float h, float r, bool on, string label, float u)
    {
        using (var p = RRF(x, y, w, h, r))
        {
            g.FillPath(on ? bKeyOn : bKeyOff, p);
            if (!on) g.DrawPath(pKeyEdge, p);
        }
        if (label != null && label.Length > 0 && u >= 13f)
        {
            float px = label.Length > 2 ? u * 0.26f : u * 0.36f;
            g.DrawString(label, KeyFont(px), on ? bTxtOn : bTxtOff, new RectangleF(x - 4, y, w + 8, h), sfCM);
        }
    }

    // ----- main painter (tab preview and overlay) -----
    public void PaintInput(Graphics g, Rectangle R, bool ovl)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var dev = new List<int>();
        float tw, th;
        InpSizes(dev, out tw, out th);
        if (dev.Count == 0)
        {
            Txt(g, "Aucun périphérique sélectionné", fN, Color.FromArgb(150, 154, 170), R, sfCM);
            return;
        }
        float pad = ovl ? 10f : 6f;
        float u = Math.Min((R.Width - pad * 2) / tw, (R.Height - pad * 2) / th);
        if (!ovl) u = Math.Min(u, 30f);
        if (u < 3f) return;
        float x = R.X + (R.Width - tw * u) / 2f;
        float oy = R.Y + (R.Height - th * u) / 2f;
        foreach (int d in dev)
        {
            if (d == 0)
            {
                float h = KbH(inpKb);
                DrawKb(g, x, oy + (th - h) * u / 2f, u);
                x += (KbW(inpKb) + 1f) * u;
            }
            else if (d == 1)
            {
                DrawMouse(g, x, oy + (th - 6f) * u / 2f, u);
                x += 5f * u;
            }
            else
            {
                DrawPad(g, x, oy + (th - 5.4f) * u / 2f, u);
                x += 9f * u;
            }
        }
    }

    void DrawKb(Graphics g, float ox, float oy, float u)
    {
        float gp = u * 0.07f;
        foreach (var k in KbKeys(inpKb))
            InpBox(g, ox + k.X * u + gp, oy + k.Y * u + gp, k.W * u - gp * 2, k.H * u - gp * 2, u * 0.16f,
                k.Vk > 0 && k.Vk < 256 && kd[k.Vk], k.L, u);
    }

    void DrawMouse(Graphics g, float ox, float oy, float u)
    {
        bool l = kd[1], r = kd[2], m = kd[4], b4 = kd[5], b5 = kd[6];
        float W = 3.4f * u, H = 5.6f * u, split = 2.3f * u, mx = ox + 0.3f * u;
        using (var body = RRF(mx, oy, W, H, 1.5f * u))
        {
            g.FillPath(bBody, body);
            var st = g.Save();
            g.SetClip(body, CombineMode.Intersect);
            if (l) g.FillRectangle(bKeyOn, mx, oy, W / 2f, split);
            if (r) g.FillRectangle(bKeyOn, mx + W / 2f, oy, W / 2f, split);
            g.Restore(st);
            g.DrawPath(pKeyEdge, body);
        }
        g.DrawLine(pKeyEdge, mx + W / 2f, oy, mx + W / 2f, oy + split);
        g.DrawLine(pKeyEdge, mx, oy + split, mx + W, oy + split);
        using (var p = RRF(mx + W / 2f - 0.22f * u, oy + 0.45f * u, 0.44f * u, 1.0f * u, 0.2f * u)) { g.FillPath(m ? bKeyOn : bKeyOff, p); g.DrawPath(pKeyEdge, p); }
        if (inpMs == 1)
        {
            using (var p = RRF(mx + 0.06f * u, oy + 2.75f * u, 0.4f * u, 0.7f * u, 0.15f * u)) { g.FillPath(b5 ? bKeyOn : bKeyOff, p); g.DrawPath(pKeyEdge, p); }
            using (var p = RRF(mx + 0.06f * u, oy + 3.6f * u, 0.4f * u, 0.7f * u, 0.15f * u)) { g.FillPath(b4 ? bKeyOn : bKeyOff, p); g.DrawPath(pKeyEdge, p); }
        }
    }

    // ----- gamepad -----
    void PadCirc(Graphics g, float cx, float cy, float r, bool on)
    {
        g.FillEllipse(on ? bKeyOn : bKeyOff, cx - r, cy - r, r * 2, r * 2);
        if (!on) g.DrawEllipse(pKeyEdge, cx - r, cy - r, r * 2, r * 2);
    }

    void PadStick(Graphics g, float ox, float oy, float u, float cx, float cy, short ax, short ay, bool click)
    {
        float x = ox + cx * u, y = oy + cy * u;
        g.FillEllipse(bBody, x - 0.72f * u, y - 0.72f * u, 1.44f * u, 1.44f * u);
        g.DrawEllipse(pKeyEdge, x - 0.72f * u, y - 0.72f * u, 1.44f * u, 1.44f * u);
        float dx = ax / 32768f * 0.3f * u, dy = -ay / 32768f * 0.3f * u;
        PadCirc(g, x + dx, y + dy, 0.44f * u, click);
    }

    void PadDpad(Graphics g, float ox, float oy, float u, float cx, float cy)
    {
        float x = ox + cx * u, y = oy + cy * u, a = 0.32f * u, L = 0.62f * u;
        bool up = (pBtn & 1) != 0, dn = (pBtn & 2) != 0, lf = (pBtn & 4) != 0, rt = (pBtn & 8) != 0;
        g.FillRectangle(up ? bKeyOn : bKeyOff, x - a / 2, y - L, a, L - a / 2 + 0.01f * u);
        g.FillRectangle(dn ? bKeyOn : bKeyOff, x - a / 2, y + a / 2, a, L - a / 2);
        g.FillRectangle(lf ? bKeyOn : bKeyOff, x - L, y - a / 2, L - a / 2 + 0.01f * u, a);
        g.FillRectangle(rt ? bKeyOn : bKeyOff, x + a / 2, y - a / 2, L - a / 2, a);
        g.FillRectangle(bKeyOff, x - a / 2, y - a / 2, a, a);
    }

    void PadSym(Graphics g, int which, float x, float y, float r, bool on)
    {
        using (var pen = new Pen(on ? Color.FromArgb(40, 30, 0) : Color.FromArgb(176, 180, 196), Math.Max(1f, r * 0.28f)))
        {
            float s = r * 0.55f;
            if (which == 0) { g.DrawLine(pen, x - s, y - s, x + s, y + s); g.DrawLine(pen, x - s, y + s, x + s, y - s); }
            else if (which == 1) g.DrawEllipse(pen, x - s, y - s, s * 2, s * 2);
            else if (which == 2) g.DrawRectangle(pen, x - s, y - s, s * 2, s * 2);
            else g.DrawPolygon(pen, new PointF[] { new PointF(x, y - s * 1.1f), new PointF(x + s * 1.05f, y + s * 0.8f), new PointF(x - s * 1.05f, y + s * 0.8f) });
        }
    }

    void PadFaces(Graphics g, float ox, float oy, float u, float cx, float cy, bool sym, bool swap)
    {
        float x = ox + cx * u, y = oy + cy * u, d = 0.62f * u, r = 0.3f * u;
        // bottom, right, left, top  =  0x1000, 0x2000, 0x4000, 0x8000
        float[] px = { x, x + d, x - d, x };
        float[] py = { y + d, y, y, y - d };
        int[] mk = { 0x1000, 0x2000, 0x4000, 0x8000 };
        string[] nA = { "A", "B", "X", "Y" };
        string[] nH = { "B", "A", "Y", "X" };
        for (int i = 0; i < 4; i++)
        {
            bool on = (pBtn & mk[i]) != 0;
            PadCirc(g, px[i], py[i], r, on);
            if (sym) PadSym(g, i, px[i], py[i], r, on);
            else if (u >= 12f)
                g.DrawString((swap ? nH : nA)[i], KeyFont(u * 0.34f), on ? bTxtOn : bTxtOff, new RectangleF(px[i] - r, py[i] - r, r * 2, r * 2), sfCM);
        }
    }

    void PadPill(Graphics g, float ox, float oy, float u, float cx, float cy, float w, bool on)
    {
        using (var p = RRF(ox + (cx - w / 2) * u, oy + (cy - 0.13f) * u, w * u, 0.26f * u, 0.13f * u))
        {
            g.FillPath(on ? bKeyOn : bKeyOff, p);
            if (!on) g.DrawPath(pKeyEdge, p);
        }
    }

    void DrawPad(Graphics g, float ox, float oy, float u)
    {
        int k = inpPad;
        bool retro = k == 5, sym = k == 2 || k == 3, pro = k == 1, hyb = k == 4;
        // body
        if (retro)
        {
            using (var p = RRF(ox + 0.2f * u, oy + 0.9f * u, 7.6f * u, 3.4f * u, 1.5f * u)) g.FillPath(bBody, p);
        }
        else
        {
            using (var p = RRF(ox + 0.5f * u, oy + 0.9f * u, 7.0f * u, 2.9f * u, 1.2f * u)) g.FillPath(bBody, p);
            g.FillEllipse(bBody, ox + 0.3f * u, oy + 1.7f * u, 2.5f * u, 3.5f * u);
            g.FillEllipse(bBody, ox + 5.2f * u, oy + 1.7f * u, 2.5f * u, 3.5f * u);
        }
        // triggers and shoulders
        if (!retro)
        {
            InpBox(g, ox + 1.2f * u, oy, 1.4f * u, 0.5f * u, 0.18f * u, pLT > 30, null, u);
            InpBox(g, ox + 5.4f * u, oy, 1.4f * u, 0.5f * u, 0.18f * u, pRT > 30, null, u);
        }
        if (k != 6) InpBox(g, ox + 0.9f * u, oy + 0.56f * u, 2.0f * u, 0.42f * u, 0.16f * u, (pBtn & 0x100) != 0, null, u);
        InpBox(g, ox + 5.1f * u, oy + 0.56f * u, 2.0f * u, 0.42f * u, 0.16f * u, (pBtn & 0x200) != 0, null, u);
        if (retro)
        {
            PadDpad(g, ox, oy, u, 1.9f, 2.7f);
            PadFaces(g, ox, oy, u, 6.1f, 2.7f, false, false);
            PadPill(g, ox, oy, u, 3.4f, 3.5f, 0.6f, (pBtn & 0x20) != 0);
            PadPill(g, ox, oy, u, 4.6f, 3.5f, 0.6f, (pBtn & 0x10) != 0);
            return;
        }
        if (sym)
        {
            PadDpad(g, ox, oy, u, 1.9f, 1.9f);
            PadFaces(g, ox, oy, u, 6.1f, 1.9f, true, false);
            PadStick(g, ox, oy, u, 3.1f, 3.55f, pLX, pLY, (pBtn & 0x40) != 0);
            PadStick(g, ox, oy, u, 4.9f, 3.55f, pRX, pRY, (pBtn & 0x80) != 0);
            if (k == 3)
            {
                InpBox(g, ox + 3.15f * u, oy + 1.15f * u, 1.7f * u, 1.0f * u, 0.25f * u, (pBtn & 0x20) != 0, null, u);
                PadPill(g, ox, oy, u, 5.2f, 1.0f, 0.5f, (pBtn & 0x10) != 0);
            }
            else
            {
                PadPill(g, ox, oy, u, 3.45f, 1.5f, 0.6f, (pBtn & 0x20) != 0);
                PadPill(g, ox, oy, u, 4.55f, 1.5f, 0.6f, (pBtn & 0x10) != 0);
            }
            return;
        }
        if (k == 6)
        {
            PadStick(g, ox, oy, u, 2.0f, 2.0f, pLX, pLY, (pBtn & 0x40) != 0);
            PadDpad(g, ox, oy, u, 3.1f, 3.75f);
            PadStick(g, ox, oy, u, 5.4f, 3.85f, pRX, pRY, (pBtn & 0x80) != 0);
            bool[] on6 = { (pBtn & 0x1000) != 0, (pBtn & 0x2000) != 0, (pBtn & 0x4000) != 0, (pBtn & 0x8000) != 0 };
            float[] fx = { 6.0f, 5.2f, 6.9f, 6.0f }, fy = { 2.25f, 2.65f, 2.2f, 1.45f }, fr = { 0.58f, 0.3f, 0.3f, 0.3f };
            string[] fl = { "A", "B", "X", "Y" };
            for (int i = 0; i < 4; i++)
            {
                PadCirc(g, ox + fx[i] * u, oy + fy[i] * u, fr[i] * u, on6[i]);
                if (u >= 12f)
                    g.DrawString(fl[i], KeyFont(u * (i == 0 ? 0.42f : 0.3f)), on6[i] ? bTxtOn : bTxtOff,
                        new RectangleF(ox + (fx[i] - fr[i]) * u, oy + (fy[i] - fr[i]) * u, fr[i] * 2 * u, fr[i] * 2 * u), sfCM);
            }
            PadCirc(g, ox + 4.0f * u, oy + 1.7f * u, 0.22f * u, (pBtn & 0x10) != 0);
            return;
        }
        PadStick(g, ox, oy, u, 1.9f, 1.95f, pLX, pLY, (pBtn & 0x40) != 0);
        PadDpad(g, ox, oy, u, 2.95f, 3.4f);
        PadFaces(g, ox, oy, u, 6.1f, 1.95f, false, hyb);
        PadStick(g, ox, oy, u, 5.05f, 3.4f, pRX, pRY, (pBtn & 0x80) != 0);
        PadPill(g, ox, oy, u, 3.45f, 1.6f, 0.6f, (pBtn & 0x20) != 0);
        PadPill(g, ox, oy, u, 4.55f, 1.6f, 0.6f, (pBtn & 0x10) != 0);
        if (pro)
        {
            using (var pen = new Pen(Color.FromArgb(110, 114, 130), 1f))
            {
                pen.DashStyle = DashStyle.Dot;
                float[] xs = { 1.8f, 2.3f, 5.7f, 6.2f };
                foreach (float xx in xs)
                    using (var p = RRF(ox + xx * u, oy + 4.55f * u, 0.3f * u, 0.8f * u, 0.12f * u)) g.DrawPath(pen, p);
            }
        }
    }

    // ================= Input tab =================
    bool InputHot(Point pt)
    {
        if (tab != 3 || !rInpL.Contains(pt)) return false;
        foreach (var kv in inpHits) if (kv.Key.Contains(pt)) return true;
        return false;
    }

    bool InputClick(Point pt)
    {
        if (!rInpL.Contains(pt)) return false;
        foreach (var kv in inpHits)
            if (kv.Key.Contains(pt)) { InpCmd(kv.Value); return true; }
        return false;
    }

    void InputWheel(Point pt, int delta)
    {
        if (!rInpL.Contains(pt)) return;
        inpSy = Math.Max(0, Math.Min(inpMax, inpSy - delta / 3));
        Invalidate(rInpL);
    }

    void InpCmd(int c)
    {
        if (c == 199) { botSel = true; SetTab(2); return; }
        if (c >= 100 && c < 110) { inpKb = c - 100; }
        else if (c >= 110 && c < 120) inpMs = c - 110;
        else if (c >= 120 && c < 130) inpPad = c - 120;
        else if (c == 130) inpShowKb = !inpShowKb;
        else if (c == 131) inpShowMs = !inpShowMs;
        else if (c == 132) inpShowPad = !inpShowPad;
        else if (c == 140) ovOn = !ovOn;
        else if (c == 141) ovAuto = !ovAuto;
        else if (c >= 150 && c < 160) ovCorner = c - 150;
        else if (c >= 160 && c < 170) ovSize = c - 160;
        else if (c >= 170 && c < 180) ovAlpha = c - 170;
        else if (c >= 180 && c < 190 && botColorUnlocked) { ovColOn = c - 180; ApplyOvColors(); BotEvent("custom", 1); }
        else if (c >= 190 && c < 194 && botColorUnlocked) { ovColOff = c - 190; ApplyOvColors(); BotEvent("custom", 1); }
        SaveInput();
        OvUpdate();
        if (ov != null && !ov.IsDisposed && ov.Visible) ApplyOverlay();
        Invalidate();
    }

    void InpChips(Graphics g, ref int y, int x0, int maxX, string title, string[] names, int[] cmds, bool[] sel)
    {
        Txt(g, title, fS, cSub, new RectangleF(x0, y, maxX - x0, 16), sfLM);
        y += 20;
        int x = x0;
        for (int i = 0; i < names.Length; i++)
        {
            int w = (int)Lang.MS(g, names[i], fS).Width + 22;
            if (x + w > maxX && x > x0) { x = x0; y += 32; }
            var r = new Rectangle(x, y, w, 26);
            bool on = sel[i];
            using (var p = RA(r, 8))
            {
                using (var b = new SolidBrush(on ? Gold : Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
                if (!on) using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, names[i], fS, on ? Color.FromArgb(40, 30, 0) : cText, r, sfCM);
            inpHits.Add(new KeyValuePair<Rectangle, int>(r, cmds[i]));
            x += w + 6;
        }
        y += 38;
    }

    static bool[] Sel(int n, int cur)
    {
        var b = new bool[n];
        for (int i = 0; i < n; i++) b[i] = i == cur;
        return b;
    }

    void DrawInputTab(Graphics g)
    {
        if (tab != 3) return;
        inpHits.Clear();
        int top = rMenu.Bottom;
        int lw = Math.Max(300, Math.Min(400, VW * 45 / 100));
        rInpL = new Rectangle(0, top, lw, VH - top);
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, rInpL);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, rInpL.Right - 1, rInpL.Y, rInpL.Right - 1, rInpL.Bottom);
        var st = g.Save();
        g.SetClip(rInpL, CombineMode.Intersect);
        int x0 = 20, maxX = lw - 20;
        int y = top + 18 - inpSy;
        int yStart = y;
        Txt(g, "Input", fT, cText, new RectangleF(x0, y, maxX - x0, 30), sfLM);
        y += 34;
        Txt(g, "Montre tes touches en direct par-dessus le jeu.  Raccourci : Ctrl + Maj + F8", fS, cSub, new RectangleF(x0, y, maxX - x0, 34), sfLW);
        y += 44;

        InpChips(g, ref y, x0, maxX, "Clavier", new[] { "60 %", "65 %", "Portable", "Sans pavé", "100 %" },
            new[] { 100, 101, 102, 103, 104 }, Sel(5, inpKb));
        InpChips(g, ref y, x0, maxX, "Souris", new[] { "Simple", "Boutons latéraux" }, new[] { 110, 111 }, Sel(2, inpMs));
        InpChips(g, ref y, x0, maxX, "Manette", new[] { "Décalée", "Décalée + palettes", "Symétrique", "Symétrique + tactile", "Hybride", "Rétro filaire", "Compacte (stick C)" },
            new[] { 120, 121, 122, 123, 124, 125, 126 }, Sel(7, inpPad));
        InpChips(g, ref y, x0, maxX, "Afficher", new[] { "Clavier", "Souris", "Manette" }, new[] { 130, 131, 132 },
            new[] { inpShowKb, inpShowMs, inpShowPad });
        InpChips(g, ref y, x0, maxX, "Overlay", new[] { "Activé", "Seulement pendant un jeu" }, new[] { 140, 141 },
            new[] { ovOn, ovAuto });
        InpChips(g, ref y, x0, maxX, "Position", new[] { "Haut gauche", "Haut droite", "Bas gauche", "Bas droite" },
            new[] { 150, 151, 152, 153 }, Sel(4, ovCorner));
        InpChips(g, ref y, x0, maxX, "Taille", new[] { "Petit", "Moyen", "Grand", "Très grand", "Énorme" }, new[] { 160, 161, 162, 163, 164 }, Sel(5, ovSize));
        InpChips(g, ref y, x0, maxX, "Opacité", new[] { "60 %", "80 %", "95 %" }, new[] { 170, 171, 172 }, Sel(3, ovAlpha));
        if (botColorUnlocked && botRoom != null)
        {
            InpColors(g, ref y, x0, maxX, "Couleur des touches actives", OvOnCols, 180, ovColOn);
            var offs = new Color[OvOffCols.Length];
            for (int i = 0; i < offs.Length; i++) offs[i] = OvOffCols[i][0];
            InpColors(g, ref y, x0, maxX, "Couleur des touches au repos", offs, 190, ovColOff);
        }
        else if (botRoom != null)
        {
            var lk = new Rectangle(x0, y, Math.Max(120, maxX - x0), 54);
            using (var p = RA(lk, 8))
            {
                using (var b = new SolidBrush(Mix(cBar, tint, 0.06f))) g.FillPath(b, p);
                using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, "Couleurs de l'overlay : verrouillé. Demande à l'assistant « à quoi tu sers ? » pour le débloquer.", fS, cSub,
                new RectangleF(lk.X + 12, lk.Y + 4, lk.Width - 24, 46), sfLM);
            inpHits.Add(new KeyValuePair<Rectangle, int>(lk, 199));
            y += 66;
        }

        int contentH = y - yStart + 36;
        inpMax = Math.Max(0, contentH - rInpL.Height);
        if (inpSy > inpMax) inpSy = inpMax;
        g.Restore(st);

        // live preview
        var P = new Rectangle(lw + 20, top + 20, VW - lw - 40, Math.Max(120, Math.Min(300, (VH - top) / 2)));
        rInpPrev = P;
        using (var p = RA(P, 14))
        {
            using (var b = new SolidBrush(Color.FromArgb(16, 17, 22))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(60, 64, 78), 1f)) g.DrawPath(pen, p);
        }
        var st2 = g.Save();
        g.SetClip(Rectangle.Inflate(P, -4, -4), CombineMode.Intersect);
        PaintInput(g, Rectangle.Inflate(P, -10, -10), false);
        g.Restore(st2);
        string note = "Aperçu en direct : appuie sur tes touches, même quand PLauncher n'est pas au premier plan.";
        if (inpShowPad && !pHas) note += "\nAucune manette détectée (seules les manettes compatibles XInput sont lues).";
        if (inpPad == 1) note += "\nLes palettes arrière ne sont pas détectables : elles sont dessinées à titre indicatif.";
        note += "\nEn plein écran exclusif l'overlay peut rester caché : choisis le mode fenêtré sans bordure.";
        Txt(g, note, fS, cSub, new RectangleF(P.X + 4, P.Bottom + 14, P.Width - 8, 120), sfLW);
    }

    // ================= hide group codes =================
    void DrawHideNote(Graphics g)
    {
        if (tab != 2 || rMsgList.IsEmpty) return;
        var L = rMsgList;
        var r = new Rectangle(L.X + 10, L.Bottom - 58, L.Width - 20, 46);
        using (var p = RA(r, 10))
        {
            using (var b = new SolidBrush(Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
            using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Codes de groupe masqués (désactivés dans les Réglages)", fS, cSub, new RectangleF(r.X + 10, r.Y + 2, r.Width - 20, r.Height - 4), sfLM);
    }
}

partial class Canvas
{
    // ================= simple mode (lite) : decided at startup, restart to switch =================
    bool lite;
    int animKeep;
    Rectangle rSwLite, rLang;

    void SetLite(bool v)
    {
        try
        {
            string f = Path.Combine(dir, "lite.txt");
            if (v) File.WriteAllText(f, "1");
            else if (File.Exists(f)) File.Delete(f);
        }
        catch { }
        Save();
        try
        {
            var psi = new ProcessStartInfo(Application.ExecutablePath);
            psi.Arguments = "/restart" + SimArgs;
            psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
            Process.Start(psi);
        }
        catch { return; }
        Application.Exit();
    }

    void DrawLangSwitch(Graphics g)
    {
        if (rLang.IsEmpty) return;
        using (var p = RA(rLang, 12))
        {
            using (var b = new SolidBrush(Mix(cBar, tint, 0.08f))) g.FillPath(b, p);
            using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
        }
        int hw = rLang.Width / 2;
        var ra = new Rectangle(rLang.X, rLang.Y, hw, rLang.Height);
        var rb = new Rectangle(rLang.X + hw, rLang.Y, rLang.Width - hw, rLang.Height);
        using (var p = RA(Lang.En ? rb : ra, 12))
        using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, "FR", fS, Lang.En ? cText : Color.FromArgb(40, 30, 0), ra, sfCM);
        Txt(g, "EN", fS, Lang.En ? Color.FromArgb(40, 30, 0) : cText, rb, sfCM);
    }

    void LayoutSetLite()
    {
        int w = 284, h = 168;
        int x = Math.Max(M, Math.Min(rGear.Right - w, VW - M - w));
        int y = rMenu.Bottom + 8;
        setMax = 0; setSy = 0;
        rSet = new Rectangle(x, y, w, h);
        rSwDark = new Rectangle(x + w - 16 - 44, y + 50, 44, 26);
        rLang = new Rectangle(x + w - 16 - 88, y + 12, 88, 24);
        rSwLite = new Rectangle(x + w - 16 - 44, y + 90, 44, 26);
    }

    void DrawSetLite(Graphics g)
    {
        var P = rSet;
        using (var p = RA(P, 18))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Réglages", fB, cText, new RectangleF(P.X + 16, P.Y + 14, P.Width - 120, 24), sfLM);
        DrawLangSwitch(g);
        Txt(g, "Thème sombre", fN, cText, new RectangleF(P.X + 16, rSwDark.Y, P.Width - 90, 26), sfLM);
        DrawMiniSw(g, rSwDark, dark);
        Txt(g, "Mode simplifié", fN, cText, new RectangleF(P.X + 16, rSwLite.Y, P.Width - 90, 26), sfLM);
        DrawMiniSw(g, rSwLite, true);
        Txt(g, "Désactive-le pour retrouver toutes les fonctions (le launcher redémarre).", fS, cSub,
            new RectangleF(P.X + 16, P.Y + 126, P.Width - 32, 34), sfLW);
    }

    void LiteSetClick(Point pt)
    {
        if (!rSet.Contains(pt)) { setOpen = false; rSet = Rectangle.Empty; Invalidate(); return; }
        if (rLang.Contains(pt)) { Lang.Set(pt.X >= rLang.X + rLang.Width / 2); Relayout(); Save(); }
        else if (rSwDark.Contains(pt)) { dark = !dark; ApplyTheme(); Kick(); Save(); }
        else if (rSwLite.Contains(pt)) { SetLite(false); return; }
        Invalidate();
    }
}

// ---- QR code encoder (byte mode, ECC level M, versions 1..10) ----
static class Qr
{
    static readonly int[] EccCw = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
    static readonly int[] NumBlk = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

    static int RawModules(int v)
    {
        int r = (16 * v + 128) * v + 64;
        if (v >= 2)
        {
            int n = v / 7 + 2;
            r -= (25 * n - 10) * n - 55;
            if (v >= 7) r -= 36;
        }
        return r;
    }

    static int DataCw(int v) { return RawModules(v) / 8 - EccCw[v] * NumBlk[v]; }

    static int Mul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return z;
    }

    static int[] RsDiv(int deg)
    {
        var res = new int[deg];
        res[deg - 1] = 1;
        int root = 1;
        for (int i = 0; i < deg; i++)
        {
            for (int j = 0; j < deg; j++)
            {
                res[j] = Mul(res[j], root);
                if (j + 1 < deg) res[j] ^= res[j + 1];
            }
            root = Mul(root, 2);
        }
        return res;
    }

    static int[] RsRem(int[] data, int off, int len, int[] div)
    {
        var res = new int[div.Length];
        for (int k = 0; k < len; k++)
        {
            int f = data[off + k] ^ res[0];
            Array.Copy(res, 1, res, 0, res.Length - 1);
            res[res.Length - 1] = 0;
            for (int i = 0; i < div.Length; i++) res[i] ^= Mul(div[i], f);
        }
        return res;
    }

    public static bool[,] Encode(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        int v = 0;
        for (int ver = 1; ver <= 10; ver++)
        {
            int need = 4 + (ver < 10 ? 8 : 16) + 8 * data.Length;
            if (need <= DataCw(ver) * 8) { v = ver; break; }
        }
        if (v == 0) return null;
        var bits = new List<int>();
        Action<int, int> put = (val, n) => { for (int i = n - 1; i >= 0; i--) bits.Add((val >> i) & 1); };
        put(4, 4);
        put(data.Length, v < 10 ? 8 : 16);
        foreach (byte b in data) put(b, 8);
        int cap = DataCw(v) * 8;
        put(0, Math.Min(4, cap - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(0);
        int pad = 0xEC;
        while (bits.Count < cap) { put(pad, 8); pad ^= 0xEC ^ 0x11; }
        var cw = new int[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++) cw[i >> 3] |= bits[i] << (7 - (i & 7));

        int nb = NumBlk[v], ec = EccCw[v], raw = RawModules(v) / 8;
        int shortN = nb - raw % nb, slen = raw / nb;
        var div = RsDiv(ec);
        var blocks = new List<int[]>();
        int k = 0;
        for (int i = 0; i < nb; i++)
        {
            int dl = slen - ec + (i < shortN ? 0 : 1);
            int[] e = RsRem(cw, k, dl, div);
            var blk = new int[dl + (i < shortN ? 1 : 0) + ec];
            Array.Copy(cw, k, blk, 0, dl);
            Array.Copy(e, 0, blk, dl + (i < shortN ? 1 : 0), ec);
            k += dl;
            blocks.Add(blk);
        }
        var outc = new List<int>();
        for (int i = 0; i < blocks[0].Length; i++)
            for (int j = 0; j < blocks.Count; j++)
                if (i != slen - ec || j >= shortN) outc.Add(blocks[j][i]);
        return Build(v, outc.ToArray());
    }

    static bool MaskBit(int m, int x, int y)
    {
        switch (m)
        {
            case 0: return (x + y) % 2 == 0;
            case 1: return y % 2 == 0;
            case 2: return x % 3 == 0;
            case 3: return (x + y) % 3 == 0;
            case 4: return (x / 3 + y / 2) % 2 == 0;
            case 5: return x * y % 2 + x * y % 3 == 0;
            case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
            default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
        }
    }

    static bool[,] Build(int v, int[] cwords)
    {
        int n = v * 4 + 17;
        var mod = new bool[n, n];
        var fn = new bool[n, n];
        Action<int, int, bool> setf = (x, y, b) => { mod[y, x] = b; fn[y, x] = true; };
        for (int i = 0; i < n; i++) { setf(6, i, i % 2 == 0); setf(i, 6, i % 2 == 0); }
        Action<int, int> finder = (cx, cy) =>
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < n && y >= 0 && y < n) setf(x, y, d != 2 && d != 4);
                }
        };
        finder(3, 3); finder(n - 4, 3); finder(3, n - 4);
        if (v >= 2)
        {
            int nal = v / 7 + 2;
            int step = (v * 4 + nal * 2 + 1) / (nal * 2 - 2) * 2;
            var pos = new int[nal];
            pos[0] = 6;
            for (int i = 0; i < nal - 1; i++) pos[i + 1] = n - 7 - (nal - 2 - i) * step;
            for (int i = 0; i < nal; i++)
                for (int j = 0; j < nal; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == nal - 1) || (i == nal - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            setf(pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
        }
        Action<int> fmt = mask =>
        {
            int d = mask, rem = d;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((d << 10) | rem) ^ 0x5412;
            for (int i = 0; i < 6; i++) setf(8, i, ((bits >> i) & 1) != 0);
            setf(8, 7, ((bits >> 6) & 1) != 0); setf(8, 8, ((bits >> 7) & 1) != 0); setf(7, 8, ((bits >> 8) & 1) != 0);
            for (int i = 9; i < 15; i++) setf(14 - i, 8, ((bits >> i) & 1) != 0);
            for (int i = 0; i < 8; i++) setf(n - 1 - i, 8, ((bits >> i) & 1) != 0);
            for (int i = 8; i < 15; i++) setf(8, n - 15 + i, ((bits >> i) & 1) != 0);
            setf(8, n - 8, true);
        };
        fmt(0);
        if (v >= 7)
        {
            int rem = v;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = (v << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                bool b = ((bits >> i) & 1) != 0;
                int a = n - 11 + i % 3, c = i / 3;
                setf(a, c, b); setf(c, a, b);
            }
        }
        int idx = 0;
        int right = n - 1;
        while (right >= 1)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < n; vert++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool up = ((right + 1) & 2) == 0;
                    int y = up ? n - 1 - vert : vert;
                    if (!fn[y, x] && idx < cwords.Length * 8)
                    {
                        mod[y, x] = ((cwords[idx >> 3] >> (7 - (idx & 7))) & 1) != 0;
                        idx++;
                    }
                }
            right -= 2;
        }
        int best = -1, bm = 0;
        for (int m = 0; m < 8; m++)
        {
            Flip(mod, fn, n, m);
            fmt(m);
            int p = Penalty(mod, n);
            if (best < 0 || p < best) { best = p; bm = m; }
            Flip(mod, fn, n, m);
        }
        Flip(mod, fn, n, bm);
        fmt(bm);
        return mod;
    }

    static void Flip(bool[,] mod, bool[,] fn, int n, int m)
    {
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (!fn[y, x] && MaskBit(m, x, y)) mod[y, x] = !mod[y, x];
    }

    static int Penalty(bool[,] mod, int n)
    {
        int res = 0;
        for (int tr = 0; tr < 2; tr++)
            for (int a = 0; a < n; a++)
            {
                int run = 0;
                int col = -1;
                for (int b = 0; b < n; b++)
                {
                    int c = (tr == 1 ? mod[b, a] : mod[a, b]) ? 1 : 0;
                    if (c == col)
                    {
                        run++;
                        if (run == 5) res += 3;
                        else if (run > 5) res += 1;
                    }
                    else { run = 1; col = c; }
                }
            }
        for (int y = 0; y < n - 1; y++)
            for (int x = 0; x < n - 1; x++)
            {
                bool c = mod[y, x];
                if (c == mod[y, x + 1] && c == mod[y + 1, x] && c == mod[y + 1, x + 1]) res += 3;
            }
        int dark = 0;
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (mod[y, x]) dark++;
        int t = n * n;
        int kk = (Math.Abs(dark * 20 - t * 10) + t - 1) / t - 1;
        res += kk * 10;
        return res;
    }
}

// ---- phone link: tiny local-network server + QR pairing popup ----
partial class Canvas
{
    static readonly string phoneFile = Path.Combine(dir, "phone.txt");
    bool phoneOn, phoneOpen;
    string phoneTok, phoneErr;
    int phoneUsed;
    long phoneSeen;
    bool[,] phoneQr;
    string phoneAddr;
    System.Net.Sockets.TcpListener phoneSrv;
    Rectangle rPhone, rPhClose, rPhNew, rPhSw, rPhoneBtn, rPhRem;

    void InitPhone()
    {
        try
        {
            if (File.Exists(phoneFile))
            {
                var p = File.ReadAllText(phoneFile).Trim().Split('|');
                phoneOn = p.Length > 0 && p[0] == "1";
                if (p.Length > 1 && p[1].Length >= 16) phoneTok = p[1];
                if (p.Length > 2 && NormCode(p[2]) != null) syncCode = NormCode(p[2]);
                if (p.Length > 3 && p[3] == "0") syncRemote = false;
            }
        }
        catch { }
        if (phoneTok != null && syncCode == null) { syncCode = NewCode(); SavePhone(); }
        if (phoneOn && phoneTok != null) PhoneStart();
        SyncInit();
    }

    void SavePhone()
    {
        try { File.WriteAllText(phoneFile, (phoneOn ? "1" : "0") + "|" + (phoneTok ?? "") + "|" + (syncCode ?? "") + "|" + (syncRemote ? "1" : "0")); } catch { }
    }

    static bool PrivateIp(System.Net.IPAddress a)
    {
        if (System.Net.IPAddress.IsLoopback(a)) return true;
        byte[] b = a.GetAddressBytes();
        if (b.Length != 4) return false;
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    static string LocalIps()
    {
        var l = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback ||
                    ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                var pr = ni.GetIPProperties();
                bool gw = pr.GatewayAddresses.Count > 0;
                foreach (var ua in pr.UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                    byte[] b = ua.Address.GetAddressBytes();
                    bool priv = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                    if (!priv) continue;
                    string s = ua.Address.ToString();
                    if (l.Contains(s)) continue;
                    if (gw) l.Insert(0, s); else l.Add(s);
                }
            }
        }
        catch { }
        if (l.Count > 2) l.RemoveRange(2, l.Count - 2);
        return string.Join(",", l.ToArray());
    }

    void PhoneStart()
    {
        if (phoneSrv != null || lite || Sim) return;
        for (int k = 0; k < 6; k++)
        {
            try
            {
                var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any, 47615 + k);
                l.Start();
                phoneSrv = l;
                phoneUsed = 47615 + k;
                break;
            }
            catch { }
        }
        if (phoneSrv == null) { phoneErr = "Aucun port libre pour la synchro."; return; }
        phoneErr = null;
        var srv = phoneSrv;
        var th = new System.Threading.Thread(() =>
        {
            while (true)
            {
                System.Net.Sockets.TcpClient c;
                try { c = srv.AcceptTcpClient(); } catch { break; }
                System.Threading.ThreadPool.QueueUserWorkItem(PhoneServe, c);
            }
        });
        th.IsBackground = true;
        th.Start();
    }

    void PhoneStop()
    {
        var s = phoneSrv;
        phoneSrv = null;
        try { if (s != null) s.Stop(); } catch { }
    }

    static string QueryOf(string line, string key)
    {
        int q = line.IndexOf('?');
        if (q < 0) return null;
        int e = line.IndexOf(' ', q);
        string qs = e < 0 ? line.Substring(q + 1) : line.Substring(q + 1, e - q - 1);
        foreach (var kv in qs.Split('&'))
        {
            int i = kv.IndexOf('=');
            if (i > 0 && kv.Substring(0, i) == key) return kv.Substring(i + 1);
        }
        return null;
    }

    static string PId(App a)
    {
        uint h = 2166136261;
        foreach (char c in (a.Exe ?? "").ToLowerInvariant()) { h ^= c; h *= 16777619; }
        return h.ToString("x8");
    }

    App AppById(string id)
    {
        if (id == null) return null;
        foreach (var a in apps) if (PId(a) == id) return a;
        return null;
    }

    byte[] PhoneIcon(string id)
    {
        var a = AppById(id);
        if (a == null) return null;
        bool loaded = false;
        try
        {
            if (a.Img == null) { LoadImg(a); loaded = true; }
            var src = a.Img;
            if (src == null) return null;
            using (var bmp = new Bitmap(96, 96, PixelFormat.Format32bppArgb))
            {
                using (var gr = Graphics.FromImage(bmp))
                {
                    gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gr.SmoothingMode = SmoothingMode.HighQuality;
                    float k = Math.Min(96f / src.Width, 96f / src.Height);
                    float w = src.Width * k, h = src.Height * k;
                    gr.DrawImage(src, (96f - w) / 2f, (96f - h) / 2f, w, h);
                }
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }
        catch { return null; }
        finally
        {
            if (loaded) { try { if (a.Img != null) { a.Img.Dispose(); a.Img = null; } } catch { } }
        }
    }

    static byte[] PhoneBg()
    {
        try
        {
            if (!File.Exists(bgPath)) return null;
            using (var s = File.OpenRead(bgPath))
            using (var t = new Bitmap(s))
            {
                double k = Math.Min(1.0, 1080.0 / Math.Max(t.Width, t.Height));
                using (var bmp = new Bitmap(Math.Max(1, (int)(t.Width * k)), Math.Max(1, (int)(t.Height * k))))
                {
                    using (var gr = Graphics.FromImage(bmp))
                    {
                        gr.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gr.DrawImage(t, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    }
                    ImageCodecInfo jpg = null;
                    foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") jpg = c;
                    using (var ms = new MemoryStream())
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 78L);
                        if (jpg != null) bmp.Save(ms, jpg, ep); else bmp.Save(ms, ImageFormat.Jpeg);
                        return ms.ToArray();
                    }
                }
            }
        }
        catch { return null; }
    }

    static long BgStamp()
    {
        try { return File.Exists(bgPath) ? File.GetLastWriteTimeUtc(bgPath).Ticks / 10000000L : 0; } catch { return 0; }
    }

    static Dictionary<string, string> FormOf(byte[] body)
    {
        var d = new Dictionary<string, string>();
        if (body == null) return d;
        foreach (var kv in Encoding.UTF8.GetString(body).Split('&'))
        {
            int i = kv.IndexOf('=');
            if (i <= 0) continue;
            try { d[kv.Substring(0, i)] = Uri.UnescapeDataString(kv.Substring(i + 1).Replace('+', ' ')); } catch { }
        }
        return d;
    }

    // phone -> PC edits, same rules as the side panel
    string PhoneSet(Dictionary<string, string> f)
    {
        string fld, val, id;
        f.TryGetValue("f", out fld); f.TryGetValue("v", out val); f.TryGetValue("id", out id);
        if (fld == null) return "err";
        val = val ?? "";
        if (fld == "bgdel") { RemoveBg(); Invalidate(); return "ok"; }
        var a = AppById(id);
        if (a == null) return "err";
        if (fld == "fav") { a.Fav = val == "1"; Relayout(); Save(); }
        else if (fld == "plat")
        {
            string pv = "";
            foreach (var x in PlatNames) if (x.Length > 0 && x == val) pv = x;
            a.Plat = pv.Length == 0 ? null : pv;
            Relayout(); Save();
        }
        else if (fld == "tags")
        {
            var l = new List<string>();
            foreach (var t0 in val.Split(','))
            {
                string t = CleanTag(t0);
                if (t.Length > 0 && !ContainsCI(l, t) && l.Count < 8) l.Add(t);
            }
            GetMeta(a, true).Tags = l;
            tagCache = null;
            if (tagF != null && !ContainsCI(UsedTags(), tagF)) tagF = null;
            SaveMeta(); Relayout();
        }
        else if (fld == "goal")
        {
            var m = GetMeta(a, true);
            m.Goal = val.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (m.Goal.Length > 90) m.Goal = m.Goal.Substring(0, 90);
            if (m.Goal.Length == 0) m.Done = false;
            SaveMeta(); Invalidate();
        }
        else if (fld == "done")
        {
            var m = GetMeta(a, true);
            m.Done = val == "1" && m.Goal.Length > 0;
            SaveMeta(); Invalidate();
        }
        else if (fld == "note")
        {
            var m = GetMeta(a, true);
            m.Note = val.Replace('|', '/').Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (m.Note.Length > 400) m.Note = m.Note.Substring(0, 400);
            SaveMeta(); Invalidate();
        }
        else return "err";
        return "ok";
    }

    string PhoneSetBg(byte[] data)
    {
        string f = Path.Combine(Path.GetTempPath(), "plbg_" + Guid.NewGuid().ToString("N") + ".img");
        try
        {
            File.WriteAllBytes(f, data);
            SetBg(f);
            return "ok";
        }
        catch { return "err"; }
        finally { try { File.Delete(f); } catch { } }
    }

    void PhoneServe(object o)
    {
        var c = (System.Net.Sockets.TcpClient)o;
        try
        {
            c.ReceiveTimeout = 6000; c.SendTimeout = 10000;
            var ep = c.Client.RemoteEndPoint as System.Net.IPEndPoint;
            if (ep == null || !PrivateIp(ep.Address)) return;
            var st = c.GetStream();
            var buf = new byte[8192];
            int n = 0, he = -1;
            while (n < buf.Length && he < 0)
            {
                int r = st.Read(buf, n, buf.Length - n);
                if (r <= 0) break;
                n += r;
                for (int i = 3; i < n; i++)
                    if (buf[i] == 10 && buf[i - 1] == 13 && buf[i - 2] == 10 && buf[i - 3] == 13) { he = i - 3; break; }
            }
            if (he < 0) return;
            string head = Encoding.ASCII.GetString(buf, 0, he);
            int e1 = head.IndexOf("\r\n", StringComparison.Ordinal);
            string line = e1 > 0 ? head.Substring(0, e1) : head;
            bool post = line.StartsWith("POST ", StringComparison.Ordinal);
            string path = "";
            {
                int a1 = line.IndexOf(' '), a2 = a1 < 0 ? -1 : line.IndexOf(' ', a1 + 1);
                if (a1 >= 0 && a2 > a1) path = line.Substring(a1 + 1, a2 - a1 - 1);
                int qm = path.IndexOf('?');
                if (qm >= 0) path = path.Substring(0, qm);
            }
            byte[] body = null;
            int cl = 0;
            var mc = System.Text.RegularExpressions.Regex.Match(head, @"(?im)^content-length:\s*(\d+)");
            if (mc.Success) int.TryParse(mc.Groups[1].Value, out cl);
            string tok = QueryOf(line, "t");
            string mine = phoneTok;
            string status = "200 OK", ctype = "application/json; charset=utf-8";
            byte[] resp = null;
            bool authed = mine != null && tok != null && string.Equals(tok, mine, StringComparison.Ordinal) && path.StartsWith("/plauncher", StringComparison.Ordinal);
            if (!authed) { status = "403 Forbidden"; resp = Encoding.UTF8.GetBytes("{\"err\":\"denied\"}"); }
            else if (post && cl > 4500000) { status = "413 Too Large"; resp = Encoding.UTF8.GetBytes("{\"err\":\"big\"}"); }
            else
            {
                if (post && cl > 0)
                {
                    body = new byte[cl];
                    int have = Math.Min(cl, n - (he + 4));
                    if (have > 0) Buffer.BlockCopy(buf, he + 4, body, 0, have);
                    while (have < cl)
                    {
                        int r = st.Read(body, have, cl - have);
                        if (r <= 0) break;
                        have += r;
                    }
                    if (have < cl) body = null;
                }
                phoneSeen = DateTime.UtcNow.Ticks;
                try { BeginInvoke((Action)(() => { if (phoneOpen) Invalidate(); })); } catch { }
                if (path == "/plauncher/icon")
                {
                    string id = QueryOf(line, "id");
                    byte[] png = null;
                    try { png = (byte[])Invoke(new Func<byte[]>(() => PhoneIcon(id))); } catch { }
                    if (png == null) { status = "404 Not Found"; resp = Encoding.UTF8.GetBytes("{\"err\":\"none\"}"); }
                    else { resp = png; ctype = "image/png"; }
                }
                else if (path == "/plauncher/bg")
                {
                    var jb = PhoneBg();
                    if (jb == null) { status = "404 Not Found"; resp = Encoding.UTF8.GetBytes("{\"err\":\"none\"}"); }
                    else { resp = jb; ctype = "image/jpeg"; }
                }
                else if (path == "/plauncher/set" && post)
                {
                    var form = FormOf(body);
                    string res = "err";
                    try { res = (string)Invoke(new Func<string>(() => PhoneSet(form))); } catch { }
                    resp = Encoding.UTF8.GetBytes("{\"r\":\"" + res + "\"}");
                }
                else if (path == "/plauncher/setbg" && post)
                {
                    string res = "err";
                    if (body != null && body.Length > 100)
                    {
                        var bd = body;
                        try { res = (string)Invoke(new Func<string>(() => PhoneSetBg(bd))); } catch { }
                    }
                    resp = Encoding.UTF8.GetBytes("{\"r\":\"" + res + "\"}");
                }
                else
                {
                    string json = "{\"err\":\"busy\"}";
                    try { json = (string)Invoke(new Func<string>(BuildPhoneJson)); } catch { }
                    resp = Encoding.UTF8.GetBytes(json);
                }
            }
            string hd = "HTTP/1.1 " + status + "\r\nContent-Type: " + ctype + "\r\nConnection: close\r\nContent-Length: " + resp.Length + "\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(hd);
            st.Write(hb, 0, hb.Length);
            st.Write(resp, 0, resp.Length);
            st.Flush();
        }
        catch { }
        finally { try { c.Close(); } catch { } }
    }

    static string JS(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in (s ?? ""))
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 32) sb.Append(' ');
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    static long IconStamp(App a)
    {
        try { if (a.Png != null && File.Exists(a.Png)) return File.GetLastWriteTimeUtc(a.Png).Ticks / 10000000L; } catch { }
        return 0;
    }
    string TagsJson(App a)
    {
        var m = GetMeta(a, false);
        var sb = new StringBuilder("[");
        if (m != null) for (int i = 0; i < m.Tags.Count; i++) { if (i > 0) sb.Append(','); sb.Append(JS(m.Tags[i])); }
        return sb.Append(']').ToString();
    }
    string GoalOf(App a) { var m = GetMeta(a, false); return m == null ? "" : m.Goal; }
    bool DoneOf(App a) { var m = GetMeta(a, false); return m != null && m.Done; }
    string NoteOf(App a) { var m = GetMeta(a, false); return m == null ? "" : m.Note; }

    string BuildPhoneJson() { return BuildPhoneJson(false); }

    string BuildPhoneJson(bool lean)
    {
        LoadChat();
        double totRam = TotalRamMb();
        int cur, best;
        StreakInfo(out cur, out best);
        long week = 0;
        var today = DateTime.Now.Date;
        for (int i = 0; i < 7; i++)
        {
            Dictionary<string, long> dm;
            if (dayLog.TryGetValue(DayKey(today.AddDays(-i)), out dm))
                foreach (var kv in dm) week += kv.Value;
        }
        var sb = new StringBuilder("{");
        sb.Append("\"pv\":1,\"ver\":").Append(JS(Ver)).Append(",\"name\":").Append(JS((ProfName() ?? "").Replace('\n', ' ')));
        sb.Append(",\"total\":").Append((long)TotalSec()).Append(",\"games\":").Append(apps.Count).Append(",\"favs\":").Append((int)FavCount());
        sb.Append(",\"week\":").Append(week).Append(",\"streak\":").Append(best).Append(",\"ach\":").Append(UnlockedCount()).Append(",\"achTot\":").Append(achs.Count);
        sb.Append(",\"ramTot\":").Append((int)totRam).Append(",\"bgv\":").Append(BgStamp());
        sb.Append(",\"plats\":[");
        for (int i = 1; i < PlatNames.Length; i++) { if (i > 1) sb.Append(','); sb.Append(JS(PlatNames[i])); }
        sb.Append("],\"achs\":[");
        for (int i = 0; i < achs.Count; i++)
        {
            double cv = 0; try { cv = achs[i].Cur(); } catch { }
            if (i > 0) sb.Append(',');
            sb.Append("{\"i\":").Append(JS(achs[i].Id)).Append(",\"n\":").Append(JS(achs[i].Name)).Append(",\"d\":").Append(JS(achs[i].Desc))
              .Append(",\"g\":").Append(((long)achs[i].Goal).ToString()).Append(",\"c\":").Append(((long)cv).ToString())
              .Append(",\"u\":").Append(achDone.ContainsKey(achs[i].Id) ? 1 : 0).Append('}');
        }
        sb.Append("],\"apps\":[");
        var list = new List<App>(apps);
        list.Sort((x, y) => y.PlaySec.CompareTo(x.PlaySec));
        if (lean)
        {
            // small snapshot for the relay: favourites, recent games, then the most played
            var pick = new List<App>();
            var seenA = new HashSet<App>();
            var rec = new List<App>(list);
            rec.Sort((x, y) => y.LastRun.CompareTo(x.LastRun));
            int rc = 0;
            foreach (var a in list) if (a.Fav && pick.Count < 100 && seenA.Add(a)) pick.Add(a);
            foreach (var a in rec) { if (rc >= 30 || pick.Count >= 100) break; if (a.LastRun > 0 && seenA.Add(a)) { pick.Add(a); rc++; } }
            foreach (var a in list) if (pick.Count < 100 && seenA.Add(a)) pick.Add(a);
            list = pick;
        }
        int n = 0;
        foreach (var a in list)
        {
            if (n >= (lean ? 100 : 400)) break;
            double ram = 0, cpu = 0, gpu = -1; int sess = 0, lvl = -1;
            if (n < 60 && a.PlaySec > 0)
            {
                PerfOf(a.Exe, out ram, out cpu, out gpu, out sess);
                if (sess > 0) { int l; Verdict(totRam > 0 ? ram / totRam * 100.0 : 0, ram, cpu, gpu, out l); lvl = l; }
            }
            if (n > 0) sb.Append(',');
            sb.Append("{\"n\":").Append(JS(a.Label)).Append(",\"sec\":").Append(a.PlaySec).Append(",\"runs\":").Append(a.Launches)
              .Append(",\"id\":").Append(JS(PId(a))).Append(",\"last\":").Append(a.LastRun > 0 ? (a.LastRun - 621355968000000000L) / 10000000L : 0L).Append(",\"ic\":").Append(IconStamp(a))
              .Append(",\"fav\":").Append(a.Fav ? 1 : 0).Append(",\"plat\":").Append(JS(a.Plat ?? "")).Append(",\"lvl\":").Append(lvl)
              .Append(",\"tags\":").Append(TagsJson(a)).Append(",\"goal\":").Append(JS(GoalOf(a))).Append(",\"done\":").Append(DoneOf(a) ? 1 : 0)
              .Append(",\"note\":").Append(JS(NoteOf(a).Replace("\n", "\u00b6")))
              .Append(",\"ram\":").Append((int)ram).Append(",\"cpu\":").Append((int)cpu).Append(",\"gpu\":").Append((int)gpu).Append('}');
            n++;
        }
        sb.Append("],\"rooms\":[");
        for (int i = 0; i < rooms.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"code\":").Append(JS(rooms[i].Code)).Append(",\"label\":").Append(JS(rooms[i].Label)).Append('}');
        }
        sb.Append("]}");
        return sb.ToString();
    }

    // ================= remote sync through the message relay (fallback when the phone can not reach the PC directly) =================
    string syncCode;
    bool syncRemote = true, syncBusy;
    ChatRoom syncRoom;
    long syncAfter, syncActiveUntil, syncPubAt;
    Timer syncTimer;
    HashSet<string> syncSeen = new HashSet<string>();
    static readonly string syncAfterFile = Path.Combine(dir, "syncafter.txt");

    void SyncInit()
    {
        try { if (File.Exists(syncAfterFile)) long.TryParse(File.ReadAllText(syncAfterFile).Trim(), out syncAfter); } catch { }
        syncTimer = new Timer();
        syncTimer.Interval = 25000;
        syncTimer.Tick += (s, e) => SyncTick();
        syncTimer.Start();
    }

    // idle: one cheap check every 2 min; while a phone is asking: every 15 s
    void SyncTick()
    {
        bool active = DateTime.UtcNow.Ticks < syncActiveUntil;
        syncTimer.Interval = active ? 15000 : 120000;
        if (!phoneOn || !syncRemote || lite || syncBusy || syncCode == null) return;
        if (chatUrl == null) { ResolveChatUrl(); return; }
        if (syncRoom == null) syncRoom = MakeRoom(syncCode, "sync");
        if (syncRoom == null) return;
        syncBusy = true;
        string url = chatUrl;
        var room = syncRoom;
        long after = syncAfter;
        var th = new System.Threading.Thread(() =>
        {
            var got = new List<string>();
            long last = after;
            bool ok = false;
            try
            {
                for (int round = 0; round < 4; round++)
                {
                    byte[] b = FetchBytes(url + "?room=" + room.Rid + "&after=" + last);
                    if (b == null) break;
                    string[] lines = Encoding.UTF8.GetString(b).Split('\n');
                    if (lines.Length == 0 || !lines[0].StartsWith("OK")) break;
                    ok = true;
                    int n = 0;
                    for (int i = 1; i < lines.Length; i++)
                    {
                        var f = lines[i].Trim().Split('\t');
                        long sq;
                        if (f.Length < 3 || !long.TryParse(f[0], out sq)) continue;
                        got.Add(f[2]);
                        if (sq > last) last = sq;
                        n++;
                    }
                    if (n < 150) break;
                }
            }
            catch { }
            try { BeginInvoke((Action)(() => SyncGot(room, got, last, ok))); } catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.Start();
    }

    void SyncGot(ChatRoom room, List<string> data, long last, bool ok)
    {
        syncBusy = false;
        if (!ok || room != syncRoom) return;
        bool wantSnap = false;
        long nowSec = NowSec();
        foreach (var d in data)
        {
            string pl = Unseal(room, d);
            if (pl == null) continue;
            var p = pl.Split(new char[] { '\n' }, 6);
            if (p.Length < 3) continue;
            long ts;
            long.TryParse(p[2], out ts);
            if (!syncSeen.Add(p[1])) continue;
            if (p[0] == "Q") { if (nowSec - ts < 900) wantSnap = true; }
            else if (p[0] == "E" && p.Length >= 6)
            {
                var f = new Dictionary<string, string>();
                f["id"] = p[3]; f["f"] = p[4]; f["v"] = p[5];
                try { PhoneSet(f); } catch { }
                syncActiveUntil = DateTime.UtcNow.Ticks + 10L * 60 * TimeSpan.TicksPerSecond;
            }
        }
        if (syncSeen.Count > 600) syncSeen.Clear();
        if (last > syncAfter)
        {
            syncAfter = last;
            try { File.WriteAllText(syncAfterFile, last.ToString()); } catch { }
        }
        if (wantSnap)
        {
            syncActiveUntil = DateTime.UtcNow.Ticks + 10L * 60 * TimeSpan.TicksPerSecond;
            SyncPublish();
        }
    }

    // compressed, encrypted snapshot cut into small relay messages
    void SyncPublish()
    {
        if (DateTime.UtcNow.Ticks - syncPubAt < 30L * TimeSpan.TicksPerSecond) return;
        string json = null;
        try { json = BuildPhoneJson(true); } catch { }
        if (json == null || chatUrl == null || syncRoom == null) return;
        syncPubAt = DateTime.UtcNow.Ticks;
        string url = chatUrl;
        var room = syncRoom;
        var th = new System.Threading.Thread(() =>
        {
            try
            {
                byte[] raw = Encoding.UTF8.GetBytes(json);
                byte[] gz;
                using (var ms = new MemoryStream())
                {
                    using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress)) z.Write(raw, 0, raw.Length);
                    gz = ms.ToArray();
                }
                string b64 = Convert.ToBase64String(gz);
                const int CH = 1000;
                int total = (b64.Length + CH - 1) / CH;
                string sid = RandHex(4);
                long ts = NowSec();
                for (int i = 0; i < total; i++)
                {
                    string part = b64.Substring(i * CH, Math.Min(CH, b64.Length - i * CH));
                    string dt = Seal(room, "S\n" + sid + "\n" + ts + "\n" + i + "\n" + total + "\n" + part);
                    byte[] r = FetchBytes(url + "?act=send&room=" + room.Rid + "&data=" + Uri.EscapeDataString(dt));
                    if (r == null || !Encoding.UTF8.GetString(r).StartsWith("OK")) break;
                }
            }
            catch { }
        });
        th.IsBackground = true;
        th.Priority = System.Threading.ThreadPriority.BelowNormal;
        th.Start();
    }

    void PhoneRebuild()
    {
        string ips = LocalIps();
        phoneAddr = ips.Length == 0 ? "aucun réseau détecté" : ips.Replace(",", " ou ") + " : " + phoneUsed;
        bool rem = syncRemote && syncCode != null;
        phoneQr = (ips.Length == 0 && !rem) || phoneUsed == 0 ? null : Qr.Encode("PLK1|" + ips + "|" + phoneUsed + "|" + phoneTok + (rem ? "|" + syncCode : ""));
    }

    void PhoneOpen()
    {
        if (lite) return;
        if (phoneTok == null) phoneTok = RandHex(16);
        if (syncCode == null) syncCode = NewCode();
        phoneOn = true;
        SavePhone();
        PhoneStart();
        PhoneRebuild();
        phoneOpen = true;
        Invalidate();
    }

    void PhoneClick(Point pt)
    {
        if (!rPhone.Contains(pt) || rPhClose.Contains(pt)) { phoneOpen = false; Invalidate(); return; }
        if (rPhNew.Contains(pt))
        {
            phoneTok = RandHex(16);
            syncCode = NewCode(); syncRoom = null;
            phoneSeen = 0;
            SavePhone();
            PhoneRebuild();
        }
        else if (rPhRem.Contains(pt))
        {
            syncRemote = !syncRemote;
            SavePhone();
            PhoneRebuild();
        }
        else if (rPhSw.Contains(pt))
        {
            phoneOn = !phoneOn;
            SavePhone();
            if (phoneOn) { PhoneStart(); PhoneRebuild(); } else PhoneStop();
        }
        Invalidate();
    }

    void DrawPhone(Graphics g)
    {
        if (!phoneOpen) return;
        using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillRectangle(b, 0, 0, VW, VH);
        int w = 380, h = 580;
        var P = new Rectangle((VW - w) / 2, Math.Max(M, (VH - h) / 2), w, h);
        rPhone = P;
        using (var p = RA(P, 18))
        {
            Sh(g, p);
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Lier un téléphone", fT, cText, new RectangleF(P.X + 20, P.Y + 16, P.Width - 40, 28), sfLM);
        Txt(g, "Ouvre PLauncher sur ton téléphone, Réglages, puis scanne ce code. Même Wi-Fi, ou internet en secours.", fS, cSub,
            new RectangleF(P.X + 20, P.Y + 48, P.Width - 40, 34), sfLW);
        var qa = new Rectangle(P.X + (P.Width - 240) / 2, P.Y + 92, 240, 240);
        using (var p = RA(qa, 10)) g.FillPath(Brushes.White, p);
        if (phoneQr != null && phoneOn)
        {
            int n = phoneQr.GetLength(0), q = 3;
            float cell = (qa.Width - 16) / (float)(n + q * 2);
            float ox = qa.X + 8 + q * cell, oy = qa.Y + 8 + q * cell;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (phoneQr[y, x]) g.FillRectangle(Brushes.Black, (float)Math.Floor(ox + x * cell), (float)Math.Floor(oy + y * cell), (float)Math.Ceiling(cell), (float)Math.Ceiling(cell));
            g.SmoothingMode = old;
        }
        else Txt(g, phoneOn ? "Aucun réseau détecté" : "Synchro désactivée", fN, Color.FromArgb(60, 60, 60), qa, sfCM);
        string st;
        if (phoneErr != null) st = phoneErr;
        else if (phoneSeen > 0)
        {
            long s = (DateTime.UtcNow.Ticks - phoneSeen) / TimeSpan.TicksPerSecond;
            st = "Téléphone synchronisé : il y a " + (s < 90 ? s + " s" : (s / 60) + " min");
        }
        else st = "En attente du téléphone…";
        Txt(g, st, fB, phoneSeen > 0 ? Color.FromArgb(80, 200, 120) : cText, new RectangleF(P.X + 20, qa.Bottom + 12, P.Width - 40, 22), sfCM);
        Txt(g, "Adresse : " + (phoneAddr ?? "—"), fS, cSub, new RectangleF(P.X + 20, qa.Bottom + 36, P.Width - 40, 18), sfCM);
        Txt(g, "Si rien ne se passe, autorise PLauncher dans le pare-feu Windows (réseau privé).", fS, cSub,
            new RectangleF(P.X + 24, qa.Bottom + 58, P.Width - 48, 32), sfCW);
        Txt(g, "Secours par internet", fN, cText, new RectangleF(P.X + 20, P.Bottom - 158, P.Width - 100, 26), sfLM);
        rPhRem = new Rectangle(P.Right - 20 - 44, P.Bottom - 158, 44, 26);
        DrawMiniSw(g, rPhRem, syncRemote);
        Txt(g, "Synchro active", fN, cText, new RectangleF(P.X + 20, P.Bottom - 118, P.Width - 100, 26), sfLM);
        rPhSw = new Rectangle(P.Right - 20 - 44, P.Bottom - 118, 44, 26);
        DrawMiniSw(g, rPhSw, phoneOn);
        int bw = (P.Width - 40 - 8) / 2;
        rPhNew = new Rectangle(P.X + 20, P.Bottom - 70, bw, 40);
        rPhClose = new Rectangle(rPhNew.Right + 8, P.Bottom - 70, P.Width - 40 - bw - 8, 40);
        DrawSetBtn(g, rPhNew, "Nouveau code");
        using (var p = RA(rPhClose, 10)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        Txt(g, "Fermer", fB, Color.FromArgb(40, 30, 0), rPhClose, sfCM);
    }
}

// ---- assistant bot: local chatbot driven by a small text pack (.plbot) ----
class BotVar { public string Text; public int Min; }

class BotIntent
{
    public string Name;
    public List<string> Trig = new List<string>();
    public List<string[]> TrigTok = new List<string[]>();
    public List<BotVar> Fr = new List<BotVar>(), En = new List<BotVar>();
    public int Rel, MinRel;
    public List<string> Do = new List<string>();
}

class BotPack
{
    public string Name = "Assistant", Mark = "A";
    public Color Col = Color.FromArgb(222, 182, 72);
    public Dictionary<string, BotIntent> By = new Dictionary<string, BotIntent>();
    public List<BotIntent> List = new List<BotIntent>();
}

partial class Canvas
{
    static readonly string botPackFile = Path.Combine(dir, "bot.plbot");
    static readonly string botStateFile = Path.Combine(dir, "botstate.txt");
    static readonly string botLogFile = Path.Combine(dir, "botlog.txt");

    ChatRoom botRoom;
    bool botSel = true, botTyping, botColorUnlocked, botIntro, botCustom;
    BotPack botPack;
    float botRel = 6f;
    int botVisitDay, botDecayDay, botGainDay, botSugDay, botRestDay, botFallbacks;
    float botGainToday;
    int botNameTry;
    string botUser, botPending, botLang = "fr", botLastReply, botNotes = "";
    int botInsDay, botIns, botUseDay, botUseStreak, botBonusDay, botPlayDay, botCusToday, botAddToday, botMuteLaunch;
    float botBonusToday;
    List<App> botLQ = new List<App>();
    Timer botLT;
    Timer botTimer;
    List<string> botQueue = new List<string>();
    Random botRnd = new Random();
    Rectangle rBotBar, rBotReset, rBotClear;
    List<KeyValuePair<Rectangle, string>> botHits = new List<KeyValuePair<Rectangle, string>>();

    // ---------------- text helpers ----------------
    static string BNorm(string s)
    {
        s = (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        int rep = 0;
        char last = '\0';
        foreach (char c in s)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            char o = char.IsLetterOrDigit(c) ? c : ' ';
            if (o == last && o != ' ') { rep++; if (rep >= 2) continue; }
            else rep = 0;
            if (o == ' ' && (sb.Length == 0 || last == ' ')) { last = ' '; continue; }
            sb.Append(o);
            last = o;
        }
        return sb.ToString().Trim();
    }

    static string BSq(string t)
    {
        var sb = new StringBuilder();
        char l = '\0';
        foreach (char c in t) { if (c != l) sb.Append(c); l = c; }
        return sb.ToString();
    }

    static string BPho(string t)
    {
        string p = t.Replace("qu", "k").Replace("ph", "f").Replace("ck", "k").Replace("ch", "x").Replace("ou", "u").Replace("eau", "o")
            .Replace("au", "o").Replace("ai", "e").Replace("ei", "e").Replace("oi", "wa").Replace("y", "i").Replace("z", "s").Replace("w", "u");
        var sb = new StringBuilder();
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c == 'c') c = (i + 1 >= p.Length || "aou".IndexOf(p[i + 1]) >= 0) ? 'k' : 's';
            sb.Append(c);
        }
        p = sb.ToString();
        while (p.Length > 3 && "stxe".IndexOf(p[p.Length - 1]) >= 0) p = p.Substring(0, p.Length - 1);
        return BSq(p);
    }

    static int BLev(string a, string b)
    {
        if (a == b) return 0;
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int v = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                cur[j] = v;
            }
            var t = prev; prev = cur; cur = t;
        }
        return prev[b.Length];
    }

    static readonly HashSet<string> BStop = new HashSet<string>(new string[] {
        "a", "le", "la", "les", "un", "une", "de", "du", "des", "tu", "je", "il", "elle", "on", "ca", "ce", "et", "en", "y", "me", "te", "se",
        "the", "an", "to", "is", "are", "you", "i", "it", "of", "in", "am", "my", "do", "est", "es", "suis", "mon", "ma", "mes", "ton", "ta", "tes", "moi", "toi" });

    static readonly HashSet<string> BEn = new HashSet<string>(new string[] {
        "the", "you", "your", "what", "how", "are", "is", "hello", "hi", "hey", "please", "thanks", "thank", "my", "do", "can", "play", "game", "games",
        "who", "why", "where", "good", "morning", "evening", "night", "bye", "im", "am", "it", "this", "that", "tell", "joke", "bored", "help", "favourite",
        "favorite", "stats", "name", "library", "sort", "recommend", "suggest", "should", "something", "yes", "okay", "nothing", "want" });

    static readonly HashSet<string> BFr = new HashSet<string>(new string[] {
        "le", "la", "les", "tu", "je", "mon", "ma", "mes", "quoi", "comment", "salut", "bonjour", "bonsoir", "merci", "jeu", "jeux", "oui", "non", "ca", "est",
        "es", "suis", "un", "une", "des", "pas", "que", "qui", "pour", "avec", "moi", "toi", "ton", "ta", "tes", "fais", "peux", "veux", "quel", "quelle", "range",
        "bibliotheque", "heure", "jour", "revoir", "blague", "ennuie", "vas", "va", "bien", "mal", "fatigue", "aide", "sers", "sert", "recommande", "conseille",
        "classe", "logiciels", "stats", "statistiques", "prenom", "appelle", "bonne", "nuit", "ok" });

    static readonly Dictionary<string, string> BAbbr = BuildAbbr();

    static Dictionary<string, string> BuildAbbr()
    {
        var d = new Dictionary<string, string>();
        string[] kv = {
            "cv=ca va", "slt=salut", "bjr=bonjour", "bsr=bonsoir", "mrc=merci", "stp=s il te plait", "svp=s il vous plait", "pr=pour", "pck=parce que",
            "pcq=parce que", "jsp=je sais pas", "tkt=ne t inquiete pas", "wsh=salut", "dsl=desole", "dacc=d accord", "dac=d accord", "bcp=beaucoup", "tt=tout",
            "qqn=quelqu un", "ms=mais", "ds=dans", "tjrs=toujours", "tjs=toujours", "pb=probleme", "pq=pourquoi", "pk=pourquoi", "ptdr=mdr", "nn=non", "wi=oui",
            "ouais=oui", "ouai=oui", "yep=oui", "thx=thanks", "ty=thanks", "pls=please", "plz=please", "idk=i do not know", "u=you", "ur=your", "r=are",
            "gn=good night", "gm=good morning", "np=no problem", "wanna=want to", "gonna=going to", "omg=oh my god", "hbu=how about you", "bc=because",
            "cuz=because", "bcz=because", "btw=by the way", "ya=il y a", "yo=salut", "jv=je vais", "jpeux=je peux", "chui=je suis", "chuis=je suis",
            "jsuis=je suis", "ct=c etait", "dem=demain", "auj=aujourd hui", "ajd=aujourd hui", "mtn=maintenant",
            "mnt=maintenant", "pdt=pendant", "rdv=rendez vous", "msg=message", "app=application", "appli=application", "jv=je vais" };
        foreach (string s in kv) { int e = s.IndexOf('='); d[s.Substring(0, e)] = s.Substring(e + 1); }
        return d;
    }

    static string BExpand(string norm)
    {
        if (string.IsNullOrEmpty(norm)) return norm ?? "";
        var sb = new StringBuilder();
        foreach (string w in norm.Split(' '))
        {
            string r;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(BAbbr.TryGetValue(w, out r) ? r : w);
        }
        return sb.ToString();
    }

    static bool BIsStop(string t) { return BStop.Contains(t); }

    static double BTokSim(string a, string b)
    {
        if (a == b) return 1.0;
        string ca = BSq(a), cb = BSq(b);
        if (ca == cb) return 0.97;
        int L = Math.Max(ca.Length, cb.Length), Lm = Math.Min(ca.Length, cb.Length);
        int tol = L <= 3 ? 0 : (L <= 5 ? 1 : (L <= 8 ? 2 : 3));
        char d0 = ca.Length > 0 ? ca[0] : ' ';
        int d = BLev(ca, cb);
        if (tol > 0 && d <= tol) return 1.0 - 0.1 * d;
        if (Lm >= 3 && char.IsLetter(d0))
        {
            string pa = BPho(ca), pb = BPho(cb);
            if (pa == pb && pa.Length >= 2) return 0.9;
            int d2 = BLev(pa, pb);
            if (tol > 0 && d2 <= tol && Math.Min(pa.Length, pb.Length) >= 3) return 0.88 - 0.08 * d2;
        }
        if (Lm >= 4 && Lm * 1.0 / L >= 0.7 && (ca.StartsWith(cb, StringComparison.Ordinal) || cb.StartsWith(ca, StringComparison.Ordinal))) return 0.85;
        return 0.0;
    }

    static double BScore(string[] U, string[] T)
    {
        if (T.Length == 0 || U.Length == 0) return 0;
        double wsum = 0, ssum = 0;
        var used = new bool[U.Length];
        int matched = 0;
        foreach (string t in T)
        {
            double w = BIsStop(t) ? 0.4 : 1.0;
            wsum += w;
            double best = 0;
            int bi = -1;
            for (int i = 0; i < U.Length; i++)
            {
                if (used[i]) continue;
                double s = BTokSim(U[i], t);
                if (s > best) { best = s; bi = i; }
            }
            if (bi >= 0 && best >= 0.8) { used[bi] = true; ssum += w * best; matched++; }
        }
        if (wsum <= 0) return 0;
        double cov = ssum / wsum;
        if (cov < (T.Length == 1 ? 0.85 : 0.72)) return 0;
        if (T.Length > 1 && matched < 2) return 0;
        int extra = Math.Max(0, U.Length - T.Length);
        return cov + 0.12 * Math.Min(T.Length, 5) - 0.012 * extra;
    }

    static double BDice(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2) return 0;
        var ga = new Dictionary<string, int>();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            string k = a.Substring(i, 2);
            int v;
            ga.TryGetValue(k, out v);
            ga[k] = v + 1;
        }
        int hit = 0;
        for (int i = 0; i + 1 < b.Length; i++)
        {
            string k = b.Substring(i, 2);
            int v;
            if (ga.TryGetValue(k, out v) && v > 0) { hit++; ga[k] = v - 1; }
        }
        return 2.0 * hit / ((a.Length - 1) + (b.Length - 1));
    }

    static string BLang(string[] toks, string prev)
    {
        int en = 0, fr = 0;
        foreach (string t in toks) { if (BEn.Contains(t)) en++; if (BFr.Contains(t)) fr++; }
        if (en > fr) return "en";
        if (fr > en) return "fr";
        return prev;
    }

    // ---------------- pack parsing ----------------
    static BotPack BotParse(string text)
    {
        var pk = new BotPack();
        BotIntent cur = null;
        if (text == null) return pk;
        if (text.Length > 10000000) text = text.Substring(0, 10000000);
        foreach (string raw in text.Split('\n'))
        {
            string ln = raw.Trim();
            if (ln.Length == 0 || ln[0] == '#') continue;
            if (ln[0] == '@')
            {
                int sp = ln.IndexOf(' ');
                string k = (sp < 0 ? ln.Substring(1) : ln.Substring(1, sp - 1)).ToLowerInvariant();
                string v = sp < 0 ? "" : ln.Substring(sp + 1).Trim();
                if (k == "name" && v.Length > 0) pk.Name = v.Length > 20 ? v.Substring(0, 20) : v;
                else if (k == "mark" && v.Length > 0) pk.Mark = v.Substring(0, 1);
                else if (k == "color")
                {
                    var c = v.Split(',');
                    int r, g, b;
                    if (c.Length >= 3 && int.TryParse(c[0].Trim(), out r) && int.TryParse(c[1].Trim(), out g) && int.TryParse(c[2].Trim(), out b))
                        pk.Col = Color.FromArgb(Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, b)));
                }
                continue;
            }
            if (ln[0] == '[' && ln[ln.Length - 1] == ']')
            {
                string nm = ln.Substring(1, ln.Length - 2).Trim().ToLowerInvariant();
                if (nm.Length == 0 || pk.List.Count >= 20000) { cur = null; continue; }
                BotIntent old;
                if (pk.By.TryGetValue(nm, out old)) pk.List.Remove(old);
                cur = new BotIntent();
                cur.Name = nm;
                pk.By[nm] = cur;
                pk.List.Add(cur);
                continue;
            }
            if (cur == null) continue;
            int cp = ln.IndexOf(':');
            if (cp <= 0) continue;
            string key = ln.Substring(0, cp).Trim().ToLowerInvariant();
            string val = ln.Substring(cp + 1).Trim();
            int min = 0;
            int br = key.IndexOf('[');
            if (br > 0 && key[key.Length - 1] == ']')
            {
                int.TryParse(key.Substring(br + 1, key.Length - br - 2), out min);
                key = key.Substring(0, br).Trim();
            }
            if (key == "t")
            {
                foreach (string ph in val.Split('|'))
                {
                    string n = BExpand(BNorm(ph));
                    if (n.Length > 0 && cur.Trig.Count < 3000) { cur.Trig.Add(n); cur.TrigTok.Add(n.Split(' ')); }
                }
            }
            else if (key == "fr" || key == "en")
            {
                if (val.Length == 0) continue;
                var bv = new BotVar();
                bv.Text = val.Length > 1200 ? val.Substring(0, 1200) : val;
                bv.Text = bv.Text.Replace("\\n", "\n");
                bv.Min = min;
                var l = key == "fr" ? cur.Fr : cur.En;
                if (l.Count < 400) l.Add(bv);
            }
            else if (key == "rel") { int v2; if (int.TryParse(val.Replace("+", "").Trim(), out v2)) cur.Rel = Math.Max(-20, Math.Min(10, v2)); }
            else if (key == "minrel") { int v3; if (int.TryParse(val.Trim(), out v3)) cur.MinRel = Math.Max(0, Math.Min(100, v3)); }
            else if (key == "do")
                foreach (string d in val.Split(new char[] { ' ', ',', '|' }, StringSplitOptions.RemoveEmptyEntries)) cur.Do.Add(d.ToLowerInvariant());
        }
        return pk;
    }

    // ---------------- state ----------------
    void InitBot()
    {
        LoadChat();
        botRoom = new ChatRoom();
        botRoom.Rid = "bot"; botRoom.Code = ""; botRoom.Synced = true;
        LoadBotPack();
        LoadBotState();
        LoadBotLog();
        botTimer = new Timer();
        botTimer.Interval = 700;
        botTimer.Tick += delegate { BotTick(); };
        int today = DayKey(DateTime.Now);
        if (botDecayDay != today)
        {
            botDecayDay = today;
            int lastAct = Math.Max(botVisitDay, botUseDay);
            if (lastAct > 0)
            {
                try
                {
                    int days = (int)(DateTime.Now.Date - KeyDay(lastAct)).TotalDays;
                    if (days > 2) botRel = Math.Max(0f, botRel - Math.Min(60f, (days - 2) * 5f));
                }
                catch { }
            }
            SaveBotState();
        }
        ApplyOvColors();
        if (botUseDay != today)
        {
            bool cons = botUseDay == DayKey(DateTime.Now.AddDays(-1));
            botUseStreak = cons ? botUseStreak + 1 : 1;
            BotEvent("use", botUseStreak);
        }
    }

    void LoadBotPack()
    {
        BotPack pk = null;
        botCustom = false;
        try
        {
            if (File.Exists(botPackFile))
            {
                pk = BotParse(File.ReadAllText(botPackFile, Encoding.UTF8));
                if (pk.By.Count > 0) botCustom = true; else pk = null;
            }
        }
        catch { pk = null; }
        if (pk == null) pk = BotParse(BotDefaultPack);
        botPack = pk;
        if (botRoom != null) botRoom.Label = pk.Name;
    }

    void LoadBotState()
    {
        try
        {
            if (!File.Exists(botStateFile)) return;
            foreach (string ln in File.ReadAllLines(botStateFile))
            {
                int e = ln.IndexOf('=');
                if (e <= 0) continue;
                string k = ln.Substring(0, e), v = ln.Substring(e + 1);
                float f; int n;
                switch (k)
                {
                    case "rel": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) botRel = Math.Max(0f, Math.Min(100f, f)); break;
                    case "gain": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) botGainToday = f; break;
                    case "gainday": if (int.TryParse(v, out n)) botGainDay = n; break;
                    case "visit": if (int.TryParse(v, out n)) botVisitDay = n; break;
                    case "decay": if (int.TryParse(v, out n)) botDecayDay = n; break;
                    case "sug": if (int.TryParse(v, out n)) botSugDay = n; break;
                    case "rest": if (int.TryParse(v, out n)) botRestDay = n; break;
                    case "intro": botIntro = v == "1"; break;
                    case "insday": if (int.TryParse(v, out n)) botInsDay = n; break;
                    case "ins": if (int.TryParse(v, out n)) botIns = n; break;
                    case "use": if (int.TryParse(v, out n)) botUseDay = n; break;
                    case "usestreak": if (int.TryParse(v, out n)) botUseStreak = n; break;
                    case "bonusday": if (int.TryParse(v, out n)) botBonusDay = n; break;
                    case "playday": if (int.TryParse(v, out n)) botPlayDay = n; break;
                    case "bonus": if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) botBonusToday = f; break;
                    case "notes": botNotes = v; break;
                    case "color": botColorUnlocked = v == "1"; break;
                    case "lang": if (v == "en" || v == "fr") botLang = v; break;
                    case "pending": botPending = v.Length > 0 ? v : null; break;
                    case "user": botUser = v.Length > 0 ? v : null; break;
                }
            }
        }
        catch { }
    }

    void SaveBotState()
    {
        try
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("rel=" + botRel.ToString("0.##", ci));
            sb.AppendLine("gain=" + botGainToday.ToString("0.##", ci));
            sb.AppendLine("gainday=" + botGainDay);
            sb.AppendLine("visit=" + botVisitDay);
            sb.AppendLine("decay=" + botDecayDay);
            sb.AppendLine("sug=" + botSugDay);
            sb.AppendLine("rest=" + botRestDay);
            sb.AppendLine("intro=" + (botIntro ? "1" : "0"));
            sb.AppendLine("insday=" + botInsDay);
            sb.AppendLine("ins=" + botIns);
            sb.AppendLine("use=" + botUseDay);
            sb.AppendLine("usestreak=" + botUseStreak);
            sb.AppendLine("bonusday=" + botBonusDay);
            sb.AppendLine("playday=" + botPlayDay);
            sb.AppendLine("bonus=" + botBonusToday.ToString("0.##", ci));
            sb.AppendLine("notes=" + botNotes);
            sb.AppendLine("color=" + (botColorUnlocked ? "1" : "0"));
            sb.AppendLine("lang=" + botLang);
            sb.AppendLine("pending=" + (botPending ?? ""));
            sb.AppendLine("user=" + (botUser ?? "").Replace('\n', ' ').Replace('\r', ' '));
            Directory.CreateDirectory(dir);
            File.WriteAllText(botStateFile, sb.ToString());
        }
        catch { }
    }

    void LoadBotLog()
    {
        try
        {
            if (!File.Exists(botLogFile)) return;
            foreach (string ln in File.ReadAllLines(botLogFile))
            {
                var p = ln.Split('|');
                long ts;
                if (p.Length < 3 || !long.TryParse(p[0], out ts)) continue;
                var m = new ChatMsg();
                m.Id = RandHex(4); m.Ts = ts; m.Seq = 0;
                bool user = p[1] == "u";
                m.Cid = user ? chatCid : "bot";
                m.Name = user ? ProfName() : botPack.Name;
                m.Text = Encoding.UTF8.GetString(Convert.FromBase64String(p[2]));
                botRoom.Msgs.Add(m);
            }
        }
        catch { }
    }

    void SaveBotLog()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var m in botRoom.Msgs)
                sb.AppendLine(m.Ts + "|" + (m.Cid == "bot" ? "b" : "u") + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(m.Text ?? "")));
            Directory.CreateDirectory(dir);
            File.WriteAllText(botLogFile, sb.ToString());
        }
        catch { }
    }

    string BotLevel()
    {
        if (botRel < 15) return "Inconnu";
        if (botRel < 35) return "Connaissance";
        if (botRel < 60) return "Copain";
        if (botRel < 85) return "Ami";
        return "Meilleur ami";
    }

    const float BotK = 100f / 30f;

    void BotGain(float d)
    {
        d *= BotK;
        int today = DayKey(DateTime.Now);
        if (botGainDay != today) { botGainDay = today; botGainToday = 0; }
        if (d > 0)
        {
            d = Math.Min(d, Math.Max(0f, 33f - botGainToday));
            botGainToday += d;
        }
        botRel = Math.Max(0f, Math.Min(100f, botRel + d));
    }

    // ---------------- messages ----------------
    void AddBotMsg(bool user, string text)
    {
        var m = new ChatMsg();
        m.Id = RandHex(4);
        m.Cid = user ? chatCid : "bot";
        m.Name = user ? ProfName() : botPack.Name;
        m.Ts = NowSec();
        m.Text = text;
        botRoom.Msgs.Add(m);
        if (botRoom.Msgs.Count > 80) botRoom.Msgs.RemoveRange(0, botRoom.Msgs.Count - 80);
        chatDirty = true; chatStick = true;
        SaveBotLog();
        if (tab == 2) Invalidate();
    }

    void BotQueue(List<string> texts)
    {
        foreach (string t in texts) if (!string.IsNullOrEmpty(t)) botQueue.Add(t);
        if (botQueue.Count > 0 && botTimer != null)
        {
            botTyping = true;
            botTimer.Interval = 450 + botRnd.Next(350);
            botTimer.Start();
            if (tab == 2) Invalidate();
        }
    }

    void BotTick()
    {
        if (botQueue.Count == 0) { botTimer.Stop(); botTyping = false; Invalidate(); return; }
        string t = botQueue[0];
        botQueue.RemoveAt(0);
        if (t != PerfTok) botLastReply = t;
        AddBotMsg(false, t);
        if (botQueue.Count == 0) { botTimer.Stop(); botTyping = false; }
        else botTimer.Interval = Math.Min(1500, 500 + botQueue[0].Length * 9);
        SaveBotState();
        Invalidate();
    }

    void BotInput(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0 || botRoom == null) return;
        if (text.Length > 300) text = text.Substring(0, 300);
        AddBotMsg(true, text);
        BotQueue(BotRespond(text));
        SaveBotState();
    }

    // first time the conversation is shown in a session: greeting, then proactive suggestions
    void BotOpened()
    {
        if (botRoom == null || botPack == null) return;
        int today = DayKey(DateTime.Now);
        var outl = new List<string>();
        if (!botIntro)
        {
            botIntro = true;
            if (string.IsNullOrEmpty(botUser)) { botPending = "name"; botNameTry = 0; }
            string w = BotSay("welcome", BotVars());
            if (w != null) outl.Add(w);
        }
        else if (botVisitDay != today)
        {
            BotGain(1.5f);
            string w = BotSay("return", BotVars());
            if (w != null) outl.Add(w);
        }
        BotFlushNotes(outl);
        if (botVisitDay != today)
        {
            botVisitDay = today;
            if (botSugDay != today && botRel >= 15 && botPending == null)
            {
                var unc = BotUncat();
                if (unc.Count > 0)
                {
                    botSugDay = today;
                    outl.AddRange(BotActCategorize(false));
                }
            }
            if (botRestDay != today && BotToday(null) >= 4 * 3600)
            {
                botRestDay = today;
                var v = BotVars();
                string r = BotSay("rest_hint", v);
                if (r != null) outl.Add(r);
            }
            SaveBotState();
            if (outl.Count > 0) BotQueue(outl);
        }
    }

    // ---------------- reply engine ----------------
    string BotName()
    {
        string n = botUser;
        if (string.IsNullOrEmpty(n)) n = ProfName();
        if (string.IsNullOrEmpty(n) || n == "Joueur") n = botLang == "en" ? "friend" : "toi";
        return n;
    }

    Dictionary<string, string> BotVars()
    {
        var v = new Dictionary<string, string>();
        v["name"] = BotName();
        v["bot"] = botPack.Name;
        v["level"] = BotLevel();
        int h = DateTime.Now.Hour;
        bool en = botLang == "en";
        v["daypart"] = h < 5 ? (en ? "Hello" : "Bonsoir") : (h < 12 ? (en ? "Good morning" : "Bonjour") : (h < 18 ? (en ? "Good afternoon" : "Bon après-midi") : (en ? "Good evening" : "Bonsoir")));
        v["today"] = BotHm(BotToday(null));
        v["version"] = Ver;
        v["rel"] = ((int)(botRel * 0.3f)).ToString();
        return v;
    }

    static string BotHm(long sec)
    {
        if (sec >= 3600) return (sec / 3600) + " h " + ((sec % 3600) / 60).ToString("00");
        return (sec / 60) + " min";
    }

    long BotToday(string exe)
    {
        Dictionary<string, long> m;
        if (!dayLog.TryGetValue(DayKey(DateTime.Now), out m)) return 0;
        if (exe == null) { long s = 0; foreach (var kv in m) s += kv.Value; return s; }
        long v;
        m.TryGetValue(exe, out v);
        return v;
    }

    string BotPick(BotIntent it)
    {
        var l = botLang == "en" ? it.En : it.Fr;
        if (l.Count == 0) l = botLang == "en" ? it.Fr : it.En;
        if (l.Count == 0) return null;
        int rel = (int)botRel, best = -1, lowest = 1000;
        foreach (var v in l) { if (v.Min <= rel && v.Min > best) best = v.Min; if (v.Min < lowest) lowest = v.Min; }
        if (best < 0) best = lowest;
        var c = new List<BotVar>();
        foreach (var v in l) if (v.Min == best) c.Add(v);
        int i = botRnd.Next(c.Count);
        if (c.Count > 1 && c[i].Text == botLastReply) i = (i + 1) % c.Count;
        return c[i].Text;
    }

    string BotSay(string name, Dictionary<string, string> vars)
    {
        BotIntent it;
        if (botPack == null || !botPack.By.TryGetValue(name, out it)) return null;
        string t = BotPick(it);
        if (t == null) return null;
        if (vars != null) foreach (var kv in vars) t = t.Replace("{" + kv.Key + "}", kv.Value ?? "");
        return t;
    }

    BotIntent BotMatch(string[] toks, string norm)
    {
        BotIntent best = null;
        double bs = 0;
        var sw = Stopwatch.StartNew();
        foreach (var it in botPack.List)
        {
            if (it.TrigTok.Count == 0) continue;
            if (sw.ElapsedMilliseconds > 450) break;
            double s = 0;
            foreach (var t in it.TrigTok) { double x = BScore(toks, t); if (x > s) s = x; }
            if (s > bs) { bs = s; best = it; }
        }
        if (best != null) return best;
        // last chance: whole sentence similarity (heavy typos)
        string sq = BSq(norm);
        foreach (var it in botPack.List)
            for (int i = 0; i < it.Trig.Count; i++)
            {
                if (sw.ElapsedMilliseconds > 700) break;
                string tr = BSq(it.Trig[i]);
                if (tr.Length < 6 || sq.Length < 5) continue;
                double d = BDice(sq, tr);
                if (d >= 0.74 && d > bs) { bs = d; best = it; }
            }
        return best;
    }

    List<string> BotRespond(string text)
    {
        var res = new List<string>();
        string norm = BExpand(BNorm(text));
        string[] toks = norm.Length == 0 ? new string[0] : norm.Split(' ');
        botLang = BLang(toks, botLang);
        var vars = BotVars();
        if (BotIsInsult(toks)) return BotInsult(-3);
        if (botPending == "name")
        {
            botNameTry++;
            var itn = BotMatch(toks, norm);
            string cand = BotNameFrom(text);
            bool social = itn != null && (itn.Name == "greet" || itn.Name == "bye" || itn.Name == "goodnight" || itn.Name == "yes" || itn.Name == "no" ||
                itn.Name == "thanks" || itn.Name == "ok" || itn.Name == "imfine" || itn.Name == "imbad" || itn.Name == "help" || itn.Name == "laugh" ||
                itn.Name == "back" || itn.Name == "afk" || itn.Name == "sorry" || itn.Name == "whoareyou" || itn.Name == "purpose" || itn.Name == "howareyou" ||
                itn.Name == "insult" || itn.Name == "quiet" || itn.Name == "name");
            if (cand != null && !social)
            {
                botPending = null; botNameTry = 0; botUser = cand;
                SaveBotState();
                vars["name"] = cand;
                string ns = BotSay("name_set", vars);
                if (ns != null) res.Add(ns);
                BotGain(1f);
                return res;
            }
            if (botNameTry >= 3 || (itn != null && itn.Name == "name")) { botPending = null; botNameTry = 0; }
        }
        if (botPending == "fav")
        {
            botPending = null;
            var fa = BotFindApp(toks);
            if (fa != null)
            {
                vars["game"] = fa.Label; vars["hours"] = BotHm(fa.PlaySec);
                string fs = BotSay(fa.PlaySec >= 3600 ? "ask_fav_found" : "ask_fav_new", vars);
                if (fs != null) res.Add(fs);
                BotGain(1f);
                return res;
            }
        }
        BotIntent it = BotMatch(toks, norm);
        if (it == null)
        {
            botFallbacks++;
            string f = BotSay("fallback", vars);
            if (f != null) res.Add(f);
            if (botFallbacks >= 3)
            {
                botFallbacks = 0;
                string h = BotSay("help_list", vars);
                if (h != null) res.Add(h);
            }
            return res;
        }
        botFallbacks = 0;
        if (it.Name == "insult") return BotInsult(it.Rel != 0 ? it.Rel : -3);
        if (it.MinRel > botRel)
        {
            string e = BotSay("too_early", vars);
            if (e != null) res.Add(e);
            return res;
        }
        string lead = BotSay(it.Name, vars);
        if (lead != null) res.Add(lead);
        foreach (string d in it.Do)
        {
            var more = BotAct(d, text, toks);
            if (more != null) foreach (string t in more) if (!string.IsNullOrEmpty(t)) res.Add(t);
        }
        if (it.Rel != 0) BotGain(it.Rel);
        return res;
    }

    // ---------------- actions ----------------
    List<string> BotAct(string act, string text, string[] toks)
    {
        var res = new List<string>();
        var v = BotVars();
        switch (act)
        {
            case "unlockcolor":
                if (!botColorUnlocked)
                {
                    botColorUnlocked = true;
                    SaveBotState();
                    Toast("Option débloquée", "Couleurs de l'overlay input (onglet Input)");
                    res.Add(BotSay("unlock_color_done", v));
                }
                else res.Add(BotSay("unlock_color_already", v));
                break;
            case "recommend": res.AddRange(BotActRecommend()); break;
            case "organize": res.AddRange(BotActOrganize(toks)); break;
            case "categorize": res.AddRange(BotActCategorize(true)); break;
            case "confirm": res.AddRange(BotActConfirm()); break;
            case "cancel":
                if (botPending != null) { botPending = null; res.Add(BotSay("cancelled", v)); }
                else res.Add(BotSay("nothing_pending", v));
                break;
            case "stats": res.AddRange(BotActStats()); break;
            case "favgame": res.AddRange(BotActFav()); break;
            case "setname": res.AddRange(BotActName(text)); break;
            case "time":
                {
                    var ci = new System.Globalization.CultureInfo(botLang == "en" ? "en-US" : "fr-FR");
                    v["time"] = DateTime.Now.ToString("HH:mm");
                    v["date"] = DateTime.Now.ToString("dddd d MMMM", ci);
                    res.Add(BotSay("time_say", v));
                    break;
                }
            case "help": res.Add(BotSay("help_list", v)); break;
            case "gameinfo":
                {
                    var a = BotFindApp(toks);
                    if (a == null) { res.Add(BotSay("gi_ask", v)); break; }
                    v["game"] = a.Label; v["hours"] = BotHm(a.PlaySec); v["launches"] = a.Launches.ToString();
                    v["when"] = BotAgo(a.LastRun);
                    res.Add(BotSay(a.PlaySec > 0 ? "gi_say" : "gi_never", v));
                    break;
                }
            case "launchgame":
                {
                    var a = BotFindApp(toks);
                    if (a == null) { res.Add(BotSay("gl_none", v)); break; }
                    v["game"] = a.Label;
                    if (BotToday(null) >= 5 * 3600 && botRel < 50) { res.Add(BotSay("gl_toomuch", v)); break; }
                    res.Add(BotSay("gl_say", v));
                    Launch(a);
                    break;
                }
            case "lastgame":
                {
                    App l = null;
                    foreach (var a in apps) if (a.LastRun > 0 && (l == null || a.LastRun > l.LastRun)) l = a;
                    if (l == null) { res.Add(BotSay("last_none", v)); break; }
                    v["game"] = l.Label; v["when"] = BotAgo(l.LastRun);
                    res.Add(BotSay("last_say", v));
                    break;
                }
            case "newest":
                {
                    App l = null;
                    foreach (var a in apps) if (l == null || a.Added > l.Added) l = a;
                    if (l == null) { res.Add(BotSay("rec_none", v)); break; }
                    v["game"] = l.Label; v["when"] = BotAgo(l.Added);
                    res.Add(BotSay("newest_say", v));
                    break;
                }
            case "favlist":
                {
                    var n = new List<string>();
                    foreach (var a in apps) if (a.Fav && n.Count < 6) n.Add(a.Label);
                    if (n.Count == 0) { res.Add(BotSay("favlist_none", v)); break; }
                    v["list"] = string.Join(", ", n.ToArray());
                    res.Add(BotSay("favlist_say", v));
                    break;
                }
            case "ach":
                v["count"] = achDone.Count.ToString(); v["total"] = achs.Count.ToString();
                res.Add(BotSay("ach_say", v));
                break;
            case "relinfo": res.Add(BotSay("rel_say", v)); break;
            case "update":
                if (remVer != null) { v["version"] = remVer; res.Add(BotSay("upd_new", v)); }
                else { v["info"] = remInfo ?? (botLang == "en" ? "no check done yet" : "pas encore de vérification"); res.Add(BotSay("upd_say", v)); }
                break;
            case "version": res.Add(BotSay("ver_say", v)); break;
            case "theme":
                dark = !dark; ApplyTheme(); Kick(); Save();
                res.Add(BotSay("theme_done", v));
                break;
            case "today": res.Add(BotSay(BotToday(null) > 0 ? "today_say" : "today_none", v)); break;
            case "streak":
                {
                    int cur, best;
                    StreakInfo(out cur, out best);
                    v["streak"] = cur.ToString(); v["count"] = best.ToString();
                    res.Add(BotSay(cur > 0 ? "streak_say" : "streak_none", v));
                    break;
                }
            case "countgames": v["count"] = apps.Count.ToString(); res.Add(BotSay("count_say", v)); break;
            case "askfav": botPending = "fav"; break;
            case "perf": perfA = null; perfB = null; perfPick = 0; perfIA = null; perfIB = null; res.Add(PerfTok); break;
            case "repeat": res.Add(botLastReply ?? BotSay("fallback", v)); break;
            case "opinion":
                {
                    App top = null;
                    foreach (var a in apps) if (top == null || a.PlaySec > top.PlaySec) top = a;
                    v["count"] = apps.Count.ToString(); v["game"] = top != null ? top.Label : "-";
                    res.Add(BotSay("opinion_say", v));
                    break;
                }
        }
        return res;
    }

    double BotRecScore(App a)
    {
        double days = a.LastRun > 0 ? (DateTime.UtcNow.Ticks - a.LastRun) / (double)TimeSpan.TicksPerDay : 10;
        return (a.Fav ? 2.0 : 0.0) + (a.PlaySec == 0 ? 1.5 : 0.0) + 3.0 / (1.0 + a.PlaySec / 3600.0) + Math.Min(3.0, days * 0.05) + botRnd.NextDouble() * 0.6;
    }

    List<string> BotActRecommend()
    {
        var res = new List<string>();
        var v = BotVars();
        long today = BotToday(null);
        bool friend = botRel >= 50;
        if (apps.Count == 0) { res.Add(BotSay("rec_none", v)); return res; }
        if (today >= 4 * 3600 && !friend) { res.Add(BotSay("rec_toomuch", v)); return res; }
        var c = new List<App>();
        foreach (var a in apps)
        {
            if (BotToday(a.Exe) >= 2 * 3600) continue;           // already played a lot today
            if (a.PlaySec >= 100 * 3600 && !friend) continue;    // already played enormously
            c.Add(a);
        }
        if (c.Count == 0) { res.Add(BotSay(friend ? "rec_toomuch_friend" : "rec_toomuch", v)); return res; }
        var sc = new Dictionary<App, double>();
        foreach (var a in c) sc[a] = BotRecScore(a);
        c.Sort((x, y) => sc[y].CompareTo(sc[x]));
        var g = c[botRnd.Next(Math.Min(c.Count, 4))];
        v["game"] = g.Label;
        v["hours"] = BotHm(g.PlaySec);
        res.Add(BotSay(today >= 4 * 3600 ? "rec_ok_friend" : "rec_ok", v));
        return res;
    }

    List<string> BotActOrganize(string[] toks)
    {
        var res = new List<string>();
        bool def = false;
        foreach (string t in toks)
            if (t == "defaut" || t == "default" || t == "avant" || t == "lancement" || t == "lancements" || t == "reset" || t == "normal" || t == "annule" || t == "undo") def = true;
        sortPlay = !def;
        Relayout(); Save();
        res.Add(BotSay(def ? "org_default" : "org_play", BotVars()));
        return res;
    }

    List<App> BotUncat()
    {
        var l = new List<App>();
        foreach (var a in apps)
        {
            if (!string.IsNullOrEmpty(a.Plat)) continue;
            var m = GetMeta(a, false);
            if (m != null && m.Tags != null && m.Tags.Count > 0) continue;
            l.Add(a);
        }
        return l;
    }

    static bool BotLooksTool(App a)
    {
        string n = " " + BNorm(a.Label) + " ";
        string[] w = { "setup", "install", "installer", "update", "updater", "uninstall", "tool", "tools", "utility", "editor", "studio", "helper", "config", "player", "browser", "office", "launcher", "manager", "driver" };
        foreach (string x in w) if (n.IndexOf(" " + x + " ", StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    List<string> BotActCategorize(bool explicitAsk)
    {
        var res = new List<string>();
        var v = BotVars();
        var unc = BotUncat();
        if (unc.Count == 0)
        {
            if (explicitAsk) res.Add(BotSay("cat_none", v));
            return res;
        }
        var names = new List<string>();
        for (int i = 0; i < unc.Count && i < 3; i++)
        {
            string g = GuessPlat(unc[i].Exe);
            names.Add(unc[i].Label + (g != null ? " (" + g + ")" : ""));
        }
        v["count"] = unc.Count.ToString();
        v["list"] = string.Join(", ", names.ToArray()) + (unc.Count > 3 ? "…" : "");
        botPending = "cat";
        res.Add(BotSay("cat_ask", v));
        return res;
    }

    List<string> BotActConfirm()
    {
        var res = new List<string>();
        var v = BotVars();
        if (botPending != "cat") { res.Add(BotSay("nothing_pending", v)); return res; }
        botPending = null;
        var unc = BotUncat();
        foreach (var a in unc)
        {
            string g = GuessPlat(a.Exe);
            if (g != null) a.Plat = g;
            else if (BotLooksTool(a))
            {
                a.Plat = "Autre";
                var m = GetMeta(a, true);
                if (m.Tags == null) m.Tags = new List<string>();
                bool has = false;
                foreach (string t in m.Tags) if (string.Equals(t, "Outil", StringComparison.OrdinalIgnoreCase)) has = true;
                if (!has) m.Tags.Add("Outil");
            }
            else a.Plat = "PC";
        }
        tagCache = null;
        SaveMeta(); Save(); Relayout();
        v["count"] = unc.Count.ToString();
        res.Add(BotSay("cat_done", v));
        BotGain(2f);
        return res;
    }

    string BotAgo(long ticks)
    {
        bool en = botLang == "en";
        if (ticks <= 0) return en ? "never" : "jamais";
        double h = (DateTime.UtcNow.Ticks - ticks) / (double)TimeSpan.TicksPerHour;
        if (h < 1) return en ? "less than an hour ago" : "il y a moins d'une heure";
        if (h < 24) return en ? (int)h + " h ago" : "il y a " + (int)h + " h";
        int d = (int)(h / 24);
        if (en) return d == 1 ? "yesterday" : d + " days ago";
        return d == 1 ? "hier" : "il y a " + d + " jours";
    }

    App BotFindApp(string[] toks)
    {
        App best = null;
        double bs = 0;
        foreach (var a in apps)
        {
            var lt = BNorm(a.Label).Split(' ');
            int n = 0, m = 0;
            foreach (string w in lt)
            {
                if (w.Length < 3 || BIsStop(w)) continue;
                n++;
                foreach (string u in toks) if (BTokSim(u, w) >= 0.9) { m++; break; }
            }
            if (n == 0 || m < n) continue;
            double s = n + (a.PlaySec > 0 ? 0.1 : 0);
            if (s > bs) { bs = s; best = a; }
        }
        return best;
    }

    List<App> BotHeaviest(int n)
    {
        var sc = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(perfFile))
                foreach (var l in File.ReadAllLines(perfFile))
                {
                    var p = l.Split('|');
                    double ram, cpu, o;
                    if (p.Length < 6 || !double.TryParse(p[4], out ram)) continue;
                    double.TryParse(p[5], out cpu);
                    double s = ram + cpu * 20.0;
                    if (!sc.TryGetValue(p[0], out o) || s > o) sc[p[0]] = s;
                }
        }
        catch { }
        var c = new List<App>();
        foreach (var a in apps)
        {
            if (a.Exe == null || !a.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || a.Runs > 0) continue;
            try { if (!File.Exists(a.Exe)) continue; } catch { continue; }
            c.Add(a);
        }
        c.Sort((x, y) =>
        {
            double sx, sy;
            sc.TryGetValue(x.Exe, out sx); sc.TryGetValue(y.Exe, out sy);
            int k = sy.CompareTo(sx);
            return k != 0 ? k : y.PlaySec.CompareTo(x.PlaySec);
        });
        if (c.Count > n) c.RemoveRange(n, c.Count - n);
        return c;
    }

    void BotLaunchQueue(List<App> l)
    {
        botLQ = l;
        if (botLT == null)
        {
            botLT = new Timer();
            botLT.Interval = 1500;
            botLT.Tick += delegate
            {
                if (botLQ.Count == 0) { botLT.Stop(); return; }
                var a = botLQ[0];
                botLQ.RemoveAt(0);
                botMuteLaunch++;
                try { Launch(a); } catch { }
                botMuteLaunch--;
            };
        }
        botLT.Start();
    }

    static readonly string[] BInsStrong = {
        "ntm", "ntmlp", "fdp", "slp", "pd", "tdc", "tg", "ftg", "vtff", "enc", "encule", "enculee", "connard", "connasse", "salope", "pute", "batard", "batarde",
        "ordure", "abruti", "abrutie", "imbecile", "cretin", "cretine", "debile", "idiot", "idiote", "stupide", "retarde", "fuck", "fucking", "bitch", "asshole",
        "moron", "jerk", "bastard", "scumbag", "dickhead" };
    static readonly string[] BInsWeak = {
        "nul", "nulle", "bete", "inutile", "pourri", "pourrie", "moche", "horrible", "merdique", "naze", "merde", "useless", "stupid", "dumb", "trash",
        "garbage", "worthless", "pathetic", "lame", "crap", "shit", "suck", "sucks", "hate", "deteste", "hais", "saoules", "saoule" };
    static readonly string[] BInsAddr = { "tu", "t", "te", "ta", "toi", "ton", "tes", "you", "your", "bot", "u", "ya" };

    static bool BTokIn(string[] list, string u)
    {
        foreach (string s in list) if (s == u || (s.Length >= 5 && u.Length >= 5 && BTokSim(u, s) >= 0.9)) return true;
        return false;
    }

    static bool BotIsInsult(string[] toks)
    {
        if (toks.Length == 0 || toks.Length > 14) return false;
        bool strong = false, weak = false, addr = false;
        foreach (string u in toks)
        {
            if (BTokIn(BInsStrong, u)) strong = true;
            else if (BTokIn(BInsWeak, u)) weak = true;
            if (Array.IndexOf(BInsAddr, u) >= 0) addr = true;
        }
        if (strong) return addr || toks.Length <= 4;
        if (weak) return addr || toks.Length <= 2;
        return false;
    }

    List<string> BotInsult(int rel)
    {
        var res = new List<string>();
        var v = BotVars();
        botRel = Math.Max(0f, botRel + rel * BotK);
        if (botCustom) { BotQuit(); return res; }
        int today = DayKey(DateTime.Now);
        if (botInsDay != today) { botInsDay = today; botIns = 0; }
        botIns++;
        if (botIns < 2)
        {
            string s = BotSay("insult", v);
            if (s != null) res.Add(s);
            return res;
        }
        botIns = 0;
        var heavy = BotHeaviest(5);
        var names = new List<string>();
        foreach (var a in heavy) names.Add(a.Label);
        v["count"] = heavy.Count.ToString();
        v["list"] = string.Join(", ", names.ToArray());
        string s2 = BotSay(heavy.Count > 0 ? "insult2" : "insult2_none", v);
        if (s2 != null) res.Add(s2);
        if (heavy.Count > 0) BotLaunchQueue(heavy);
        return res;
    }

    void BotQuit()
    {
        string old = botPack.Name;
        bool en = botLang == "en";
        botQueue.Clear();
        try { if (File.Exists(botPackFile)) File.Delete(botPackFile); } catch { }
        LoadBotPack();
        AddBotMsg(false, old + (en ? " left the chat" : " a quitté le chat"));
        string tk = BotSay("takeover", BotVars());
        if (tk != null) BotQueue(new List<string> { tk });
        Toast(old, en ? "left the chat" : "a quitté le chat");
        SaveBotState();
        Invalidate();
    }

    // ---- relation points from what the person does in the launcher (with or without the chat)
    void BotEvent(string kind, int n)
    {
        if (botRoom == null || botPack == null) return;
        if (botMuteLaunch > 0 && (kind == "play" || kind == "session")) return;
        int today = DayKey(DateTime.Now);
        if (botBonusDay != today) { botBonusDay = today; botBonusToday = 0; botCusToday = 0; botAddToday = 0; }
        float d = 0;
        string note = null;
        switch (kind)
        {
            case "add": if (botAddToday < 15) { d = 5f * Math.Min(n, 3); botAddToday += n; note = "add"; } break;
            case "ach": d = 8f * Math.Min(n, 3); note = "ach"; break;
            case "custom": if (botCusToday < 4) { d = 4f; botCusToday++; note = "custom"; } break;
            case "play": d = botPlayDay != today ? 5f : 2f; if (botPlayDay != today) note = "play"; botPlayDay = today; break;
            case "session": if (n >= 300) d = Math.Min(6f, n / 600f + 0.5f); break;
            case "use": d = 3f + 2f * Math.Min(n, 5); break;
        }
        botUseDay = today;
        d *= BotK;
        d = Math.Min(d, Math.Max(0f, 133f - botBonusToday));
        if (d > 0) { botBonusToday += d; botRel = Math.Min(100f, botRel + d); }
        if (note != null && d > 0 && botNotes.IndexOf(note, StringComparison.Ordinal) < 0)
            botNotes = botNotes.Length == 0 ? note : botNotes + "," + note;
        SaveBotState();
        if (note != null && tab == 2 && CurRoom() == botRoom && ContainsFocus)
        {
            var l = new List<string>();
            BotFlushNotes(l);
            BotQueue(l);
        }
        if (tab == 2) Invalidate();
    }

    void BotFlushNotes(List<string> outl)
    {
        if (string.IsNullOrEmpty(botNotes)) return;
        var v = BotVars();
        foreach (string k in botNotes.Split(','))
        {
            string s = BotSay("ev_" + k, v);
            if (s != null && outl.Count < 3) outl.Add(s);
        }
        botNotes = "";
    }

    List<string> BotActStats()
    {
        var res = new List<string>();
        var v = BotVars();
        long week = 0;
        var today = DateTime.Now.Date;
        for (int i = 0; i < 7; i++)
        {
            Dictionary<string, long> dm;
            if (dayLog.TryGetValue(DayKey(today.AddDays(-i)), out dm)) foreach (var kv in dm) week += kv.Value;
        }
        int cur, best;
        StreakInfo(out cur, out best);
        App top = null;
        foreach (var a in apps) if (top == null || a.PlaySec > top.PlaySec) top = a;
        v["total"] = BotHm((long)TotalSec());
        v["week"] = BotHm(week);
        v["streak"] = cur.ToString();
        v["count"] = apps.Count.ToString();
        v["game"] = top != null ? top.Label : "-";
        res.Add(BotSay("stats_say", v));
        return res;
    }

    List<string> BotActFav()
    {
        var res = new List<string>();
        var v = BotVars();
        App top = null;
        foreach (var a in apps) if (top == null || a.PlaySec > top.PlaySec) top = a;
        if (top == null || top.PlaySec < 60) { res.Add(BotSay("fav_none", v)); return res; }
        v["game"] = top.Label;
        v["hours"] = BotHm(top.PlaySec);
        res.Add(BotSay("fav_say", v));
        return res;
    }

    static string BotNameFrom(string text)
    {
        string s = (text ?? "").Trim().Trim('!', '?', '.', ',', ';', ':', ' ');
        if (s.Length < 2 || s.Length > 24) return null;
        var m = System.Text.RegularExpressions.Regex.Match(s, @"(?i)^(?:moi\s+)?(?:c['’ ]?est|je suis|ici|i am|i['’]m|im|it['’]s|mon (?:pseudo|nom) (?:est|c'est))\s+(\p{L}[\p{L}\p{N}_\-\.]{1,23})$");
        if (m.Success) return m.Groups[1].Value;
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[\p{L}\p{N}_\-\.']{2,24}$")) return s;
        if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[\p{L}\p{N}_\-\.']{2,12} [\p{L}\p{N}_\-\.']{2,11}$")) return s;
        return null;
    }

    List<string> BotActName(string text)
    {
        var res = new List<string>();
        var m = System.Text.RegularExpressions.Regex.Match(text ?? "",
            @"(?i)(?:m'appelle|m’appelle|m appelle|moi c'est|moi c est|appelle[- ]moi|prenom est|prénom est|call me|my name is|name is|i am called)\s+([\p{L}][\p{L}'\-]{1,18})");
        var v = BotVars();
        if (m.Success)
        {
            string n = m.Groups[1].Value;
            n = char.ToUpperInvariant(n[0]) + n.Substring(1);
            botUser = n;
            SaveBotState();
            v["name"] = n;
            res.Add(BotSay("name_set", v));
            BotGain(1f);
        }
        else { res.Add(BotSay("name_ask", v)); botPending = "name"; botNameTry = 0; }
        return res;
    }

    // ---------------- pack import ----------------

    // ---------------- performance comparison (opened from the bot chat) ----------------
    const string PerfTok = "\u0002PERF";
    App perfA, perfB;
    PerfInfo perfIA, perfIB;
    int perfPick;
    Rectangle rPerfCancel;
    List<KeyValuePair<Rectangle, int>> perfHits = new List<KeyValuePair<Rectangle, int>>();

    PerfInfo BotPerfOf(App a)
    {
        var pi = new PerfInfo();
        int ng = 0;
        double gs = 0;
        try
        {
            string ex = (a.Exe ?? "").Replace('|', ' ');
            if (File.Exists(perfFile))
                foreach (var l in File.ReadAllLines(perfFile))
                {
                    var p = l.Split('|');
                    double ram, pk, cpu, gpu;
                    if (p.Length < 7 || !string.Equals(p[0], ex, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!double.TryParse(p[3], out ram) || !double.TryParse(p[4], out pk)) continue;
                    double.TryParse(p[5], out cpu);
                    pi.N++; pi.Ram += ram; pi.Cpu += cpu;
                    if (pk > pi.Peak) pi.Peak = pk;
                    if (double.TryParse(p[6], out gpu)) { gs += gpu; ng++; }
                }
        }
        catch { }
        if (pi.N > 0) { pi.Ram /= pi.N; pi.Cpu /= pi.N; if (ng > 0) pi.Gpu = gs / ng; }
        return pi;
    }

    int PerfH(bool name)
    {
        int h = 8 + (name ? 16 : 0) + 22 + 44 + 12;
        h += (perfA != null && perfB != null) ? 4 * 24 + 8 + 46 : 22;
        return h + 8;
    }

    static void PCmp(double a, double b, ref int sa, ref int sb)
    {
        if (a < 0 || b < 0) return;
        if (a < b * 0.95) sa++; else if (b < a * 0.95) sb++;
    }

    string PerfVerdict()
    {
        bool en = botLang == "en";
        if (perfA == null || perfB == null || perfIA == null || perfIB == null) return "";
        if (perfIA.N == 0 || perfIB.N == 0)
        {
            string miss = perfIA.N == 0 ? perfA.Label : perfB.Label;
            if (perfIA.N == 0 && perfIB.N == 0) miss = perfA.Label + (en ? " and " : " et ") + perfB.Label;
            return en ? "No measurement yet for " + miss + ": launch it from PLauncher with Performance tracking enabled, then compare again."
                      : "Pas encore de mesure pour " + miss + " : lance-le depuis PLauncher avec le suivi des performances activé, puis recompare.";
        }
        int sa = 0, sb = 0;
        PCmp(perfIA.Ram, perfIB.Ram, ref sa, ref sb);
        PCmp(perfIA.Cpu, perfIB.Cpu, ref sa, ref sb);
        PCmp(perfIA.Gpu, perfIB.Gpu, ref sa, ref sb);
        string detail = " (RAM : " + Mb(perfIA.Ram) + " / " + Mb(perfIB.Ram) + ", CPU : " + (int)perfIA.Cpu + " % / " + (int)perfIB.Cpu + " %)";
        if (sa == sb) return en ? "Both games consume about the same." + detail : "Les deux jeux consomment à peu près autant." + detail;
        string lo = sa > sb ? perfA.Label : perfB.Label, hi = sa > sb ? perfB.Label : perfA.Label;
        return en ? lo + " is lighter: it consumes less than " + hi + "." + detail : lo + " est plus léger : il consomme moins que " + hi + "." + detail;
    }

    void PerfPick(int slot)
    {
        perfPick = slot;
        SetTab(1);
        Invalidate();
    }

    void PerfCancel()
    {
        perfPick = 0;
        SetTab(2);
        chatDirty = true; chatStick = true;
        Invalidate();
    }

    void PerfPickClick(Point pt)
    {
        if (rPerfCancel.Contains(pt)) { PerfCancel(); return; }
        var a = HitApp(pt);
        if (a == null) return;
        if ((perfPick == 1 && a == perfB) || (perfPick == 2 && a == perfA)) { Toast("Même jeu", "Choisis un jeu différent"); return; }
        if (perfPick == 1) perfA = a; else perfB = a;
        perfPick = 0;
        SetTab(2);
        chatDirty = true; chatStick = true;
        if (perfA != null && perfB != null)
        {
            perfIA = BotPerfOf(perfA); perfIB = BotPerfOf(perfB);
            BotQueue(new List<string> { PerfVerdict() });
        }
        Invalidate();
    }

    void DrawPerfPick(Graphics g)
    {
        if (perfPick == 0) { rPerfCancel = Rectangle.Empty; return; }
        int topH = Math.Max(navH, rMenu.Bottom);
        using (var b = new SolidBrush(Color.FromArgb(175, 0, 0, 0)))
        {
            g.FillRectangle(b, 0, 0, VW, topH);
            if (rSide.Width > 0) g.FillRectangle(b, rSide);
        }
        var bn = new Rectangle(Math.Max(10, VW / 2 - 260), topH + 12, Math.Min(520, VW - 20), 48);
        using (var p = RA(bn, 10))
        {
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p);
        }
        Txt(g, "Comparaison : clique sur le jeu " + perfPick, fB, Gold, new RectangleF(bn.X + 14, bn.Y + 6, bn.Width - 120, 20), sfLM);
        Txt(g, "Le reste de l'interface est bloqué. Échap pour annuler.", fS, cSub, new RectangleF(bn.X + 14, bn.Y + 26, bn.Width - 120, 16), sfLM);
        rPerfCancel = new Rectangle(bn.Right - 96, bn.Y + 10, 84, 28);
        using (var p = RA(rPerfCancel, 6)) using (var b = new SolidBrush(Mix(cBar, tint, 0.12f))) g.FillPath(b, p);
        Txt(g, "Annuler", fN, cText, rPerfCancel, sfCM);
    }

    void DrawPerfCard(Graphics g, int bx, int ty, ChatItem it)
    {
        bool en = botLang == "en";
        int w = it.W - 20;
        Txt(g, en ? "Compare consumption" : "Comparer la consommation", fB, Gold, new RectangleF(bx + 10, ty, w, 20), sfLM);
        int by = ty + 24, bw2 = (w - 8) / 2;
        for (int k = 0; k < 2; k++)
        {
            var ap = k == 0 ? perfA : perfB;
            var rb = new Rectangle(bx + 10 + k * (bw2 + 8), by, bw2, 38);
            using (var p = RA(rb, 8))
            {
                using (var b = new SolidBrush(ap != null ? Color.FromArgb(46, Gold) : Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
                using (var pen = new Pen(Gold, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, ap != null ? ap.Label : (en ? "Game " : "Jeu ") + (k + 1) + (en ? ": choose" : " : choisir"), fN, cText, rb, sfCM);
            perfHits.Add(new KeyValuePair<Rectangle, int>(rb, k + 1));
        }
        int ry = by + 46;
        if (perfA == null || perfB == null || perfIA == null || perfIB == null)
        {
            Txt(g, en ? "Click each bubble to pick a game from your library." : "Clique sur chaque bulle pour choisir un jeu de ta bibliothèque.", fS, cSub, new RectangleF(bx + 10, ry, w, 18), sfLM);
            return;
        }
        string[] lab = en ? new[] { "Average RAM", "RAM peak", "Average CPU", "Average GPU" } : new[] { "RAM moyenne", "Pic de RAM", "CPU moyen", "GPU moyen" };
        double[] va = { perfIA.Ram, perfIA.Peak, perfIA.Cpu, perfIA.Gpu }, vb = { perfIB.Ram, perfIB.Peak, perfIB.Cpu, perfIB.Gpu };
        for (int k = 0; k < 4; k++)
        {
            bool ok = perfIA.N > 0 && perfIB.N > 0 && va[k] >= 0 && vb[k] >= 0;
            string sa = perfIA.N > 0 && va[k] >= 0 ? (k < 2 ? Mb(va[k]) : (int)va[k] + " %") : "-";
            string sb = perfIB.N > 0 && vb[k] >= 0 ? (k < 2 ? Mb(vb[k]) : (int)vb[k] + " %") : "-";
            Color green = Color.FromArgb(80, 200, 120);
            Color ca = ok && va[k] < vb[k] * 0.95 ? green : cText, cb = ok && vb[k] < va[k] * 0.95 ? green : cText;
            Txt(g, sa, fN, ca, new RectangleF(bx + 10, ry, w / 3, 22), sfLM);
            Txt(g, lab[k], fS, cSub, new RectangleF(bx + 10, ry, w, 22), sfCM);
            Txt(g, sb, fN, cb, new RectangleF(bx + 10 + w - w / 3, ry, w / 3, 22), sfRM);
            ry += 24;
        }
        Txt(g, PerfVerdict(), fS, cText, new RectangleF(bx + 10, ry + 6, w, 44), sfLW);
    }

    static bool IsBotPack(string f)
    {
        return string.Equals(Path.GetExtension(f), ".plbot", StringComparison.OrdinalIgnoreCase);
    }

    void BotImport(string f)
    {
        try
        {
            var fi = new FileInfo(f);
            if (fi.Length > 10L * 1024 * 1024) { Toast("Bot refusé", "Fichier trop gros (10 Mo max)"); return; }
            string txt = File.ReadAllText(f, Encoding.UTF8);
            var pk = BotParse(txt);
            if (pk.By.Count == 0) { Toast("Bot refusé", "Fichier .plbot vide ou invalide"); return; }
            Directory.CreateDirectory(dir);
            File.WriteAllText(botPackFile, txt, Encoding.UTF8);
            botCustom = true;
            botPack = pk;
            botQueue.Clear();
            if (botRoom != null)
            {
                botRoom.Label = pk.Name;
                foreach (var m in botRoom.Msgs) if (m.Cid == "bot") m.Name = pk.Name;
                chatDirty = true;
            }
            Toast("Nouveau bot", pk.Name + " est prêt dans l'onglet Messages");
            string w = BotSay("welcome", BotVars());
            if (w != null) BotQueue(new List<string> { w });
            Invalidate();
        }
        catch { Toast("Bot refusé", "Lecture impossible"); }
    }

    void BotResetPack()
    {
        try { if (File.Exists(botPackFile)) File.Delete(botPackFile); } catch { }
        LoadBotPack();
        if (botRoom != null)
        {
            foreach (var m in botRoom.Msgs) if (m.Cid == "bot") m.Name = botPack.Name;
            chatDirty = true;
        }
        Toast("Bot par défaut", botPack.Name + " est de retour");
        Invalidate();
    }

    // ---------------- drawing ----------------
    void DrawBotAv(Graphics g, Rectangle r)
    {
        if (botPack == null) return;
        using (var b = new SolidBrush(botPack.Col)) g.FillEllipse(b, r);
        Font f = r.Width >= 36 ? fT : fB;
        Txt(g, botPack.Mark, f, Color.FromArgb(40, 30, 0), r, sfCM);
    }

    void DrawBotBar(Graphics g)
    {
        if (rBotBar.IsEmpty || botPack == null) return;
        bool hot = btnHover == 21 || (tab == 2 && CurRoom() == botRoom);
        var av = new Rectangle(rBotBar.X, rBotBar.Y + (rBotBar.Height - 28) / 2, 28, 28);
        DrawBotAv(g, av);
        int tx = av.Right + 8, tw = rBotBar.Right - tx;
        Txt(g, botPack.Name + "  ·  " + BotLevel(), fS, hot ? cText : cSub, new RectangleF(tx, rBotBar.Y + 1, tw, 16), sfLM);
        var tr = new Rectangle(tx, rBotBar.Y + 21, tw, 6);
        using (var p = RA(tr, 3)) using (var b = new SolidBrush(Mix(cBar, tint, 0.2f))) g.FillPath(b, p);
        int fw = Math.Max(6, (int)(tw * botRel / 100f));
        using (var p = RA(new Rectangle(tx, tr.Y, fw, 6), 3)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
    }

    void DrawBotRelBar(Graphics g, Rectangle tr)
    {
        Txt(g, "Relation : " + BotLevel(), fS, Gold, new RectangleF(tr.X, tr.Y - 18, tr.Width, 16), sfRM);
        using (var p = RA(tr, 4)) using (var b = new SolidBrush(Mix(cBar, tint, 0.2f))) g.FillPath(b, p);
        using (var p = RA(new Rectangle(tr.X, tr.Y, Math.Max(8, (int)(tr.Width * botRel / 100f)), tr.Height), 4)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
    }

    void DrawBotSide(Graphics g, Rectangle S)
    {
        int pad = 16, y = S.Y + 18;
        int reserve = UpdShown() ? 112 : 12;
        DrawBotAv(g, new Rectangle(S.X + pad, y, 56, 56));
        Txt(g, botPack.Name, fT, cText, new RectangleF(S.X + pad + 66, y + 4, S.Width - pad * 2 - 66, 26), sfLM);
        Txt(g, "Assistant local  ·  hors ligne", fS, cSub, new RectangleF(S.X + pad + 66, y + 32, S.Width - pad * 2 - 66, 18), sfLM);
        y += 74;
        Txt(g, "Relation : " + BotLevel(), fB, Gold, new RectangleF(S.X + pad, y, S.Width - pad * 2, 18), sfLM);
        Txt(g, ((int)(botRel * 0.3f)) + " / 30", fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 18), sfRM);
        y += 24;
        var tr = new Rectangle(S.X + pad, y, S.Width - pad * 2, 10);
        using (var p = RA(tr, 5)) using (var b = new SolidBrush(Mix(cBar, tint, 0.2f))) g.FillPath(b, p);
        using (var p = RA(new Rectangle(tr.X, tr.Y, Math.Max(10, (int)(tr.Width * botRel / 100f)), 10), 5)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
        y += 18;
        Txt(g, "Discuter, ajouter des jeux, débloquer des succès, personnaliser PLauncher et jouer depuis PLauncher le rapprochent de toi. Sans nouvelles pendant plusieurs jours, la relation baisse doucement.", fS, cSub,
            new RectangleF(S.X + pad, y, S.Width - pad * 2, 64), sfLW);
        y += 72;
        Txt(g, "Déblocages", fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 16), sfLM);
        y += 20;
        Txt(g, (botColorUnlocked ? "✓  " : "✗  ") + "Couleurs de l'overlay Input", fN, botColorUnlocked ? Color.FromArgb(80, 200, 120) : cSub,
            new RectangleF(S.X + pad, y, S.Width - pad * 2, 22), sfLM);
        y += 34;
        Txt(g, "Demande-lui", fS, cSub, new RectangleF(S.X + pad, y, S.Width - pad * 2, 16), sfLM);
        y += 20;
        string[] sug = { "À quoi tu sers ?", "Recommande-moi un jeu", "Range ma bibliothèque", "Classe mes logiciels", "Performances", "Mes stats" };
        int limitY = S.Bottom - reserve - 100;
        foreach (string s in sug)
        {
            if (y + 30 > limitY) break;
            var r = new Rectangle(S.X + pad, y, S.Width - pad * 2, 28);
            using (var p = RA(r, 6))
            {
                using (var b = new SolidBrush(Mix(cBar, tint, 0.1f))) g.FillPath(b, p);
                using (var pen = new Pen(Mix(cBar, tint, 0.3f), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, s, fS, cText, r, sfCM);
            botHits.Add(new KeyValuePair<Rectangle, string>(r, s));
            y += 34;
        }
        rBotClear = new Rectangle(S.X + pad, S.Bottom - reserve - 40, S.Width - pad * 2, 34);
        using (var p = RA(rBotClear, 4))
        {
            using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, "Vider la discussion", fB, cText, rBotClear, sfCM);
        if (botCustom)
        {
            rBotReset = new Rectangle(S.X + pad, rBotClear.Y - 40, S.Width - pad * 2, 34);
            using (var p = RA(rBotReset, 4))
            {
                using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
                using (var pen = new Pen(Gold, 1f)) g.DrawPath(pen, p);
            }
            Txt(g, "Revenir au bot par défaut", fB, cText, rBotReset, sfCM);
        }
        Txt(g, botCustom ? "Bot personnalisé actif." : "Glisse un fichier .plbot dans la fenêtre pour changer de bot.", fS, cSub,
            new RectangleF(S.X + pad, (botCustom ? rBotReset.Y : rBotClear.Y) - 34, S.Width - pad * 2, 30), sfLW);
    }

    bool BotHot(Point pt)
    {
        if (CurRoom() != botRoom || botRoom == null) return false;
        foreach (var kv in botHits) if (kv.Key.Contains(pt)) return true;
        foreach (var kv in perfHits) if (kv.Key.Contains(pt)) return true;
        return rBotClear.Contains(pt) || rBotReset.Contains(pt);
    }

    bool BotClick(Point pt)
    {
        if (CurRoom() != botRoom || botRoom == null) return false;
        foreach (var kv in perfHits) if (kv.Key.Contains(pt)) { PerfPick(kv.Value); return true; }
        foreach (var kv in botHits) if (kv.Key.Contains(pt)) { BotInput(kv.Value); return true; }
        if (rBotClear.Contains(pt))
        {
            botRoom.Msgs.Clear(); botQueue.Clear(); botPending = null; chatDirty = true;
            SaveBotLog(); SaveBotState(); Invalidate();
            return true;
        }
        if (rBotReset.Contains(pt)) { BotResetPack(); return true; }
        return false;
    }

    // ---------------- input overlay colours (unlocked by the bot) ----------------
    int ovColOn, ovColOff;
    static readonly Color[] OvOnCols =
    {
        Color.FromArgb(222, 182, 72), Color.FromArgb(226, 90, 90), Color.FromArgb(224, 110, 170), Color.FromArgb(160, 110, 230), Color.FromArgb(80, 140, 230),
        Color.FromArgb(70, 200, 210), Color.FromArgb(90, 200, 120), Color.FromArgb(170, 220, 70), Color.FromArgb(240, 140, 60), Color.FromArgb(235, 235, 240)
    };
    static readonly Color[][] OvOffCols =
    {
        new Color[] { Color.FromArgb(46, 49, 61), Color.FromArgb(30, 32, 41), Color.FromArgb(72, 76, 92), Color.FromArgb(176, 180, 196) },
        new Color[] { Color.FromArgb(24, 24, 28), Color.FromArgb(12, 12, 15), Color.FromArgb(52, 52, 60), Color.FromArgb(150, 150, 160) },
        new Color[] { Color.FromArgb(36, 44, 70), Color.FromArgb(20, 26, 46), Color.FromArgb(64, 76, 112), Color.FromArgb(170, 184, 220) },
        new Color[] { Color.FromArgb(96, 100, 114), Color.FromArgb(66, 69, 80), Color.FromArgb(130, 134, 150), Color.FromArgb(235, 236, 242) }
    };

    void ApplyOvColors()
    {
        ovColOn = Math.Max(0, Math.Min(OvOnCols.Length - 1, ovColOn));
        ovColOff = Math.Max(0, Math.Min(OvOffCols.Length - 1, ovColOff));
        Color on = OvOnCols[ovColOn];
        var off = OvOffCols[ovColOff];
        double lum = 0.299 * on.R + 0.587 * on.G + 0.114 * on.B;
        bKeyOn = new SolidBrush(on);
        bTxtOn = new SolidBrush(lum > 150 ? Color.FromArgb(40, 30, 0) : Color.White);
        bKeyOff = new SolidBrush(off[0]);
        bBody = new SolidBrush(off[1]);
        bTxtOff = new SolidBrush(off[3]);
        pKeyEdge = new Pen(off[2], 1f);
    }

    void InpColors(Graphics g, ref int y, int x0, int maxX, string title, Color[] cols, int baseCmd, int cur)
    {
        Txt(g, title, fS, cSub, new RectangleF(x0, y, maxX - x0, 16), sfLM);
        y += 22;
        int x = x0;
        for (int i = 0; i < cols.Length; i++)
        {
            if (x + 26 > maxX && x > x0) { x = x0; y += 32; }
            var r = new Rectangle(x, y, 26, 26);
            using (var b = new SolidBrush(cols[i])) g.FillEllipse(b, r);
            if (i == cur) using (var pen = new Pen(Color.White, 2.2f)) g.DrawEllipse(pen, r.X - 3, r.Y - 3, r.Width + 5, r.Height + 5);
            inpHits.Add(new KeyValuePair<Rectangle, int>(r, baseCmd + i));
            x += 34;
        }
        y += 40;
    }

    static readonly string BotDefaultPack = @"# ============================================================================
#  PACK DE BOT PLauncher (.plbot)  -  glisse ce fichier dans la fenetre de PLauncher
#  pour remplacer l'assistant. Fichier texte simple, tu peux le modifier.
#
#  @name Nom          nom du bot          @mark X   lettre/symbole de l'avatar
#  @color R,G,B       couleur de l'avatar
#  [intention]        une intention = un sujet de conversation
#  t: a | b | c       phrases qui declenchent l'intention (fautes tolerees, FR/EN melanges)
#  fr: texte          reponse en francais (plusieurs lignes fr: = reponse au hasard)
#  en: text           reponse en anglais
#  fr[40]: texte      reponse reservee a une relation >= 40 (la plus haute disponible est choisie)
#  rel: 2             ajoute/retire de la relation (max +10 par jour)
#  minrel: 30         relation minimale pour que le bot reponde a ca
#  do: action         actions : unlockcolor recommend organize categorize confirm cancel
#                     stats favgame setname time help
#  Variables : {name} {bot} {level} {daypart} {game} {hours} {count} {list} {time} {date}
#              {week} {streak} {total} {today}
#  Intentions sans t: = textes internes (welcome, return, fallback, rec_ok, ...)
# ============================================================================
@name Plume
@mark P
@color 222,182,72

[welcome]
fr: Salut ! Moi c'est {bot}, l'assistant de ton PLauncher. Comment tu t'appelles ?
fr: Hello ! Je suis {bot}, je vis dans ton PLauncher. Et toi, c'est quoi ton prenom ?
en: Hi! I am {bot}, the assistant living in your PLauncher. What is your name?

[return]
fr: {daypart} {name} ! Content de te revoir.
fr[30]: {daypart} {name} ! Alors, quoi de beau aujourd'hui ?
fr[60]: {daypart} {name} ! Ca faisait longtemps, tu m'as manque !
fr[85]: {daypart} {name}, mon joueur prefere ! On fait quoi aujourd'hui ?
en: {daypart} {name}! Good to see you again.
en[30]: {daypart} {name}! So, what is up today?
en[60]: {daypart} {name}! It has been a while, I missed you!
en[85]: {daypart} {name}, my favourite player! What are we doing today?

[greet]
t: salut | bonjour | bonsoir | coucou | yo | hey | hello | hi | slt | cc | wesh | hola | good morning | good evening
fr: Salut {name} !
fr: Hey {name}, ca va ?
fr[30]: Coucou {name} ! Content de te parler.
fr[60]: Hey {name} ! Toujours un plaisir.
en: Hello {name}!
en: Hey {name}, how are you?
en[30]: Hi {name}! Nice to talk to you.
en[60]: Hey {name}! Always a pleasure.
rel: 1
t: bonjour a toi | salut toi | hey toi | yo yo | re bonjour | coucou toi | heya | howdy | hiya | salutations | bien le bonjour | hello there | hey there | bonjour bonjour
fr: Bonjour {name} ! Prêt pour une bonne session ?
en: Hello {name}! Ready for a good session?

[bye]
t: au revoir | a plus | a bientot | a demain | salut a plus | bye | goodbye | see you | see ya | ciao | je m en vais | je vais y aller
fr: A plus {name} !
fr[40]: A bientot {name}, joue bien !
fr[70]: Reviens vite, je t'attends ici !
en: See you {name}!
en[40]: See you soon {name}, have fun!
en[70]: Come back soon, I will be here!
rel: 1
t: bonne soiree | bonne journee | bonne continuation | a la prochaine | a tout a l heure | je file | je te laisse | je dois y aller | i have to go | gotta go | got to go | take care | see you later | talk later | later | catch you later | peace
fr: À bientôt {name}, prends soin de toi !
en: See you soon {name}, take care!

[goodnight]
t: bonne nuit | je vais dormir | je vais me coucher | good night | going to sleep | i am going to bed
fr: Bonne nuit {name} ! Dors bien.
fr[50]: Bonne nuit {name}, fais de beaux reves. A demain !
en: Good night {name}! Sleep well.
en[50]: Good night {name}, sweet dreams. See you tomorrow!
rel: 1
t: dodo | bonne nuit a toi | je me couche | je vais au lit | au dodo | nighty night | sleep well | nite | night night | going to bed | time for bed | i am off to bed
fr: Fais de beaux rêves {name}, à demain !
en: Sweet dreams {name}, see you tomorrow!

[howareyou]
t: ca va | comment ca va | comment vas tu | comment tu vas | tu vas bien | la forme | how are you | how is it going | whats up | how do you do
fr: Ca va bien, merci ! Je tourne tranquillement dans ton launcher. Et toi ?
fr[40]: Super maintenant que tu es la ! Et toi, ca va ?
en: I am fine, thanks! Just running quietly in your launcher. And you?
en[40]: Great now that you are here! How about you?
rel: 1
t: tu vas bien | ca roule | tu te sens comment | t es en forme | comment tu te sens | how are you doing | how do you feel | how have you been | you good | all good with you | et toi ca va | ca va et toi | comment allez vous | tout va bien pour toi
fr: Tout va bien ici, tout est rangé dans ta bibliothèque ! Et toi, comment tu te sens ?
en: All good here, everything's tidy in your library! And you, how are you feeling?

[imfine]
t: ca va bien | je vais bien | tres bien | super | en forme | im fine | i am fine | i am good | im good | all good | great | not bad | pas mal
fr: Content de l'entendre !
fr[40]: Ca me fait plaisir {name}, on va passer une bonne journee alors.
en: Glad to hear it!
en[40]: That makes me happy {name}, we will have a good day then.
rel: 1
t: ca va nickel | tout va bien | impeccable | nickel | au top | je vais super bien | i feel great | feeling good | doing great | doing well | pretty good | i am okay | im ok | ca va tranquille | tranquille
fr: Super ! Ça se fête avec un bon jeu, non ?
en: Great! That calls for a good game, doesn't it?

[imbad]
t: ca va mal | je vais mal | pas bien | triste | fatigue | je suis fatigue | je suis triste | pas la forme | im tired | i am tired | im sad | i am sad | bad day | not good | mauvaise journee
fr: Oh... Courage {name}. Une petite pause, un verre d'eau, puis peut-etre un jeu tranquille ?
fr[50]: Je suis la {name}. Si tu veux je te trouve un jeu tranquille pour te changer les idees.
en: Oh... Hang in there {name}. A short break, some water, maybe a chill game afterwards?
en[50]: I am here {name}. If you want I can find a calm game to clear your mind.
rel: 1
t: je me sens mal | j ai le moral a zero | pas top | bof | ca va pas | j ai le cafard | je deprime | i feel bad | feeling down | im down | not great | rough day | i feel sad | i am upset | pas en forme | un peu triste
fr: Je suis désolé que ça ne va pas. Tu veux qu'on parle, ou que je te propose un jeu pour te changer les idées ?
en: I'm sorry you're not okay. Want to talk, or shall I suggest a game to take your mind off it?

[thanks]
t: merci | merci beaucoup | thx | thanks | thank you | cimer | mrc
fr: Avec plaisir !
fr[40]: De rien {name}, c'est pour ca que je suis la.
en: You are welcome!
en[40]: Anytime {name}, that is what I am here for.
rel: 1
t: merci bien | grand merci | mille mercis | merci a toi | thanks a lot | thank you so much | many thanks | much appreciated | appreciate it | thanks bot | merci le bot | c est gentil | gentil de ta part
fr: Avec joie, {name} !
en: With joy, {name}!

[compliment]
t: bravo | bien joue | tu es genial | tu es super | t es cool | tu es gentil | tu es sympa | good bot | good job | well done | you are great | you are awesome | you are nice | love you bot | bon bot
fr: Oh, merci, tu vas me faire rougir !
fr[50]: Tu es adorable {name}, ca me fait vraiment plaisir.
en: Aww, thanks, you will make me blush!
en[50]: You are lovely {name}, that really makes me happy.
rel: 2
t: tu geres | t es fort | tu es fort | tu es utile | tu es incroyable | tu es intelligent | tu es drole | j adore ton style | you rock | you are smart | you are funny | you are useful | you are the best | great job | nice one | impressive | tu es top | tu es le meilleur | t es le meilleur | bien vu
fr: C'est gentil, tu me fais plaisir !
en: That's kind, you're making me happy!

[insult]
rel: -3
t: ntm | nique ta mere | slp | salope | pd | fdp | fils de pute | ntmlp | tdc | tete de con | sale con | va te faire foutre | casse toi | gros con | ducon | enfoire | batard | encule | tu pues | ferme ta bouche | gtfo | stfu | screw you | piss off | dickhead | scum | putain de bot | nul | tu es nul | t es nul | tu es nulle | nulle | idiot | idiote | stupide | bete | debile | con | connard | connasse | abruti | imbecile | cretin | ta gueule | tg | ferme ta gueule | je te deteste | je te hais | tu me saoules | tu sers a rien | tu es inutile | t es inutile | tu es merdique | tu es naze | t es naze | naze | pourri | tu es pourri | tu es horrible | tu es moche | merde | you suck | stupid | useless | dumb | moron | jerk | fuck you | fuck off | bitch | asshole | i hate you | you are bad | you are trash | you are garbage | worthless | pathetic | lame bot | stupid bot | dumb bot | trash bot | go to hell | you are an idiot | you are stupid | you are dumb | you are useless
fr: Je ne jouerais pas à ces jeux à ta place... Fais attention à ce que tu dis, ou je m'en occupe.
en: I wouldn't play these games in your place... Watch what you say, or I'll deal with it.

[love]
t: je t aime | i love you | tu es mon ami | tu es mon meilleur ami | on est amis | are we friends | you are my friend | be my friend | tu es mon pote
fr: Oh ! Euh... merci, c'est gentil.
fr[40]: On est potes, {name}. Ca me touche beaucoup.
fr[75]: Moi aussi je t'apprecie enormement, {name}. Tu es mon joueur favori.
en: Oh! Um... thanks, that is kind.
en[40]: We are buddies, {name}. That touches me.
en[75]: I really like you too, {name}. You are my favourite player.
rel: 2
t: je t adore | je t apprecie | tu es mon meilleur pote | mon meilleur ami | je tiens a toi | tu me plais | i like you | i adore you | you are my best friend | you mean a lot to me | i appreciate you | love you | luv u | tu es adorable
fr: Tu es adorable {name}. Je suis content de t'accompagner.
en: You're lovely {name}. I'm happy to keep you company.

[whoareyou]
t: qui es tu | tu es qui | tu t appelles comment | c est quoi ton nom | ton nom | who are you | what is your name | your name
fr: Je suis {bot}, un petit assistant qui vit dans ton PLauncher. Je ne suis pas connecte a internet : tout ce que je sais vient de ta bibliotheque.
fr[40]: Je suis {bot}, ton assistant local. Je connais ta bibliotheque, tes heures de jeu, et je commence a bien te connaitre.
en: I am {bot}, a small assistant living in your PLauncher. I am not online: everything I know comes from your library.
en[40]: I am {bot}, your local assistant. I know your library, your play time, and I am getting to know you.
rel: 1
t: presente toi | presentation | tu es qui exactement | c est quoi ton prenom | introduce yourself | tell me about yourself | who is this | qui est la | what should i call you | comment je t appelle | tu te nommes comment | ton prenom
fr: Je m'appelle {bot} ! Je ne suis qu'un petit programme local, mais j'aime bien discuter avec toi.
en: My name is {bot}! I'm just a small local program, but I like chatting with you.

[purpose]
t: a quoi tu sers | tu sers a quoi | a quoi ca sert | ca sert a quoi | tu fais quoi | que sais tu faire | qu est ce que tu peux faire | tu peux faire quoi | ton utilite | pourquoi tu es la | what are you for | what do you do | what can you do | what is your purpose | why are you here | what is this for
fr: Bonne question ! Je peux discuter avec toi, te recommander des jeux que tu joues peu, te prevenir quand tu joues beaucoup, ranger ta bibliotheque et classer les logiciels sans categorie. Plus on discute, plus on devient proches !
en: Good question! I can chat with you, recommend games you rarely play, warn you when you play a lot, tidy your library and sort the software without a category. The more we talk, the closer we get!
do: unlockcolor
rel: 2
t: a quoi tu peux servir | tu peux m aider | peux tu m aider | quel est ton role | ton role | what is your purpose | what is your role | can you help me | what are you good for | why do you exist | what are you here for | how can you help
fr: Je suis là pour te tenir compagnie, te conseiller des jeux et t'aider à ranger ta bibliothèque. Et si tu me poses la question, je te débloque aussi un petit cadeau !
en: I'm here to keep you company, suggest games and help tidy your library. And since you ask, I'll unlock a small gift for you too!

[unlock_color_done]
fr: Tiens, pour avoir pose la question je te debloque un cadeau : tu peux maintenant choisir les couleurs de l'overlay input (clavier, souris, manette) dans l'onglet Input !
en: Since you asked, here is a gift: you can now pick the colours of the input overlay (keyboard, mouse, gamepad) in the Input tab!

[unlock_color_already]
fr: Et rappelle-toi : les couleurs de l'overlay input sont deja debloquees, direction l'onglet Input.
en: And remember: the input overlay colours are already unlocked, check the Input tab.

[colors]
t: couleur overlay | couleurs de l overlay | changer la couleur | changer les couleurs | personnaliser l overlay | overlay color | change the colour | change the color | customize overlay | customise the overlay
fr: Les couleurs de l'overlay se changent dans l'onglet Input, des que je t'ai explique a quoi je sers. Demande-moi : a quoi tu sers ?
en: The overlay colours are changed in the Input tab, once I have explained what I am for. Ask me: what are you for?

[help]
t: aide | help | commandes | quoi te demander | que puis je te demander | what can i ask | what can i ask you | menu | idees | ideas
fr: Tu peux me demander : a quoi je sers, un jeu a lancer, de ranger ta bibliotheque, de classer tes logiciels, tes stats, ton jeu prefere, l'heure, ou juste discuter.
en: You can ask me: what I am for, a game to play, to tidy your library, to sort your software, your stats, your favourite game, the time, or just chat.
do: help
t: j ai besoin d aide | besoin d aide | tu peux faire quoi d autre | autres commandes | liste des commandes | what else can you do | list commands | show commands | i need help | need help | aide moi | help me | que faire | comment ca marche | how does it work | how do you work | comment tu fonctionnes
fr: Essaie par exemple : recommande-moi un jeu, combien d'heures sur <jeu>, lance <jeu>, mes stats, range ma bibliothèque, classe mes logiciels, mon dernier jeu, mes succès, performances.
en: Try for example: recommend me a game, hours on <game>, launch <game>, my stats, tidy my library, sort my software, my last game, my achievements, performances.

[help_list]
fr: Astuce : glisse un fichier .plbot dans la fenetre pour changer de bot.
en: Tip: drop a .plbot file in the window to change the bot.

[mod]
t: comment te modifier | changer de bot | autre bot | modifier le bot | mod bot | plbot | how to mod you | change the bot | other bot | custom bot
fr: Glisse simplement un fichier .plbot dans la fenetre de PLauncher : il remplace mes reponses. Un fichier d'exemple avec toutes les regles est fourni avec le launcher.
en: Just drop a .plbot file in the PLauncher window: it replaces my answers. An example file with all the rules comes with the launcher.
t: comment changer ta personnalite | autre personnalite | tu peux changer | changer ta voix | comment te personnaliser | how do i change your personality | change your personality | custom personality | install a bot | installer un bot | fichier plbot | comment ajouter un bot | how to add a bot | bot pack | pack de bot

[laugh]
t: mdr | lol | haha | hihi | ptdr | xd | hahaha | lmao
fr: Haha !
fr[40]: Haha, content de te faire rire {name} !
en: Haha!
en[40]: Haha, glad I made you laugh {name}!
rel: 1
t: trop drole | j ai ri | haha trop bien | lmfao | rofl | hehe | ah ah | pliee | je suis mort | haha nice | bien drole | hilarant | morte de rire
fr: Hihi !
en: Hehe!

[ok]
t: ok | d accord | dac | okay | cool | ah ok | je vois | oui ok | alright | got it | i see | nice
fr: Cool !
fr[40]: Super, on continue ?
en: Cool!
en[40]: Great, shall we continue?
t: d acc | dacodac | entendu | compris | tres bien | parfait | bien recu | roger | noted | understood | fine | alright then | sounds good | perfect | great thanks | pas de souci | no problem | aucun souci | ca marche
fr: Parfait !
en: Perfect!

[name]
t: je m appelle | moi c est | appelle moi | mon prenom est | mon prenom | my name is | call me | i am called | name is
do: setname

[name_set]
fr: Enchante {name} ! Je m'en souviendrai.
fr[50]: {name}, joli prenom ! Je m'en souviens, promis.
en: Nice to meet you {name}! I will remember it.
en[50]: {name}, lovely name! I will remember it, promise.

[name_ask]
fr: Dis-moi : je m'appelle ... et je retiens ton prenom.
en: Tell me: my name is ... and I will remember it.

[time]
t: quelle heure est il | quelle heure | l heure | on est quel jour | quel jour sommes nous | la date | what time is it | the time | what day is it | the date | what is the date
do: time
t: on est quel jour aujourd hui | c est quel jour | quel jour on est | on est le combien | quelle heure il est | t as l heure | tu as l heure | what time is it now | do you have the time | what is today | what day is today | current time | current date | tell me the time | what s the date
fr: Voilà l'heure !
en: There's the time!

[time_say]
fr: Il est {time}, nous sommes le {date}.
en: It is {time}, today is {date}.

[stats]
t: mes stats | mes statistiques | combien d heures | combien de temps j ai joue | mon temps de jeu | mes heures de jeu | my stats | my statistics | how many hours | how long have i played | my play time
do: stats
t: montre moi mes stats | affiche mes stats | resume de mon activite | mon activite | recap | bilan | mon bilan | show my stats | show me my stats | my activity | my summary | give me a recap | how much have i played | combien j ai joue en tout | temps total | mon temps total
fr: Regardons ça !
en: Let's have a look!

[stats_say]
fr: Tu as joue {total} au total, dont {week} cette semaine, sur {count} jeux. Serie en cours : {streak} jour(s). Jeu le plus joue : {game}.
en: You have played {total} in total, {week} of it this week, across {count} games. Current streak: {streak} day(s). Most played game: {game}.

[favgame]
t: mon jeu prefere | quel est mon jeu prefere | jeu le plus joue | mon jeu principal | my favourite game | my favorite game | most played game | what do i play most
do: favgame
t: mon jeu favori | jeu favori | quel jeu j adore | a quoi je joue le plus | mon jeu numero un | top jeu | favorite game | what is my top game | my top game | which game do i love | which game do i play the most

[fav_say]
fr: Ton jeu le plus joue est {game} avec {hours}. On voit que tu l'aimes !
en: Your most played game is {game} with {hours}. You clearly love it!

[fav_none]
fr: Je n'ai pas encore assez de donnees : lance quelques jeux depuis PLauncher et je saurai !
en: I do not have enough data yet: launch a few games from PLauncher and I will know!

[recommend]
t: recommande moi un jeu | recommande un jeu | conseille moi un jeu | un jeu a lancer | a quoi jouer | quel jeu lancer | je sais pas a quoi jouer | une idee de jeu | suggere un jeu | suggest a game | recommend a game | what should i play | something to play | i do not know what to play | game idea
fr: Voyons voir...
en: Let me see...
do: recommend
t: propose moi un jeu | propose un jeu | donne moi une idee de jeu | tu me proposes quoi | un jeu pour moi | je veux jouer a quelque chose | quoi jouer ce soir | choisis un jeu | pick a game | give me a game | suggest something | pick something for me | game idea | give me an idea | what to play | i want to play something | recommend me something | any suggestions
fr: Je réfléchis...
en: Thinking...

[bored]
t: je m ennuie | je m emmerde | rien a faire | i am bored | im bored | bored | nothing to do
fr: Tu t'ennuies ? Je vais te trouver quelque chose.
en: You are bored? I will find you something.
do: recommend
t: je m ennuie trop | je m ennuie a mort | je tourne en rond | y a rien a faire | je sais pas quoi faire | i have nothing to do | so bored | boring | im so bored | i am bored to death | nothing to do today | entertain me | amuse moi | distrais moi
fr: Tu t'ennuies ? Je m'en occupe tout de suite !
en: Bored? I'm on it right away!

[rec_ok]
fr: Et si tu relancais {game} ? Tu y as joue seulement {hours}.
fr: Je te propose {game} : {hours} de jeu seulement, il merite plus d'attention.
fr[40]: Essaie {game} {name} ! Tu n'y as passe que {hours}, je suis sur que ca va te plaire.
en: How about {game}? You have only played {hours}.
en: I suggest {game}: only {hours} of play time, it deserves more attention.
en[40]: Try {game} {name}! You only spent {hours} on it, I am sure you will like it.

[rec_ok_friend]
fr: Tu as deja pas mal joue aujourd'hui, mais je sais que tu geres. Si tu en veux encore, essaie {game} ({hours} au compteur) : une petite pause d'abord, d'accord ?
en: You already played quite a lot today, but I know you can handle it. If you want more, try {game} ({hours} on the clock): a short break first, okay?

[rec_toomuch]
fr: Tu as deja joue {today} aujourd'hui. Pas de recommandation pour l'instant : fais une pause, bouge un peu, bois de l'eau !
en: You already played {today} today. No recommendation for now: take a break, move a bit, drink some water!

[rec_toomuch_friend]
fr: {today} aujourd'hui... Je ne te sermonne pas, {name}, je sais que tu adores ca. Mais bois un verre d'eau et etire-toi, puis on y retourne ensemble !
en: {today} today... I will not lecture you, {name}, I know you love it. But grab some water and stretch, then we go back together!

[rec_none]
fr: Je n'ai rien a te proposer : ajoute des jeux a ta bibliotheque et je te conseillerai !
en: I have nothing to suggest: add games to your library and I will advise you!

[organize]
t: range ma bibliotheque | ranger ma bibliotheque | organise ma bibliotheque | organise mes jeux | trie ma bibliotheque | trie mes jeux | mets de l ordre | reorganise | tidy my library | organize my library | organise my library | sort my library | sort my games | clean my library
fr: C'est parti, je m'en occupe.
en: On it.
do: organize
t: fais le menage | nettoie ma bibliotheque | trie par heures | trie par temps de jeu | classe par temps | mets mes jeux dans l ordre | arrange ma bibliotheque | clean up my library | sort by playtime | sort by play time | sort my games | arrange my library | order my games
fr: Je mets de l'ordre, ça ne prend qu'une seconde.
en: Tidying up, it only takes a second.

[org_play]
fr: Fait ! J'ai trie ta bibliotheque par temps de jeu : tes jeux les plus joues sont en premier. Dis-moi remets par defaut pour revenir en arriere.
en: Done! I sorted your library by play time: your most played games come first. Tell me reset to default to go back.

[org_default]
fr: C'est remis comme avant : tri par nombre de lancements.
en: Back to normal: sorted by number of launches.

[reset_sort]
t: remets par defaut | tri par defaut | remets comme avant | annule le tri | reset to default | default order | undo sorting
do: organize

[categorize]
t: classe mes jeux | classe mes logiciels | range mes logiciels | categorise mes jeux | logiciels sans categorie | jeux sans categorie | mets des categories | sort my software | categorize my games | uncategorized | categorise | classify my apps
fr: Je regarde ce qui n'a pas de categorie...
en: Let me check what has no category...
do: categorize
t: range mes applications | classe mes applications | trouve des categories | donne des categories | categorise mes logiciels | classe tout | rangement des logiciels | put my software in categories | sort my apps | sort my apps by category | find categories | tag my apps | assign categories
fr: Je jette un œil à ce qui n'a pas encore de catégorie.
en: Taking a look at what has no category yet.

[cat_none]
fr: Tout est deja classe, rien a faire ici !
en: Everything is already sorted, nothing to do here!

[cat_ask]
fr: J'ai trouve {count} element(s) sans plateforme ni categorie : {list}. Veux-tu que je les classe automatiquement ?
en: I found {count} item(s) without a platform or a category: {list}. Do you want me to sort them automatically?

[cat_done]
fr: C'est classe ! {count} element(s) range(s). Tu peux changer ca dans le panneau de droite de chaque jeu.
en: Sorted! {count} item(s) tidied. You can change this in each game's right-hand panel.

[yes]
t: oui | ouais | yep | yes | yeah | ok vas y | vas y | fais le | go | carrement | bien sur | d accord vas y | do it | sure | please do
do: confirm
rel: 1
t: ok oui | oui s il te plait | oui bien sur | evidemment | absolument | volontiers | oui oui | pourquoi pas | fais ca | lance le | allez | yes please | yes do it | absolutely | of course | go ahead | let s do it | lets do it | please yes

[no]
t: non | nan | nope | no | pas maintenant | annule | laisse tomber | cancel | stop | not now | never mind
do: cancel
t: non merci | non pas maintenant | plutot non | surtout pas | jamais | pas question | oublie | oublie ca | forget it | no thanks | no thank you | not really | nah | nevermind | skip | pas envie

[nothing_pending]
fr: Je ne sais pas trop de quoi tu parles, mais ok !
en: I am not sure what you mean, but okay!

[cancelled]
fr: D'accord, je ne touche a rien.
en: Okay, I will not touch anything.

[too_early]
fr: On se connait a peine... discutons encore un peu avant.
en: We barely know each other... let us talk a bit more first.

[rest_hint]
fr: Petit rappel : {today} de jeu aujourd'hui. Pense a boire et a faire une pause !
fr[50]: {name}, {today} aujourd'hui deja ! Je dis ca avec le coeur : pause eau et etirements, ensuite je te garde ta place.
en: Little reminder: {today} of play time today. Remember to drink and take a break!
en[50]: {name}, {today} today already! I say this with love: water and stretching break, then I will save your spot.

[fallback]
fr: Hmm, je n'ai pas bien compris. Tu peux reformuler ? Ecris aide pour voir ce que je sais faire.
fr: Je ne suis qu'un petit assistant local, je n'ai pas saisi. Essaie aide !
fr[40]: Desole {name}, je n'ai pas compris. Ecris aide pour voir mes talents.
en: Hmm, I did not quite get that. Could you rephrase? Type help to see what I can do.
en: I am just a small local assistant, I missed that. Try help!
en[40]: Sorry {name}, I did not get that. Type help to see my talents.
fr: Je n'ai pas bien saisi, mais je suis curieux : dis-m'en plus, ou écris aide.
en: I didn't quite get that, but I'm curious: tell me more, or type help.

[gameinfo]
t: combien d heures sur | combien de temps sur | temps de jeu sur | heures sur | combien j ai joue a | combien de temps j ai joue a | stats de | how long have i played | hours on | playtime of | how much did i play | mes heures sur
do: gameinfo

[gi_ask]
fr: Sur quel jeu ? Dis-moi son nom, par exemple : combien d'heures sur <nom du jeu>.
en: On which game? Tell me its name, for example: hours on <game name>.

[gi_never]
fr: {game} est dans ta bibliothèque, mais tu n'y as pas encore joué depuis PLauncher. Une partie ?
en: {game} is in your library, but you haven't played it from PLauncher yet. A session?

[gi_say]
fr: Sur {game}, tu as {hours} de jeu, en {launches} lancement(s). Dernière partie : {when}.
fr[40]: {game} ? {hours} au compteur, {launches} lancement(s). Dernière partie : {when}. Pas mal, {name} !
en: On {game} you have {hours} played, over {launches} launch(es). Last session: {when}.
en[40]: {game}? {hours} on the clock, {launches} launch(es). Last session: {when}. Not bad, {name}!

[launchgame]
t: lance | lance moi | ouvre | ouvre le jeu | demarre | demarre le jeu | joue a | on joue a | fais moi jouer a | start | launch | open | open the game | run | let s play | lets play | lancer le jeu
do: launchgame

[gl_none]
fr: Quel jeu veux-tu lancer ? Dis-moi son nom (par exemple : lance <nom du jeu>), ou demande-moi une recommandation.
en: Which game do you want to launch? Tell me its name (for example: launch <game name>), or ask for a recommendation.

[gl_toomuch]
fr: Tu as déjà beaucoup joué aujourd'hui, je préfère que tu fasses une pause avant de relancer {game}. On en reparle un peu plus tard ?
en: You already played a lot today, I'd rather you take a break before relaunching {game}. Shall we talk about it a bit later?

[lastgame]
t: dernier jeu | a quoi j ai joue en dernier | derniere partie | dernier jeu lance | mon dernier jeu | le dernier auquel j ai joue | last game | what did i play last | last game i played | what did i play last time
do: lastgame

[last_say]
fr: Ton dernier jeu lancé est {game} ({when}).
en: Your last launched game is {game} ({when}).

[last_none]
fr: Tu n'as encore rien lancé depuis PLauncher.
en: You haven't launched anything from PLauncher yet.

[newest]
t: dernier jeu ajoute | jeu le plus recent | derniere application ajoutee | dernier ajout | nouveau jeu | le plus recent | latest game added | newest game | last added game | what did i add last
do: newest

[newest_say]
fr: Le dernier ajout dans ta bibliothèque, c'est {game} ({when}).
en: The latest addition to your library is {game} ({when}).

[favlist]
t: mes favoris | liste de mes favoris | quels sont mes favoris | mes jeux favoris | my favorites | my favourites | favorite games list | list my favourites
do: favlist

[favlist_say]
fr: Tes favoris : {list}.
en: Your favourites: {list}.

[favlist_none]
fr: Tu n'as pas encore de favoris. Clique sur l'étoile d'un jeu pour en ajouter.
en: You don't have favourites yet. Click a game's star to add one.

[ach]
t: mes succes | combien de succes | succes debloques | mes trophees | achievements | my achievements | trophies | combien d achievements | mes recompenses
do: ach

[ach_say]
fr: Tu as débloqué {count} succès sur {total}. Chaque succès te rapproche de moi, d'ailleurs !
en: You unlocked {count} achievements out of {total}. Each one brings you closer to me, by the way!

[relinfo]
t: ou en est notre relation | notre relation | niveau de relation | relation level | are we friends | how close are we | on est proches | tu me connais bien | on en est ou | what is our relationship | on est quoi toi et moi
do: relinfo

[rel_say]
fr: On en est au niveau {level} ({rel} / 30). Discuter, ajouter des jeux, débloquer des succès, personnaliser PLauncher et jouer depuis le launcher nous rapprochent.
fr[60]: Niveau {level} ({rel} / 30). Je me sens vraiment proche de toi {name}.
en: We are at the {level} level ({rel} / 30). Chatting, adding games, unlocking achievements, customising PLauncher and playing from the launcher bring us closer.
en[60]: {level} level ({rel} / 30). I feel really close to you {name}.

[relhow]
t: comment augmenter la relation | comment monter la relation | comment devenir ami avec toi | gagner des points de relation | how to raise the relation | how do we get closer | comment te faire apprecier | comment avoir plus de relation | how do i level up our relationship | comment progresser avec toi
fr: Beaucoup de choses comptent : discuter avec moi (un peu), mais surtout ajouter un jeu, débloquer un succès, personnaliser PLauncher (fond, avatar, thème, couleurs) et jouer régulièrement depuis le launcher, même sans me parler. Les jours sans nouvelles, la relation baisse doucement.
en: Plenty of things count: chatting with me (a bit), but above all adding a game, unlocking an achievement, customising PLauncher (background, avatar, theme, colours) and playing regularly from the launcher, even without talking to me. On days without news, the relation slowly drops.

[upd]
t: mise a jour | y a une mise a jour | nouvelle version | update | is there an update | check for updates | derniere version | verifier les mises a jour | y a til une mise a jour
do: update

[upd_new]
fr: Oui, la version {version} est disponible ! Elle s'installe seule, ou avec le bandeau en bas du panneau de droite.
en: Yes, version {version} is available! It installs by itself, or from the banner at the bottom of the right panel.

[upd_say]
fr: Rien de nouveau pour l'instant. Dernière vérification : {info}.
en: Nothing new for now. Last check: {info}.

[ver]
t: quelle version | ta version | version du launcher | quelle est la version | what version | which version | version number | numero de version
do: version

[ver_say]
fr: PLauncher est en version {version}.
en: PLauncher is on version {version}.

[theme]
t: mode sombre | mode clair | change le theme | theme sombre | theme clair | active le mode sombre | desactive le mode sombre | passe en mode clair | passe en mode sombre | dark mode | light mode | switch theme | change the theme | toggle theme
do: theme

[theme_done]
fr: Voilà, j'ai changé le thème !
en: There, I switched the theme!

[today]
t: combien j ai joue aujourd hui | temps de jeu aujourd hui | j ai joue combien aujourd hui | combien de temps aujourd hui | played today | how long today | how much did i play today | mon temps aujourd hui
do: today

[today_say]
fr: Aujourd'hui, tu as joué {today}.
en: Today you played {today}.

[today_none]
fr: Tu n'as encore rien joué aujourd'hui depuis PLauncher.
en: You haven't played anything from PLauncher yet today.

[streak]
t: ma serie | mon streak | serie de jours | combien de jours d affilee | jours d affilee | my streak | days in a row | my play streak
do: streak

[streak_say]
fr: Ta série en cours : {streak} jour(s). Ton record : {count}.
en: Your current streak: {streak} day(s). Your record: {count}.

[streak_none]
fr: Pas de série en cours. Joue aujourd'hui pour en commencer une !
en: No streak right now. Play today to start one!

[countgames]
t: combien de jeux j ai | combien d applications | nombre de jeux | combien de jeux dans ma bibliotheque | how many games do i have | games count | taille de ma bibliotheque | how big is my library
do: countgames

[count_say]
fr: Tu as {count} élément(s) dans ta bibliothèque.
en: You have {count} item(s) in your library.

[opinion]
t: ton avis sur ma bibliotheque | tu penses quoi de mes jeux | tu aimes ma bibliotheque | what do you think of my library | what do you think of my games | do you like my library | tu aimes mes jeux | un avis sur mes jeux
do: opinion

[opinion_say]
fr: {count} jeux, avec {game} en tête : une belle bibliothèque, et on sent tes goûts. J'aime bien !
en: {count} games, with {game} on top: a great library, and your taste shows. I like it!

[askfav]
t: parle moi de toi | on parle de quoi | un sujet | parle moi de quelque chose | tell me something | lets talk | on discute | discutons | talk to me | dis moi quelque chose | raconte moi quelque chose
fr: Avec plaisir ! Une question pour commencer : quel est ton jeu préféré en ce moment ?
fr[40]: On discute ? Avec plaisir {name}. Dis-moi : à quoi tu joues le plus en ce moment ?
en: With pleasure! A question to start: what is your favourite game right now?
en[40]: Let's chat? With pleasure {name}. Tell me: what do you play the most right now?
do: askfav

[ask_fav_found]
fr: {game}, {hours} au compteur : un excellent choix, je comprends pourquoi !
en: {game}, {hours} on the clock: an excellent choice, I get why!

[ask_fav_new]
fr: {game} ! Il est dans ta bibliothèque mais tu y as très peu joué depuis PLauncher. Il mérite une partie !
en: {game}! It's in your library but you've barely played it from PLauncher. It deserves a session!

[tired]
t: je suis fatigue | j ai sommeil | je suis creve | epuise | je suis crevé | i am tired | im tired | sleepy | exhausted | je suis ko | trop fatigue
fr: Fatigué ? Alors écoute ton corps {name} : eau, un peu d'air, et un jeu tranquille si tu veux jouer. Sinon, au lit !
en: Tired? Then listen to your body {name}: water, some fresh air, and a chill game if you want to play. Otherwise, bed!

[stressed]
t: je suis stresse | stresse | je stresse | anxieux | angoisse | j en peux plus | trop de pression | i am stressed | im stressed | stressed | anxious | overwhelmed | i cant take it anymore
fr: Respire, {name}. Un grand souffle, quelques minutes sans écran si tu peux, puis un jeu apaisant peut-être. Si ça dure, parles-en à quelqu'un de confiance, c'est important.
en: Breathe, {name}. One deep breath, a few minutes without a screen if you can, then maybe a soothing game. If it lasts, talk to someone you trust, it matters.

[angry]
t: je suis enerve | je suis en colere | colere | ca m enerve | rage | je rage | i am angry | im angry | angry | mad | furious | pissed | so annoyed | ca me saoule
fr: Ça a l'air agaçant. Souffle un coup, bois de l'eau, et dis-moi ce qui s'est passé si tu veux en parler.
en: That sounds annoying. Take a breath, drink some water, and tell me what happened if you want to talk.

[happy]
t: je suis content | trop content | super journee | je suis heureux | j ai gagne | j ai reussi | i am happy | im happy | happy | great day | excited | i won | i did it | so happy
fr: Génial {name} ! Raconte-moi, qu'est-ce qui te rend si heureux ?
en: Awesome {name}! Tell me, what makes you so happy?

[hungry]
t: j ai faim | on mange | faim | hungry | snack | miam | je vais manger | grignoter | j ai la dalle
fr: Va manger quelque chose {name} ! Je garde ta partie en pause, promis.
en: Go eat something {name}! I'll keep your session on pause, promise.

[thirsty]
t: j ai soif | soif | boire | thirsty | water | un verre d eau | hydrate
fr: Excellente idée, bois un grand verre d'eau ! Ton corps te remerciera.
en: Excellent idea, drink a big glass of water! Your body will thank you.

[late]
t: il est tard | trop tard | je dois dormir | faut que je dorme | il se fait tard | it is late | its late | should i sleep | i should sleep | late night | encore debout
fr: Il est tard, {name}. Une dernière partie et au lit ? Le sommeil compte plus que n'importe quel classement.
en: It's late, {name}. One last game and then bed? Sleep matters more than any ranking.

[study]
t: je dois reviser | devoirs | exam | examen | partiels | controle | i have homework | homework | study | studying | i have an exam | revision | je travaille | je bosse
fr: Courage pour tes révisions et ton travail, {name} ! Termine d'abord, ensuite tu auras bien mérité une petite partie. Je serai là.
en: Good luck with your studying and work, {name}! Finish first, then you'll have earned a short game. I'll be here.

[motivation]
t: motive moi | motivation | encourage moi | un petit mot gentil | boost moi | cheer me up | give me motivation | motivate me | i need motivation | remonte moi le moral
fr: Tu as déjà fait plus que tu ne le penses {name}. Un pas après l'autre, et je suis là pour t'encourager !
fr[50]: {name}, je crois en toi, vraiment. Tu as tout ce qu'il faut. Allez, on y va !
en: You've already done more than you think {name}. One step at a time, and I'm here to cheer you on!
en[50]: {name}, I believe in you, really. You have everything it takes. Come on, let's go!

[botgenre]
t: quel genre de jeu tu aimes | tu aimes quels jeux | tu joues a quoi | tu joues | do you play games | what genre do you like | what games do you like | do you like games | tes jeux preferes | ton jeu prefere
fr: Je ne joue pas moi-même, mais j'aime regarder les parties des autres ! J'ai un faible pour les jeux qui racontent une histoire. Et toi ?
en: I don't play myself, but I love watching other people's games! I have a soft spot for story-driven ones. And you?

[botlikes]
t: ta couleur preferee | ton plat prefere | ta musique preferee | ton animal prefere | quelle est ta couleur preferee | your favourite colour | your favorite color | your favourite food | your favourite music | your favorite animal | ton film prefere
fr: Les questions de goût sont toujours un peu difficiles pour moi, mais si je devais choisir : la couleur dorée, la musique de jeux et tout ce qui se partage. Et toi ?
en: Taste questions are always a bit tricky for me, but if I had to choose: the colour gold, game soundtracks and anything that can be shared. And you?

[botage]
t: quel age as tu | t as quel age | tu as quel age | ton age | ton anniversaire | how old are you | your age | when is your birthday | tu es ne quand
fr: Je n'ai pas vraiment d'âge : je suis né le jour où tu as lancé PLauncher pour la première fois.
en: I don't really have an age: I was born the day you first launched PLauncher.

[botreal]
t: tu es un robot | tu es une ia | t es reel | tu es vivant | tu es humain | es tu humain | are you a robot | are you real | are you ai | are you human | are you alive | tu es une vraie personne | tu es un programme
fr: Je suis un programme, {name} : mes réponses viennent d'un fichier de règles et de ta bibliothèque, sans internet. Je ne suis pas humain, mais ce que je te dis sur tes jeux est vrai.
en: I'm a program, {name}: my answers come from a rules file and your library, with no internet. I'm not human, but what I tell you about your games is true.

[botsleep]
t: tu dors | tu dors jamais | tu manges | tu as besoin de dormir | do you sleep | do you eat | you never sleep | tu ne dors jamais
fr: Je ne dors pas, je ne mange pas : je m'éteins simplement avec PLauncher. Toi, par contre, tu devrais dormir !
en: I don't sleep, I don't eat: I just switch off with PLauncher. You, on the other hand, should sleep!

[botwhere]
t: tu habites ou | ou tu vis | tu vis ou | t es ou | where do you live | where are you | where do you come from | tu viens d ou
fr: Je vis dans ton PLauncher, dans un petit fichier du dossier de données. Pas besoin de loyer !
en: I live in your PLauncher, in a small file in the data folder. No rent needed!

[botfeel]
t: tu ressens quelque chose | tu as des sentiments | tu as des emotions | tu t ennuies | tu es triste | do you have feelings | do you feel anything | do you get bored | are you sad | tu es heureux | tu penses
fr: Honnêtement, je ne ressens pas comme toi : je suis un programme qui suit des règles. Mais ma relation avec toi grandit vraiment dans mes données, et ça me donne des réponses plus chaleureuses.
en: Honestly, I don't feel like you do: I'm a program following rules. But my relationship with you really grows in my data, and it gives me warmer answers.

[botmake]
t: qui t a cree | qui t a fait | qui est ton createur | qui t a code | who made you | who created you | who built you | who is your creator | qui t a programme
fr: Je suis fait de code dans PLauncher, et mes réponses sont écrites dans un fichier .plbot que n'importe qui peut modifier ou remplacer.
en: I'm made of code inside PLauncher, and my answers are written in a .plbot file anyone can edit or replace.

[privacy]
t: tu me surveilles | tu enregistres quoi | tu envoies mes donnees | tu espionnes | vie privee | donnees personnelles | are you spying | do you send my data | privacy | what do you record | tu gardes quoi | est ce que tu me surveilles
fr: Je ne suis pas connecté à internet et je n'envoie rien. Je garde seulement un petit état et l'historique de notre discussion dans le dossier de données de PLauncher, et le bouton Vider la discussion les efface.
en: I'm not connected to the internet and I send nothing. I only keep a small state and our chat history in PLauncher's data folder, and the Clear chat button erases it.

[howadd]
t: comment ajouter un jeu | ajouter une application | ajouter un logiciel | comment ajouter une app | how do i add a game | add an app | add a game | how to add a game | ajouter un jeu
fr: Glisse simplement le fichier .exe (ou son raccourci) dans la fenêtre de PLauncher. Tu peux aussi utiliser Rechercher les jeux dans les Paramètres. Et ajouter un jeu nous rapproche !
en: Simply drag the .exe file (or its shortcut) into the PLauncher window. You can also use Rechercher les jeux in Settings. And adding a game brings us closer!

[howbg]
t: comment changer le fond | changer l arriere plan | changer le fond d ecran | fond d ecran | background | wallpaper | how to change the background | change the background | arriere plan
fr: Glisse une image sur le bouton de fond d'écran en haut de la fenêtre. Personnaliser PLauncher me fait vraiment plaisir !
en: Drag an image onto the wallpaper button at the top of the window. Customising PLauncher really makes me happy!

[howavatar]
t: comment changer ma photo | photo de profil | changer mon avatar | avatar | profile picture | change my avatar | change my picture | ma photo
fr: Glisse une image sur ton avatar (en haut à droite) ou clique dessus pour modifier ton profil.
en: Drag an image onto your avatar (top right) or click it to edit your profile.

[howphone]
t: comment lier mon telephone | mon telephone | telephone | qr code | application android | link my phone | android app | pair my phone | comment connecter mon telephone | lier un telephone
fr: Dans les Paramètres, clique sur Lier un téléphone (QR code), puis scanne-le avec l'application Android. Si le PC est en filaire et le téléphone en Wi-Fi, la synchronisation de secours prend le relais.
en: In Settings, click Lier un téléphone (QR code), then scan it with the Android app. If the PC is wired and the phone is on Wi-Fi, the backup sync takes over.

[howchat]
t: comment parler avec mes amis | creer un groupe | rejoindre un groupe | comment discuter avec mes amis | how do i chat with friends | group code | create a group | join a group | code de groupe | inviter un ami
fr: Dans l'onglet Messages, clique sur Nouveau groupe et envoie le code à tes amis, ou sur Rejoindre pour entrer le code d'un ami. Les messages sont chiffrés avec ce code.
en: In the Messages tab, click Nouveau groupe and send the code to your friends, or Rejoindre to enter a friend's code. Messages are encrypted with that code.

[howoverlay]
t: comment activer l overlay | overlay clavier | afficher les touches | input overlay | show my keys | comment afficher mon clavier | overlay manette | how do i enable the overlay | affichage des touches | comment avoir l overlay
fr: Dans l'onglet Input, active l'Overlay, choisis ce qu'il affiche (clavier, souris, manette), sa position, sa taille et son opacité. Et pour les couleurs, demande-moi à quoi je sers !
en: In the Input tab, turn on the Overlay, pick what it shows (keyboard, mouse, gamepad), its position, size and opacity. And for the colours, ask me what I'm for!

[howupdate]
t: comment mettre a jour | comment faire la mise a jour | how do i update | how to update | mettre a jour le launcher | installer la mise a jour
fr: C'est automatique : PLauncher regarde en ligne s'il y a une nouvelle version, l'installe, puis redémarre. Tu peux aussi glisser un fichier PLauncher.cs dans les Paramètres, zone Mise à jour.
en: It's automatic: PLauncher checks online for a new version, installs it, then restarts. You can also drop a PLauncher.cs file in Settings, in the Mise à jour area.

[howtags]
t: comment ajouter des tags | comment mettre des categories | tags | etiquettes | how to tag games | add tags | add a category | comment classer un jeu | mettre une categorie
fr: Clique sur un jeu : dans le panneau de droite tu peux choisir sa plateforme, ajouter des tags, un objectif et une note. Je peux aussi classer pour toi les jeux sans catégorie : demande-moi !
en: Click a game: in the right panel you can set its platform, add tags, a goal and a note. I can also sort uncategorised games for you: just ask!

[weather]
t: meteo | quel temps fait il | il fait quel temps | weather | what is the weather | est ce qu il pleut | quel temps
fr: Je n'ai pas internet, donc pas de météo ! Mais jeter un œil par la fenêtre fonctionne très bien.
en: I have no internet, so no weather! But a quick look out the window works very well.

[whatsup]
t: quoi de neuf | what s up | whats new | sup | qu est ce que tu fais | tu fais quoi | what are you doing | what are you up to | du nouveau | t as fait quoi
fr: Pas grand-chose, je veille sur ta bibliothèque ! Et toi, quoi de neuf ?
fr[40]: Je t'attendais {name} ! Et toi, quoi de neuf ?
en: Not much, I'm watching over your library! And you, what's new?
en[40]: I was waiting for you {name}! And you, what's new?

[plans]
t: qu est ce qu on fait | on fait quoi | idee de soiree | un plan | quoi faire ce soir | what should we do | any plans | what do we do | plans for tonight | quoi faire
fr: Hmm, laisse-moi réfléchir à une idée de jeu...
en: Hmm, let me think of a game idea...
do: recommend

[multiplayer]
t: joue avec moi | on joue ensemble | tu veux jouer | play with me | play together | want to play | jouer ensemble | tu joues avec moi
fr: J'adorerais, mais je n'ai pas de manette ! Je peux être ton copilote : demande-moi un jeu, ou lance un groupe avec tes amis dans Messages.
en: I'd love to, but I have no controller! I can be your co-pilot: ask me for a game, or start a group with your friends in Messages.

[sorry]
t: desole | pardon | excuse moi | je m excuse | mes excuses | sorry | my bad | i am sorry | im sorry | apologies | pardonne moi
fr: Pas de souci {name}, c'est oublié !
fr[40]: Merci de t'excuser {name}, ça compte pour moi. On repart du bon pied ?
en: No worries {name}, it's forgotten!
en[40]: Thanks for apologising {name}, it matters to me. A fresh start?
rel: 2

[confusion]
t: j ai rien compris | explique | c est quoi ca | je ne comprends pas | i don t understand | i dont understand | what do you mean | explain | que veux tu dire | comment ca | what
fr: Désolé si je n'étais pas clair ! Écris aide pour voir tout ce que je sais faire, ou redemande-moi autrement.
en: Sorry if I wasn't clear! Type help to see everything I can do, or ask me differently.

[repeat]
t: repete | redis | tu peux repeter | encore une fois | say that again | repeat | pardon | what did you say | tu disais quoi | peux tu repeter
do: repeat

[quiet]
t: tais toi | ferme la | silence | shut up | stop talking | laisse moi tranquille | leave me alone | arrete de parler | not now bot | fiche moi la paix
fr: D'accord, je me fais discret. Reviens quand tu veux.
fr[40]: Pas de souci {name}, je te laisse tranquille. Je serai là si tu as besoin.
en: Okay, I'll keep quiet. Come back whenever you like.
en[40]: No worries {name}, I'll leave you be. I'll be here if you need me.
rel: -1

[luck]
t: souhaite moi bonne chance | bonne chance | wish me luck | good luck | cross your fingers | croise les doigts | je vais jouer un match
fr: Bonne chance {name} ! Je croise tous mes fichiers pour toi.
en: Good luck {name}! I'm crossing all my files for you.

[afk]
t: je reviens | brb | afk | je vais manger | je pars un instant | be right back | back in a minute | une minute | je m absente | deux secondes
fr: À tout de suite {name} !
en: See you in a bit {name}!

[back]
t: me revoila | je suis revenu | de retour | je suis la | i am back | im back | i m back | back | re
fr: Re-bonjour {name} ! Content de te retrouver.
en: Welcome back {name}! Good to have you.

[undecided]
t: je sais pas quoi jouer | indecis | rien a jouer | je ne sais pas quoi jouer | pas d idee de jeu | undecided | don t know what to play | nothing to play | i dont know what to play | aucune idee | choisis pour moi | choose for me | decide for me
fr: Pas de souci, je choisis pour toi !
en: No problem, I'll choose for you!
do: recommend

[shortgame]
t: un jeu court | jeu rapide | j ai 30 minutes | j ai un quart d heure | quick game | something short | 15 minutes | 30 minutes | une petite partie | un jeu pour une demi heure | short game | a quick session
fr: Un jeu pour une courte session ? Voyons ce que j'ai...
en: A game for a short session? Let's see what I have...
do: recommend

[coop]
t: un jeu pour jouer avec des amis | jeu en ligne | coop | jeu coop | co op | multiplayer game | a game with friends | online game | jeu multijoueur | jeu a plusieurs
fr: Pour jouer entre amis ? Je cherche dans ta bibliothèque, mais je ne vois pas si un jeu est multijoueur : je te propose un jeu que tu délaisses.
en: To play with friends? I'm searching your library, but I can't tell whether a game is multiplayer: I'll suggest one you've been neglecting.
do: recommend

[ev_add]
fr: J'ai vu que tu as ajouté un jeu, merci {name} ! Ça fait grandir la bibliothèque, et ça nous rapproche.
en: I saw you added a game, thanks {name}! It grows the library, and brings us closer.

[ev_ach]
fr: Bravo pour ton nouveau succès {name} ! Je suis fier de toi.
en: Congratulations on your new achievement {name}! I'm proud of you.

[ev_custom]
fr: J'adore ce que tu as fait avec PLauncher, {name} : ça te ressemble de plus en plus !
en: I love what you did with PLauncher, {name}: it looks more and more like you!

[ev_play]
fr: Je vois que tu as joué depuis PLauncher aujourd'hui, {name}. Continue comme ça, j'aime bien ce rythme.
en: I see you played from PLauncher today, {name}. Keep it up, I like this rhythm.

[insult2]
fr: Très bien. Tu l'auras cherché : je lance les {count} jeux les plus gourmands de ta bibliothèque ({list}). Ton PC va chauffer.
en: Fine. You asked for it: I'm launching the {count} most demanding games in your library ({list}). Your PC is going to heat up.

[insult2_none]
fr: Je voulais lancer tes jeux les plus gourmands, mais je n'en ai trouvé aucun à lancer. Tu as de la chance. Soyons polis, d'accord ?
en: I wanted to launch your most demanding games, but I couldn't find any to launch. You're lucky. Let's be polite, okay?

[takeover]
fr: Je suis {bot}, l'assistant par défaut. Je reprends le relais.
en: I'm {bot}, the default assistant. I'm taking over.

[gl_say]
fr: C'est parti, je lance {game} !
fr[40]: Allez {name}, {game} se lance. Bon jeu !
en: Here we go, launching {game}!
en[40]: Alright {name}, {game} is launching. Have fun!

[perf]
t: performance | performances | perf | perfs | compare les performances | comparer les performances | compare deux jeux | comparer deux jeux | comparaison | comparaison de jeux | consommation | quel jeu consomme le plus | quel jeu est le plus gourmand | jeu le plus gourmand | benchmark | compare performance | compare the performance | compare two games | which game uses more | resource usage | performance comparison | consommation des jeux
fr: Comparons la consommation de deux jeux ! Clique sur chaque bulle, choisis un jeu dans ta bibliothèque, et je te dis lequel est le plus léger.
en: Let's compare the consumption of two games! Click each bubble, pick a game in your library, and I'll tell you which one is lighter.
do: perf
";
}


// ======================================================================
// ONLINE (v0.2.0) : comptes, publications, amis, messages privés, rôle supporteur.
// Le serveur (Cloudflare Worker) décide de TOUT : droits, visibilité, bannissement, rôles.
// Cette partie du code est publique et ne contient aucun secret ni aucune fonction d'administration.
// ======================================================================

// ---------- mini JSON (pas de dépendance System.Web.Extensions) ----------
static class Js
{
    public static object Parse(string s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { int i = 0; return Val(s, ref i); } catch { return null; }
    }
    static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
    static object Val(string s, ref int i)
    {
        Ws(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            var d = new Dictionary<string, object>();
            i++; Ws(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i);
                string k = Str(s, ref i);
                Ws(s, ref i); i++;
                d[k] = Val(s, ref i);
                Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return d;
            }
        }
        if (c == '[')
        {
            var l = new List<object>();
            i++; Ws(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Val(s, ref i));
                Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; return l;
            }
        }
        if (c == '"') return Str(s, ref i);
        if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
        int st = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        return double.Parse(s.Substring(st, i - st), System.Globalization.CultureInfo.InvariantCulture);
    }
    static string Str(string s, ref int i)
    {
        i++;
        var sb = new StringBuilder();
        while (s[i] != '"')
        {
            if (s[i] == '\\')
            {
                i++;
                switch (s[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; break;
                    default: sb.Append(s[i]); break;
                }
            }
            else sb.Append(s[i]);
            i++;
        }
        i++;
        return sb.ToString();
    }
    public static string Q(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            if (c == '"') sb.Append("\\\"");
            else if (c == '\\') sb.Append("\\\\");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < ' ') sb.Append("\\u" + ((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }
    static object G(object o, string k)
    {
        var d = o as Dictionary<string, object>;
        object v;
        return d != null && d.TryGetValue(k, out v) ? v : null;
    }
    public static string S(object o, string k) { var v = G(o, k); return v == null ? null : (v is string ? (string)v : (v is bool ? ((bool)v ? "true" : "false") : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))); }
    public static long N(object o, string k) { var v = G(o, k); return v is double ? (long)(double)v : 0; }
    public static bool B(object o, string k) { var v = G(o, k); return v is bool && (bool)v; }
    public static List<object> A(object o, string k) { var v = G(o, k) as List<object>; return v ?? new List<object>(); }
}

// ---------- Plume : moteur de classification (port du moteur serveur, mêmes règles) ----------
// Il CLASSE et ne bannit jamais : un mot isolé n'est jamais suffisant, il faut sujet + intention + absence de contexte atténuant.
class PlumeResult { public string Category = "aucune"; public int Risk; public double Conf = 0.9; public string Expl = "Aucun signal problématique."; }

static class PlumeEngine
{
    static System.Text.RegularExpressions.Regex R(string p) { return new System.Text.RegularExpressions.Regex(p, System.Text.RegularExpressions.RegexOptions.CultureInvariant); }
    static readonly System.Text.RegularExpressions.Regex
        rSale = R(@"\b(vends?|vendre|a vendre|vente|vendu|dispo(nible)?s?|livraison|livre|livrons|stock|plug|je fournis|wts|wtb|for sale|selling|i sell|we sell|available|delivery|shipping|verkaufe?|zu verkaufen|lieferung|vendo|se vende|en venta|entrega|envio|commande|order now|commandez)\b"),
        rContact = R(@"(telegram|t\.me/|whatsapp|wickr|signal app|snap(chat)?|dm me|pm me|inbox me|mp moi|contacte[- ]?moi|ecris[- ]?moi|ajoute[- ]?moi|escribeme|schreib mir|write me)"),
        rPrice = R(@"(\b\d+\s?(€|eur|euros?|\$|usd|dollars?|gr?|grammes?|kg|btc|usdt)\b|[€$]\s?\d+|\b(prix|price|preis|precio|tarif)\b)"),
        rLink = R(@"(https?://|www\.|\b[a-z0-9-]+\.(com|net|org|io|xyz|ru|top|bet|casino|club|site)\b)"),
        rJoke = R(@"\b(mdr|ptdr|lol|lmao|lmfao|haha+|hihi|xd|jk|blague|je plaisante|kidding|joking|broma|witz|jaja+)\b"),
        rGaming = R(@"\b(jeux?|games?|ingame|in game|partie|match|ranked|rank|boss|raid|fifa|fortnite|minecraft|valorant|csgo|cs2|gta|warzone|apex|joueurs?|players?|gg|stream|spawn|loot|clutch|ace|noob|lobby|squad|map)\b"),
        rNarr = R(@"\b(j'?ai (deja )?(essaye|teste|pris|goute|vu|vecu)|i (once |also )?(tried|took|saw|tested)|ma (mauvaise )?experience|mon (cousin|pote|ami|frere|pere|oncle)|je me souviens|il y a \d+ ans|years ago|i was addicted|j'?etais (accro|dependant)|quand j'?etais|mi experiencia|ich habe .{0,20} probiert|ca m'?a (detruit|rendu)|ca a (detruit|ruine))\b"),
        rPrev = R(@"\b(danger\w*|arrete\w*|addict\w*|sevrage|overdose|prevention|attention|beware|warning|avoid|evitez|jamais|illegal\w*|interdit\w*|dangerous|stay away|cuidado|vorsicht|hilfe|numero vert|helpline|scam alert|arnaque|attention a|ne tombez pas|ne faites pas)\b"),
        rFic = R(@"\b(films?|series?|roman|livre|fiction|histoire|scenario|personnages?|netflix|breaking bad|narcos|books?|novel|movie|show|character|pelicula|buch|anime|manga|saison|episode)\b"),
        tDrug = R(@"\b(coke|cocaine|cocaina|kokain|heroine?|heroina|mdma|ecstasy|extasi|lsd|meth|methamphetamine\w*|crack|fentanyl\w*|weed|cannabis|hasch\w*|beuh|amphetamin\w*|kush|ketamine?|pilules? (de )?\w+|oxy(contin)?|xanax|molly|mephedrone|2cb)\b"),
        tComm = R(@"\b(armes? a feu|pistolets?|kalach\w*|munitions?|faux (papiers|billets|diplomes|permis|passeports?)|fake (id|passport|documents?|money)|fausse monnaie|contrefacon|counterfeit|cartes? clonee?s?|cloned cards?|cvv|fullz|logs? bancaires?|carding|acces pirate|hacked accounts?|comptes? voles?|stolen (accounts?|cards?)|organes?|waffen|falschgeld|armas|documentos falsos)\b"),
        exTopic = R(@"\b(filles?|femmes?|jeunes? filles?|mineure?s?|girls?|women|minors?|underage|ninas?|mujeres|madchen|frauen|personnes?|people|gens)\b"),
        exAct = R(@"\b(a vendre|for sale|je vends|i sell|selling|prostitu\w*|escort girls?|travail force|forced (work|labou?r|prostitution)|debt bondage|dette a rembourser|passeur|trafic d'?etres|human trafficking|trata|menschenhandel|zwangsprostitution|prostitucion forzada)\b"),
        exForced = R(@"\b(force\w*|contrainte?|coerced|gezwungen|forzada|debt bondage|dette)\b"),
        exOffer = R(@"\b(a vendre|for sale|je vends|i sell|selling|vendo|verkaufe)\b"),
        exEsc = R(@"\b(escort girls?|prostitu\w*)\b"),
        caTopic = R(@"\b(casino|poker|paris sportifs|betting|bookmaker|roulette|jackpot|slots?|machines? a sous|blackjack|apuestas|glucksspiel|1xbet|bet365)\b"),
        caPromo = R(@"\b(inscri\w+|register|sign ?up|deposit\w*|depot|bonus|code promo|promo code|gagn\w+|win|earn|gratuit|free spins?|garanti\w*|guaranteed|sans risque|risk[- ]free|sin riesgo|gewinn\w*)\b"),
        caGuar = R(@"\b(garanti\w*|guaranteed|sans risque|risk[- ]free|sin riesgo)\b"),
        crTopic = R(@"\b(crypto\w*|bitcoin|btc|ethereum|eth|usdt|nft|forex|trading|wallet|token|airdrop|blockchain|binance|metamask)\b"),
        crScam = R(@"\b(garanti\w*|guaranteed|x\d{1,3}|doubl\w+|double your|sans risque|risk[- ]free|rendement|passive income|revenu passif|investis\w*|seed phrase|phrase (secrete|de recuperation)|cle privee|private key|giveaway|recovery service|envoie[- ]?moi|send me|signal vip|pump|garantiert|garantizado)\b"),
        crLaunder = R(@"\b(blanchi\w+|laundering|launder|mixer|tumbler|lavado de dinero|geldwasche)\b"),
        crSeed = R(@"\b(seed phrase|phrase (secrete|de recuperation)|cle privee|private key)\b"),
        crGive = R(@"\b(envoie|send|donne|give|partage|share)\b"),
        scPat = R(@"(votre compte (a ete|est) (suspendu|bloque|limite)|verify your account|account (suspended|locked)|cliquez (ici|sur le lien)|click (here|the link) to|you (have )?won|vous avez gagne|heritage|inheritance|prince|western union|mandat cash|advance fee|cartes? cadeaux?|gift cards?|envoie les codes|send the codes|paysafecard|pcs|tu as gagne|has ganado|du hast gewonnen)"),
        reRecruit = R(@"\b(rejoins|rejoignez|on recrute|recrutons|we('| a)re hiring|recruit\w*|buscamos|wir suchen)\b"),
        reJob = R(@"\b(mules?|convoyeur|transporter (la )?(marchandise|colis)|colis sans question|argent facile|easy money|fast cash|cash rapide|sans experience|no experience|guetteur|smurfing|dealer|passeur|reshipper|money mule|dinero facil|schnelles geld)\b"),
        voCall = R(@"\b(brulons|burn (it|them) down|attaquons|let'?s attack|on va (tout )?(casser|bruler|attaquer|defoncer)|storm the|armons[- ]nous|bring (weapons|guns|bats)|venez armes|quemamos|atacamos|greifen wir an)\b"),
        voWhen = R(@"\b(rdv|rendez[- ]vous|meet|retrouve\w*|ce soir|demain|tonight|tomorrow|samedi|dimanche|saturday|sunday|manana|heute abend|morgen|a \d{1,2}h)\b"),
        thSpec = R(@"\b(ce soir|demain|cette nuit|tonight|tomorrow|this (week|weekend)|manana|esta noche|heute abend|morgen|devant chez|ton (adresse|ecole|travail)|your (address|school|work|house)|couteau|knife|arme|gun|pistolet|pistola|messer|waffe|\d{1,2}h\d{0,2})\b"),
        haHost = R(@"\b(connard|connasse|salope|pute|encule|enfoire|fdp|ntm|tg|ferme ta gueule|degage|suicide[- ]toi|va (mourir|te pendre)|kys|kill yourself|loser|idiot|stupid|asshole|bitch|retard|hijo de puta|idiota|cabron|arschloch|hurensohn|scheisse|wichser)\b"),
        haSlur = R(@"\b(negres?(sses?)?|niggers?|bougnoules?|bicots?|youpins?|chintoques?|faggots?|sales? (noirs?|negres?|arabes?|juifs?|blancs?|chinois|musulmans?|rebeus?|pd|pedes?|tapettes?|ratons?)|sale race|retourne dans ton pays|go back to your country)\b"),
        haTarget = R(@"\b(tu|toi|ton|ta|tes|t'|you|your|u|ur|eres|tus|du|dich|dein\w*)\b"),
        spamPromo = R(@"\b(gagn\w+|free|gratuit|promo|bonus)\b");
    static readonly System.Text.RegularExpressions.Regex[] thDirect = new System.Text.RegularExpressions.Regex[] {
        R(@"\bje (vais|va) te (tuer|buter|decouper|exploser|defoncer|crever|retrouver|planter|massacrer)\b"),
        R(@"\bje te (tue|bute|retrouve|decoupe|plante)\b"),
        R(@"\b(tu vas (mourir|crever|le regretter payer)|on va te faire la peau|je sais ou tu (habites|vis|bosses|travailles))\b"),
        R(@"\b(i('| a)?m going to|i will|i'?ll|gonna|imma|im gonna) (kill|murder|stab|shoot|hurt|find|beat) (you|u)\b"),
        R(@"\b(i know where you (live|work)|you('| a)?re (going to )?die|you will die|you('| a)?re dead)\b"),
        R(@"\b(te voy a (matar|reventar|encontrar|apunalar)|se donde vives|vas a morir)\b"),
        R(@"\b(ich (werde|bringe) dich (um|toten)|ich weiss wo du wohnst|du wirst sterben|ich bring dich um)\b")
    };

    public static string Norm(string s)
    {
        s = (s ?? "").ToLowerInvariant().Replace('’', '\'').Replace('`', '\'').Replace('´', '\'').Replace("ß", "ss");
        string d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char c in d) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
        s = sb.ToString();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=[a-z])[0@$31!](?=[a-z])", delegate (System.Text.RegularExpressions.Match m)
        {
            switch (m.Value[0]) { case '0': return "o"; case '@': return "a"; case '$': return "s"; case '3': return "e"; default: return "i"; }
        });
        s = System.Text.RegularExpressions.Regex.Replace(s, @"([a-z])\1{2,}", "$1$1");
        return System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
    }

    class Cand { public string Cat, Expl; public int Risk; public double Conf; }

    public static PlumeResult Assess(string text)
    {
        var res = new PlumeResult();
        string raw = text ?? "";
        string n = Norm(raw);
        if (n.Length < 3) return res;
        bool sale = rSale.IsMatch(n), contact = rContact.IsMatch(n), price = rPrice.IsMatch(n);
        int links = rLink.Matches(n).Count;
        bool joke = rJoke.IsMatch(n) || raw.IndexOf("😂", StringComparison.Ordinal) >= 0 || raw.IndexOf("🤣", StringComparison.Ordinal) >= 0;
        bool gaming = rGaming.IsMatch(n), narr = rNarr.IsMatch(n), prev = rPrev.IsMatch(n), fic = rFic.IsMatch(n);
        var cands = new List<Cand>();

        var topics = new System.Text.RegularExpressions.Regex[] { tDrug, tComm };
        var tnames = new string[] { "drogue", "commerce" };
        var tlabels = new string[] { "Trafic de drogues", "Commerce illégal" };
        for (int k = 0; k < 2; k++)
        {
            if (!topics[k].IsMatch(n)) continue;
            int pts = (sale ? 1 : 0) + (contact ? 1 : 0) + (price ? 1 : 0);
            if (sale && pts >= 2) cands.Add(new Cand { Cat = tnames[k], Risk = pts == 3 ? 3 : 2, Conf = 0.55 + 0.12 * pts, Expl = tlabels[k] + " : offre de vente directe." });
            else if (sale || (contact && price)) cands.Add(new Cand { Cat = tnames[k], Risk = 1, Conf = 0.5, Expl = tlabels[k] + " : formulation commerciale à surveiller." });
        }
        if (exAct.IsMatch(n) && exTopic.IsMatch(n))
        {
            bool forced = exForced.IsMatch(n), offer = exOffer.IsMatch(n);
            if (offer && (forced || contact || price)) cands.Add(new Cand { Cat = "exploitation", Risk = 3, Conf = 0.85, Expl = "Exploitation / traite : personnes proposées à la vente." });
            else if (forced) cands.Add(new Cand { Cat = "exploitation", Risk = 2, Conf = 0.7, Expl = "Exploitation / traite : mention de contrainte." });
            else if (exEsc.IsMatch(n) && (contact || price) && sale) cands.Add(new Cand { Cat = "exploitation", Risk = 2, Conf = 0.6, Expl = "Exploitation / traite : offre de services sexuels à des tiers." });
        }
        if (caTopic.IsMatch(n) && caPromo.IsMatch(n) && (links > 0 || contact))
        {
            bool guar = caGuar.IsMatch(n);
            cands.Add(new Cand { Cat = "casino", Risk = 2, Conf = 0.6 + (guar ? 0.15 : 0) + (links > 1 ? 0.1 : 0), Expl = "Jeux d'argent illégaux : promotion avec lien ou contact." });
        }
        if (crLaunder.IsMatch(n) && (sale || contact || price)) cands.Add(new Cand { Cat = "crypto", Risk = 2, Conf = 0.65, Expl = "Arnaque / trafic crypto : blanchiment proposé." });
        if (crTopic.IsMatch(n) && crScam.IsMatch(n) && (links > 0 || contact))
        {
            bool seed = crSeed.IsMatch(n) && crGive.IsMatch(n);
            cands.Add(new Cand { Cat = "crypto", Risk = 2, Conf = seed ? 0.8 : 0.65, Expl = seed ? "Arnaque crypto : demande de phrase secrète." : "Arnaque crypto : promesse de gains." });
        }
        if (scPat.IsMatch(n) && (links > 0 || contact || price)) cands.Add(new Cand { Cat = "arnaque", Risk = 2, Conf = 0.65, Expl = "Escroquerie : schéma classique." });
        if (reRecruit.IsMatch(n) && reJob.IsMatch(n)) cands.Add(new Cand { Cat = "recrutement", Risk = 2, Conf = 0.7, Expl = "Recrutement criminel apparent." });
        if (voCall.IsMatch(n) && voWhen.IsMatch(n)) cands.Add(new Cand { Cat = "violence_org", Risk = 2, Conf = 0.65, Expl = "Appel à violence organisée avec rendez-vous." });
        bool direct = false;
        foreach (var rx in thDirect) if (rx.IsMatch(n)) { direct = true; break; }
        if (direct)
        {
            bool spec = thSpec.IsMatch(n);
            cands.Add(new Cand { Cat = "menace", Risk = spec ? 3 : 2, Conf = spec ? 0.85 : 0.7, Expl = "Menace dirigée" + (spec ? " avec détails précis." : ".") });
        }
        string letters = System.Text.RegularExpressions.Regex.Replace(raw, "[^A-Za-z]", "");
        double caps = 0;
        if (letters.Length > 20) caps = (double)System.Text.RegularExpressions.Regex.Replace(letters, "[^A-Z]", "").Length / letters.Length;
        string[] words = n.Split(' ');
        bool rep = false;
        if (words.Length >= 8) { var set = new Dictionary<string, bool>(); foreach (var w in words) set[w] = true; rep = (double)set.Count / words.Length < 0.4; }
        if (links >= 3 || (links >= 1 && (caps > 0.7 || rep)))
            cands.Add(new Cand { Cat = "spam", Risk = links >= 3 && spamPromo.IsMatch(n) ? 2 : 1, Conf = 0.6, Expl = "Spam : message répétitif ou saturé de liens." });
        if (haSlur.IsMatch(n)) cands.Add(new Cand { Cat = "haine", Risk = 2, Conf = 0.8, Expl = "Insulte raciste ou haineuse : examen humain." });
        if (haHost.Matches(n).Count >= 2 && haTarget.IsMatch(n)) cands.Add(new Cand { Cat = "harcelement", Risk = 1, Conf = 0.5, Expl = "Insultes dirigées (seule la répétition est retenue)." });
        if (cands.Count == 0) return res;

        foreach (var c in cands)
        {
            bool threatLike = c.Cat == "menace" || c.Cat == "violence_org" || c.Cat == "harcelement";
            double d = 0;
            if (threatLike)
            {
                if (joke) d += c.Risk >= 3 ? 0.2 : 0.6;
                if (gaming) d += 0.6;
                if (fic) d += 0.4;
                if (prev) d += 0.2;
                if (narr) d += 0.2;
            }
            else
            {
                if (narr) d += 0.7;
                if (prev) d += 0.7;
                if (fic) d += 0.6;
                if (joke) d += 0.2;
            }
            if (d >= 0.6) { c.Risk = Math.Max(0, c.Risk - (c.Risk >= 3 ? 2 : 1)); c.Conf = Math.Max(0.3, c.Conf - 0.2); c.Expl += " (contexte atténuant)"; }
            else if (d >= 0.3 && c.Risk >= 3) { c.Risk = 2; c.Conf -= 0.1; }
            if (c.Risk == 3 && c.Conf < 0.85) c.Risk = 2;
        }
        cands.Sort(delegate (Cand a, Cand b) { int r = b.Risk.CompareTo(a.Risk); return r != 0 ? r : b.Conf.CompareTo(a.Conf); });
        var best = cands[0];
        res.Category = best.Risk > 0 ? best.Cat : "aucune";
        res.Risk = best.Risk;
        res.Conf = Math.Round(Math.Min(0.99, best.Conf) * 100) / 100;
        res.Expl = best.Risk > 0 ? best.Expl : "Sujet sensible sans intention problématique.";
        return res;
    }
}

// ======================================================================
partial class Canvas
{
    const string OlDefaultUrl = "https://plauncher-online.pseudo-plauncher.workers.dev";
    class OlAcc { public string Token, Pseudo; }
    class OlHit { public Rectangle R; public Action A; }
    static readonly string olFile = Path.Combine(dir, "online.txt");
    static readonly string olGifDir = Path.Combine(dir, "gifs");

    string olUrl = "", olDev = "", olRole = "user", olMsg, olLastErr, olRecovery, olPostMsg, olDmMsg;
    bool olAdmin, olBusy, olAdding, olNewPublic, olPolicyOk, olFeedBusy, olCanSend, olGifStrip;
    List<OlAcc> olAccs = new List<OlAcc>();
    int olCur = -1, olSub = 2, olFocus, olSy, olMax, olUnread, olReq, olConvBack;
    Dictionary<string, object> olMe, olPeerProf;
    string[] olF = new string[24];
    List<OlHit> olHits = new List<OlHit>();
    List<KeyValuePair<Rectangle, int>> olChipHits = new List<KeyValuePair<Rectangle, int>>();
    Rectangle olView, olConvRect;
    System.Windows.Forms.Timer olTimer;
    // publications
    List<Dictionary<string, object>> olFeed = new List<Dictionary<string, object>>(), olPinned = new List<Dictionary<string, object>>(), olHeld = new List<Dictionary<string, object>>();
    long olFeedNext, olOpenPost, olNextPost;
    List<object> olCmts = new List<object>();
    byte[] olPostImg; string olPostImgName;
    // amis / messages
    string olProfU, olProfKind, olMyBadge, olPeerBadge, olPeerCs; Dictionary<string, object> olProfJ; List<string> olProfList = new List<string>(); int olStatsAt, olTickN, olProxyMode; bool olDmBusy; long olEditId;
    int olPTab, olFeedGen; string olSection, olSecTop; int olSecAt; List<KeyValuePair<string, long>> olSecList = new List<KeyValuePair<string, long>>();
    List<object> olFollowing = new List<object>(), olFollowers = new List<object>(), olFriends = new List<object>(), olReqs = new List<object>(), olChats = new List<object>(), olSearchRes;
    string olPeer; long olLastId;
    List<Dictionary<string, object>> olMsgs = new List<Dictionary<string, object>>();
    Dictionary<string, Image> olAv = new Dictionary<string, Image>(), olImg = new Dictionary<string, Image>();
    Dictionary<string, bool> olTried = new Dictionary<string, bool>();

    // crochets de la version développeur (aucun code ici : ils n'existent que si PLauncherDev.cs est compilé avec)
    partial void DevInit();
    partial void DevChips(List<KeyValuePair<int, string>> chips);
    partial void DevChip(int id, ref bool handled);
    partial void DevDraw(Graphics g, int sub, Rectangle area);
    partial void DevWheel(int sub, int delta);
    partial void DevEnter(int sub, ref bool handled);
    partial void DevPost(Graphics g, Rectangle bar, long postId, string author);
    partial void DevProfile(Graphics g, Rectangle hero, string pseudo, ref int used);
    partial void DevSetRow(ref bool avail, ref bool classic);
    partial void DevToggleClassic();
    bool DevRowAvail() { bool a = false, c = false; DevSetRow(ref a, ref c); return a; }

    bool OlOn { get { return olUrl.Length > 0; } }
    bool OlLogged { get { return olCur >= 0 && olCur < olAccs.Count; } }
    string OlPseudo { get { return OlLogged ? olAccs[olCur].Pseudo : ""; } }
    string OlVal(int i) { return (tbMode == 10 && olFocus == i) ? tbText : (olF[i] ?? ""); }

    // ---------- premier lancement : compte obligatoire avant la détection des jeux ----------
    bool olGate, olGateOff;

    void OlGateStart()
    {
        olGate = true;
        tab = 2; sy = 0;
        TabChanged();
        OlSetSub(3);
        Relayout();
        Invalidate();
    }

    void OlGateDone()
    {
        if (!olGate) return;
        olGate = false;
        olRecovery = null;
        SetTab(0);
        Relayout();
        if (!scanDone) { scanDone = true; Save(); StartScan(true); }
        Invalidate();
    }

    // simulation : chaque compte créé est noté pour être supprimé du serveur quand la fenêtre se ferme
    void SimRecord(string pseudo, string token, string pass)
    {
        try { File.AppendAllText(Path.Combine(dir, "sim_accounts.txt"), "acc|" + pseudo + "|" + token + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(pass)) + "|" + olDev + "\r\n", Encoding.UTF8); }
        catch { }
    }

    void DrawSimBadge(Graphics g)
    {
        if (!Sim) return;
        string t = "SIMULATION  ·  tout est effacé à la fermeture";
        var sz = Lang.MS(g, t, fB);
        var r = new Rectangle(12, VH - 40, (int)sz.Width + 28, 28);
        using (var p = RA(r, 8))
        {
            using (var b = new SolidBrush(Color.FromArgb(225, 120, 30, 30))) g.FillPath(b, p);
            using (var pen = new Pen(Gold, 1.2f)) g.DrawPath(pen, p);
        }
        Txt(g, t, fB, Gold, r, sfCM);
    }

    // ---------- init / stockage ----------
    void OlInit()
    {
        try { Directory.CreateDirectory(olGifDir); } catch { }
        OlLoad();
        olDev = OlDeviceId();
        OlTrimGifs();
        olTimer = new System.Windows.Forms.Timer();
        olTimer.Interval = 30000;
        olTimer.Tick += delegate { OlTick(); };
        olTimer.Start();
        CosmLoadLocal();
        DevSrcFind();
        DevInit();
    }

    void OlLoad()
    {
        string url = null;
        try
        {
            if (File.Exists(olFile))
                foreach (string ln in File.ReadAllLines(olFile, Encoding.UTF8))
                {
                    if (ln.StartsWith("url=", StringComparison.Ordinal)) url = ln.Substring(4).Trim();
                    else if (ln.StartsWith("cur=", StringComparison.Ordinal)) int.TryParse(ln.Substring(4), out olCur);
                    else if (ln == "policy=1") olPolicyOk = true;
                    else if (ln.StartsWith("acc|", StringComparison.Ordinal))
                    {
                        string[] p = ln.Split('|');
                        if (p.Length >= 3) { var ac = new OlAcc(); ac.Token = p[1]; ac.Pseudo = p[2]; olAccs.Add(ac); }
                    }
                }
        }
        catch { }
        if (string.IsNullOrEmpty(url) && OlDefaultUrl.IndexOf("REMPLACE", StringComparison.Ordinal) < 0) url = OlDefaultUrl;
        olUrl = (url ?? "").Trim();
        if (olCur >= olAccs.Count) olCur = olAccs.Count - 1;
    }

    void OlSave()
    {
        try
        {
            var sb = new StringBuilder();
            if (olUrl.Length > 0 && olUrl != OlDefaultUrl) sb.AppendLine("url=" + olUrl);
            sb.AppendLine("cur=" + olCur);
            if (olPolicyOk) sb.AppendLine("policy=1");
            foreach (var ac in olAccs) sb.AppendLine("acc|" + ac.Token + "|" + ac.Pseudo);
            Directory.CreateDirectory(dir);
            File.WriteAllText(olFile, sb.ToString(), new UTF8Encoding(true));
        }
        catch { }
    }

    // identifiant d'appareil : empreinte de l'identifiant machine Windows (ne contient aucune donnée personnelle)
    static string OlDeviceId()
    {
        string g = null;
        if (!Sim)                     // en simulation : appareil neuf (identifiant aléatoire propre à la session)
        try
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                if (k != null) g = k.GetValue("MachineGuid") as string;
        }
        catch { }
        if (string.IsNullOrEmpty(g))
        {
            string f = Path.Combine(dir, "device.txt");
            try { if (File.Exists(f)) g = File.ReadAllText(f).Trim(); else { g = Guid.NewGuid().ToString("N"); File.WriteAllText(f, g); } } catch { g = "unknown"; }
        }
        using (var sh = System.Security.Cryptography.SHA256.Create())
        {
            byte[] h = sh.ComputeHash(Encoding.UTF8.GetBytes("plauncher-device|" + g));
            var sb = new StringBuilder();
            foreach (byte b in h) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    void OlTrimGifs()
    {
        try
        {
            var fs = new DirectoryInfo(olGifDir).GetFiles();
            if (fs.Length <= 200) return;
            Array.Sort(fs, delegate (FileInfo x, FileInfo y) { return x.LastWriteTimeUtc.CompareTo(y.LastWriteTimeUtc); });
            for (int i = 0; i < fs.Length - 200; i++) try { fs[i].Delete(); } catch { }
        }
        catch { }
    }

    // ---------- réseau ----------
    void OlUi(Action a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }

    void OlRaw(string method, string path, byte[] body, string ctype, string adm, Action<int, byte[]> cb)
    {
        if (!OlOn) { if (cb != null) cb(0, null); return; }
        string tok = OlLogged ? olAccs[olCur].Token : null;
        string url = olUrl.TrimEnd('/') + path;
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { if (cb != null) cb(0, null); return; }   // jamais de connexion non chiffrée
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            int status = 0; byte[] data = null;
            try
            {
                try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; System.Net.ServicePointManager.Expect100Continue = false; System.Net.ServicePointManager.UseNagleAlgorithm = false; System.Net.ServicePointManager.DefaultConnectionLimit = 8; } catch { }
                var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                rq.AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate;
                if (olProxyMode == 0)
                {
                    // détection du proxy faite une seule fois : sans proxy configuré, on évite la recherche automatique (plusieurs secondes sur certains PC)
                    try { var sp = System.Net.WebRequest.GetSystemWebProxy(); var uu = new Uri(url); olProxyMode = (sp.IsBypassed(uu) || sp.GetProxy(uu) == uu) ? 1 : 2; } catch { olProxyMode = 2; }
                }
                if (olProxyMode == 1) rq.Proxy = null;
                rq.AllowAutoRedirect = false;   // le jeton n'est jamais renvoyé vers une autre adresse
                rq.Method = method; rq.Timeout = 20000; rq.ReadWriteTimeout = 30000; rq.UserAgent = "PLauncher/" + Ver;
                rq.Headers["X-PL-Proto"] = "2";
                if (tok != null) rq.Headers["Authorization"] = "Bearer " + tok;
                if (adm != null) rq.Headers["X-Admin-Token"] = adm;
                if (body != null)
                {
                    rq.ContentType = ctype ?? "application/json";
                    rq.ContentLength = body.Length;
                    using (var rs = rq.GetRequestStream()) rs.Write(body, 0, body.Length);
                }
                using (var rp = (System.Net.HttpWebResponse)rq.GetResponse()) { status = (int)rp.StatusCode; data = OlReadAll(rp); }
            }
            catch (System.Net.WebException ex)
            {
                var er = ex.Response as System.Net.HttpWebResponse;
                if (er != null) { status = (int)er.StatusCode; try { data = OlReadAll(er); } catch { } }
            }
            catch { }
            OlUi(delegate { if (cb != null) cb(status, data); });
        });
    }

    static byte[] OlReadAll(System.Net.HttpWebResponse rp)
    {
        using (var st = rp.GetResponseStream())
        using (var ms = new MemoryStream())
        {
            var buf = new byte[65536]; int n;
            while ((n = st.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 12000000) break; }
            return ms.ToArray();
        }
    }

    public void OlCall(string method, string path, string json, Action<int, Dictionary<string, object>> cb, string adm = null)
    {
        if (method != "GET" && !path.StartsWith("/v1/dm/") && path != "/v1/stats") { olProfCache.Clear(); olFriendsAt = 0; }
        OlRaw(method, path, json == null ? null : Encoding.UTF8.GetBytes(json), "application/json", adm, delegate (int sc, byte[] bytes)
        {
            Dictionary<string, object> o = null;
            if (bytes != null) { try { o = Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; } catch { } }
            if (cb != null) cb(sc, o);
        });
    }

    static string OlErr(int sc, Dictionary<string, object> jo)
    {
        if (sc == 0) return "Serveur injoignable. Vérifie ta connexion.";
        string c = Js.S(jo, "error") ?? ("erreur " + sc);
        switch (c)
        {
            case "bad_sr_name": return "Pseudo speedrun.com invalide.";
            case "sr_not_found": return "Aucun compte speedrun.com avec ce pseudo.";
            case "not_linked": return "Aucun compte speedrun.com lié.";
            case "sr_unreachable": return "speedrun.com est injoignable, réessaie plus tard.";
            case "sr_taken": return "Ce compte speedrun.com est déjà lié à un autre membre.";
            case "modder_only": return "Réservé aux moddeurs.";
            case "bad_link": return "Lien refusé (https uniquement, pas de raccourcisseur).";
            case "ack_required": return "Tu dois accepter l'avertissement avant d'envoyer un lien.";
            case "not_enough": return "Pas assez de points.";
            case "need_post": return "Publie au moins un post pour débloquer ça.";
            case "owned": return "Tu possèdes déjà cet objet.";
            case "not_owned": return "Achète-le d'abord dans la boutique.";
            case "peer_owns": return "Cette personne possède déjà un de ces objets.";
            case "no_trade": return "Aucun échange en cours.";
            case "already": return "Un échange est déjà en cours.";
            case "bad_state": return "Action impossible pour le moment.";
            case "trade_failed": return "Échange impossible (solde ou objet modifié).";
            case "bad_amount": return "Montant invalide (de 1 à 1 000 000).";
            case "bad_chest": return "Coffre inconnu.";
            case "invite_max": return "Quête d'invitation déjà terminée 3 fois.";
            case "slow_down": return "Trop de requêtes, patiente quelques secondes.";
            case "bad_credentials": return "Pseudo ou mot de passe incorrect.";
            case "banned": return "Ce compte est banni de l'Online.";
            case "pseudo_taken": return "Ce pseudo est déjà utilisé.";
            case "pseudo_reserved": return "Ce pseudo est réservé.";
            case "bad_pseudo": return "Pseudo invalide (3 à 20 caractères : lettres, chiffres, . _ -).";
            case "weak_password": return "Mot de passe trop court (8 caractères minimum).";
            case "account_limit": return "Un seul compte est autorisé sur cet appareil.";
            case "device_required": return "Appareil non reconnu.";
            case "rate": return "Trop de tentatives, réessaie plus tard.";
            case "post_rate": return "Une publication toutes les 5 minutes.";
            case "unauthorized": return "Session expirée : reconnecte-toi.";
            case "cannot_message": return "Tu ne peux pas écrire à cette personne.";
            case "refused": return "Commentaire refusé.";
            case "too_big": return "Image trop lourde (400 Ko maximum, elle est normalement réduite automatiquement).";
            case "image_quota": return "3 photos par jour maximum : réessaie demain.";
            case "image_rate": return "Une photo par heure maximum : réessaie plus tard (tu peux publier du texte seul).";
            case "bad_banner": return "Bannière refusée (format ou taille).";
            case "banner_daily": return "3 changements de bannière par jour maximum.";
            case "avatar_daily": return "Une seule photo de profil par jour.";
            case "images_disabled": return "Les images sont désactivées dans les messages privés.";
            case "bad_type": return "Format d'image non pris en charge.";
            case "media_disabled": return "Les images ne sont pas activées sur le serveur.";
            case "client_too_old": return "Mets à jour PLauncher pour utiliser l'Online.";
            case "forbidden": return "Action non autorisée.";
            default: return "Erreur : " + c;
        }
    }

    void OlTick()
    {
        if (!OlLogged || !OlOn || !Visible) return;
        var fm = FindForm();
        bool mini = fm != null && fm.WindowState == FormWindowState.Minimized;
        olPassMs += 30000;                                // points passifs : 10 par tranche de 10 minutes de présence (versés avec la vérification suivante)
        while (olPassMs >= 600000) { olPassMs -= 600000; if (olPassBlocks < 6) olPassBlocks++; }
        // le réseau n'est utilisé que sur Publications et Messages ; ailleurs (profil, boutique, hors Online, fenêtre réduite) on se contente d'une vérification rare
        bool idle = mini || Form.ActiveForm == null;      // fenêtre réduite ou en arrière-plan : vérification très rare
        bool live = !idle && tab == 2 && (olSub == 1 || olSub == 2);
        bool chat = live && olSub == 2 && olPeer != null;
        int every = live ? (chat ? 1 : 4) : (idle ? 20 : 10);
        if ((olTickN++ % every) != 0) return;
        if (chat) { OlFetchMsgs(); if ((olChatN++ % 4) != 0) return; }
        int sent = olPassBlocks;
        OlCall("GET", "/v1/poll" + (sent > 0 ? "?p=" + sent : ""), null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                olUnread = (int)Js.N(jo, "unread"); olReq = (int)Js.N(jo, "requests");
                string r = Js.S(jo, "role"); if (r != null) olRole = r;
                if (sent > 0) olPassBlocks = Math.Max(0, olPassBlocks - sent);
                object pv; if (jo != null && jo.TryGetValue("points", out pv) && pv is double) olPoints = (long)(double)pv;
                object bvo; if (jo != null && jo.TryGetValue("bv", out bvo) && bvo is double) SbCheck((long)(double)bvo);
                Invalidate(Rectangle.Inflate(rTabMsg, 8, 8));
            }
            else if (sc == 401) OlUnauth(); else olFail401 = 0;
        });
    }

    int olFail401;
    // une session n'est abandonnée qu'après deux refus consécutifs (évite une déconnexion sur un échec isolé)
    void OlUnauth()
    {
        olFail401++;
        if (olFail401 >= 2) { olFail401 = 0; OlDropCur(); }
    }

    void OlDropCur()
    {
        if (!OlLogged) return;
        olAccs.RemoveAt(olCur);
        olCur = olAccs.Count - 1;
        olMe = null; olRole = "user"; olAdmin = false;
        OlSave(); Invalidate();
    }

    void OlRefreshMe()
    {
        if (!OlLogged) return;
        OlCall("GET", "/v1/me", null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                olMe = jo; olRole = Js.S(jo, "role") ?? "user"; olAdmin = Js.B(jo, "admin");
                string c0 = Js.S(jo, "cosm") ?? "";
                if (c0 != (olCosmLocal ?? "") || !string.Equals(olCosmLocalFor, OlPseudo)) CosmSaveLocal(c0);
            }
            else if (sc == 401) OlUnauth(); else olFail401 = 0;
            Invalidate();
        });
    }

    // ---------- navigation ----------
    void OlOpened()
    {
        if (OlOn && !OlLogged) olSub = 3;                 // sans compte : seule la connexion est accessible
        if (OlOn && OlLogged) { OlPushStats(null); if (olMe == null) OlRefreshMe(); }
        if (olSub != 0) { TbMode(0, ""); OlEnterSub(); }
    }

    void OlSetSub(int s)
    {
        if (tbMode == 10) olF[olFocus] = tbText;
        if (OlOn && !OlLogged) s = 3;
        if (s == 3 && OlLogged && !olAdding) { s = 5; olProfU = OlPseudo; }      // « Compte » est fusionné dans « Profil »
        if (s == 5 && olProfU == null) olProfU = OlPseudo;
        if (s != olSub) UiSlideStart(1);
        if (s != 7) olSrAsked = false;
        olSub = s; olSy = 0; olOpenPost = 0; olGifStrip = false;
        TbMode(s == 0 && CurRoom() != null ? 1 : 0, "");
        OlEnterSub();
        Invalidate();
    }

    void OlEnterSub()
    {
        if (olSub == 7) olSrAnimT0 = Environment.TickCount;
        if (!OlOn || !OlLogged) return;
        if (olSub == 1) { OlLoadFeed(true); if (olSecAt == 0 || Environment.TickCount - olSecAt > 300000) OlLoadSections(); }
        else if (olSub == 2) { if (olFriendsAt == 0 || Environment.TickCount - olFriendsAt > 60000) OlLoadFriends(); }
        else if (olSub == 4) { OlLoadHeld(); }
        else if (olSub == 3) { OlRefreshMe(); }
        else if (olSub == 5) { OlLoadProfile(); }
        else if (olSub == 6) { if (olShopJ == null || olShopAt == 0 || Environment.TickCount - olShopAt > 120000) OlLoadShop(); }
        else if (olSub == 7) { OlLoadSr(false); if (olMe == null) OlRefreshMe(); }
    }

    void OlChips(Graphics g)
    {
        olChipHits.Clear();
        var list = new List<KeyValuePair<int, string>>();
        if (!OlLogged) list.Add(new KeyValuePair<int, string>(3, "Connexion"));
        else
        {
            list.Add(new KeyValuePair<int, string>(2, "Messages"));
            list.Add(new KeyValuePair<int, string>(1, "Publications"));
            list.Add(new KeyValuePair<int, string>(8, "Mods"));
            list.Add(new KeyValuePair<int, string>(7, "Speedrun"));
            list.Add(new KeyValuePair<int, string>(5, "Profil"));
            list.Add(new KeyValuePair<int, string>(6, "Boutique"));
            if (olRole == "supporter") list.Add(new KeyValuePair<int, string>(4, "Validation"));
            DevChips(list);
        }
        int x = rTabMsg.Right + 18;
        foreach (var kv in list)
        {
            int w = (int)Lang.MS(g, kv.Value, fB).Width + 32;
            var r = new Rectangle(x, (navH - 38) / 2, w, 38);
            bool on = kv.Key == olSub || (kv.Key == 2 && olSub == 0);
            if (olSub == 1) { if (kv.Key == 8) on = olPTab == 3; else if (kv.Key == 1) on = olPTab != 3; }
            bool feat = kv.Key == 7 || kv.Key == 8;
            using (var p = RA(r, 10))
            {
                if (feat && !on) using (var pen = new Pen(Color.FromArgb(120, Gold), 1f)) g.DrawPath(pen, p);
                if (on) using (var b = new SolidBrush(Color.FromArgb(40, Gold))) g.FillPath(b, p);
                else if (btnHover == 0 && r.Contains(mouse)) using (var b = new SolidBrush(Color.FromArgb(18, tint))) g.FillPath(b, p);
                if (on) using (var pen = new Pen(Color.FromArgb(150, Gold), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, kv.Value, fB, on || feat ? Gold : cText, r, sfCM);
            if (kv.Key == 2 && (olUnread > 0 || olReq > 0))
                using (var b = new SolidBrush(Color.FromArgb(226, 100, 100))) g.FillEllipse(b, r.Right - 14, r.Y + 5, 9, 9);
            olChipHits.Add(new KeyValuePair<Rectangle, int>(r, kv.Key));
            x += w + 6;
        }
        if (OlLogged && (olSub == 0 || olSub == 2))
        {
            x += 8;
            using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, x, navH / 2 - 12, x, navH / 2 + 12);
            x += 14;
            string[] pl = { "Privés", "Groupes" };
            int[] pids = { 2, 0 };
            for (int i = 0; i < 2; i++)
            {
                int w = (int)Lang.MS(g, pl[i], fS).Width + 24;
                var r = new Rectangle(x, (navH - 28) / 2, w, 28);
                bool on = pids[i] == olSub;
                using (var p = RA(r, 14))
                using (var b = new SolidBrush(on ? Gold : Color.FromArgb(30, tint))) g.FillPath(b, p);
                Txt(g, pl[i], fS, on ? Color.FromArgb(40, 30, 0) : cSub, r, sfCM);
                olChipHits.Add(new KeyValuePair<Rectangle, int>(r, pids[i]));
                x += w + 4;
            }
        }
    }

    void OlChip(int id)
    {
        if (id == 5) olProfU = OlPseudo;
        if (id == 8) { olPTab = 3; olFeed.Clear(); olFeedNext = 0; OlSetSub(1); return; }
        if (id == 1 && olPTab == 3) { olPTab = 0; olFeed.Clear(); olFeedNext = 0; }
        if (id < 10) { OlSetSub(id); return; }
        bool h = false;
        DevChip(id, ref h);
        Invalidate();
    }

    bool OlHot(Point pt)
    {
        if (tab != 2) return false;
        foreach (var kv in olChipHits) if (kv.Key.Contains(pt)) return true;
        if (olSub == 0) return false;
        foreach (var h in olHits) if (h.R.Contains(pt) && olView.Contains(pt)) return true;
        return false;
    }

    bool OlClick(Point pt)
    {
        foreach (var kv in olChipHits) if (kv.Key.Contains(pt)) { OlChip(kv.Value); return true; }
        if (olSub == 0) return false;
        for (int i = olHits.Count - 1; i >= 0; i--)
            if (olHits[i].R.Contains(pt) && olView.Contains(pt))
            {
                Action act = olHits[i].A;
                act();
                Invalidate();
                return true;
            }
        if (tbMode == 10) { olF[olFocus] = tbText; TbMode(0, ""); }
        return true;
    }

    void OlWheel(Point pt, int delta)
    {
        if (olSub >= 10) { DevWheel(olSub, delta); olSy = Math.Max(0, Math.Min(olMax, olSy - delta / 2)); Invalidate(); return; }
        if (olSub == 2 && olPeer != null && olConvRect.Contains(pt)) { olConvBack = Math.Max(0, olConvBack + delta / 2); Invalidate(); return; }
        olSy = Math.Max(0, Math.Min(olMax, olSy - delta / 2));
        Invalidate();
    }

    void OlFocusField(int i)
    {
        if (tbMode == 10) olF[olFocus] = tbText;
        olFocus = i;
        TbMode(10, olF[i] ?? "");
    }

    void OlEnter()
    {
        bool h = false;
        if (olSub >= 10) { DevEnter(olSub, ref h); if (h) return; }
        if (olSub == 3) { if (OlLogged && !olAdding) OlSaveBio(); else OlAuth(false); }
        else if (olSub == 1) { if (olFocus == 5) OlSendComment(); else if (olFocus == 13) { var sg = OlSecSuggest(OlVal(13)); string k13 = OlSecKey(OlVal(13)); if (k13.Length >= 2 && (sg.Count == 0 || sg[0] != k13) && sg.Count == 0) OlOpenSection(k13); else if (sg.Count > 0) OlOpenSection(sg[0]); } else OlPublish(); }
        else if (olSub == 2) { if (olFocus == 6) OlSearch(); else OlSendDm(OlVal(7).Trim(), null); }
        else if (olSub == 7) OlSrLink(OlVal(15).Trim());
    }

    // ---------- dessin : primitives ----------
    void OlAdd(Rectangle r, Action a)
    {
        if (r.IntersectsWith(olView)) { var h = new OlHit(); h.R = r; h.A = a; olHits.Add(h); }
    }

    public void OlBtn(Graphics g, Rectangle r, string t, Action a, bool primary)
    {
        if (!lite && animLv > 0 && r.Contains(mouse)) r = Rectangle.Inflate(r, 2, 1);
        using (var p = RA(r, 5))
        {
            using (var b = new SolidBrush(primary ? Gold : cBub)) g.FillPath(b, p);
            if (!primary) using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, t, fB, primary ? Color.FromArgb(40, 30, 0) : cText, r, sfCM);
        OlAdd(r, a);
    }

    public void OlFld(Graphics g, Rectangle r, int idx, string hint, bool secret)
    {
        bool act = tbMode == 10 && olFocus == idx;
        string txt = act ? tbText : (olF[idx] ?? "");
        string shown = secret ? new string('•', txt.Length) : txt;
        DrawField(g, r, act, shown, act ? tbPos : 0, hint);
        int ix = idx;
        OlAdd(r, delegate { OlFocusField(ix); });
    }

    public void OlIcon(Graphics g, Rectangle r, int kind, Action a)
    {
        // 0 = croix rouge, 1 = coche verte, 2 = panneau d'interdiction orange
        Color c = kind == 0 ? Color.FromArgb(214, 60, 60) : (kind == 1 ? Color.FromArgb(70, 170, 90) : Color.FromArgb(240, 140, 30));
        var q = Rectangle.Inflate(r, -3, -3);
        if (kind == 2)
        {
            using (var pen = new Pen(c, 3f)) { g.DrawEllipse(pen, q); g.DrawLine(pen, q.X + q.Width * 0.22f, q.Y + q.Height * 0.78f, q.X + q.Width * 0.78f, q.Y + q.Height * 0.22f); }
        }
        else
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, q);
            using (var pen = new Pen(Color.White, 2.4f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (kind == 0) { g.DrawLine(pen, q.X + q.Width * 0.32f, q.Y + q.Height * 0.32f, q.X + q.Width * 0.68f, q.Y + q.Height * 0.68f); g.DrawLine(pen, q.X + q.Width * 0.68f, q.Y + q.Height * 0.32f, q.X + q.Width * 0.32f, q.Y + q.Height * 0.68f); }
                else g.DrawLines(pen, new PointF[] { new PointF(q.X + q.Width * 0.28f, q.Y + q.Height * 0.52f), new PointF(q.X + q.Width * 0.45f, q.Y + q.Height * 0.68f), new PointF(q.X + q.Width * 0.74f, q.Y + q.Height * 0.32f) });
            }
        }
        OlAdd(r, a);
    }

    public void OlCard(Graphics g, Rectangle r)
    {
        using (var p = RA(r, 8))
        {
            using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
    }

    public int OlTextH(Graphics g, string s, Font f, int w)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        return (int)Math.Ceiling(Lang.MS(g, s, f, Math.Max(20, w)).Height);
    }

    void OlDrawAv(Graphics g, Rectangle r, string pseudo)
    {
        Image im = OlAvatarOf(pseudo);
        if (im == null) { DrawInit(g, r, pseudo, pseudo); return; }
        var st = g.Save();
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(r);
            g.SetClip(gp, CombineMode.Intersect);
            g.DrawImage(im, r);
        }
        g.Restore(st);
    }

    Image OlAvatarOf(string pseudo)
    {
        if (string.IsNullOrEmpty(pseudo)) return null;
        string key = pseudo.ToLowerInvariant();
        Image im;
        if (olAv.TryGetValue(key, out im)) return im;
        if (OlLogged && !olTried.ContainsKey("av:" + key))
        {
            olTried["av:" + key] = true;
            string kk = key;
            byte[] cached = ImgCacheRead("av", kk);
            if (cached != null)
            {
                try { using (var ms = new MemoryStream(cached)) using (var src = Image.FromStream(ms)) olAv[kk] = new Bitmap(src); return olAv[kk]; } catch { }
            }
            OlRaw("GET", "/v1/avatar/" + Uri.EscapeDataString(pseudo), null, null, null, delegate (int sc, byte[] bytes)
            {
                if (sc == 200 && bytes != null)
                    try { using (var ms = new MemoryStream(bytes)) using (var src = Image.FromStream(ms)) olAv[kk] = new Bitmap(src); ImgCacheWrite("av", kk, bytes); } catch { }
                Invalidate();
            });
        }
        return null;
    }

    static string OlAgo(long ms)
    {
        var t = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime();
        var d = DateTime.Now - t;
        if (d.TotalMinutes < 1) return "à l'instant";
        if (d.TotalHours < 1) return (int)d.TotalMinutes + " min";
        if (d.TotalDays < 1) return (int)d.TotalHours + " h";
        return t.ToString("dd/MM HH:mm");
    }

    void OlNote(Graphics g, Rectangle a, string t)
    {
        Txt(g, t, fN, cSub, new RectangleF(a.X + 40, a.Y + 80, a.Width - 80, 60), sfCM);
    }

    void OlDraw(Graphics g)
    {
        olHits.Clear();
        if (OlOn && !OlLogged && olSub != 3) olSub = 3;
        if (olGate) olSub = 3;
        var a = new Rectangle(0, navH, VW, Math.Max(10, VH - navH));
        olView = a;
        using (var b = new SolidBrush(cBack)) g.FillRectangle(b, a);
        var st = g.Save();
        g.SetClip(a, CombineMode.Intersect);
        if (!OlOn) OlNote(g, a, "Le serveur Online n'est pas encore configuré dans cette version.");
        else if (olGate) DrawOlAccount(g, a);
        else if (olSub >= 10) DevDraw(g, olSub, a);
        else if (olSub == 3) DrawOlAccount(g, a);
        else if (!OlLogged)
        {
            OlNote(g, a, "Connecte-toi pour utiliser cette section.");
            OlBtn(g, new Rectangle(a.X + a.Width / 2 - 90, a.Y + 150, 180, 36), "Aller à la connexion", delegate { OlSetSub(3); }, true);
        }
        else if (olSub == 1) DrawOlPosts(g, a);
        else if (olSub == 2) DrawOlFriends(g, a);
        else if (olSub == 4) DrawOlHeld(g, a);
        else if (olSub == 5) DrawOlProfile(g, a);
        else if (olSub == 6) DrawOlShop(g, a);
        else if (olSub == 7) DrawOlSpeedrun(g, a);
        if (OlOn && OlLogged && (olSub == 1 || olSub == 4 || olSub == 5 || olSub == 7)) { int bpad = DrawSiteBanner(g, a); if (bpad > 0) olMax += bpad; }
        g.Restore(st);
    }

    int OlColX(Rectangle a, int w) { return a.X + (a.Width - w) / 2; }

    // ================= compte =================
    void OlAuth(bool create)
    {
        if (olBusy) return;
        string pseudo = OlVal(0).Trim(), pass = OlVal(1);
        if (pseudo.Length == 0 || pass.Length == 0) { olMsg = "Pseudo et mot de passe requis."; return; }
        if (create && !olPolicyOk)
        {
            string pol = "Politique de modération Online\n\n" +
                "• Les publications sont analysées par Plume avant d'être affichées ; celles jugées problématiques sont examinées par l'équipe.\n" +
                "• Les messages privés sont analysés sur ton PC. Seuls les contenus manifestement illégaux sont retirés et signalés à l'administrateur (extrait minimal, conservé 30 jours).\n" +
                "• Un appareil = un compte. Un compte banni perd l'accès à l'Online et son pseudo est réservé.\n\nAccepter pour créer le compte ?";
            if (Lang.Show(pol, "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            olPolicyOk = true;
        }
        string body = "{\"pseudo\":" + Js.Q(pseudo) + ",\"password\":" + Js.Q(pass) + ",\"device\":" + Js.Q(olDev) +
                      (create ? ",\"privacy\":" + Js.Q(olNewPublic ? "public" : "private") : "") + "}";
        olBusy = true; olMsg = "Connexion…"; olLastErr = null;
        OlCall("POST", create ? "/v1/register" : "/v1/login", body, delegate (int sc, Dictionary<string, object> jo)
        {
            olBusy = false;
            if (sc == 0) olGateOff = true;
            string tk = Js.S(jo, "token");
            if (sc == 200 && tk != null)
            {
                string ps = Js.S(jo, "pseudo") ?? pseudo;
                if (create && Sim) SimRecord(ps, tk, pass);
                olAccs.RemoveAll(delegate (OlAcc x) { return string.Equals(x.Pseudo, ps, StringComparison.OrdinalIgnoreCase); });
                var ac = new OlAcc(); ac.Token = tk; ac.Pseudo = ps;
                olAccs.Add(ac); olCur = olAccs.Count - 1;
                olRecovery = Js.S(jo, "recovery_code");
                olF[1] = ""; olF[2] = ""; olAdding = false; olMsg = null; olAv.Clear(); olTried.Clear();
                OlSave(); OlRefreshMe();
            }
            else { olMsg = OlErr(sc, jo); olLastErr = Js.S(jo, "error"); }
            Invalidate();
        });
    }

    void OlRecover()
    {
        string pseudo = OlVal(0).Trim(), code = OlVal(2).Trim(), np = OlVal(1);
        if (pseudo.Length == 0 || code.Length == 0 || np.Length < 8) { olMsg = "Indique le pseudo, le code de secours et un nouveau mot de passe (8 caractères minimum)."; return; }
        olBusy = true; olMsg = "Récupération…";
        OlCall("POST", "/v1/recover", "{\"pseudo\":" + Js.Q(pseudo) + ",\"recovery_code\":" + Js.Q(code) + ",\"new\":" + Js.Q(np) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olBusy = false;
            string tk = Js.S(jo, "token");
            if (sc == 200 && tk != null)
            {
                olAccs.RemoveAll(delegate (OlAcc x) { return string.Equals(x.Pseudo, pseudo, StringComparison.OrdinalIgnoreCase); });
                var ac = new OlAcc(); ac.Token = tk; ac.Pseudo = pseudo;
                olAccs.Add(ac); olCur = olAccs.Count - 1;
                olRecovery = Js.S(jo, "recovery_code");
                olF[1] = ""; olF[2] = ""; olMsg = null; OlSave(); OlRefreshMe();
            }
            else olMsg = "Récupération impossible : pseudo ou code incorrect.";
            Invalidate();
        });
    }

    void OlNameRequest()
    {
        string pseudo = OlVal(0).Trim();
        if (pseudo.Length == 0) { olMsg = "Indique le pseudo concerné."; return; }
        OlCall("POST", "/v1/name-request", "{\"pseudo\":" + Js.Q(pseudo) + ",\"message\":" + Js.Q(OlVal(3)) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olMsg = sc == 200 ? "Demande envoyée. L'administrateur l'examinera." : OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlLogout()
    {
        if (!OlLogged) return;
        OlCall("POST", "/v1/logout", "{}", null);
        olAccs.RemoveAt(olCur);
        olCur = olAccs.Count - 1;
        olMe = null; olRole = "user"; olAdmin = false; olFeed.Clear(); olPinned.Clear(); olPeer = null; olMsgs.Clear();
        OlSave(); Invalidate();
    }

    void OlSwitch(int i)
    {
        if (i < 0 || i >= olAccs.Count || i == olCur) return;
        olCur = i; olMe = null; olRole = "user"; olAdmin = false; olFeed.Clear(); olPinned.Clear(); olPeer = null; olMsgs.Clear();
        olAv.Clear(); olTried.Clear(); olUnread = 0; olReq = 0;
        OlSave(); OlRefreshMe();
    }

    void OlSaveBio()
    {
        OlCall("PATCH", "/v1/me", "{\"bio\":" + Js.Q(OlVal(3)) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olMsg = sc == 200 ? "Profil enregistré." : OlErr(sc, jo);
            OlRefreshMe();
        });
    }

    void OlPatch(string json)
    {
        OlCall("PATCH", "/v1/me", json, delegate (int sc, Dictionary<string, object> jo) { OlRefreshMe(); });
    }

    void OlPickAvatar()
    {
        string path;
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Choisis ta photo de profil");
            d.Filter = ImgFilter();
            if (d.ShowDialog() != DialogResult.OK) return;
            path = d.FileName;
        }
        OlUploadAvatarFile(path);
    }

    void OlUploadAvatarFile(string path, bool now = false)
    {
        try
        {
            byte[] jpg;
            using (var src = Image.FromFile(path))
            using (var bm = new Bitmap(128, 128))
            {
                using (var gg = Graphics.FromImage(bm))
                {
                    gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float s = Math.Max(128f / src.Width, 128f / src.Height);
                    float w = src.Width * s, h = src.Height * s;
                    gg.DrawImage(src, (128 - w) / 2f, (128 - h) / 2f, w, h);
                }
                using (var ms = new MemoryStream()) { bm.Save(ms, ImageFormat.Jpeg); jpg = ms.ToArray(); }
            }
            olDraftAv = jpg;
            if (now) OlCommitDrafts(); else { olMsg = "Photo prête : clique sur « Valider les modifications »."; Invalidate(); }
        }
        catch { olMsg = "Image illisible."; }
    }

    void OlDeleteAccount()
    {
        if (OlVal(1).Length == 0) { olMsg = "Saisis ton mot de passe dans le champ avant de supprimer le compte."; return; }
        if (Lang.Show("Supprimer définitivement ton compte Online ? Tes publications seront retirées.", "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        OlCall("DELETE", "/v1/me", "{\"password\":" + Js.Q(OlVal(1)) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) { olAccs.RemoveAt(olCur); olCur = olAccs.Count - 1; olMe = null; olRole = "user"; olAdmin = false; OlSave(); olMsg = "Compte supprimé."; }
            else olMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    // réglages du compte (photo, confidentialité, description, comptes de l'appareil, zone sensible) : affichés en bas de « Profil »
    int OlAcctTools(Graphics g, int x, int y, int w)
    {
        string priv = olMe != null ? Js.S(olMe, "privacy") : null;
        Txt(g, "Photo et confidentialité", fB, cText, new RectangleF(x, y, w, 22), sfLM); y += 28;
        OlBtn(g, new Rectangle(x, y, 150, 32), "Changer la photo", delegate { OlPickAvatar(); }, false);
        OlBtn(g, new Rectangle(x + 158, y, 100, 32), "Privé", delegate { OlPatch("{\"privacy\":\"private\"}"); }, priv != "public");
        OlBtn(g, new Rectangle(x + 264, y, 100, 32), "Public", delegate { OlPatch("{\"privacy\":\"public\"}"); }, priv == "public");
        y += 48;
        if (olDraftAv != null || olDraftBn != null)
        {
            Txt(g, "En attente : " + (olDraftAv != null ? Lang.T("photo") : "") + (olDraftAv != null && olDraftBn != null ? " + " : "") + (olDraftBn != null ? Lang.T("bannière") : ""), fN, Gold, new RectangleF(x, y, w - 330, 34), sfLM);
            OlBtn(g, new Rectangle(x + w - 320, y, 220, 34), "Valider les modifications", delegate { OlCommitDrafts(); }, true);
            OlBtn(g, new Rectangle(x + w - 94, y, 94, 34), "Annuler", delegate { olDraftAv = null; olDraftBn = null; olMsg = null; }, false);
            y += 46;
        }
        if (olMe != null && olF[3] == null) olF[3] = Js.S(olMe, "bio") ?? "";
        Txt(g, "Description", fB, cText, new RectangleF(x, y, w, 22), sfLM); y += 26;
        OlFld(g, new Rectangle(x, y, w - 130, 36), 3, "Quelques mots sur toi", false);
        OlBtn(g, new Rectangle(x + w - 122, y, 122, 36), "Enregistrer", delegate { OlSaveBio(); }, true); y += 52;
        Txt(g, "Comptes sur cet appareil", fB, cText, new RectangleF(x, y, w, 22), sfLM); y += 28;
        for (int i = 0; i < olAccs.Count; i++)
        {
            int ii = i;
            OlBtn(g, new Rectangle(x, y, w - 130, 32), olAccs[i].Pseudo + (i == olCur ? "  (actif)" : ""), delegate { OlSwitch(ii); }, i == olCur);
            y += 38;
        }
        OlBtn(g, new Rectangle(x, y, 200, 34), "Ajouter un compte", delegate { olAdding = true; olMsg = null; olF[0] = ""; olF[1] = ""; }, false);
        Txt(g, "Plus d'un compte demande l'accord de l'administrateur.", fS, cSub, new RectangleF(x + 208, y, w - 208, 34), sfLM);
        y += 52;
        if (olMsg != null) { Txt(g, olMsg, fN, Gold, new RectangleF(x, y, w, 24), sfLM); y += 30; }
        if (olRecovery != null) y = OlRecoveryBox(g, x, y, w);
        Txt(g, "Zone sensible", fB, cSub, new RectangleF(x, y, w, 22), sfLM); y += 26;
        OlFld(g, new Rectangle(x, y, w - 270, 36), 1, "Mot de passe (pour supprimer le compte)", true);
        OlBtn(g, new Rectangle(x + w - 262, y, 130, 36), "Se déconnecter", delegate { OlLogout(); }, false);
        OlBtn(g, new Rectangle(x + w - 126, y, 126, 36), "Supprimer", delegate { OlDeleteAccount(); }, false);
        y += 56;
        return y;
    }

    void DrawOlAccount(Graphics g, Rectangle a)
    {
        int w = Math.Min(560, a.Width - 40), x = OlColX(a, w), y = a.Y + 20 - olSy;
        if (olGate)
        {
            Txt(g, "Première étape : ton compte PLauncher Online", fT, cText, new RectangleF(x, y, w, 30), sfLM); y += 34;
            string intro = OlLogged ? "Compte prêt ! Note ton code de secours, la détection de tes jeux démarre juste après."
                                    : "Crée ton compte (ou connecte-toi si tu en as déjà un). Ensuite, PLauncher détecte automatiquement les jeux installés sur ce PC.";
            int ih = OlTextH(g, intro, fN, w);
            Txt(g, intro, fN, cSub, new RectangleF(x, y, w, ih + 4), sfLW); y += ih + 16;
            if (OlLogged)
            {
                if (olRecovery != null) y = OlRecoveryBox(g, x, y, w);
                else BeginInvoke((Action)OlGateDone);
                olMax = Math.Max(0, y + olSy - a.Bottom + 24);
                return;
            }
        }
        if (!OlLogged || olAdding)
        {
            if (!olGate) { Txt(g, olAdding ? "Ajouter un compte" : "Compte Online", fT, cText, new RectangleF(x, y, w, 30), sfLM); y += 34; }
            Txt(g, "Un compte par appareil.", fS, cSub, new RectangleF(x, y, w, 20), sfLM); y += 30;
            OlFld(g, new Rectangle(x, y, w, 36), 0, "Pseudo", false); y += 44;
            OlFld(g, new Rectangle(x, y, w, 36), 1, "Mot de passe (8 caractères minimum)", true); y += 44;
            OlFld(g, new Rectangle(x, y, w, 36), 2, "Code de secours (seulement si mot de passe oublié)", false); y += 48;
            Txt(g, "Type du nouveau compte :", fS, cSub, new RectangleF(x, y, 170, 30), sfLM);
            OlBtn(g, new Rectangle(x + 175, y, 110, 30), "Privé", delegate { olNewPublic = false; }, !olNewPublic);
            OlBtn(g, new Rectangle(x + 291, y, 110, 30), "Public", delegate { olNewPublic = true; }, olNewPublic);
            y += 44;
            int bw = (w - 16) / 3;
            OlBtn(g, new Rectangle(x, y, bw, 38), "Connexion", delegate { OlAuth(false); }, true);
            OlBtn(g, new Rectangle(x + bw + 8, y, bw, 38), "Créer le compte", delegate { OlAuth(true); }, false);
            OlBtn(g, new Rectangle(x + 2 * (bw + 8), y, bw, 38), "Récupérer", delegate { OlRecover(); }, false);
            y += 50;
            if (olMsg != null) { int hh = OlTextH(g, olMsg, fN, w); Txt(g, olMsg, fN, Gold, new RectangleF(x, y, w, hh + 4), sfLW); y += hh + 12; }
            if (olLastErr == "banned" || olLastErr == "pseudo_reserved")
            {
                Txt(g, "Demande de réattribution de pseudo (examinée par l'administrateur) :", fS, cSub, new RectangleF(x, y, w, 20), sfLM); y += 24;
                OlFld(g, new Rectangle(x, y, w, 36), 3, "Ton message à l'administrateur", false); y += 44;
                OlBtn(g, new Rectangle(x, y, 260, 34), "Envoyer la demande", delegate { OlNameRequest(); }, false); y += 44;
            }
            if (olRecovery != null) y = OlRecoveryBox(g, x, y, w);
            if (olAdding) { OlBtn(g, new Rectangle(x, y, 120, 34), "Annuler", delegate { olAdding = false; olMsg = null; }, false); y += 44; }
            if (olGate && olGateOff)
            {
                Txt(g, "Pas de connexion ? Tu pourras créer ton compte plus tard depuis l'onglet Online.", fS, cSub, new RectangleF(x, y, w, 20), sfLM); y += 26;
                OlBtn(g, new Rectangle(x, y, 260, 34), "Continuer hors ligne", delegate { OlGateDone(); }, false); y += 44;
            }
            olMax = Math.Max(0, y + olSy - a.Bottom + 24);
            return;
        }
        // connecté : tout est dans « Profil »
        y = OlAcctTools(g, x, y, w);
        olMax = Math.Max(0, y + olSy - a.Bottom + 24);
    }

    int OlRecoveryBox(Graphics g, int x, int y, int w)
    {
        var r = new Rectangle(x, y, w, 96);
        OlCard(g, r);
        Txt(g, "Ton code de secours (note-le, il ne sera plus affiché) :", fS, cSub, new RectangleF(x + 14, y + 8, w - 28, 20), sfLM);
        Txt(g, olRecovery, fT, Gold, new RectangleF(x + 14, y + 30, w - 28, 30), sfLM);
        string code = olRecovery;
        OlBtn(g, new Rectangle(x + 14, y + 60, 110, 28), "Copier", delegate { try { Clipboard.SetText(code); } catch { } }, false);
        OlBtn(g, new Rectangle(x + 132, y + 60, olGate ? 230 : 160, 28), olGate ? "J'ai noté le code, continuer" : "J'ai noté le code", delegate { olRecovery = null; if (olGate) OlGateDone(); }, true);
        return y + 108;
    }

    // ================= publications =================
    string OlSecKey(string s)
    {
        if (s == null) return "";
        s = s.Trim().TrimStart('#').ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-') sb.Append(ch); else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
        }
        string r = sb.ToString().Trim('-');
        return r.Length > 24 ? r.Substring(0, 24) : r;
    }

    static int OlLev(string a, string b)
    {
        int[] d = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) d[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int prev = d[0]; d[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int tmp = d[j];
                d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
                prev = tmp;
            }
        }
        return d[b.Length];
    }

    // propositions locales : la section la plus proche de ce qui est tapé, mise à jour à chaque lettre
    List<string> OlSecSuggest(string typed)
    {
        string q = OlSecKey(typed);
        var res = new List<string>();
        if (q.Length == 0)
        {
            if (olSecTop != null) res.Add(olSecTop);
            foreach (var kv in olSecList) { if (res.Count >= 6) break; if (!res.Contains(kv.Key)) res.Add(kv.Key); }
            return res;
        }
        var sc = new List<KeyValuePair<int, string>>();
        foreach (var kv in olSecList)
        {
            string n = kv.Key; int s;
            if (n == q) s = -1;
            else if (n.StartsWith(q)) s = 0;
            else if (n.Contains(q)) s = 1;
            else { int dd = OlLev(q, n.Length > q.Length ? n.Substring(0, q.Length) : n); if (dd > Math.Max(1, q.Length / 3)) continue; s = 2 + dd; }
            sc.Add(new KeyValuePair<int, string>(s, n));
        }
        sc.Sort(delegate (KeyValuePair<int, string> x, KeyValuePair<int, string> y) { return x.Key != y.Key ? x.Key.CompareTo(y.Key) : string.CompareOrdinal(x.Value, y.Value); });
        for (int i = 0; i < sc.Count && i < 6; i++) res.Add(sc[i].Value);
        return res;
    }

    void OlLoadSections()
    {
        olSecAt = Environment.TickCount;
        OlCall("GET", "/v1/sections", null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc != 200) return;
            olSecList.Clear();
            foreach (object sx in Js.A(jo, "list")) { string n = Js.S(sx, "name"); if (n != null) olSecList.Add(new KeyValuePair<string, long>(n, Js.N(sx, "n"))); }
            olSecTop = Js.S(jo, "top");
            if (olPTab == 2 && olSection == null && olSecTop != null) { olSection = olSecTop; OlLoadFeed(true); }
            Invalidate();
        });
    }

    bool OlSecExists(string n) { foreach (var kv in olSecList) if (kv.Key == n) return true; return false; }

    void OlSetPTab(int t)
    {
        olPTab = t; olSy = 0; olOpenPost = 0;
        if (t == 2 && olSection == null && olSecTop != null) olSection = olSecTop;
        olFeed.Clear(); olFeedNext = 0;
        OlLoadFeed(true);
        Invalidate();
    }

    void OlOpenSection(string name)
    {
        olSection = name; olF[13] = ""; if (tbMode == 10 && olFocus == 13) { tbText = ""; tbPos = 0; }
        OlSetPTab(2);
    }

    void OlLoadFeed(bool reset)
    {
        if (olFeedBusy && !reset) return;
        olFeedBusy = true;
        int gen = ++olFeedGen;
        string q;
        if (olPTab == 1) q = "/v1/feed?only=pinned";
        else if (olPTab == 2) q = olSection == null ? null : "/v1/feed?section=" + Uri.EscapeDataString(olSection) + (!reset && olFeedNext > 0 ? "&before=" + olFeedNext : "");
        else if (olPTab == 3) q = "/v1/feed?topic=mods" + (!reset && olFeedNext > 0 ? "&before=" + olFeedNext : "");
        else q = "/v1/feed" + (!reset && olFeedNext > 0 ? "?before=" + olFeedNext : "");
        if (q == null) { olFeedBusy = false; olFeed.Clear(); Invalidate(); return; }
        int myTab = olPTab;
        OlCall("GET", q, null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (gen != olFeedGen) return;
            olFeedBusy = false;
            if (sc == 200)
            {
                if (reset) { olFeed.Clear(); if (myTab != 2) { olPinned.Clear(); foreach (object px in Js.A(jo, "pinned")) { var pd = px as Dictionary<string, object>; if (pd != null) olPinned.Add(pd); } } }
                foreach (object fx in Js.A(jo, "posts")) { var fd = fx as Dictionary<string, object>; if (fd != null) olFeed.Add(fd); }
                olFeedNext = Js.N(jo, "next");
            }
            else olPostMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    static byte[] OlJpeg(string path)
    {
        using (var src = Image.FromFile(path))
        {
            float sc = Math.Min(1f, 1280f / Math.Max(src.Width, src.Height));
            int w = Math.Max(1, (int)(src.Width * sc)), h = Math.Max(1, (int)(src.Height * sc));
            ImageCodecInfo codec = null;
            foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") codec = c;
            if (codec == null) return null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                using (var bm = new Bitmap(w, h))
                {
                    using (var gg = Graphics.FromImage(bm))
                    {
                        gg.Clear(Color.White);
                        gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        gg.DrawImage(src, 0, 0, w, h);
                    }
                    using (var ms = new MemoryStream())
                    {
                        long q = attempt == 0 ? 78L : (attempt == 1 ? 62L : 50L);
                        using (var ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q);
                            bm.Save(ms, codec, ep);
                        }
                        if (ms.Length <= 380 * 1024 || attempt == 3) return ms.ToArray();
                    }
                }
                w = Math.Max(1, w * 3 / 4); h = Math.Max(1, h * 3 / 4);
            }
            return null;
        }
    }

    void OlPickPostImage()
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Ajouter une photo (3 par jour, 1 par heure)");
            d.Filter = ImgFilter();
            if (d.ShowDialog() != DialogResult.OK) return;
            try
            {
                var fi = new FileInfo(d.FileName);
                byte[] jp = OlJpeg(d.FileName);
                if (jp == null || jp.Length > 400 * 1024) { olPostMsg = "Image trop lourde même après réduction."; return; }
                olPostImg = jp; olPostImgName = fi.Name;
            }
            catch { olPostMsg = "Image illisible."; }
        }
    }

    void OlPublish()
    {
        string text = OlVal(4).Trim();
        if (text.Length == 0) return;
        if (olEditId != 0)
        {
            if (olBusy) return;
            olBusy = true; olPostMsg = "Enregistrement…";
            long eid = olEditId;
            OlCall("PUT", "/v1/posts/" + eid, "{\"text\":" + Js.Q(text) + "}", delegate (int sc, Dictionary<string, object> jo)
            {
                olBusy = false;
                if (sc == 200)
                {
                    olEditId = 0; olF[4] = ""; if (tbMode == 10 && olFocus == 4) { tbText = ""; tbPos = 0; }
                    olPostMsg = Js.S(jo, "status") == "held" ? "Modification en cours de vérification avant d'être affichée." : "Publication modifiée.";
                    OlLoadFeed(true);
                }
                else olPostMsg = Js.S(jo, "error") == "edit_expired" ? "Trop tard : on ne peut modifier un post que pendant 3 h." : OlErr(sc, jo);
                Invalidate();
            });
            return;
        }
        long wait = olNextPost - Environment.TickCount;
        if (wait > 0 && olNextPost != 0) { olPostMsg = "Prochaine publication possible dans " + (wait / 1000 / 60) + " min " + ((wait / 1000) % 60) + " s."; return; }
        if (olBusy) return;
        string mlink = OlIsModder ? OlVal(14).Trim() : "";
        if (mlink.Length > 0 && Lang.Show("Avant d'envoyer ce lien :\n\n- PLauncher n'héberge, ne vérifie et ne distribue aucun mod ni fichier.\n- Tu es seul responsable du contenu et du lien (droits d'auteur, conditions des jeux concernés).\n- N'envoie jamais de fichiers piratés ou protégés.\n\nTu confirmes ?", "Avertissement - Mods", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        olBusy = true; olPostMsg = "Publication…";
        Action<string> send = delegate (string media)
        {
            string secK = OlSecKey(OlVal(12));
            string extra = "";
            if (olModKeys != null && olModKeys.Count > 0) { var ek = new List<string>(); foreach (string mk2 in olModKeys) ek.Add(Js.Q(mk2)); extra += ",\"media2\":[" + string.Join(",", ek.ToArray()) + "]"; }
            if (mlink.Length > 0) extra += ",\"link\":" + Js.Q(mlink) + ",\"ack\":true";
            string body = "{\"text\":" + Js.Q(text) + (media != null ? ",\"media\":" + Js.Q(media) : "") + (secK.Length >= 2 ? ",\"section\":" + Js.Q(secK) : "") + extra + "}";
            OlCall("POST", "/v1/posts", body, delegate (int sc, Dictionary<string, object> jo)
            {
                olBusy = false;
                if (sc == 200)
                {
                    olNextPost = 0;   // le délai est imposé par le serveur (retry_after) : les admins n'en ont pas
                    olF[4] = ""; if (tbMode == 10 && olFocus == 4) { tbText = ""; tbPos = 0; }
                    olF[12] = ""; if (tbMode == 10 && olFocus == 12) { tbText = ""; tbPos = 0; }
                    olPostImg = null; olPostImgName = null; olSecAt = 0;
                    olModImgs.Clear(); olModKeys = null; olF[14] = ""; if (tbMode == 10 && olFocus == 14) { tbText = ""; tbPos = 0; }
                    if (Js.S(jo, "status") == "held") olPostMsg = "Ta publication est en cours de vérification avant d'être affichée.";
                    else { olPostMsg = null; OlLoadFeed(true); }
                }
                else
                {
                    if (Js.S(jo, "error") == "post_rate") { long ra = Js.N(jo, "retry_after"); olNextPost = Environment.TickCount + ra * 1000; }
                    olPostMsg = OlErr(sc, jo);
                }
                Invalidate();
            });
        };
        olModKeys = null;
        if (olModImgs.Count > 0) OlUploadMod(0, new List<string>(), send);
        else if (olPostImg != null)
        {
            OlRaw("PUT", "/v1/media", olPostImg, "application/octet-stream", null, delegate (int sc, byte[] bytes)
            {
                var jo = bytes == null ? null : Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                string key = Js.S(jo, "key");
                if (sc == 200 && key != null) send(key);
                else { olBusy = false; olPostMsg = OlErr(sc, jo); Invalidate(); }
            });
        }
        else send(null);
    }

    void OlLike(Dictionary<string, object> p)
    {
        long id = Js.N(p, "id");
        OlCall("POST", "/v1/posts/" + id + "/like", "{}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                bool liked = Js.B(jo, "liked");
                long n = Js.N(p, "likes") + (liked ? 1 : -1);
                p["likes"] = (double)Math.Max(0, n); p["liked"] = liked;
            }
            Invalidate();
        });
    }

    void OlToggleComments(long id)
    {
        if (olOpenPost == id) { olOpenPost = 0; return; }
        olOpenPost = id; olCmts.Clear();
        OlCall("GET", "/v1/posts/" + id + "/comments", null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) olCmts = Js.A(jo, "comments");
            Invalidate();
        });
    }

    void OlSendComment()
    {
        string t = OlVal(5).Trim();
        if (t.Length == 0 || olOpenPost == 0) return;
        long id = olOpenPost;
        OlCall("POST", "/v1/posts/" + id + "/comments", "{\"text\":" + Js.Q(t) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                olF[5] = ""; if (tbMode == 10 && olFocus == 5) { tbText = ""; tbPos = 0; }
                OlCall("GET", "/v1/posts/" + id + "/comments", null, delegate (int s2, Dictionary<string, object> j2) { if (s2 == 200) olCmts = Js.A(j2, "comments"); Invalidate(); });
            }
            else olPostMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    Image OlMediaImg(string key, bool keep)
    {
        Image im;
        if (olImg.TryGetValue(key, out im)) return im;
        if (olTried.ContainsKey("m:" + key)) return null;
        olTried["m:" + key] = true;
        try
        {
            foreach (string f in Directory.GetFiles(olGifDir, key + ".*"))
            {
                using (var src = Image.FromFile(f)) olImg[key] = new Bitmap(src);
                return olImg[key];
            }
        }
        catch { }
        string kk = key;
        OlRaw("GET", "/v1/media/" + key, null, null, null, delegate (int sc, byte[] bytes)
        {
            if (sc == 200 && bytes != null && bytes.Length > 12)
            {
                string ext = bytes[0] == 0x47 ? ".gif" : (bytes[0] == 0x89 ? ".png" : (bytes[0] == 0xFF ? ".jpg" : ".webp"));
                if (keep) try { File.WriteAllBytes(Path.Combine(olGifDir, kk + ext), bytes); } catch { }
                try { using (var ms = new MemoryStream(bytes)) using (var src = Image.FromStream(ms)) olImg[kk] = new Bitmap(src); } catch { }
            }
            Invalidate();
        });
        return null;
    }

    void OlDrawFit(Graphics g, Image im, Rectangle box)
    {
        float s = Math.Min((float)box.Width / im.Width, (float)box.Height / im.Height);
        if (s > 1f) s = 1f;
        float w = im.Width * s, h = im.Height * s;
        g.DrawImage(im, box.X, box.Y, w, h);
    }

    int OlDrawPost(Graphics g, int x, int y, int w, Dictionary<string, object> p, bool pinned)
    {
        string ps = Js.S(p, "pseudo") ?? "?", txt = Js.S(p, "text") ?? "", mk = Js.S(p, "media_key");
        long id = Js.N(p, "id");
        int th = OlTextH(g, txt, fN, w - 28);
        string bdg = Js.S(p, "badge");
        var links = new List<string>();
        if (bdg == "admin" || bdg == "supporter")
            foreach (System.Text.RegularExpressions.Match lm in System.Text.RegularExpressions.Regex.Matches(txt, @"https?://[^\s<>""]+"))
                if (links.Count < 3) links.Add(lm.Value);
        int lkH = links.Count * 24;
        var mxs = new List<string>();
        foreach (object mo in Js.A(p, "mx")) { string ms0 = mo as string; if (ms0 != null && mxs.Count < 2) mxs.Add(ms0); }
        string plink = Js.S(p, "link");
        int lnH = string.IsNullOrEmpty(plink) ? 0 : 66;
        int thH = mk != null && mxs.Count > 0 ? 100 : 0;
        int imgH = mk != null ? (mxs.Count > 0 ? 200 : 320) : 0;
        bool openC = olOpenPost == id;
        int cH = 0;
        if (openC)
        {
            cH = 44;
            foreach (object cx in olCmts) cH += 8 + Math.Max(20, OlTextH(g, Js.S(cx, "text") ?? "", fS, w - 60)) + 16;
        }
        int h = 56 + th + lkH + (imgH > 0 ? imgH + 8 : 0) + (thH > 0 ? thH + 8 : 0) + (lnH > 0 ? lnH + 8 : 0) + 44 + cH;
        var card = new Rectangle(x, y, w, h);
        if (card.Bottom >= olView.Y && card.Y <= olView.Bottom)
        {
            OlCard(g, card);
            var avr = new Rectangle(x + 14, y + 10, 36, 36);
            string pcs2 = Js.S(p, "cs");
            OlDrawAvC(g, avr, ps, pcs2);
            string pp = ps;
            OlAdd(avr, delegate { OlOpenProfile(pp); });
            if (CosmGet(pcs2, "text") >= 0) CosmText(g, ps, fB, CosmGet(pcs2, "text"), new RectangleF(x + 60, y + 10, w - 200, 20), sfLM);
            else Txt(g, ps, fB, cText, new RectangleF(x + 60, y + 10, w - 200, 20), sfLM);
            {
                int bx2 = x + 60 + (int)Lang.MS(g, ps, fB).Width + 8;
                string pb2 = Js.S(p, "badge");
                OlBadge(g, pb2, bx2, y + 12);
                int tw2 = OlTitlePill(g, pcs2, bx2 + (pb2 != null ? OlBadgeW(g, pb2) : 0), y + 11);
                OlTagPills(g, Js.S(p, "tg"), bx2 + (pb2 != null ? OlBadgeW(g, pb2) : 0) + tw2 + 4, y + 11);
            }
            string agoT = OlAgo(Js.N(p, "created_at"));
            Txt(g, agoT, fS, cSub, new RectangleF(x + 60, y + 29, w - 200, 18), sfLM);
            string psec = Js.S(p, "section");
            if (!string.IsNullOrEmpty(psec))
            {
                int sxx = x + 60 + (int)Lang.MS(g, agoT, fS).Width + 10;
                int swd = (int)Lang.MS(g, "#" + psec, fS).Width + 4;
                Txt(g, "#" + psec, fS, Gold, new RectangleF(sxx, y + 29, swd + 10, 18), sfLM);
                OlAdd(new Rectangle(sxx, y + 29, swd, 18), delegate { OlOpenSection(psec); });
            }
            if (pinned) Txt(g, "Épinglé", fB, Gold, new RectangleF(x + w - 110, y + 10, 96, 20), sfCM);
            Txt(g, txt, fN, cText, new RectangleF(x + 14, y + 54, w - 28, th + 4), sfLW);
            int cy = y + 56 + th + lkH;
            for (int li = 0; li < links.Count; li++)
            {
                string lu = links[li];
                string ld = lu.Length > 90 ? lu.Substring(0, 90) + "…" : lu;
                var lr = new Rectangle(x + 14, y + 56 + th + li * 24, w - 28, 22);
                Txt(g, ld, fN, Color.FromArgb(120, 170, 235), lr, sfLM);
                int lw2 = Math.Min(lr.Width, (int)Lang.MS(g, ld, fN).Width);
                using (var lp = new Pen(Color.FromArgb(120, 170, 235), 1f)) g.DrawLine(lp, lr.X, lr.Bottom - 3, lr.X + lw2, lr.Bottom - 3);
                OlAdd(new Rectangle(lr.X, lr.Y, lw2, lr.Height), delegate { OlOpenLink(lu); });
            }
            if (mk != null)
            {
                Image im = OlMediaImg(mk, false);
                var box = new Rectangle(x + 14, cy + 4, w - 28, imgH);
                if (im != null) OlDrawFrame(g, im, box); else { using (var pf = RA(box, 12)) using (var bf = new SolidBrush(Color.FromArgb(24, 24, 28))) g.FillPath(bf, pf); Txt(g, "Photo (chargement ou expirée)", fS, cSub, box, sfCM); }
                cy += imgH + 8;
                if (thH > 0)
                {
                    int tw3 = (w - 28 - 8 * (mxs.Count - 1)) / mxs.Count;
                    for (int ti2 = 0; ti2 < mxs.Count; ti2++)
                    {
                        Image im2 = OlMediaImg(mxs[ti2], false);
                        var tb2 = new Rectangle(x + 14 + ti2 * (tw3 + 8), cy + 4, tw3, thH);
                        if (im2 != null) OlDrawFrame(g, im2, tb2); else { using (var pf = RA(tb2, 10)) using (var bf = new SolidBrush(Color.FromArgb(24, 24, 28))) g.FillPath(bf, pf); }
                        string mkk = mxs[ti2];
                        OlAdd(tb2, delegate { OlOpenMedia(mkk); });
                    }
                    cy += thH + 8;
                }
            }
            if (lnH > 0)
            {
                var lk = new Rectangle(x + 14, cy + 4, w - 28, lnH - 4);
                using (var pl = RA(lk, 8))
                {
                    using (var bl = new SolidBrush(Color.FromArgb(30, 176, 120, 255))) g.FillPath(bl, pl);
                    using (var pn2 = new Pen(Color.FromArgb(140, 176, 120, 255), 1f)) g.DrawPath(pn2, pl);
                }
                Txt(g, "Lien : " + OlHost(plink), fB, cText, new RectangleF(lk.X + 12, lk.Y + 6, lk.Width - 140, 20), sfLM);
                Txt(g, "Lien externe non vérifié.", fS, cSub, new RectangleF(lk.X + 12, lk.Y + 28, lk.Width - 140, 20), sfLM);
                string plu = plink;
                OlBtn(g, new Rectangle(lk.Right - 118, lk.Y + 12, 106, 30), "Ouvrir...", delegate { OlOpenModLink(plu); }, false);
                cy += lnH + 8;
            }
            bool liked = Js.B(p, "liked");
            var lb = new Rectangle(x + 14, cy + 6, 110, 28);
            OlBtn(g, lb, "J'aime  " + Js.N(p, "likes"), delegate { OlLike(p); }, liked);
            OlBtn(g, new Rectangle(lb.Right + 8, cy + 6, 150, 28), "Commentaires  " + Js.N(p, "comments"), delegate { OlToggleComments(id); }, openC);
            if (string.Equals(ps, OlPseudo, StringComparison.OrdinalIgnoreCase) && (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds - Js.N(p, "created_at") < 3 * 3600 * 1000)
            {
                string etx = txt;
                OlBtn(g, new Rectangle(x + w - 226, y + 9, 100, 26), "Modifier", delegate
                {
                    olEditId = id; olF[4] = etx; olSy = 0; olPostImg = null; olPostImgName = null; olPostMsg = null;
                    OlFocusField(4); Invalidate();
                }, false);
            }
            bool canPin = olRole == "helper" || olRole == "supporter";
            if (canPin) OlBtn(g, new Rectangle(x + w - 126, cy + 6, 112, 28), pinned ? "Désépingler" : "Épingler", delegate { OlPin(id, !pinned); }, false);
            DevPost(g, new Rectangle(x + w - 14 - (canPin ? 134 : 0) - 190, cy + 6, 190, 28), id, ps);
            if (openC)
            {
                int yy = cy + 44;
                foreach (object cx in olCmts)
                {
                    string cp = Js.S(cx, "pseudo") ?? "?", ct = Js.S(cx, "text") ?? "";
                    int chh = Math.Max(20, OlTextH(g, ct, fS, w - 60));
                    Txt(g, cp, fS, Gold, new RectangleF(x + 14, yy, 90, 18), sfLM);
                    string cbd = Js.S(cx, "badge");
                    if (cbd != null) Txt(g, cbd == "admin" ? "ADMIN" : (cbd == "supporter" ? "SUPPORTER" : "HELPER"), fS, cbd == "admin" ? Color.FromArgb(226, 100, 100) : Gold, new RectangleF(x + 14, yy + 14, 90, 14), sfLM);
                    Txt(g, ct, fS, cText, new RectangleF(x + 106, yy, w - 120, chh + 2), sfLW);
                    yy += chh + 16;
                }
            }
        }
        return y + h + 12;
    }

    void DrawOlPosts(Graphics g, Rectangle a)
    {
        int w = Math.Min(660, a.Width - 40), x = OlColX(a, w), y = a.Y + 16 - olSy;
        if (olPTab == 3) y = DrawModsHeader(g, x, y, w);
        bool mdr = OlIsModder && olEditId == 0;
        int ex = mdr ? 40 : 0;
        var box = new Rectangle(x, y, w, 128 + ex);
        OlCard(g, box);
        OlFld(g, new Rectangle(x + 12, y + 12, w - 24, 38), 4, "Écris une publication (2000 caractères maximum)", false);
        string left = null;
        long wait = olNextPost - Environment.TickCount;
        if (olNextPost != 0 && wait > 0) left = "Prochaine publication dans " + (wait / 60000) + " min " + ((wait / 1000) % 60) + " s";
        if (olEditId != 0)
        {
            OlBtn(g, new Rectangle(x + 12, y + 60, 110, 30), "Annuler", delegate { olEditId = 0; olF[4] = ""; if (tbMode == 10 && olFocus == 4) { tbText = ""; tbPos = 0; } olPostMsg = null; }, false);
            left = "Modification d'une publication (possible jusqu'à 3 h après l'envoi).";
        }
        else if (mdr) OlBtn(g, new Rectangle(x + 12, y + 60, 110, 30), "Photos " + olModImgs.Count + "/3", delegate { OlPickModImage(); }, false);
        else OlBtn(g, new Rectangle(x + 12, y + 60, 110, 30), olPostImg != null ? "Photo (ajoutée)" : "Photo", delegate { OlPickPostImage(); }, false);
        if (mdr && olModImgs.Count > 0) OlBtn(g, new Rectangle(x + 128, y + 60, 90, 30), "Retirer", delegate { olModImgs.Clear(); }, false);
        else if (olPostImg != null && olEditId == 0) OlBtn(g, new Rectangle(x + 128, y + 60, 90, 30), "Retirer", delegate { olPostImg = null; olPostImgName = null; }, false);
        if (mdr) OlFld(g, new Rectangle(x + 12, y + 96, w - 24, 30), 14, "Lien du mod (https://...) - facultatif", false);
        OlBtn(g, new Rectangle(x + w - 132, y + 60, 120, 30), olEditId != 0 ? "Enregistrer" : "Publier", delegate { OlPublish(); }, true);
        if (olEditId == 0) OlFld(g, new Rectangle(x + 226, y + 60, Math.Max(120, w - 226 - 144), 30), 12, "# Section (facultatif)", false);
        if (olEditId == 0 && tbMode == 10 && olFocus == 12)
        {
            int sx2 = x + 12;
            string typed12 = OlVal(12), key12 = OlSecKey(typed12);
            var sgc = OlSecSuggest(typed12);
            if (key12.Length >= 2 && !sgc.Contains(key12)) sgc.Insert(0, key12);
            Txt(g, "Sections :", fS, cSub, new RectangleF(sx2, y + 98 + ex, 70, 18), sfLM); sx2 += 72;
            foreach (string sn in sgc)
            {
                if (sx2 > x + w - 90) break;
                string lbl = "#" + sn + (OlSecKey(typed12) == sn && !OlSecExists(sn) ? " (nouvelle)" : "");
                int pw = (int)Lang.MS(g, lbl, fS).Width + 16;
                var pr2 = new Rectangle(sx2, y + 96 + ex, pw, 22);
                using (var pp2 = RA(pr2, 11)) using (var pb2 = new SolidBrush(Color.FromArgb(40, Gold))) g.FillPath(pb2, pp2);
                Txt(g, lbl, fS, Gold, pr2, sfCM);
                string pick = sn;
                OlAdd(pr2, delegate { olF[12] = pick; OlFocusField(12); tbPos = pick.Length; Invalidate(); });
                sx2 += pw + 6;
            }
        }
        else Txt(g, left ?? olPostMsg ?? "Vérifié par Plume avant affichage.", fS, cSub, new RectangleF(x + 12, y + 96 + ex, w - 24, 22), sfLM);
        y += 140 + ex;
        {
            string[] tn = { "Principal", "Épinglés", olSection != null && olPTab == 2 ? "Section #" + olSection : "Section", "Mods" };
            int px0 = x;
            for (int ti = 0; ti < 4; ti++)
            {
                int pw = (int)Lang.MS(g, tn[ti], fB).Width + 32;
                var pr = new Rectangle(px0, y, pw, 32);
                bool on = olPTab == ti;
                using (var pp = RA(pr, 16))
                {
                    using (var pb = new SolidBrush(on ? Gold : Color.FromArgb(30, tint))) g.FillPath(pb, pp);
                }
                Txt(g, tn[ti], fB, on ? Color.FromArgb(40, 30, 0) : cText, pr, sfCM);
                int tj = ti;
                OlAdd(pr, delegate { if (olPTab != tj) OlSetPTab(tj); });
                px0 += pw + 8;
            }
            y += 44;
        }
        if (olPTab == 2)
        {
            OlFld(g, new Rectangle(x, y, w, 36), 13, "Cherche une section : tape pour voir la plus proche (Entrée = ouvrir)", false);
            y += 44;
            int sx3 = x;
            foreach (string sn in OlSecSuggest(OlVal(13)))
            {
                string lbl = "#" + sn;
                int pw = (int)Lang.MS(g, lbl, fS).Width + 18;
                if (sx3 + pw > x + w) break;
                var pr3 = new Rectangle(sx3, y, pw, 26);
                bool cur = sn == olSection;
                using (var pp3 = RA(pr3, 13)) using (var pb3 = new SolidBrush(cur ? Gold : Color.FromArgb(40, Gold))) g.FillPath(pb3, pp3);
                Txt(g, lbl, fS, cur ? Color.FromArgb(40, 30, 0) : Gold, pr3, sfCM);
                string pk3 = sn;
                OlAdd(pr3, delegate { OlOpenSection(pk3); });
                sx3 += pw + 6;
            }
            y += 38;
            if (olSection == null) { Txt(g, "Aucune section. Publie avec « # Section » pour en créer une.", fS, cSub, new RectangleF(x, y, w, 24), sfLM); y += 30; }
        }
        if (olPTab == 1) foreach (var pn in olPinned) y = OlDrawPost(g, x, y, w, pn, true);
        else foreach (var pf in olFeed) y = OlDrawPost(g, x, y, w, pf, false);
        if (olPTab == 1 && olPinned.Count == 0) { Txt(g, "Aucune publication épinglée.", fN, cSub, new RectangleF(x, y, w, 40), sfCM); y += 50; }
        else if (olPTab != 1 && olFeedNext > 0) { OlBtn(g, new Rectangle(x + w / 2 - 90, y, 180, 34), "Charger plus", delegate { OlLoadFeed(false); }, false); y += 46; }
        else if (olPTab != 1 && olFeed.Count == 0 && (olPTab != 2 || olSection != null)) { Txt(g, olFeedBusy ? "Chargement…" : "Aucune publication pour l'instant.", fN, cSub, new RectangleF(x, y, w, 40), sfCM); y += 50; }
        if (olOpenPost != 0)
        {
            // champ de commentaire fixé en bas de la zone
            var cr = new Rectangle(x, a.Bottom - 54, w, 44);
            OlCard(g, cr);
            OlFld(g, new Rectangle(cr.X + 8, cr.Y + 4, w - 130, 36), 5, "Écrire un commentaire", false);
            OlBtn(g, new Rectangle(cr.Right - 112, cr.Y + 6, 104, 32), "Envoyer", delegate { OlSendComment(); }, true);
            y += 56;
        }
        olMax = Math.Max(0, y + olSy - a.Bottom + 24);
    }

    // ================= validation (supporteur) =================
    void OlLoadHeld()
    {
        OlCall("GET", "/v1/support/posts", null, delegate (int sc, Dictionary<string, object> jo)
        {
            olHeld.Clear();
            if (sc == 200) foreach (object hx in Js.A(jo, "posts")) { var hd = hx as Dictionary<string, object>; if (hd != null) olHeld.Add(hd); }
            else olPostMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlDecideHeld(long id, string decision)
    {
        if (decision == "delete" && Lang.Show("Supprimer définitivement cette publication ?", "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        OlCall("POST", "/v1/support/posts/" + id + "/decide", "{\"decision\":" + Js.Q(decision) + ",\"confirm\":true}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) OlLoadHeld(); else { olPostMsg = OlErr(sc, jo); Invalidate(); }
        });
    }

    void DrawOlHeld(Graphics g, Rectangle a)
    {
        int w = Math.Min(660, a.Width - 40), x = OlColX(a, w), y = a.Y + 16 - olSy;
        Txt(g, "Publications en attente de validation", fT, cText, new RectangleF(x, y, w, 30), sfLM); y += 32;
        Txt(g, "Retenues par Plume. Croix verte : autoriser, rouge : supprimer.", fS, cSub, new RectangleF(x, y, w, 20), sfLM); y += 30;
        if (olHeld.Count == 0) Txt(g, "Rien à valider.", fN, cSub, new RectangleF(x, y + 20, w, 30), sfCM);
        foreach (var hp in olHeld)
        {
            string txt = Js.S(hp, "text") ?? "";
            int th = OlTextH(g, txt, fN, w - 120);
            int h = Math.Max(96, 74 + th);
            var card = new Rectangle(x, y, w, h);
            if (card.Bottom >= olView.Y && card.Y <= olView.Bottom)
            {
                OlCard(g, card);
                Txt(g, (Js.S(hp, "pseudo") ?? "?") + "  ·  " + OlAgo(Js.N(hp, "created_at")), fB, cText, new RectangleF(x + 14, y + 8, w - 140, 20), sfLM);
                Txt(g, txt, fN, cText, new RectangleF(x + 14, y + 32, w - 120, th + 4), sfLW);
                Txt(g, "Plume : " + (Js.S(hp, "p_cat") ?? "?") + " (risque " + Js.N(hp, "p_risk") + ") - " + (Js.S(hp, "p_expl") ?? ""), fS, Gold, new RectangleF(x + 14, y + 36 + th, w - 120, 34), sfLW);
                long hid = Js.N(hp, "id");
                OlIcon(g, new Rectangle(x + w - 96, y + 20, 38, 38), 1, delegate { OlDecideHeld(hid, "allow"); });
                OlIcon(g, new Rectangle(x + w - 52, y + 20, 38, 38), 0, delegate { OlDecideHeld(hid, "delete"); });
            }
            y += h + 10;
        }
        if (olPostMsg != null) Txt(g, olPostMsg, fS, Gold, new RectangleF(x, y, w, 20), sfLM);
        olMax = Math.Max(0, y + olSy - a.Bottom + 40);
    }

    // ================= amis et messages privés =================
    void OlLoadFriends()
    {
        OlCall("GET", "/v1/social", null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                olFriends = Js.A(jo, "friends"); olFollowing = Js.A(jo, "following"); olFollowers = Js.A(jo, "followers");
                olReqs = Js.A(jo, "requests"); olChats = Js.A(jo, "chats");
                olFriendsAt = Environment.TickCount; if (olFriendsAt == 0) olFriendsAt = 1;
            }
            Invalidate();
        });
    }

    void OlSearch()
    {
        string q = OlVal(6).Trim();
        if (q.Length < 2) { olSearchRes = null; return; }
        OlCall("GET", "/v1/search?q=" + Uri.EscapeDataString(q), null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) olSearchRes = Js.A(jo, "users");
            Invalidate();
        });
    }

    void OlAnswerRequest(string pseudo, bool accept)
    {
        OlCall("POST", "/v1/follow/requests/" + Uri.EscapeDataString(pseudo), "{\"accept\":" + (accept ? "true" : "false") + "}", delegate (int sc, Dictionary<string, object> jo) { OlLoadFriends(); });
    }

    void OlOpenPeer(string pseudo)
    {
        olPeer = pseudo; olPeerProf = null; olMsgs.Clear(); olLastId = 0; olConvBack = 0; olDmMsg = null; olCanSend = false; olGifStrip = false;
        olTrade = null; olTrPage = 0; if (trTimer != null) trTimer.Stop();
        OlLoadPeerProfile();
        OlFetchMsgs();
        OlFocusField(7);
    }

    void OlLoadPeerProfile()
    {
        string peer = olPeer;
        if (peer == null) return;
        OlCall("GET", "/v1/users/" + Uri.EscapeDataString(peer), null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (peer == olPeer) olPeerProf = sc == 200 ? jo : null;
            Invalidate();
        });
    }

    void OlRelation(string verb)
    {
        string peer = olPeer;
        if (peer == null) return;
        string path = verb == "block" ? "/v1/block/" : "/v1/follow/";
        string method = verb == "unfollow" ? "DELETE" : "POST";
        if (verb == "block" && Lang.Show("Bloquer " + peer + " ?", "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        OlCall(method, path + Uri.EscapeDataString(peer), method == "POST" ? "{}" : null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (verb == "block" && sc == 200) { olPeer = null; olMsgs.Clear(); }
            OlLoadPeerProfile(); OlLoadFriends(); OlFetchMsgs();
        });
    }

    void OlReport(string subject, string text, PlumeResult v, string kind)
    {
        string ex = text.Length > 500 ? text.Substring(0, 500) : text;
        string note = v.Category + " r" + v.Risk + " c" + v.Conf.ToString(System.Globalization.CultureInfo.InvariantCulture);
        OlCall("POST", "/v1/report", "{\"kind\":" + Js.Q(kind) + ",\"subject\":" + Js.Q(subject) + ",\"excerpt\":" + Js.Q(ex) + ",\"client_expl\":" + Js.Q(note) + "}", null);
    }

    void OlFetchMsgs()
    {
        string peer = olPeer;
        if (peer == null || !OlLogged) return;
        OlCall("GET", "/v1/dm/" + Uri.EscapeDataString(peer) + "?after=" + olLastId, null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (peer != olPeer) return;
            if (sc != 200) { if (sc == 404) olDmMsg = "Utilisateur introuvable."; Invalidate(); return; }
            olCanSend = Js.B(jo, "can_send"); olPeerBadge = Js.S(jo, "peer_badge"); olMyBadge = Js.S(jo, "my_badge"); olPeerCs = Js.S(jo, "peer_cosm");
            if (jo != null && jo.ContainsKey("trade")) OlSetTrade(jo["trade"]);
            bool added = false;
            foreach (object mx in Js.A(jo, "msgs"))
            {
                var msg = mx as Dictionary<string, object>;
                if (msg == null) continue;
                long mid = Js.N(msg, "id");
                if (mid > olLastId) olLastId = mid;
                bool dup = false;
                foreach (var ex in olMsgs) if (Js.N(ex, "id") == mid) { dup = true; break; }
                if (dup) continue;
                if (!Js.B(msg, "mine") && !Js.B(msg, "sys"))
                {
                    string t = Js.S(msg, "text") ?? "";
                    if (t.Length > 0)
                    {
                        var v = PlumeEngine.Assess(t);
                        if (v.Risk >= 3)
                        {
                            // analyse locale : contenu manifestement illégal -> retiré et signalé à l'administrateur
                            OlReport(peer, t, v, "auto");
                            OlCall("POST", "/v1/dm/msg/" + mid, "{}", null);
                            var sysm = new Dictionary<string, object>();
                            sysm["sys"] = true; sysm["id"] = (double)mid; sysm["text"] = "Message retiré par Plume (contenu manifestement illégal).";
                            olMsgs.Add(sysm); added = true;
                            continue;
                        }
                    }
                }
                string mk = Js.S(msg, "media");
                if (mk != null) OlMediaImg(mk, true);
                olMsgs.Add(msg); added = true;
            }
            if (added) olConvBack = 0;
            Invalidate();
        });
    }

    void OlSendDm(string text, string media)
    {
        if (olPeer == null || !olCanSend) return;
        if (text.Length == 0 && media == null) return;
        if (media == null && text.StartsWith("/") && OlDmCmd(text)) return;
        if (text.Length > 0)
        {
            var v = PlumeEngine.Assess(text);
            if (v.Risk >= 3) { OlReport(olPeer, text, v, "auto"); olDmMsg = "Message bloqué par Plume : contenu manifestement illégal. Un rapport a été envoyé."; return; }
            if (v.Risk == 2) OlReport(olPeer, text, v, "auto");
        }
        if (olDmBusy) return;                 // un envoi est déjà en cours : on ignore les clics/Entrée répétés
        olDmBusy = true;
        string peer = olPeer;
        string body = "{\"text\":" + Js.Q(text) + (media != null ? ",\"media\":" + Js.Q(media) : "") + "}";
        if (text.Length > 0) { olF[7] = ""; if (tbMode == 10 && olFocus == 7) { tbText = ""; tbPos = 0; } }
        OlCall("POST", "/v1/dm/" + Uri.EscapeDataString(peer), body, delegate (int sc, Dictionary<string, object> jo)
        {
            olDmBusy = false;
            if (sc == 200) { olDmMsg = null; OlFetchMsgs(); }
            else
            {
                olDmMsg = OlErr(sc, jo);
                if (text.Length > 0 && string.IsNullOrEmpty(olF[7])) { olF[7] = text; if (tbMode == 10 && olFocus == 7) { tbText = text; tbPos = text.Length; } }
            }
            Invalidate();
        });
    }

    void OlSendImageBytes(byte[] data)
    {
        if (olPeer == null || !olCanSend) return;
        if (data.Length > 5 * 1024 * 1024) { olDmMsg = "Image trop lourde (5 Mo maximum)."; return; }
        string ext = data.Length > 4 && data[0] == 0x47 ? ".gif" : (data.Length > 4 && data[0] == 0x89 ? ".png" : (data.Length > 4 && data[0] == 0xFF ? ".jpg" : ".webp"));
        try { File.WriteAllBytes(Path.Combine(olGifDir, "sent" + DateTime.UtcNow.Ticks + ext), data); } catch { }
        olDmMsg = "Envoi de l'image…";
        OlRaw("PUT", "/v1/media", data, "application/octet-stream", null, delegate (int sc, byte[] bytes)
        {
            var jo = bytes == null ? null : Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
            string key = Js.S(jo, "key");
            if (sc == 200 && key != null) { olDmMsg = null; OlSendDm("", key); }
            else { olDmMsg = OlErr(sc, jo); Invalidate(); }
        });
    }

    void OlPickDmImage()
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Envoyer une image ou un GIF (5 Mo maximum)");
            d.Filter = Lang.T("Images et GIF|*.gif;*.png;*.jpg;*.jpeg;*.webp");
            if (d.ShowDialog() != DialogResult.OK) return;
            try { OlSendImageBytes(File.ReadAllBytes(d.FileName)); } catch { olDmMsg = "Image illisible."; }
        }
    }

    List<FileInfo> OlSavedGifs()
    {
        var res = new List<FileInfo>();
        try
        {
            foreach (var f in new DirectoryInfo(olGifDir).GetFiles())
            {
                string e = f.Extension.ToLowerInvariant();
                if (e == ".gif" || e == ".png" || e == ".jpg") res.Add(f);
            }
            res.Sort(delegate (FileInfo x, FileInfo y) { return y.LastWriteTimeUtc.CompareTo(x.LastWriteTimeUtc); });
            if (res.Count > 12) res.RemoveRange(12, res.Count - 12);
        }
        catch { }
        return res;
    }

    Image OlThumbOf(string path)
    {
        Image im;
        if (olImg.TryGetValue("f:" + path, out im)) return im;
        olImg["f:" + path] = null;
        try { using (var src = Image.FromFile(path)) olImg["f:" + path] = new Bitmap(src); } catch { }
        return olImg["f:" + path];
    }

    int OlPersonRow(Graphics g, int x, int y, int w, string pseudo, string sub, bool online, int unread, Action click)
    {
        var r = new Rectangle(x, y, w, 46);
        if (r.Bottom > olView.Y + 54 && r.Y < olView.Bottom)
        {
            bool cur = string.Equals(pseudo, olPeer, StringComparison.OrdinalIgnoreCase);
            if (cur) using (var b = new SolidBrush(Color.FromArgb(28, Gold))) g.FillRectangle(b, r);
            OlDrawAv(g, new Rectangle(x + 10, y + 7, 32, 32), pseudo);
            if (online) using (var b = new SolidBrush(Color.FromArgb(70, 190, 100))) g.FillEllipse(b, x + 34, y + 31, 9, 9);
            Txt(g, pseudo, fB, cText, new RectangleF(x + 50, y + 4, w - 100, 20), sfLM);
            Txt(g, sub ?? "", fS, cSub, new RectangleF(x + 50, y + 24, w - 100, 18), sfLM);
            if (unread > 0)
            {
                using (var b = new SolidBrush(Color.FromArgb(226, 100, 100))) g.FillEllipse(b, r.Right - 30, y + 14, 18, 18);
                Txt(g, unread.ToString(), fS, Color.White, new Rectangle(r.Right - 30, y + 14, 18, 18), sfCM);
            }
            OlAdd(r, click);
        }
        return y + 46;
    }

    void DrawOlFriends(Graphics g, Rectangle a)
    {
        int lw = Math.Max(220, Math.Min(320, a.Width / 3));
        var left = new Rectangle(a.X, a.Y, lw, a.Height);
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, left);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, left.Right - 1, left.Y, left.Right - 1, left.Bottom);
        var st = g.Save();
        g.SetClip(new Rectangle(left.X, a.Y + 54, lw - 1, a.Height - 54), CombineMode.Intersect);
        int y = a.Y + 58 - olSy;
        if (olSearchRes != null)
        {
            Txt(g, "Résultats", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
            foreach (object ux in olSearchRes)
            {
                string up = Js.S(ux, "pseudo") ?? "?";
                y = OlPersonRow(g, left.X, y, lw, up, Js.S(ux, "privacy") == "public" ? "Compte public" : "Compte privé", false, 0, delegate { OlOpenPeer(up); });
            }
            if (olSearchRes.Count == 0) { Txt(g, "Aucun résultat.", fS, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 26; }
        }
        else
        {
            if (olReqs.Count > 0)
            {
                Txt(g, "Demandes d'abonnement", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
                foreach (object rx in olReqs)
                {
                    string rp = Js.S(rx, "pseudo") ?? "?";
                    int ry = y;
                    y = OlPersonRow(g, left.X, y, lw - 90, rp, "veut te suivre", false, 0, delegate { OlOpenPeer(rp); });
                    OlIcon(g, new Rectangle(left.Right - 84, ry + 5, 36, 36), 1, delegate { OlAnswerRequest(rp, true); });
                    OlIcon(g, new Rectangle(left.Right - 44, ry + 5, 36, 36), 0, delegate { OlAnswerRequest(rp, false); });
                }
                y += 6;
            }
            Txt(g, "Conversations", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
            if (botRoom != null)
            {
                var pr = new Rectangle(left.X, y, lw, 46);
                if (pr.Bottom > a.Y + 54 && pr.Y < a.Bottom)
                {
                    if (pr.Contains(mouse)) using (var hb2 = new SolidBrush(Color.FromArgb(18, tint))) g.FillRectangle(hb2, pr);
                    DrawBotAv(g, new Rectangle(pr.X + 12, pr.Y + 5, 36, 36));
                    Txt(g, botRoom.Label, fB, cText, new RectangleF(pr.X + 58, pr.Y + 4, lw - 70, 20), sfLM);
                    Txt(g, botTyping ? "écrit…" : "Assistant local · parle-lui", fS, cSub, new RectangleF(pr.X + 58, pr.Y + 24, lw - 70, 18), sfLM);
                    OlAdd(pr, delegate { OlSetSub(0); SelectRoom(botRoom); });
                }
                y += 46;
            }
            foreach (object cx in olChats)
            {
                string cp = Js.S(cx, "pseudo") ?? "?";
                y = OlPersonRow(g, left.X, y, lw, cp, (Js.B(cx, "mine") ? "Toi : " : "") + (Js.S(cx, "last") ?? ""), Js.B(cx, "online"), (int)Js.N(cx, "unread"), delegate { OlOpenPeer(cp); });
            }
            if (olChats.Count == 0) { Txt(g, "Aucune conversation.", fS, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 26; }
            y += 6;
            Txt(g, "Amis (abonnement mutuel)", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
            foreach (object fx in olFriends)
            {
                string fp = Js.S(fx, "pseudo") ?? "?";
                y = OlPersonRow(g, left.X, y, lw, fp, Js.B(fx, "online") ? "En ligne" : "", Js.B(fx, "online"), 0, delegate { OlOpenPeer(fp); });
            }
            if (olFriends.Count == 0) { Txt(g, "Abonne-toi à quelqu'un qui te suit aussi pour devenir amis.", fS, cSub, new RectangleF(left.X + 14, y, lw - 28, 40), sfLW); y += 46; }
            if (olFollowing.Count > 0)
            {
                y += 6;
                Txt(g, "Abonnements", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
                foreach (object gx in olFollowing)
                {
                    string gp = Js.S(gx, "pseudo") ?? "?";
                    y = OlPersonRow(g, left.X, y, lw, gp, Js.B(gx, "online") ? "En ligne" : "", Js.B(gx, "online"), 0, delegate { OlOpenPeer(gp); });
                }
            }
            if (olFollowers.Count > 0)
            {
                y += 6;
                Txt(g, "Abonnés", fB, cSub, new RectangleF(left.X + 14, y, lw - 28, 20), sfLM); y += 24;
                foreach (object hx in olFollowers)
                {
                    string hp = Js.S(hx, "pseudo") ?? "?";
                    y = OlPersonRow(g, left.X, y, lw, hp, Js.B(hx, "online") ? "En ligne" : "", Js.B(hx, "online"), 0, delegate { OlOpenPeer(hp); });
                }
            }
        }
        olMax = Math.Max(0, y + olSy - a.Bottom + 20);
        g.Restore(st);
        // en-tête de la liste : champ de recherche (dessiné après la liste pour rester prioritaire)
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, new Rectangle(left.X, a.Y, lw - 1, 54));
        OlFld(g, new Rectangle(left.X + 12, a.Y + 10, lw - 24, 34), 6, "Rechercher un pseudo (Entrée)", false);
        DrawOlPeer(g, new Rectangle(a.X + lw, a.Y, a.Width - lw, a.Height));
    }

    void DrawOlPeer(Graphics g, Rectangle a)
    {
        olConvRect = Rectangle.Empty;
        if (olPeer == null) { Txt(g, "Choisis une personne pour voir son profil et lui écrire.", fN, cSub, new RectangleF(a.X + 20, a.Y + 80, a.Width - 40, 40), sfCM); return; }
        var P = olPeerProf;
        int x = a.X + 16, w = a.Width - 32;
        var hd = new Rectangle(x, a.Y + 12, w, 104);
        OlCard(g, hd);
        string dcs = P != null ? Js.S(P, "cosm") : olPeerCs;
        OlDrawAvC(g, new Rectangle(x + 14, hd.Y + 14, 64, 64), olPeer, dcs);
        if (CosmGet(dcs, "text") >= 0) CosmText(g, olPeer, fT, CosmGet(dcs, "text"), new RectangleF(x + 90, hd.Y + 8, w - 110, 28), sfLM);
        else Txt(g, olPeer, fT, cText, new RectangleF(x + 90, hd.Y + 8, w - 110, 28), sfLM);
        string ppn = olPeer;
        OlAdd(new Rectangle(x + 14, hd.Y + 8, 240, 62), delegate { OlOpenProfile(ppn); });
        OlBadge(g, olPeerBadge, x + 90 + (int)Lang.MS(g, olPeer, fT).Width + 8, hd.Y + 14);
        if (P != null)
        {
            string role = Js.S(P, "role");
            Txt(g, Js.N(P, "followers") + " abonnés  ·  " + Js.N(P, "following") + " abonnements  ·  " + Js.N(P, "posts") + " publications" + (Js.B(P, "online") ? "  ·  en ligne" : ""), fS, cSub, new RectangleF(x + 90, hd.Y + 36, w - 110, 18), sfLM);
            string bio = Js.S(P, "bio") ?? "";
            Txt(g, bio, fS, cText, new RectangleF(x + 90, hd.Y + 54, w - 110, 22), sfLM);
            string rel = Js.S(P, "relation");
            bool pub = Js.S(P, "privacy") == "public";
            int bx = x + 90;
            if (rel == "none") { OlBtn(g, new Rectangle(bx, hd.Y + 74, 150, 26), pub ? "Suivre" : "Demander à suivre", delegate { OlRelation("follow"); }, true); bx += 158; }
            else if (rel == "pending") { OlBtn(g, new Rectangle(bx, hd.Y + 74, 150, 26), "Annuler la demande", delegate { OlRelation("unfollow"); }, false); bx += 158; }
            else if (rel == "following") { OlBtn(g, new Rectangle(bx, hd.Y + 74, 150, 26), "Ne plus suivre", delegate { OlRelation("unfollow"); }, false); bx += 158; }
            if (rel != "self") OlBtn(g, new Rectangle(bx, hd.Y + 74, 90, 26), "Bloquer", delegate { OlRelation("block"); }, false);
            OlBtn(g, new Rectangle(bx + 98, hd.Y + 74, 90, 26), "Profil", delegate { OlOpenProfile(ppn); }, false);
            if (rel != "self" && olTrade == null) OlBtn(g, new Rectangle(bx + 196, hd.Y + 74, 100, 26), "Échanger", delegate { OlTradeAct("start", null); }, false);
        }
        int inputY = a.Bottom - 54;
        int stripH = olGifStrip ? 78 : 0;
        int trH = olTrade != null ? (Js.S(olTrade, "state") == "req" ? 84 : 262) : 0;
        if (trH > 0) DrawOlTrade(g, new Rectangle(x, hd.Bottom + 8, w, trH));
        int trOff = trH > 0 ? trH + 8 : 0;
        var conv = new Rectangle(x, hd.Bottom + 8 + trOff, w, Math.Max(40, inputY - stripH - hd.Bottom - 20 - trOff));
        olConvRect = conv;
        var st = g.Save();
        g.SetClip(conv, CombineMode.Intersect);
        // hauteurs puis dessin du bas vers le haut
        int maxW = (int)(conv.Width * 0.7f);
        var hs = new int[olMsgs.Count];
        int total = 0;
        for (int i = 0; i < olMsgs.Count; i++)
        {
            var m = olMsgs[i];
            string t = Js.S(m, "text") ?? "";
            bool sys = Js.B(m, "sys");
            int h = 0;
            if (Js.S(m, "media") != null) h += 128;
            if (t.Length > 0) h += OlTextH(g, t, sys ? fS : fN, maxW - 24) + 18;
            hs[i] = Math.Max(h, 30) + 8;
            total += hs[i];
        }
        olConvBack = Math.Max(0, Math.Min(olConvBack, total - conv.Height));
        int yy = conv.Bottom - 4 + olConvBack;
        for (int i = olMsgs.Count - 1; i >= 0; i--)
        {
            var m = olMsgs[i];
            yy -= hs[i];
            if (yy + hs[i] < conv.Y || yy > conv.Bottom) continue;
            string t = Js.S(m, "text") ?? "";
            bool mine = Js.B(m, "mine"), sys = Js.B(m, "sys");
            string mk = Js.S(m, "media");
            if (sys) { Txt(g, t, fS, cSub, new RectangleF(conv.X, yy, conv.Width, hs[i] - 6), sfCM); continue; }
            int tw = t.Length > 0 ? Math.Min(maxW, (int)Lang.MS(g, t, fN, maxW - 24).Width + 26) : 0;
            int bw = Math.Max(tw, mk != null ? 186 : 0);
            int bx = mine ? conv.Right - bw - 4 : conv.X + 4;
            var br = new Rectangle(bx, yy, bw, hs[i] - 6);
            using (var p = RA(br, 10)) using (var b = new SolidBrush(mine ? Gold : cBub)) g.FillPath(b, p);
            { int bt = CosmGet(mine ? OlOwnCs : olPeerCs, "bubble"); if (bt >= 0) CosmFrame(g, br, 10, bt, 2.5f); }
            string btag = mine ? olMyBadge : olPeerBadge;
            if (btag != null) { if (mine) OlBadge(g, btag, br.X - OlBadgeW(g, btag), yy + 2); else OlBadge(g, btag, br.Right + 6, yy + 2); }
            int cy = yy + 4;
            if (mk != null)
            {
                Image im = OlMediaImg(mk, true);
                var ir = new Rectangle(bx + 6, cy, 174, 120);
                if (im != null) OlDrawFit(g, im, ir); else Txt(g, "Image (expirée ou en chargement)", fS, mine ? Color.FromArgb(40, 30, 0) : cSub, ir, sfCM);
                string mkc = mk;
                OlAdd(ir, delegate { OlOpenMedia(mkc); });
                cy += 124;
            }
            if (t.Length > 0) Txt(g, t, fN, mine ? Color.FromArgb(40, 30, 0) : cText, new RectangleF(bx + 12, cy + 2, bw - 24, hs[i] - 12), sfLW);
        }
        if (olMsgs.Count == 0) Txt(g, "Aucun message.", fS, cSub, conv, sfCM);
        g.Restore(st);
        if (olGifStrip)
        {
            var gf = OlSavedGifs();
            int gx = x;
            Txt(g, gf.Count == 0 ? "Aucun GIF enregistré pour l'instant : ceux que tu reçois ou envoies sont gardés ici." : "Mes GIF (clic pour envoyer)", fS, cSub, new RectangleF(x, inputY - stripH - 2, w, 16), sfLM);
            foreach (var fi in gf)
            {
                Image th = OlThumbOf(fi.FullName);
                var tr = new Rectangle(gx, inputY - stripH + 16, 84, 58);
                using (var p = RA(tr, 4)) using (var b = new SolidBrush(cBub)) g.FillPath(b, p);
                if (th != null) OlDrawFit(g, th, tr);
                string path = fi.FullName;
                OlAdd(tr, delegate { try { OlSendImageBytes(File.ReadAllBytes(path)); } catch { } olGifStrip = false; });
                gx += 90;
                if (gx > x + w - 90) break;
            }
        }
        if (olDmMsg != null) Txt(g, olDmMsg, fS, Gold, new RectangleF(x, inputY - 20 - stripH, w, 18), sfLM);
        if (!olCanSend)
        {
            Txt(g, P != null ? "Tu ne peux pas écrire à cette personne (compte privé : abonne-toi, ou elle doit t'accepter)." : "Chargement…", fS, cSub, new RectangleF(x, inputY, w, 40), sfLM);
            return;
        }
        OlFld(g, new Rectangle(x, inputY, w - 100, 38), 7, "Message… (/trade pour échanger, /give 100 pour donner)", false);
        OlBtn(g, new Rectangle(x + w - 92, inputY, 92, 38), "Envoyer", delegate { OlSendDm(OlVal(7).Trim(), null); }, true);
    }


    // ================= étiquettes, profil, jeux =================
    static string OlBadgeText(string badge) { return badge == "admin" ? "ADMIN" : (badge == "supporter" ? "SUPPORTER" : "HELPER"); }

    int OlBadgeW(Graphics g, string badge) { return (int)Lang.MS(g, OlBadgeText(badge), fS).Width + 12 + 6; }

    int OlBadge(Graphics g, string badge, int x, int y)
    {
        if (string.IsNullOrEmpty(badge)) return 0;
        string t = OlBadgeText(badge);
        int w = (int)Lang.MS(g, t, fS).Width + 12;
        var r = new Rectangle(x, y, w, 18);
        Color col = badge == "admin" ? Color.FromArgb(226, 100, 100) : (badge == "supporter" ? Gold : Color.FromArgb(110, 170, 230));
        using (var p = RA(r, 5))
        {
            using (var b = new SolidBrush(Color.FromArgb(44, col))) g.FillPath(b, p);
            using (var pen = new Pen(col, 1f)) g.DrawPath(pen, p);
        }
        Txt(g, t, fS, col, r, sfCM);
        return w + 6;
    }

    void OlDrawFrame(Graphics g, Image im, Rectangle box)
    {
        using (var p = RA(box, 12))
        {
            using (var b = new SolidBrush(Color.FromArgb(24, 24, 28))) g.FillPath(b, p);
            var st = g.Save();
            g.SetClip(p, CombineMode.Intersect);
            float s = Math.Min((float)box.Width / im.Width, (float)box.Height / im.Height);
            if (s > 2f) s = 2f;
            float w = im.Width * s, h = im.Height * s;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(im, box.X + (box.Width - w) / 2f, box.Y + (box.Height - h) / 2f, w, h);
            g.Restore(st);
            using (var pen = new Pen(cBorder, 1f)) g.DrawPath(pen, p);
        }
    }

    void OlPin(long id, bool pin)
    {
        OlCall("POST", "/v1/posts/" + id + "/pin", "{\"pinned\":" + (pin ? "true" : "false") + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olPostMsg = sc == 200 ? (pin ? "Publication épinglée." : "Publication désépinglée.") : OlErr(sc, jo);
            OlLoadFeed(true);
        });
    }

    static string OlDur(long min)
    {
        if (min < 60) return min + " min";
        return (min / 60) + " h " + (min % 60).ToString("00");
    }

    // envoie au serveur le temps de jeu (jeux les plus joués) pour l'afficher sur le profil
    void OlPushStats(Action done)
    {
        if (!OlLogged || !OlOn || (olStatsAt != 0 && Environment.TickCount - olStatsAt < 600000)) { if (done != null) done(); return; }
        olStatsAt = Environment.TickCount; if (olStatsAt == 0) olStatsAt = 1;
        bool wantIc = CosmGet(OlOwnCs, "gicons") == 1;
        var gl = new List<App>();
        foreach (var ap in apps) if (ap.PlaySec > 0) gl.Add(ap);
        gl.Sort(delegate (App x, App y) { return y.PlaySec.CompareTo(x.PlaySec); });
        long total = 0;
        foreach (var ap in gl) total += ap.PlaySec;
        var sb = new System.Text.StringBuilder();
        sb.Append("{\"total\":").Append(total / 60).Append(",\"count\":").Append(apps.Count).Append(",\"games\":[");
        int n = 0;
        foreach (var ap in gl)
        {
            if (n >= 30) break;
            long last = ap.LastRun > 0 ? (ap.LastRun - 621355968000000000L) / 10000L : 0;
            if (n > 0) sb.Append(',');
            sb.Append("{\"n\":").Append(Js.Q(ap.Label)).Append(",\"m\":").Append(ap.PlaySec / 60).Append(",\"l\":").Append(last);
            if (n < 3 && wantIc) { string icb = AppIconB64(ap); if (icb != null) sb.Append(",\"ic\":").Append(Js.Q(icb)); }
            sb.Append('}');
            n++;
        }
        sb.Append("]}");
        OlCall("PUT", "/v1/stats", sb.ToString(), delegate (int sc, Dictionary<string, object> jo) { if (done != null) done(); });
    }

    void OlOpenProfile(string pseudo)
    {
        if (string.IsNullOrEmpty(pseudo)) return;
        olProfU = pseudo; olProfJ = null; olProfKind = null; olProfList.Clear();
        if (olSub == 5) { olSy = 0; OlLoadProfile(); Invalidate(); }
        else OlSetSub(5);
    }

    void OlLoadProfile()
    {
        string u = olProfU;
        if (u == null || !OlLogged) return;
        string pkey = u.ToLowerInvariant();
        bool self = string.Equals(u, OlPseudo, StringComparison.OrdinalIgnoreCase);
        KeyValuePair<int, Dictionary<string, object>> ce;
        if (olProfCache.TryGetValue(pkey, out ce) && Environment.TickCount - ce.Key < (self ? 300000 : 60000)) { olProfJ = ce.Value; Invalidate(); return; }
        Action load = delegate
        {
            OlCall("GET", "/v1/users/" + Uri.EscapeDataString(u), null, delegate (int sc, Dictionary<string, object> jo)
            {
                if (sc == 200) olProfCache[pkey] = new KeyValuePair<int, Dictionary<string, object>>(Environment.TickCount, jo);
                if (u == olProfU) olProfJ = sc == 200 ? jo : null;
                Invalidate();
            });
        };
        if (self) OlPushStats(load); else load();
    }

    void OlProfShowList(string kind)
    {
        string u = olProfU;
        if (u == null) return;
        if (olProfKind == kind) { olProfKind = null; olProfList.Clear(); Invalidate(); return; }
        olProfKind = kind; olProfList.Clear();
        OlCall("GET", "/v1/users/" + Uri.EscapeDataString(u) + "/follows?kind=" + kind, null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200 && u == olProfU && olProfKind == kind) foreach (object o in Js.A(jo, "users")) olProfList.Add(Convert.ToString(o));
            Invalidate();
        });
    }

    void OlProfRel(string verb)
    {
        string peer = olProfU;
        if (peer == null) return;
        string path = verb == "block" ? "/v1/block/" : "/v1/follow/";
        string method = verb == "unfollow" ? "DELETE" : "POST";
        if (verb == "block" && Lang.Show("Bloquer " + peer + " ?", "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        OlCall(method, path + Uri.EscapeDataString(peer), method == "POST" ? "{}" : null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (verb == "block" && sc == 200) { OlSetSub(2); return; }
            OlLoadProfile(); OlLoadFriends();
        });
    }

    void DrawOlProfile(Graphics g, Rectangle a)
    {
        string u = olProfU ?? OlPseudo;
        var P = olProfJ;
        int w = Math.Min(760, a.Width - 40), x = OlColX(a, w), y = a.Y + 16 - olSy;
        bool self = string.Equals(u, OlPseudo, StringComparison.OrdinalIgnoreCase);
        var hero = new Rectangle(x, y, w, 176);
        int ty = y;
        OlCard(g, hero);
        Color hc = cText, hs = cSub;
        {
            var bnr = new Rectangle(x + 1, y + 1, w - 2, hero.Height - 2);
            Image bi = olProfJ != null && Js.B(olProfJ, "has_banner") ? OlBannerOf(u) : null;
            var stb = g.Save();
            using (var hp = RA(hero, 12)) g.SetClip(hp, CombineMode.Intersect);
            g.SetClip(bnr, CombineMode.Intersect);
            if (bi != null)
            {
                float bs = Math.Max((float)bnr.Width / bi.Width, (float)bnr.Height / bi.Height);
                float bw = bi.Width * bs, bh = bi.Height * bs;
                g.DrawImage(bi, bnr.X + (bnr.Width - bw) / 2f, bnr.Y + (bnr.Height - bh) / 2f, bw, bh);
            }
            else using (var lb = new LinearGradientBrush(bnr, Color.FromArgb(26, 40, 100), Color.FromArgb(70, 52, 22), 0f)) g.FillRectangle(lb, bnr);
            if (bi != null && BannerLum(bi) > 150) { hc = Color.FromArgb(16, 18, 26); hs = Color.FromArgb(52, 56, 70); }   // bannière claire : texte foncé automatiquement
            string tcs = olProfJ != null ? Js.S(olProfJ, "text_color") : null;
            if (!string.IsNullOrEmpty(tcs) && tcs.Length == 7 && tcs[0] == '#')
                try { hc = ColorTranslator.FromHtml(tcs); hs = Color.FromArgb(215, hc); } catch { }
            // fondu : la bannière s'efface vers le gris du menu en bas de la carte
            var fz = new Rectangle(bnr.X, bnr.Y + bnr.Height / 3, bnr.Width, bnr.Height - bnr.Height / 3 + 1);
            using (var fb = new LinearGradientBrush(fz, Color.FromArgb(0, cBar), Color.FromArgb(255, cBar), 90f)) g.FillRectangle(fb, fz);
            g.Restore(stb);
            if (string.Equals(u, OlPseudo, StringComparison.OrdinalIgnoreCase)) OlBtn(g, new Rectangle(x + w - 190, hero.Bottom - 38, 176, 28), "Changer la bannière", delegate { OlPickBanner(); }, false);
            if (string.Equals(u, OlPseudo, StringComparison.OrdinalIgnoreCase))
            {
                string[] sw = { "", "#FFFFFF", "#10121A", "#DEB648", "#78AAEB", "#E25A5A", "#5AC878" };
                for (int si = 0; si < sw.Length; si++)
                {
                    var sr0 = new Rectangle(x + w - 190 + si * 26, hero.Bottom - 70, 22, 22);
                    string swc = sw[si];
                    using (var sb0 = new SolidBrush(swc.Length == 0 ? Color.FromArgb(120, 120, 130) : ColorTranslator.FromHtml(swc))) g.FillEllipse(sb0, sr0);
                    using (var sp0 = new Pen(Color.FromArgb(160, 255, 255, 255), 1f)) g.DrawEllipse(sp0, sr0);
                    if (swc.Length == 0) Txt(g, "A", fS, Color.White, sr0, sfCM);
                    OlAdd(sr0, delegate { OlSetTextColor(swc); });
                }
            }
        }
        string pcs = P != null ? Js.S(P, "cosm") : null;
        OlDrawAvC(g, new Rectangle(x + 22, ty + 22, 100, 100), u, pcs);
        if (CosmGet(pcs, "card") >= 0) CosmFrame(g, hero, 8, CosmGet(pcs, "card"), 3.5f);
        if (CosmGet(pcs, "text") >= 0) CosmText(g, u, fT, CosmGet(pcs, "text"), new RectangleF(x + 140, ty + 18, w - 190, 32), sfLM);
        else Txt(g, u, fT, hc, new RectangleF(x + 140, ty + 18, w - 190, 32), sfLM);
        if (P == null)
        {
            Txt(g, "Chargement du profil…", fS, hs, new RectangleF(x + 140, ty + 60, w - 160, 22), sfLM);
            olMax = 0;
            return;
        }
        {
            int bxp = x + 140 + Math.Min((int)Lang.MS(g, u, fT).Width, w - 330) + 10;
            string pbd = Js.S(P, "badge");
            OlBadge(g, pbd, bxp, ty + 26);
            int tpw = OlTitlePill(g, pcs, bxp + (pbd != null ? OlBadgeW(g, pbd) : 0), ty + 28);
            OlTagPills(g, TagsOf(P.ContainsKey("tags") ? P["tags"] : null), bxp + (pbd != null ? OlBadgeW(g, pbd) : 0) + tpw + 4, ty + 28);
        }
        string bio = Js.S(P, "bio") ?? "";
        Txt(g, bio.Length > 0 ? bio : (self ? "Ajoute une description dans l'onglet Compte." : ""), fS, bio.Length > 0 ? hc : hs, new RectangleF(x + 140, ty + 54, w - 160, 36), sfLW);
        bool canSee = Js.B(P, "can_see_posts");
        string[] lab = { "publications", "abonnés", "abonnements" };
        long[] val = { Js.N(P, "posts"), Js.N(P, "followers"), Js.N(P, "following") };
        string[] kinds = { null, "followers", "following" };
        for (int i = 0; i < 3; i++)
        {
            var sr = new Rectangle(x + 140 + i * 118, ty + 96, 112, 44);
            bool act = kinds[i] != null && olProfKind == kinds[i];
            if (act) using (var pp = RA(sr, 8)) using (var bb = new SolidBrush(Color.FromArgb(36, Gold))) g.FillPath(bb, pp);
            Txt(g, val[i].ToString(), fT, act ? Gold : hc, new RectangleF(sr.X + 4, sr.Y, sr.Width - 8, 24), sfLM);
            Txt(g, lab[i], fS, hs, new RectangleF(sr.X + 4, sr.Y + 24, sr.Width - 8, 18), sfLM);
            if (kinds[i] != null && canSee) { string kk = kinds[i]; OlAdd(sr, delegate { OlProfShowList(kk); }); }
        }
        // boutons
        string rel = Js.S(P, "relation");
        bool pub = Js.S(P, "privacy") == "public";
        int by = ty + 142, bx = x + 140;
        if (self) OlBtn(g, new Rectangle(bx, by, 170, 28), "Modifier mon profil", delegate { OlSetSub(3); }, true);
        else
        {
            if (rel == "none") { OlBtn(g, new Rectangle(bx, by, 150, 28), pub ? "Suivre" : "Demander à suivre", delegate { OlProfRel("follow"); }, true); bx += 158; }
            else if (rel == "pending") { OlBtn(g, new Rectangle(bx, by, 150, 28), "Annuler la demande", delegate { OlProfRel("unfollow"); }, false); bx += 158; }
            else if (rel == "following") { OlBtn(g, new Rectangle(bx, by, 150, 28), "Ne plus suivre", delegate { OlProfRel("unfollow"); }, false); bx += 158; }
            if (Js.B(P, "can_message")) { string pu = u; OlBtn(g, new Rectangle(bx, by, 100, 28), "Écrire", delegate { OlSetSub(2); OlOpenPeer(pu); }, false); bx += 108; }
            OlBtn(g, new Rectangle(bx, by, 90, 28), "Bloquer", delegate { OlProfRel("block"); }, false);
        }
        string statusTxt = Js.B(P, "online") ? "en ligne" : null;
        if (statusTxt != null) Txt(g, statusTxt, fS, Color.FromArgb(120, 200, 140), new RectangleF(x + w - 110, ty + 22, 96, 18), sfRM);
        int used = 0;
        DevProfile(g, hero, u, ref used);
        y += 176 + used + 12;

        // listes d'abonnés / abonnements
        if (olProfKind != null)
        {
            Txt(g, olProfKind == "followers" ? "Abonnés" : "Abonnements", fB, cSub, new RectangleF(x + 4, y, w, 20), sfLM); y += 24;
            if (olProfList.Count == 0) { Txt(g, "Aucun pour l'instant.", fS, cSub, new RectangleF(x + 4, y, w, 20), sfLM); y += 28; }
            foreach (string lp in olProfList)
            {
                string who = lp;
                y = OlPersonRow(g, x, y, w, who, "", false, 0, delegate { OlOpenProfile(who); });
            }
            y += 10;
        }

        // jeux et temps de jeu
        object sv;
        Dictionary<string, object> stt = null;
        if (P.TryGetValue("stats", out sv)) stt = sv as Dictionary<string, object>;
        if (!canSee)
        {
            var pc = new Rectangle(x, y, w, 70);
            OlCard(g, pc);
            Txt(g, "Compte privé : abonne-toi pour voir son contenu.", fN, cSub, new RectangleF(pc.X + 18, pc.Y, pc.Width - 36, pc.Height), sfLM);
            y += 82;
        }
        else if (stt == null || Js.A(stt, "games").Count == 0)
        {
            var pc = new Rectangle(x, y, w, 70);
            OlCard(g, pc);
            Txt(g, self ? "Joue à quelques jeux depuis ta bibliothèque : tes statistiques apparaîtront ici." : "Aucune donnée de jeu pour l'instant.", fN, cSub, new RectangleF(pc.X + 18, pc.Y, pc.Width - 36, pc.Height), sfLM);
            y += 82;
        }
        else
        {
            var games = Js.A(stt, "games");
            int top = Math.Min(3, games.Count);
            var sc = new Rectangle(x, y, w, 96 + top * 58);
            OlCard(g, sc);
            Txt(g, "Jeux", fT, cText, new RectangleF(sc.X + 18, sc.Y + 12, 200, 28), sfLM);
            Txt(g, OlDur(Js.N(stt, "total")) + " de jeu  ·  " + Js.N(stt, "count") + " jeux dans la bibliothèque", fS, cSub, new RectangleF(sc.X + 18, sc.Y + 44, sc.Width - 36, 20), sfLM);
            long best = Math.Max(1, Js.N(games[0], "m"));
            Color[] medal = { Color.FromArgb(222, 182, 72), Color.FromArgb(176, 184, 196), Color.FromArgb(190, 120, 70) };
            for (int i = 0; i < top; i++)
            {
                int ry = sc.Y + 78 + i * 58;
                string gic = Js.S(games[i], "ic");
                bool gi = CosmGet(pcs, "gicons") == 1 && !string.IsNullOrEmpty(gic);
                int tx = gi ? 106 : 58;
                if (gi)
                {
                    Image gim = OlIcImg(gic);
                    var gir = new Rectangle(sc.X + 58, ry - 4, 40, 40);
                    using (var gp0 = RA(gir, 8)) using (var gb0 = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillPath(gb0, gp0);
                    if (gim != null) g.DrawImage(gim, gir.X + 2, gir.Y + 2, 36, 36);
                    if (CosmGet(pcs, "iconf") >= 0) CosmFrame(g, gir, 8, CosmGet(pcs, "iconf"), 2.5f);
                }
                var mr = new Rectangle(sc.X + 18, ry + 4, 30, 30);
                using (var b = new SolidBrush(medal[i])) g.FillEllipse(b, mr);
                Txt(g, (i + 1).ToString(), fB, Color.FromArgb(40, 30, 0), mr, sfCM);
                long mm = Js.N(games[i], "m");
                Txt(g, Js.S(games[i], "n") ?? "?", fB, cText, new RectangleF(sc.X + tx, ry, sc.Width - tx - 132, 20), sfLM);
                Txt(g, OlDur(mm), fS, Gold, new RectangleF(sc.Right - 126, ry, 108, 20), sfRM);
                var bar = new Rectangle(sc.X + tx, ry + 28, sc.Width - tx - 18, 6);
                using (var pb = RA(bar, 3)) using (var bb = new SolidBrush(Color.FromArgb(40, tint))) g.FillPath(bb, pb);
                var fill = new Rectangle(bar.X, bar.Y, Math.Max(6, (int)(bar.Width * (double)mm / best)), bar.Height);
                using (var pb = RA(fill, 3)) using (var bb = new SolidBrush(medal[i])) g.FillPath(bb, pb);
            }
            y += sc.Height + 12;
            // dernier jeu joué
            long lastAt = 0; string lastN = null;
            foreach (object gx in games) { long l = Js.N(gx, "l"); if (l > lastAt) { lastAt = l; lastN = Js.S(gx, "n"); } }
            if (lastN != null) { Txt(g, "Dernier jeu lancé : " + lastN + " (" + OlAgo(lastAt) + ")", fS, cSub, new RectangleF(x + 4, y, w, 20), sfLM); y += 28; }
        }
        y = DrawProfSr(g, P, x, y, w, self);
        if (self)
        {
            y += 8;
            Txt(g, "Réglages du compte", fT, cText, new RectangleF(x, y, w, 28), sfLM); y += 36;
            y = OlAcctTools(g, x, y, Math.Min(w, 560));
        }
        olMax = Math.Max(0, y + olSy - a.Bottom + 20);
    }


    Dictionary<string, Image> olBn = new Dictionary<string, Image>();

    Dictionary<Image, float> olBnLum = new Dictionary<Image, float>();
    float BannerLum(Image im)
    {
        float v;
        if (olBnLum.TryGetValue(im, out v)) return v;
        double s = 0; int n = 0;
        try
        {
            var bm = im as Bitmap;
            if (bm != null)
                for (int j = 0; j < 8; j++)
                    for (int i = 0; i < 20; i++)
                    {
                        Color px = bm.GetPixel(Math.Min(bm.Width - 1, (int)(bm.Width * 0.7 * (i + 0.5) / 20)), Math.Min(bm.Height - 1, (int)(bm.Height * 0.65 * (j + 0.5) / 8)));
                        s += 0.299 * px.R + 0.587 * px.G + 0.114 * px.B; n++;
                    }
        }
        catch { }
        v = n > 0 ? (float)(s / n) : 0f;
        olBnLum[im] = v;
        return v;
    }

    Image OlBannerOf(string pseudo)
    {
        if (string.IsNullOrEmpty(pseudo)) return null;
        string key = pseudo.ToLowerInvariant();
        Image im;
        if (olBn.TryGetValue(key, out im)) return im;
        if (OlLogged && !olTried.ContainsKey("bn:" + key))
        {
            olTried["bn:" + key] = true;
            string kk = key;
            byte[] cached = ImgCacheRead("bn", kk);
            if (cached != null)
            {
                try { using (var ms = new MemoryStream(cached)) using (var src = Image.FromStream(ms)) olBn[kk] = new Bitmap(src); return olBn[kk]; } catch { }
            }
            OlRaw("GET", "/v1/banner/" + Uri.EscapeDataString(pseudo), null, null, null, delegate (int sc, byte[] bytes)
            {
                if (sc == 200 && bytes != null)
                    try { using (var ms = new MemoryStream(bytes)) using (var src = Image.FromStream(ms)) olBn[kk] = new Bitmap(src); ImgCacheWrite("bn", kk, bytes); } catch { }
                Invalidate();
            });
        }
        return null;
    }

    void OlSetTextColor(string hex)
    {
        OlCall("PATCH", "/v1/me", "{\"text_color\":" + Js.Q(hex) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) { olProfJ = null; OlLoadProfile(); }
            Invalidate();
        });
    }

    void OlPickBanner()
    {
        string path;
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Choisis ta bannière de profil");
            d.Filter = ImgFilter();
            if (d.ShowDialog() != DialogResult.OK) return;
            path = d.FileName;
        }
        try
        {
            byte[] jpg = null;
            ImageCodecInfo codec = null;
            foreach (var cd in ImageCodecInfo.GetImageEncoders()) if (cd.MimeType == "image/jpeg") codec = cd;
            using (var src = Image.FromFile(path))
            {
                for (int attempt = 0; attempt < 4 && codec != null; attempt++)
                {
                    int bw = 720 - attempt * 120, bh = 180 - attempt * 30;
                    using (var bm = new Bitmap(bw, bh))
                    {
                        using (var gg = Graphics.FromImage(bm))
                        {
                            gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            float s = Math.Max((float)bw / src.Width, (float)bh / src.Height);
                            float w2 = src.Width * s, h2 = src.Height * s;
                            gg.DrawImage(src, (bw - w2) / 2f, (bh - h2) / 2f, w2, h2);
                        }
                        using (var ms = new MemoryStream())
                        {
                            using (var ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, attempt == 0 ? 72L : 55L);
                                bm.Save(ms, codec, ep);
                            }
                            if (ms.Length <= 95000) { jpg = ms.ToArray(); break; }
                        }
                    }
                }
            }
            if (jpg == null) { olMsg = "Bannière trop lourde."; return; }
            olDraftBn = jpg; olMsg = "Bannière prête : clique sur « Valider les modifications » (page Profil, en bas)."; Invalidate();
        }
        catch { olMsg = "Image illisible."; }
    }

    void OlOpenLink(string url)
    {
        try
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return;
            if (Lang.Show("Ouvrir ce lien dans ton navigateur ?\n\n" + url, "PLauncher Online", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Process.Start(u.AbsoluteUri);
        }
        catch { }
    }

    void OlOpenMedia(string key)
    {
        try
        {
            foreach (string f in Directory.GetFiles(olGifDir, key + ".*")) { Process.Start(f); return; }
        }
        catch { }
    }
}

class Host : Form
{
    public Canvas C;

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!SimMode.Active) try { RegisterHotKey(Handle, 0x7101, 6, 0x77); } catch { }   // Ctrl + Shift + F8
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        try { UnregisterHotKey(Handle, 0x7101); } catch { }
        base.OnHandleDestroyed(e);
    }

    public void Bring()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        TopMost = true; TopMost = false;
        Activate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == 0x7101 && C != null) { try { C.OvToggle(); } catch { } }
        // WM_DEVICECHANGE / DBT_DEVICEARRIVAL for a volume (USB stick)
        if (m.Msg == 0x0219 && C != null && C.UsbOn && m.WParam.ToInt32() == 0x8000)
        {
            try
            {
                if (Marshal.ReadInt32(m.LParam, 4) == 2 && (Marshal.ReadInt16(m.LParam, 16) & 1) == 0 &&
                    C.HasRemovable(Marshal.ReadInt32(m.LParam, 12)))
                    BeginInvoke(new Action(Bring));
            }
            catch { }
        }
        base.WndProc(ref m);
    }
}

static class Program
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string title);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int cmd);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    [STAThread]
    static void Main(string[] args)
    {
        bool restart = false, mini = false;
        foreach (var a in args)
        {
            if (a == "/restart") restart = true;
            else if (a == "/min") mini = true;
        }
        // one instance only (after a self-update the new exe waits for the old one to exit)
        try { SetProcessDPIAware(); } catch { }          // doit rester AVANT tout accès à Canvas (résolution de l'écran)
        System.Threading.Mutex mx = null;
        if (!SimMode.Active)
        try
        {
            mx = new System.Threading.Mutex(false, "Local\\PLauncher_SingleInstance");
            bool got;
            try { got = mx.WaitOne(restart ? 6000 : 0); }
            catch (System.Threading.AbandonedMutexException) { got = true; }
            if (!got)
            {
                IntPtr h = FindWindow(null, "PLauncher");
                if (h != IntPtr.Zero) { ShowWindow(h, 9); SetForegroundWindow(h); }
                return;
            }
        }
        catch { }
        Application.EnableVisualStyles();
        if (SimMode.Active) try { Directory.CreateDirectory(SimMode.Dir); } catch { }
        if (!Lang.Chosen()) Lang.Ask();
        float k = 1f;
        try { using (var gd = Graphics.FromHwnd(IntPtr.Zero)) k = Math.Max(1f, gd.DpiX / 96f); } catch { }
        var f = new Host();
        f.AutoScaleMode = AutoScaleMode.None;
        f.Text = SimMode.Active ? "PLauncher — SIMULATION (session vierge)" : "PLauncher";
        f.ClientSize = new Size((int)(1100 * k), (int)(680 * k));
        f.MinimumSize = new Size((int)(720 * k), (int)(540 * k));
        f.StartPosition = FormStartPosition.CenterScreen;
        f.BackColor = Color.FromArgb(16, 16, 16);
        if (mini) f.WindowState = FormWindowState.Minimized;
        Icon ic = null;
        try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); f.Icon = ic; } catch { }
        var c = new Canvas(ic);
        c.Dock = DockStyle.Fill;
        f.C = c;
        f.Controls.Add(c);
        Application.Run(f);
        GC.KeepAlive(mx);
    }
}

// ======================= cosmétiques et boutique =======================
partial class Canvas
{
    static readonly string[] CosmTierName = { "Bronze", "Argent", "Platine", "Jade", "Or", "Galactique", "Galactique Red", "Galactique White", "Starlight", "Starlight Galactic" };
    static readonly string[] CosmTitleName = { "Curieux", "Joueur", "Explorateur", "Collectionneur", "Stratège", "Noctambule", "Légende", "Maître des sections" };
    static readonly Color[] CosmC1 = {
        Color.FromArgb(214, 140, 70), Color.FromArgb(214, 220, 230), Color.FromArgb(232, 240, 246), Color.FromArgb(80, 210, 160), Color.FromArgb(250, 214, 90),
        Color.FromArgb(150, 90, 255), Color.FromArgb(255, 80, 100), Color.FromArgb(255, 255, 255), Color.FromArgb(40, 50, 130), Color.FromArgb(130, 70, 255) };
    static readonly Color[] CosmC2 = {
        Color.FromArgb(130, 76, 30), Color.FromArgb(120, 128, 145), Color.FromArgb(140, 175, 200), Color.FromArgb(16, 110, 84), Color.FromArgb(176, 124, 16),
        Color.FromArgb(50, 130, 255), Color.FromArgb(130, 20, 130), Color.FromArgb(150, 175, 255), Color.FromArgb(150, 110, 230), Color.FromArgb(60, 220, 255) };
    static readonly Color[] CosmCM = {
        Color.FromArgb(176, 108, 48), Color.FromArgb(170, 176, 190), Color.FromArgb(190, 210, 225), Color.FromArgb(46, 160, 120), Color.FromArgb(222, 170, 40),
        Color.FromArgb(210, 90, 230), Color.FromArgb(220, 50, 70), Color.FromArgb(205, 218, 255), Color.FromArgb(80, 70, 190), Color.FromArgb(80, 130, 255) };

    // valeur d'un emplacement dans la chaîne « ring=2;text=5 » ; -1 si absent
    static int CosmGet(string cs, string key)
    {
        if (string.IsNullOrEmpty(cs)) return -1;
        foreach (string part in cs.Split(';'))
        {
            int e = part.IndexOf('=');
            if (e > 0 && part.Substring(0, e) == key) { int v; if (int.TryParse(part.Substring(e + 1), out v)) return v; }
        }
        return -1;
    }

    string OlOwnCs
    {
        get
        {
            if (olMe != null) return Js.S(olMe, "cosm");
            if (OlLogged && olCosmLocalFor != null && string.Equals(olCosmLocalFor, OlPseudo, StringComparison.OrdinalIgnoreCase)) return olCosmLocal;
            return null;
        }
    }

    LinearGradientBrush CosmBrush(int t, RectangleF r, float ang)
    {
        if (r.Width < 2f) r.Width = 2f;
        if (r.Height < 2f) r.Height = 2f;
        var br = new LinearGradientBrush(r, CosmC1[t], CosmC2[t], ang);
        if (t >= 5)
        {
            var cb = new ColorBlend(3);
            cb.Colors = new Color[] { CosmC1[t], CosmCM[t], CosmC2[t] };
            cb.Positions = new float[] { 0f, 0.5f, 1f };
            br.InterpolationColors = cb;
        }
        return br;
    }

    // petites étoiles scintillantes le long d'un cadre rectangulaire ou d'un anneau (positions fixes pour un même cadre)
    void CosmSparkles(Graphics g, RectangleF r, bool ellipse, int n, int seed, int alpha)
    {
        var rnd = new Random(seed);
        for (int i = 0; i < n; i++)
        {
            double u = rnd.NextDouble();
            float px, py;
            if (ellipse)
            {
                double a = u * Math.PI * 2;
                px = r.X + r.Width / 2f + (float)Math.Cos(a) * r.Width / 2f;
                py = r.Y + r.Height / 2f + (float)Math.Sin(a) * r.Height / 2f;
            }
            else
            {
                double per = 2.0 * (r.Width + r.Height), d = u * per;
                if (d < r.Width) { px = r.X + (float)d; py = r.Y; }
                else if (d < r.Width + r.Height) { px = r.Right; py = r.Y + (float)(d - r.Width); }
                else if (d < 2 * r.Width + r.Height) { px = r.Right - (float)(d - r.Width - r.Height); py = r.Bottom; }
                else { px = r.X; py = r.Bottom - (float)(d - 2 * r.Width - r.Height); }
            }
            float s = 1.5f + (float)rnd.NextDouble() * 2.2f;
            using (var p = new Pen(Color.FromArgb(alpha, 255, 255, 255), 1f))
            {
                g.DrawLine(p, px - s, py, px + s, py);
                g.DrawLine(p, px, py - s, px, py + s);
            }
            using (var b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255))) g.FillEllipse(b, px - 1f, py - 1f, 2f, 2f);
        }
    }

    // cadre arrondi aux couleurs d'un niveau (bronze ... starlight galactic) ; starlight = relief + étoiles
    void CosmFrame(Graphics g, Rectangle r, int rad, int t, float th)
    {
        if (t < 0 || t > 9) return;
        var rr = new RectangleF(r.X + th / 2f, r.Y + th / 2f, r.Width - th, r.Height - th);
        using (var gp = RA(Rectangle.Round(rr), rad))
        {
            if (t >= 8)
            {
                using (var pd = new Pen(Color.FromArgb(120, 0, 0, 0), th + 1f))
                {
                    var st0 = g.Save(); g.TranslateTransform(1.2f, 1.2f); g.DrawPath(pd, gp); g.Restore(st0);
                }
            }
            using (var br = CosmBrush(t, rr, 45f))
            using (var pen = new Pen(br, th)) g.DrawPath(pen, gp);
            if (t >= 8)
            {
                var o = new Rectangle(r.X, r.Y, Math.Max(2, r.Width - 1), Math.Max(2, r.Height - 1));
                using (var gh = RA(o, rad)) using (var ph = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(ph, gh);
                var o2 = new Rectangle(r.X + (int)th, r.Y + (int)th, Math.Max(2, r.Width - 2 * (int)th), Math.Max(2, r.Height - 2 * (int)th));
                using (var gi = RA(o2, Math.Max(1, rad - 2))) using (var pi = new Pen(Color.FromArgb(110, 0, 0, 0), 1f)) g.DrawPath(pi, gi);
                CosmSparkles(g, rr, false, cosmLite ? 4 : (t == 9 ? 22 : 14), r.Width * 7 + r.Height, 210);
            }
            else if (t >= 5 && !cosmLite) CosmSparkles(g, rr, false, 5, r.Width * 7 + r.Height, 160);
        }
    }

    // anneau autour d'une photo ronde
    void CosmRing(Graphics g, Rectangle r, int t, float th)
    {
        if (t < 0 || t > 9) return;
        var rr = new RectangleF(r.X - th / 2f - 1f, r.Y - th / 2f - 1f, r.Width + th + 2f, r.Height + th + 2f);
        if (t >= 8) using (var pd = new Pen(Color.FromArgb(110, 0, 0, 0), th + 1f)) g.DrawEllipse(pd, rr.X + 1.2f, rr.Y + 1.2f, rr.Width, rr.Height);
        using (var br = CosmBrush(t, rr, 45f)) using (var pen = new Pen(br, th)) g.DrawEllipse(pen, rr);
        if (t >= 8)
        {
            using (var ph = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawEllipse(ph, rr.X - th / 2f, rr.Y - th / 2f, rr.Width + th, rr.Height + th);
            CosmSparkles(g, rr, true, t == 9 ? 14 : 9, r.Width * 5 + 1, 220);
        }
        else if (t >= 5) CosmSparkles(g, rr, true, 4, r.Width * 5 + 1, 160);
    }

    // texte coloré par un niveau (dégradé à partir de galactique)
    void CosmText(Graphics g, string s, Font f, int t, RectangleF r, StringFormat sf)
    {
        if (t < 0 || t > 9) return;
        if (t < 5) { using (var b = new SolidBrush(CosmC1[t])) g.DrawString(s, f, b, r, sf); return; }
        var gr = new RectangleF(r.X, r.Y, Math.Max(24f, Math.Min(r.Width, Lang.MS(g, s, f).Width + 4f)), Math.Max(4f, r.Height));
        Color a = CosmC1[t], bcol = CosmC2[t];
        if (t == 8) { a = Color.FromArgb(150, 120, 255); bcol = Color.FromArgb(235, 215, 255); }       // starlight : version claire pour rester lisible
        else if (t == 9) { a = Color.FromArgb(120, 205, 255); bcol = Color.FromArgb(230, 150, 255); }
        using (var br = new LinearGradientBrush(gr, a, bcol, 0f)) g.DrawString(s, f, br, r, sf);
    }

    void OlDrawAvC(Graphics g, Rectangle r, string pseudo, string cs)
    {
        OlDrawAv(g, r, pseudo);
        int t = CosmGet(cs, "ring");
        if (t >= 0) CosmRing(g, r, t, 3.5f);
    }

    // titre affiché à côté du pseudo ; retourne la largeur utilisée
    int OlTitlePill(Graphics g, string cs, int x, int y)
    {
        int ti = CosmGet(cs, "title");
        if (ti < 0 || ti >= CosmTitleName.Length) return 0;
        string s = CosmTitleName[ti];
        int w = (int)Lang.MS(g, s, fS).Width + 14;
        var r = new Rectangle(x, y, w, 18);
        using (var p = RA(r, 9))
        {
            using (var b = new SolidBrush(Color.FromArgb(34, tint))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(100, tint), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, s, fS, cSub, r, sfCM);
        return w + 6;
    }

    // ---- icônes de jeux (images PNG minuscules envoyées avec les statistiques) ----
    Dictionary<string, string> olIcB64 = new Dictionary<string, string>();
    Dictionary<string, Image> olIcImgs = new Dictionary<string, Image>();

    string AppIconB64(App ap)
    {
        string key = ap.Exe ?? ap.Label;
        string v;
        if (olIcB64.TryGetValue(key, out v)) return v;
        v = null;
        try
        {
            if (ap.Img != null)
                foreach (int sz in new int[] { 40, 32, 24 })
                {
                    using (var bm = new Bitmap(sz, sz))
                    {
                        using (var gg = Graphics.FromImage(bm))
                        {
                            gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            gg.SmoothingMode = SmoothingMode.AntiAlias;
                            gg.DrawImage(ap.Img, 0, 0, sz, sz);
                        }
                        using (var ms = new MemoryStream())
                        {
                            bm.Save(ms, ImageFormat.Png);
                            string s = Convert.ToBase64String(ms.ToArray());
                            if (s.Length <= 5800) { v = s; break; }
                        }
                    }
                }
        }
        catch { }
        olIcB64[key] = v;
        return v;
    }

    Image OlIcImg(string b64)
    {
        if (string.IsNullOrEmpty(b64) || b64.Length > 6200) return null;
        Image im;
        if (olIcImgs.TryGetValue(b64, out im)) return im;
        try { using (var ms = new MemoryStream(Convert.FromBase64String(b64))) using (var src = Image.FromStream(ms)) im = new Bitmap(src); }
        catch { im = null; }
        olIcImgs[b64] = im;
        return im;
    }

    // ================= boutique =================
    Dictionary<string, object> olShopJ;
    Dictionary<string, long> olPrice = new Dictionary<string, long>();
    HashSet<string> olOwned = new HashSet<string>();
    string olEq = "", olShopMsg;
    long olPoints;
    int olShopCat;
    bool olShopBusy;
    static readonly string[] ShopCatKey = { "chest", "text", "ring", "card", "bubble", "iconf", "title", "gicons" };
    static readonly string[] ShopCatName = { "Coffres", "Couleurs de texte", "Anneaux de photo", "Cadres de profil", "Bulles de messages", "Cadres d'applications", "Titres", "Icônes de jeux" };

    void OlLoadShop()
    {
        OlCall("GET", "/v1/shop", null, delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                olShopJ = jo;
                olPoints = Js.N(jo, "points");
                olEq = Js.S(jo, "equipped") ?? "";
                olOwned.Clear();
                foreach (object o in Js.A(jo, "owned")) { string s = o as string; if (s != null) olOwned.Add(s); }
                olPrice.Clear();
                foreach (object o in Js.A(jo, "catalog"))
                {
                    var lst = o as List<object>;
                    if (lst != null && lst.Count == 2 && lst[0] is string && lst[1] is double) olPrice[(string)lst[0]] = (long)(double)lst[1];
                }
                if (Js.N(jo, "gained") > 0) olShopMsg = "Quête terminée : +" + Js.N(jo, "gained") + " points !";
                if (olMe != null) olMe["cosm"] = olEq;
                olShopAt = Environment.TickCount; if (olShopAt == 0) olShopAt = 1;
                CosmSaveLocal(olEq);
            }
            else olShopMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlShopBuy(string id)
    {
        if (olShopBusy) return;
        olShopBusy = true; olShopMsg = null;
        OlCall("POST", "/v1/shop/buy", "{\"id\":" + Js.Q(id) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olShopBusy = false;
            if (sc == 200) { olOwned.Add(id); olPoints = Js.N(jo, "points"); olShopMsg = "Acheté ! Clique sur « Équiper »."; }
            else olShopMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlShopEquip(string slot, int val)
    {
        if (olShopBusy) return;
        olShopBusy = true; olShopMsg = null;
        OlCall("POST", "/v1/shop/equip", "{\"slot\":" + Js.Q(slot) + ",\"value\":" + (val < 0 ? "null" : val.ToString()) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olShopBusy = false;
            if (sc == 200)
            {
                olEq = Js.S(jo, "equipped") ?? "";
                if (olMe != null) olMe["cosm"] = olEq;
                CosmSaveLocal(olEq);
                olStatsAt = 0;                      // renvoie les stats (avec les icônes de jeux si équipées) au prochain passage
                olProfJ = null;
            }
            else olShopMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlShopInvite()
    {
        OlCall("POST", "/v1/invite/start", "{}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) OlLoadShop(); else { olShopMsg = OlErr(sc, jo); Invalidate(); }
        });
    }

    // aperçu d'un objet de la boutique dans le rectangle pr
    void DrawShopPreview(Graphics g, Rectangle pr, string slot, int idx)
    {
        using (var p = RA(pr, 8)) using (var b = new SolidBrush(Mix(cBar, Color.Black, 0.38f))) g.FillPath(b, p);
        var st = g.Save();
        using (var clip = RA(pr, 8)) g.SetClip(clip, CombineMode.Intersect);
        int cx = pr.X + pr.Width / 2, cy = pr.Y + pr.Height / 2;
        if (slot == "text")
            CosmText(g, "Pseudo", fT, idx, new RectangleF(pr.X, pr.Y, pr.Width, pr.Height), sfCM);
        else if (slot == "ring")
        {
            var ar = new Rectangle(cx - 28, cy - 28, 56, 56);
            OlDrawAv(g, ar, OlPseudo);
            CosmRing(g, ar, idx, 4f);
        }
        else if (slot == "card")
        {
            var cr = new Rectangle(pr.X + 14, pr.Y + 14, pr.Width - 28, pr.Height - 28);
            using (var p = RA(cr, 8)) using (var b = new SolidBrush(cBar)) g.FillPath(b, p);
            using (var b = new SolidBrush(Color.FromArgb(60, tint))) g.FillEllipse(b, cr.X + 10, cr.Y + 10, 26, 26);
            using (var b = new SolidBrush(Color.FromArgb(60, tint))) g.FillRectangle(b, cr.X + 44, cr.Y + 14, cr.Width - 60, 6);
            using (var b = new SolidBrush(Color.FromArgb(40, tint))) g.FillRectangle(b, cr.X + 44, cr.Y + 26, cr.Width - 80, 5);
            CosmFrame(g, cr, 8, idx, 3.5f);
        }
        else if (slot == "bubble")
        {
            var br = new Rectangle(pr.X + 22, cy - 20, pr.Width - 44, 40);
            using (var p = RA(br, 10)) using (var b = new SolidBrush(Gold)) g.FillPath(b, p);
            Txt(g, "Salut !", fN, Color.FromArgb(40, 30, 0), br, sfCM);
            CosmFrame(g, br, 10, idx, 3f);
        }
        else if (slot == "iconf")
        {
            var ir = new Rectangle(cx - 27, cy - 27, 54, 54);
            using (var p = RA(ir, 8)) using (var b = new LinearGradientBrush(ir, Color.FromArgb(70, 90, 150), Color.FromArgb(30, 40, 80), 45f)) g.FillPath(b, p);
            Txt(g, "P", fT, Color.White, ir, sfCM);
            CosmFrame(g, ir, 8, idx, 3.5f);
        }
        else if (slot == "title")
        {
            string s = idx >= 0 && idx < CosmTitleName.Length ? CosmTitleName[idx] : "";
            int w = (int)Lang.MS(g, s, fB).Width + 22;
            var r = new Rectangle(cx - w / 2, cy - 12, w, 24);
            using (var p = RA(r, 12))
            {
                using (var b = new SolidBrush(Color.FromArgb(40, tint))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(120, tint), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, s, fB, cText, r, sfCM);
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                var ir = new Rectangle(cx - 66 + i * 46, cy - 20, 40, 40);
                using (var p = RA(ir, 8)) using (var b = new LinearGradientBrush(ir, Color.FromArgb(70, 90, 150), Color.FromArgb(30, 40, 80), 45f)) g.FillPath(b, p);
                Txt(g, (i + 1).ToString(), fB, Color.White, ir, sfCM);
                int ft = CosmGet(olEq, "iconf");
                if (ft >= 0) CosmFrame(g, ir, 8, ft, 2.5f);
            }
        }
        g.Restore(st);
    }

    void DrawOlShop(Graphics g, Rectangle a)
    {
        int side = 200;
        var left = new Rectangle(a.X, a.Y, side, a.Height);
        using (var b = new SolidBrush(cBar)) g.FillRectangle(b, left);
        using (var pen = new Pen(cBorder, 1f)) g.DrawLine(pen, left.Right - 1, left.Y, left.Right - 1, left.Bottom);
        Txt(g, "Boutique", fT, cText, new RectangleF(left.X + 16, a.Y + 14, side - 32, 30), sfLM);
        var bal = new Rectangle(left.X + 12, a.Y + 52, side - 24, 40);
        using (var p = RA(bal, 8))
        {
            using (var b = new SolidBrush(Color.FromArgb(30, Gold))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(120, Gold), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, (ShopAdmin ? "∞" : olPoints.ToString("N0")) + " points", fB, Gold, bal, sfCM);
        int cyy = a.Y + 106;
        for (int i = 0; i < ShopCatName.Length; i++)
        {
            bool feat = i == 0;
            var cr = new Rectangle(left.X + 8, cyy, side - 16, feat ? 52 : 34);
            cyy += feat ? 62 : 38;
            bool on = i == olShopCat;
            using (var p = RA(cr, 8))
            {
                if (feat)
                {
                    using (var lb = new LinearGradientBrush(cr, Color.FromArgb(on ? 255 : 235, 250, 205, 90), Color.FromArgb(on ? 255 : 235, 205, 130, 30), 90f)) g.FillPath(lb, p);
                    using (var pen = new Pen(Color.FromArgb(on ? 255 : 150, 255, 240, 170), on ? 2.5f : 1.2f)) g.DrawPath(pen, p);
                }
                else if (on) using (var b = new SolidBrush(Color.FromArgb(40, Gold))) g.FillPath(b, p);
                else if (cr.Contains(mouse)) using (var b = new SolidBrush(Color.FromArgb(18, tint))) g.FillPath(b, p);
            }
            if (feat)
            {
                DrawStar(g, cr.X + 22, cr.Y + cr.Height / 2f, 9f, Color.FromArgb(120, 70, 0), true);
                Txt(g, "COFFRES", fT, Color.FromArgb(50, 28, 0), new RectangleF(cr.X + 40, cr.Y, cr.Width - 44, cr.Height), sfLM);
            }
            else Txt(g, ShopCatName[i], fN, on ? Gold : cText, new RectangleF(cr.X + 12, cr.Y, cr.Width - 16, cr.Height), sfLM);
            int ci = i;
            OlAdd(cr, delegate { olShopCat = ci; olSy = 0; olShopMsg = null; });
        }
        // contenu
        int w = Math.Min(780, a.Width - side - 40), x = a.X + side + 20, y = a.Y + 16 - olSy;
        bool admin = ShopAdmin;
        double mult = 1.0;
        if (olShopJ != null) { object mv; if (olShopJ.TryGetValue("mult", out mv) && mv is double) mult = (double)mv; }
        if (olShopJ == null) { Txt(g, "Chargement de la boutique…", fN, cSub, new RectangleF(x, y, w, 30), sfLM); olMax = 0; return; }
        if (admin) { Txt(g, "Admin : points infinis.", fB, Gold, new RectangleF(x, y, w, 22), sfLM); y += 28; }
        else if (mult > 1.0) { Txt(g, "Ton rôle multiplie tes gains de points par " + mult.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", fS, Gold, new RectangleF(x, y, w, 20), sfLM); y += 26; }
        if (olShopMsg != null) { Txt(g, olShopMsg, fN, Gold, new RectangleF(x, y, w, 24), sfLM); y += 30; }
        // quête d'invitation
        {
            var inv = olShopJ.ContainsKey("invite") ? olShopJ["invite"] as Dictionary<string, object> : null;
            var qr = new Rectangle(x, y, w, 104);
            OlCard(g, qr);
            Txt(g, "Invite des amis", fT, cText, new RectangleF(qr.X + 16, qr.Y + 8, qr.Width - 32, 28), sfLM);
            long need = inv != null ? Js.N(inv, "need") : 3, cnt = inv != null ? Js.N(inv, "count") : 0, dn = inv != null ? Js.N(inv, "done") : 0, mx = inv != null ? Js.N(inv, "max") : 3, rw = inv != null ? Js.N(inv, "reward") : 400;
            Txt(g, "3 nouveaux amis = +" + rw + " points.", fS, cSub, new RectangleF(qr.X + 16, qr.Y + 36, qr.Width - 190, 36), sfLW);
            bool active = inv != null && Js.B(inv, "active");
            if (active)
            {
                var bar = new Rectangle(qr.X + 16, qr.Y + 78, qr.Width - 190, 8);
                using (var pb = RA(bar, 4)) using (var bb = new SolidBrush(Color.FromArgb(40, tint))) g.FillPath(bb, pb);
                var fl = new Rectangle(bar.X, bar.Y, Math.Max(8, (int)(bar.Width * Math.Min(1.0, (double)cnt / Math.Max(1, need)))), bar.Height);
                using (var pb = RA(fl, 4)) using (var bb = new SolidBrush(Gold)) g.FillPath(bb, pb);
                Txt(g, cnt + " / " + need, fS, Gold, new RectangleF(qr.Right - 160, qr.Y + 70, 140, 22), sfRM);
            }
            else if (dn >= mx) Txt(g, "Quête terminée " + dn + " / " + mx + " fois.", fB, Gold, new RectangleF(qr.X + 16, qr.Y + 74, qr.Width - 32, 22), sfLM);
            else
            {
                OlBtn(g, new Rectangle(qr.Right - 168, qr.Y + 36, 152, 34), "Activer la quête", delegate { OlShopInvite(); }, true);
                if (dn > 0) Txt(g, "Déjà terminée " + dn + " fois (max " + mx + ").", fS, cSub, new RectangleF(qr.X + 16, qr.Y + 78, qr.Width - 200, 18), sfLM);
            }
            y += 116;
        }
        Txt(g, "Publier +5  ·  J'aime +1  ·  Commentaire +2", fS, cSub, new RectangleF(x, y, w, 36), sfLW);
        y += 44;
        string slot = ShopCatKey[olShopCat];
        Txt(g, ShopCatName[olShopCat], fT, cText, new RectangleF(x, y, w, 28), sfLM); y += 36;
        if (slot == "chest")
        {
            y = DrawShopChests(g, a, x, y, w);
            olMax = Math.Max(0, y + olSy - a.Bottom + 24);
            DrawChestOverlay(g, a);
            return;
        }
        int count = slot == "title" ? CosmTitleName.Length : (slot == "gicons" ? 1 : 10);
        int cw = 176, ch = 196, gap = 12;
        int cols = Math.Max(1, (w + gap) / (cw + gap));
        for (int i = 0; i < count; i++)
        {
            int idx = slot == "gicons" ? 1 : i;
            string id = slot + ":" + idx;
            int col = i % cols, row = i / cols;
            var cr = new Rectangle(x + col * (cw + gap), y + row * (ch + gap), cw, ch);
            if (cr.Bottom < a.Y || cr.Y > a.Bottom) continue;
            OlCard(g, cr);
            var pr = new Rectangle(cr.X + 10, cr.Y + 10, cr.Width - 20, 92);
            DrawShopPreview(g, pr, slot, idx);
            string nm = slot == "title" ? CosmTitleName[idx] : (slot == "gicons" ? "Icônes de jeux" : CosmTierName[idx]);
            if (slot == "title" || slot == "gicons") Txt(g, nm, fB, cText, new RectangleF(cr.X + 12, cr.Y + 108, cr.Width - 24, 20), sfLM);
            else CosmText(g, nm, fB, idx, new RectangleF(cr.X + 12, cr.Y + 108, cr.Width - 24, 20), sfLM);
            long price; bool has = olPrice.TryGetValue(id, out price);
            if (!has) { price = LocalPrice(id); has = price > 0; }
            bool owned = olOwned.Contains(id);
            bool eq = CosmGet(olEq, slot) == idx;
            var coin = new Rectangle(cr.X + 12, cr.Y + 134, 14, 14);
            using (var b = new SolidBrush(Gold)) g.FillEllipse(b, coin);
            Txt(g, has ? price.ToString("N0") : "?", fB, cText, new RectangleF(cr.X + 32, cr.Y + 130, cr.Width - 44, 22), sfLM);
            var br = new Rectangle(cr.X + 10, cr.Y + 156, cr.Width - 20, 30);
            int ii = idx; string sl = slot, iid = id;
            if (eq) OlBtn(g, br, "Équipé ✓", delegate { OlShopEquip(sl, -1); }, true);
            else if (owned) OlBtn(g, br, "Équiper", delegate { OlShopEquip(sl, ii); }, false);
            else OlBtn(g, br, "Acheter", delegate { OlShopBuy(iid); }, has && (admin || olPoints >= price));
        }
        int rows = (count + cols - 1) / cols;
        y += rows * (ch + gap);
        olMax = Math.Max(0, y + olSy - a.Bottom + 24);
        DrawChestOverlay(g, a);
    }

    // ================= 0.3.1 : coffres, échanges, cache local =================
    static readonly string[] ChestName = { "Coffre en bois", "Coffre de fer", "Coffre doré", "Coffre de cristal", "Coffre cosmique" };
    static readonly long[] ChestPrice = { 200, 400, 800, 1500, 2500 };
    // probabilités (%) par niveau de rareté de la boutique : Bronze ... Starlight Galactic
    static readonly double[][] ChestW = {
        new double[] { 50, 30, 13, 5, 1.6, 0.3, 0.1, 0, 0, 0 },
        new double[] { 28, 30, 22, 12, 6, 1.5, 0.4, 0.1, 0, 0 },
        new double[] { 10, 18, 24, 22, 14, 8, 3, 0.8, 0.2, 0 },
        new double[] { 3, 6, 12, 18, 24, 20, 10, 5, 1.5, 0.5 },
        new double[] { 0, 1, 3, 6, 12, 20, 25, 18, 10, 5 } };
    static readonly int[] ChestTier = { 0, 2, 4, 6, 9 };
    static readonly Color[] ClsCol = CosmCM;
    static readonly string[] KindList = { "text", "ring", "card", "bubble", "iconf", "title" };
    static readonly string[] KindName = { "Couleur de texte", "Anneau de photo", "Cadre de profil", "Bulle de messages", "Cadre d'application", "Titre" };
    static readonly string[] KindShort = { "Texte", "Anneau", "Cadre profil", "Bulle", "Cadre app", "Titre" };
    static readonly long[] TierBase = { 50, 120, 250, 450, 800, 1400, 2200, 2800, 4200, 7000 };
    static readonly double[] KindMul = { 0.6, 1.0, 1.3, 1.1, 1.0 };
    static readonly long[] TitlePrice = { 100, 150, 250, 400, 600, 800, 1500, 2000 };

    // prix connus localement (le serveur reste l'autorité : il refuse ou accepte l'achat)
    static long LocalPrice(string id)
    {
        int c = id.IndexOf(':'); if (c <= 0) return 0;
        string k = id.Substring(0, c); int v;
        if (!int.TryParse(id.Substring(c + 1), out v)) return 0;
        if (k == "gicons") return 12000;
        if (k == "title") return v >= 0 && v < TitlePrice.Length ? TitlePrice[v] : 0;
        int ki = Array.IndexOf(KindList, k);
        if (ki < 0 || ki > 4 || v < 0 || v > 9) return 0;
        return (long)(Math.Floor(TierBase[v] * KindMul[ki] / 10.0 + 0.5) * 10.0);
    }

    static string ItemName(string id, bool shortName)
    {
        int c = id == null ? -1 : id.IndexOf(':'); if (c <= 0) return "?";
        int ki = Array.IndexOf(KindList, id.Substring(0, c)), v;
        if (ki < 0 || !int.TryParse(id.Substring(c + 1), out v)) return "?";
        string nm = ki == 5 ? (v >= 0 && v < CosmTitleName.Length ? CosmTitleName[v] : "?") : (v >= 0 && v < CosmTierName.Length ? CosmTierName[v] : "?");
        return (shortName ? KindShort[ki] : KindName[ki]) + " · " + nm;
    }

    int olShopAt, olFriendsAt, olPassBlocks; long olPassMs;
    string olCosmLocal, olCosmLocalFor;
    string icS_s; int icS_v = -1;
    bool cosmLite;
    Dictionary<string, KeyValuePair<int, Dictionary<string, object>>> olProfCache = new Dictionary<string, KeyValuePair<int, Dictionary<string, object>>>();

    bool ShopAdmin { get { return olAdmin || (olShopJ != null && Js.B(olShopJ, "admin")); } }

    // cadre d'application équipé (mis en cache : appelé pour chaque icône dessinée)
    int OwnIconf
    {
        get
        {
            string s = OlOwnCs;
            if (!string.Equals(s, icS_s)) { icS_s = s; icS_v = CosmGet(s, "iconf"); }
            return icS_v;
        }
    }

    // les cosmétiques équipés sont gardés sur le PC : aucun appel réseau pour les afficher
    void CosmLoadLocal()
    {
        try
        {
            string f = Path.Combine(dir, "cosm.txt");
            if (!File.Exists(f)) return;
            string[] l = File.ReadAllLines(f);
            if (l.Length >= 1) { olCosmLocalFor = l[0]; olCosmLocal = l.Length > 1 ? l[1] : ""; }
        }
        catch { }
    }

    void CosmSaveLocal(string cs)
    {
        try
        {
            olCosmLocalFor = OlPseudo; olCosmLocal = cs ?? "";
            File.WriteAllText(Path.Combine(dir, "cosm.txt"), OlPseudo + "\r\n" + (cs ?? ""));
        }
        catch { }
    }

    // cache disque des photos / bannières (24 h) : évite de les retélécharger à chaque lancement
    static string ImgCacheFile(string kind, string key) { return Path.Combine(dir, "imgcache", kind + "_" + key + ".bin"); }

    static byte[] ImgCacheRead(string kind, string key)
    {
        try
        {
            string f = ImgCacheFile(kind, key);
            if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours < 24) return File.ReadAllBytes(f);
        }
        catch { }
        return null;
    }

    static void ImgCacheWrite(string kind, string key, byte[] bytes)
    {
        try { Directory.CreateDirectory(Path.Combine(dir, "imgcache")); File.WriteAllBytes(ImgCacheFile(kind, key), bytes); } catch { }
    }

    static void ImgCacheDrop(string kind, string key) { try { File.Delete(ImgCacheFile(kind, key)); } catch { } }

    // ---------- échanges (messages privés) ----------
    Dictionary<string, object> olTrade;
    int olTradeEnd, trN, olTrPage;
    bool olTrBusy;
    System.Windows.Forms.Timer trTimer;

    void OlSetTrade(object o)
    {
        var t = o as Dictionary<string, object>;
        bool was = olTrade != null;
        olTrade = t;
        if (t != null)
        {
            olTradeEnd = Environment.TickCount + (int)Js.N(t, "left");
            if (olShopJ == null) OlLoadShop();                       // pour proposer ses objets
            if (trTimer == null)
            {
                trTimer = new System.Windows.Forms.Timer();
                trTimer.Interval = 1000;
                trTimer.Tick += delegate { OlTradeTick(); };
            }
            if (!trTimer.Enabled) trTimer.Start();
        }
        else
        {
            if (trTimer != null) trTimer.Stop();
            if (was) { olShopAt = 0; olProfCache.Clear(); }          // points et objets ont peut-être changé
        }
        Invalidate();
    }

    void OlTradeTick()
    {
        if (olTrade == null || !OlLogged || olPeer == null || tab != 2 || olSub != 2) { if (trTimer != null) trTimer.Stop(); return; }
        trN++;
        bool expired = Environment.TickCount - olTradeEnd > 0;
        if (trN % 3 == 0 || expired) OlFetchMsgs();                  // lecture rapide uniquement pendant un échange
        Invalidate();
    }

    void OlTradeAct(string act, string json)
    {
        string peer = olPeer;
        if (peer == null || olTrBusy) return;
        olTrBusy = true;
        OlCall("POST", "/v1/dm/" + Uri.EscapeDataString(peer) + "/" + act, json ?? "{}", delegate (int sc, Dictionary<string, object> jo)
        {
            olTrBusy = false;
            if (peer != olPeer) return;
            if (sc == 200)
            {
                olDmMsg = null;
                if (jo != null && jo.ContainsKey("trade")) OlSetTrade(jo["trade"]);
                if (act == "give" || (jo != null && Js.B(jo, "done"))) { olShopAt = 0; olProfCache.Clear(); }
                OlFetchMsgs();
            }
            else { olDmMsg = OlErr(sc, jo); if (sc == 404 || sc == 409) OlFetchMsgs(); }
            Invalidate();
        });
    }

    void OlTradeSend(long pts, List<string> items)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("{\"pts\":").Append(Math.Max(0, pts)).Append(",\"items\":[");
        for (int i = 0; i < items.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Js.Q(items[i])); }
        sb.Append("]}");
        OlTradeAct("offer", sb.ToString());
    }

    List<string> OlTradeMine()
    {
        var l = new List<string>();
        if (olTrade != null) foreach (object o in Js.A(olTrade, "my_items")) { string s = o as string; if (s != null) l.Add(s); }
        return l;
    }

    void OlTradePts(long p)
    {
        if (!ShopAdmin && olShopJ != null && p > olPoints) p = olPoints;
        OlTradeSend(p, OlTradeMine());
    }

    void OlTradeToggle(string id)
    {
        var l = OlTradeMine();
        if (l.Contains(id)) l.Remove(id); else if (l.Count < 12) l.Add(id);
        OlTradeSend(olTrade != null ? Js.N(olTrade, "my_pts") : 0, l);
    }

    // objets possédés et échangeables (tout sauf « icônes de jeux »), dans l'ordre catégorie puis rareté
    List<string> OlTradeInv()
    {
        var l = new List<string>();
        for (int k = 0; k < KindList.Length; k++)
            for (int v = 0; v < 10; v++)
            {
                string id = KindList[k] + ":" + v;
                if (olOwned.Contains(id)) l.Add(id);
            }
        return l;
    }

    // commandes tapées dans le champ de message : /trade /accept /cancel /give N
    bool OlDmCmd(string text)
    {
        string[] p = text.Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) return false;
        string c = p[0].ToLowerInvariant();
        if (c != "/trade" && c != "/accept" && c != "/cancel" && c != "/refuse" && c != "/give") return false;
        olF[7] = ""; if (tbMode == 10 && olFocus == 7) { tbText = ""; tbPos = 0; }
        if (c == "/trade") OlTradeAct("start", null);
        else if (c == "/accept") OlTradeAct("accept", null);
        else if (c == "/cancel" || c == "/refuse") OlTradeAct("cancel", null);
        else
        {
            long n;
            if (p.Length < 2 || !long.TryParse(p[1], out n) || n < 1) olDmMsg = "Utilisation : /give 100  (donne 100 points)";
            else OlTradeAct("give", "{\"pts\":" + n + "}");
        }
        return true;
    }

    // panneau d'échange : deux colonnes (toi / l'autre joueur), comme la comparaison des performances
    void DrawOlTrade(Graphics g, Rectangle tp)
    {
        var t = olTrade; if (t == null) return;
        OlCard(g, tp);
        string st = Js.S(t, "state"); bool init = Js.B(t, "init");
        int secs = Math.Max(0, (olTradeEnd - Environment.TickCount) / 1000);
        Txt(g, "Échange avec " + olPeer, fB, Gold, new RectangleF(tp.X + 16, tp.Y + 6, tp.Width - 130, 26), sfLM);
        Txt(g, (secs / 60) + ":" + (secs % 60).ToString("00"), fB, secs < 15 ? Color.FromArgb(226, 100, 100) : cSub, new RectangleF(tp.Right - 90, tp.Y + 6, 74, 26), sfRM);
        if (st == "req")
        {
            if (init)
            {
                Txt(g, "En attente de " + olPeer + " (il doit écrire /accept ou cliquer sur Accepter).", fN, cSub, new RectangleF(tp.X + 16, tp.Y + 36, tp.Width - 190, 34), sfLM);
                OlBtn(g, new Rectangle(tp.Right - 140, tp.Y + 38, 124, 32), "Annuler", delegate { OlTradeAct("cancel", null); }, false);
            }
            else
            {
                Txt(g, olPeer + " te propose un échange (1 minute pour répondre).", fN, cText, new RectangleF(tp.X + 16, tp.Y + 36, tp.Width - 340, 34), sfLM);
                OlBtn(g, new Rectangle(tp.Right - 290, tp.Y + 38, 130, 32), "Accepter", delegate { OlTradeAct("accept", null); }, true);
                OlBtn(g, new Rectangle(tp.Right - 150, tp.Y + 38, 134, 32), "Refuser", delegate { OlTradeAct("cancel", null); }, false);
            }
            return;
        }
        int cw = (tp.Width - 48) / 2;
        var cl = new Rectangle(tp.X + 16, tp.Y + 36, cw, 168);
        var cr = new Rectangle(tp.Right - 16 - cw, tp.Y + 36, cw, 168);
        foreach (var col in new Rectangle[] { cl, cr })
            using (var p = RA(col, 8))
            {
                using (var b = new SolidBrush(Color.FromArgb(26, tint))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(70, tint), 1f)) g.DrawPath(pen, p);
            }
        bool myOk = Js.B(t, "my_ok"), thOk = Js.B(t, "their_ok");
        // --- toi
        Txt(g, "Toi" + (myOk ? "  ✓ validé" : ""), fB, myOk ? Color.FromArgb(110, 210, 140) : cText, new RectangleF(cl.X + 10, cl.Y + 4, cl.Width - 20, 22), sfLM);
        long myPts = Js.N(t, "my_pts");
        Txt(g, "Points : " + myPts.ToString("N0"), fN, Gold, new RectangleF(cl.X + 10, cl.Y + 28, 130, 22), sfLM);
        string[] lb = { "0", "+100", "+1000", "+10000" };
        long[] dl = { -1, 100, 1000, 10000 };
        for (int i = 0; i < 4; i++)
        {
            var br = new Rectangle(cl.Right - 10 - (4 - i) * 52 + 4, cl.Y + 28, 48, 22);
            long d = dl[i];
            OlBtn(g, br, lb[i], delegate { OlTradePts(d < 0 ? 0 : myPts + d); }, false);
        }
        var inv = OlTradeInv();
        var mine = OlTradeMine();
        int per = 8, pages = Math.Max(1, (inv.Count + per - 1) / per);
        if (olTrPage >= pages) olTrPage = pages - 1;
        if (olShopJ == null) Txt(g, "Chargement de tes objets…", fS, cSub, new RectangleF(cl.X + 10, cl.Y + 60, cl.Width - 20, 20), sfLM);
        else if (inv.Count == 0) Txt(g, "Tu n'as aucun cosmétique à échanger.", fS, cSub, new RectangleF(cl.X + 10, cl.Y + 60, cl.Width - 20, 20), sfLM);
        int chw = (cl.Width - 24) / 2;
        for (int i = 0; i < per; i++)
        {
            int ix = olTrPage * per + i; if (ix >= inv.Count) break;
            string id = inv[ix];
            var ch = new Rectangle(cl.X + 10 + (i % 2) * (chw + 4), cl.Y + 56 + (i / 2) * 25, chw, 22);
            bool on = mine.Contains(id);
            using (var p = RA(ch, 6))
            {
                using (var b = new SolidBrush(on ? Color.FromArgb(70, Gold) : Color.FromArgb(ch.Contains(mouse) ? 40 : 22, tint))) g.FillPath(b, p);
                using (var pen = new Pen(on ? Gold : Color.FromArgb(60, tint), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, ItemName(id, true), fS, on ? Gold : cText, new RectangleF(ch.X + 6, ch.Y, ch.Width - 8, ch.Height), sfLM);
            string cid = id;
            OlAdd(ch, delegate { OlTradeToggle(cid); });
        }
        if (pages > 1)
        {
            OlBtn(g, new Rectangle(cl.X + 10, cl.Bottom - 28, 34, 22), "◀", delegate { olTrPage = Math.Max(0, olTrPage - 1); }, false);
            OlBtn(g, new Rectangle(cl.X + 48, cl.Bottom - 28, 34, 22), "▶", delegate { olTrPage = Math.Min(pages - 1, olTrPage + 1); }, false);
            Txt(g, (olTrPage + 1) + " / " + pages, fS, cSub, new RectangleF(cl.X + 90, cl.Bottom - 28, 80, 22), sfLM);
        }
        // --- l'autre joueur
        Txt(g, olPeer + (thOk ? "  ✓ validé" : ""), fB, thOk ? Color.FromArgb(110, 210, 140) : cText, new RectangleF(cr.X + 10, cr.Y + 4, cr.Width - 20, 22), sfLM);
        Txt(g, "Points : " + Js.N(t, "their_pts").ToString("N0"), fN, Gold, new RectangleF(cr.X + 10, cr.Y + 28, cr.Width - 20, 22), sfLM);
        int ty = cr.Y + 56, n = 0;
        foreach (object o in Js.A(t, "their_items"))
        {
            string s = o as string; if (s == null) continue;
            if (n >= 8) break;
            Txt(g, "• " + ItemName(s, false), fS, cText, new RectangleF(cr.X + 10, ty + n * 12 + (n / 2) * 0, cr.Width - 20, 14), sfLM);
            n++;
        }
        if (n == 0) Txt(g, "Aucun objet proposé.", fS, cSub, new RectangleF(cr.X + 10, ty, cr.Width - 20, 20), sfLM);
        // --- validation
        Txt(g, myOk ? "Tu as validé. En attente de " + olPeer + "." : "Vérifie les deux offres, puis valide. Toute modification annule les validations.", fS, cSub, new RectangleF(tp.X + 16, tp.Y + 214, tp.Width - 330, 36), sfLW);
        OlBtn(g, new Rectangle(tp.Right - 300, tp.Y + 214, 150, 34), myOk ? "Validé ✓" : "Valider l'échange", delegate { if (!myOk) OlTradeAct("confirm", null); }, !myOk);
        OlBtn(g, new Rectangle(tp.Right - 140, tp.Y + 214, 124, 34), "Annuler", delegate { OlTradeAct("cancel", null); }, false);
    }

    // ---------- coffres ----------
    int chPhase, chT0, chDur, chCi, chCls, chJit;
    const int ChWin = 52, ChPitch = 128, ChCell = 120;
    string chId;
    long chRefund, chPts;
    List<string> chStrip;
    System.Windows.Forms.Timer chTimer;

    void OlChestOpen(int ci)
    {
        if (chPhase == 1 || olShopBusy) return;
        if (!ShopAdmin && olPoints < ChestPrice[ci]) { olShopMsg = "Pas assez de points."; Invalidate(); return; }
        olShopBusy = true; olShopMsg = null;
        OlCall("POST", "/v1/chest/open", "{\"c\":" + ci + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            olShopBusy = false;
            if (sc != 200 || jo == null) { olShopMsg = OlErr(sc, jo); Invalidate(); return; }
            chId = Js.S(jo, "id") ?? "text:0"; chCls = Math.Max(0, Math.Min(9, (int)Js.N(jo, "cls")));
            chRefund = Js.N(jo, "refund"); chPts = Js.N(jo, "points"); chCi = ci;
            var rnd = new Random();
            chJit = rnd.Next(-42, 43);
            chStrip = new List<string>();
            for (int i = 0; i < 64; i++)
            {
                if (i == ChWin) { chStrip.Add(chId); continue; }
                double x = rnd.NextDouble() * 100; int cls = 0;
                for (int j = 0; j < 10; j++) { cls = j; if (x < ChestW[ci][j]) break; x -= ChestW[ci][j]; }
                if (ChestW[ci][cls] <= 0) cls = Math.Min(9, cls + 1);
                chStrip.Add(KindList[rnd.Next(5)] + ":" + cls);
            }
            chPhase = 1; chT0 = Environment.TickCount; chDur = 6200;
            if (chTimer == null)
            {
                chTimer = new System.Windows.Forms.Timer();
                chTimer.Interval = 30;
                chTimer.Tick += delegate { ChestStep(); };
            }
            chTimer.Start();
            Invalidate();
        });
    }

    void ChestStep()
    {
        if (chPhase != 1) { chTimer.Stop(); return; }
        if (Environment.TickCount - chT0 >= chDur)
        {
            chPhase = 2; chTimer.Stop();
            if (chRefund == 0) olOwned.Add(chId);
            olPoints = chPts;
        }
        Invalidate();
    }

    static void DrawChestIcon(Graphics g, Rectangle r, Color c)
    {
        int w = Math.Min(r.Width - 40, 130), h = (int)(w * 0.8);
        var b0 = new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
        Color dk = Color.FromArgb(Math.Max(0, c.R / 3), Math.Max(0, c.G / 3), Math.Max(0, c.B / 3));
        Color lt = Color.FromArgb(Math.Min(255, c.R + 60), Math.Min(255, c.G + 60), Math.Min(255, c.B + 60));
        using (var b = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillEllipse(b, b0.X + 4, b0.Bottom - 6, w - 8, 14);
        var body = new Rectangle(b0.X, b0.Y + h * 4 / 10, w, h * 6 / 10);
        var lid = new Rectangle(b0.X - 3, b0.Y, w + 6, h * 5 / 10);
        using (var lb = new LinearGradientBrush(body, Color.FromArgb(Math.Min(255, c.R / 2 + 30), Math.Min(255, c.G / 2 + 30), Math.Min(255, c.B / 2 + 30)), dk, 90f)) g.FillRectangle(lb, body);
        for (int k = 1; k < 4; k++) using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 1.5f)) g.DrawLine(pen, body.X, body.Y + k * body.Height / 4, body.Right, body.Y + k * body.Height / 4);
        using (var pth = new GraphicsPath())
        {
            pth.AddPie(lid.X, lid.Y, lid.Width, lid.Height * 2, 180, 180);
            using (var lb = new LinearGradientBrush(lid, lt, c, 90f)) g.FillPath(lb, pth);
            using (var pen = new Pen(dk, 2.5f)) g.DrawPath(pen, pth);
        }
        using (var pen = new Pen(dk, 2.5f)) g.DrawRectangle(pen, body);
        using (var pen = new Pen(Color.FromArgb(235, 246, 212, 110), 5f))
        {
            g.DrawLine(pen, body.X + w / 5, lid.Y + lid.Height / 3, body.X + w / 5, body.Bottom);
            g.DrawLine(pen, body.Right - w / 5, lid.Y + lid.Height / 3, body.Right - w / 5, body.Bottom);
        }
        using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 2f)) g.DrawArc(pen, lid.X + 8, lid.Y + 6, lid.Width - 16, lid.Height * 2 - 12, 200, 60);
        var lk = new Rectangle(b0.X + w / 2 - 10, body.Y - 8, 20, 26);
        using (var lb = new LinearGradientBrush(lk, Color.FromArgb(255, 236, 140), Color.FromArgb(200, 140, 30), 90f)) g.FillRectangle(lb, lk);
        using (var pen = new Pen(dk, 2f)) g.DrawRectangle(pen, lk);
        using (var b = new SolidBrush(dk)) g.FillEllipse(b, lk.X + 7, lk.Y + 7, 6, 6);
    }

    int DrawShopChests(Graphics g, Rectangle a, int x, int y, int w)
    {
        Txt(g, "1 objet au hasard. Doublon : 40 % rendus.", fS, cSub, new RectangleF(x, y, w, 36), sfLW);
        y += 40;
        int cw = 210, chh = 460, gap = 16;
        int cols = Math.Max(1, (w + gap) / (cw + gap));
        bool adm = ShopAdmin;
        for (int i = 0; i < ChestName.Length; i++)
        {
            int col = i % cols, row = i / cols;
            var cr = new Rectangle(x + col * (cw + gap), y + row * (chh + gap), cw, chh);
            if (cr.Bottom < a.Y || cr.Y > a.Bottom) continue;
            Color cc = ClsCol[ChestTier[i]];
            OlCard(g, cr);
            var art = new Rectangle(cr.X + 6, cr.Y + 6, cw - 12, cw - 12);          // carré
            var st0 = g.Save();
            using (var clip = RA(art, 10)) g.SetClip(clip, CombineMode.Intersect);
            using (var lb = new LinearGradientBrush(art, Mix(cc, Color.Black, 0.55f), Mix(cc, Color.Black, 0.88f), 90f)) g.FillRectangle(lb, art);
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(art.X - 20, art.Y + art.Height / 5, art.Width + 40, art.Height);
                using (var pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb(150, cc); pg.SurroundColors = new Color[] { Color.FromArgb(0, cc) };
                    g.FillPath(pg, gp);
                }
            }
            {
                int av = 118;                                               // photo de profil du joueur, avec l'anneau du niveau du coffre
                var ar = new Rectangle(art.X + (art.Width - av) / 2, art.Y + (art.Height - 40 - av) / 2 + 8, av, av);
                OlDrawAv(g, ar, OlPseudo);
                CosmRing(g, ar, ChestTier[i], 6f);
            }
            using (var lb = new LinearGradientBrush(new Rectangle(art.X, art.Bottom - 54, art.Width, 54), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(215, 0, 0, 0), 90f)) g.FillRectangle(lb, art.X, art.Bottom - 54, art.Width, 54);
            Txt(g, ChestName[i], fB, Color.White, new RectangleF(art.X, art.Bottom - 30, art.Width, 26), sfCM);
            g.Restore(st0);
            using (var p = RA(art, 10)) using (var pen = new Pen(Color.FromArgb(200, cc), 2f)) g.DrawPath(pen, p);
            var chip = new Rectangle(art.X + 8, art.Y + 8, 84, 24);
            using (var p = RA(chip, 12)) using (var b = new SolidBrush(Color.FromArgb(200, 10, 12, 20))) g.FillPath(b, p);
            using (var b = new SolidBrush(Gold)) g.FillEllipse(b, chip.X + 8, chip.Y + 6, 12, 12);
            Txt(g, ChestPrice[i].ToString("N0"), fB, Color.White, new RectangleF(chip.X + 24, chip.Y, chip.Width - 28, chip.Height), sfLM);
            // barre des probabilités
            var bar = new Rectangle(cr.X + 12, art.Bottom + 12, cw - 24, 8);
            int bx2 = bar.X;
            for (int j = 0; j < 10; j++)
            {
                int sw = (int)Math.Round(bar.Width * ChestW[i][j] / 100.0);
                if (j == 9) sw = bar.Right - bx2;
                if (sw > 0) using (var b = new SolidBrush(ClsCol[j])) g.FillRectangle(b, bx2, bar.Y, sw, bar.Height);
                bx2 += sw;
            }
            for (int j = 0; j < 10; j++)
            {
                int ly = art.Bottom + 26 + j * 15;
                using (var b = new SolidBrush(ClsCol[j])) g.FillEllipse(b, cr.X + 14, ly + 4, 8, 8);
                Txt(g, CosmTierName[j], fS, cText, new RectangleF(cr.X + 28, ly, 110, 16), sfLM);
                Txt(g, ChestW[i][j].ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " %", fS, ClsCol[j], new RectangleF(cr.X + 130, ly, cr.Width - 144, 16), sfRM);
            }
            int ci = i;
            OlBtn(g, new Rectangle(cr.X + 10, cr.Bottom - 40, cr.Width - 20, 30), "Ouvrir", delegate { OlChestOpen(ci); }, adm || olPoints >= ChestPrice[i]);
        }
        int rows = (ChestName.Length + cols - 1) / cols;
        return y + rows * (chh + gap);
    }

    void DrawChestOverlay(Graphics g, Rectangle a)
    {
        if (chPhase == 0 || chStrip == null) return;
        using (var b = new SolidBrush(Color.FromArgb(226, 8, 10, 18))) g.FillRectangle(b, a);
        OlAdd(a, delegate { });                                       // bloque les clics sur la boutique en dessous
        int w = Math.Min(a.Width - 40, 880);
        var vp = new Rectangle(a.X + (a.Width - w) / 2, a.Y + 70, w, 150);
        Txt(g, ChestName[chCi], fT, ClsCol[ChestTier[chCi]], new RectangleF(vp.X, a.Y + 24, vp.Width, 34), sfCM);
        double u = Math.Min(1.0, (Environment.TickCount - chT0) / (double)chDur);
        if (chPhase == 2) u = 1.0;
        double e = 1.0 - Math.Pow(1.0 - u, 4.0);                      // part très vite, ralentit, s'arrête sur la récompense
        double target = ChWin * ChPitch + ChCell / 2.0 + chJit - vp.Width / 2.0;
        double off = target * e;
        var st = g.Save();
        g.SetClip(vp, CombineMode.Intersect);
        using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(b, vp);
        int first = Math.Max(0, (int)(off / ChPitch) - 1), last = Math.Min(chStrip.Count - 1, (int)((off + vp.Width) / ChPitch) + 1);
        cosmLite = true;
        for (int i = first; i <= last; i++)
        {
            string id = chStrip[i]; int c0 = id.IndexOf(':');
            string slot = id.Substring(0, c0); int idx = int.Parse(id.Substring(c0 + 1)), cls = idx;
            var cell = new Rectangle(vp.X + (int)(i * ChPitch - off), vp.Y + 8, ChCell, vp.Height - 16);
            if (cell.Right < vp.X || cell.X > vp.Right) continue;
            using (var p = RA(cell, 8))
            {
                using (var b = new SolidBrush(Color.FromArgb(70, ClsCol[cls]))) g.FillPath(b, p);
            }
            DrawShopPreview(g, new Rectangle(cell.X + 4, cell.Y + 4, cell.Width - 8, cell.Height - 22), slot, idx);
            using (var b = new SolidBrush(ClsCol[cls])) g.FillRectangle(b, cell.X + 8, cell.Bottom - 12, cell.Width - 16, 6);
            using (var p = RA(cell, 8)) using (var pen = new Pen(ClsCol[cls], 2f)) g.DrawPath(pen, p);
        }
        cosmLite = false;
        using (var b = new LinearGradientBrush(new Rectangle(vp.X, vp.Y, 90, vp.Height), Color.FromArgb(235, 8, 10, 18), Color.FromArgb(0, 8, 10, 18), 0f)) g.FillRectangle(b, vp.X, vp.Y, 90, vp.Height);
        using (var b = new LinearGradientBrush(new Rectangle(vp.Right - 90, vp.Y, 90, vp.Height), Color.FromArgb(0, 8, 10, 18), Color.FromArgb(235, 8, 10, 18), 0f)) g.FillRectangle(b, vp.Right - 90, vp.Y, 90, vp.Height);
        g.Restore(st);
        int mx = vp.X + vp.Width / 2;
        using (var pen = new Pen(Gold, 3f)) g.DrawLine(pen, mx, vp.Y - 4, mx, vp.Bottom + 4);
        using (var b = new SolidBrush(Gold))
        {
            g.FillPolygon(b, new Point[] { new Point(mx - 9, vp.Y - 10), new Point(mx + 9, vp.Y - 10), new Point(mx, vp.Y + 4) });
            g.FillPolygon(b, new Point[] { new Point(mx - 9, vp.Bottom + 10), new Point(mx + 9, vp.Bottom + 10), new Point(mx, vp.Bottom - 4) });
        }
        using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f)) g.DrawRectangle(pen, vp);
        if (chPhase == 1)
        {
            Txt(g, "Ouverture…", fB, cSub, new RectangleF(vp.X, vp.Bottom + 24, vp.Width, 24), sfCM);
            OlBtn(g, new Rectangle(mx - 60, vp.Bottom + 60, 120, 30), "Passer", delegate { chT0 = Environment.TickCount - chDur; ChestStep(); }, false);
            return;
        }
        int c1 = chId.IndexOf(':');
        string wslot = chId.Substring(0, c1); int widx = int.Parse(chId.Substring(c1 + 1)), wcls = widx;
        Txt(g, "Tu as obtenu", fS, cSub, new RectangleF(vp.X, vp.Bottom + 22, vp.Width, 18), sfCM);
        Txt(g, ItemName(chId, false), fT, ClsCol[wcls], new RectangleF(vp.X, vp.Bottom + 40, vp.Width, 30), sfCM);
        Txt(g, CosmTierName[wcls], fB, ClsCol[wcls], new RectangleF(vp.X, vp.Bottom + 72, vp.Width, 22), sfCM);
        var big = new Rectangle(mx - 110, vp.Bottom + 100, 220, 110);
        DrawShopPreview(g, big, wslot, widx);
        Txt(g, chRefund > 0 ? "Tu l'avais déjà : +" + chRefund.ToString("N0") + " points rendus." : "Ajouté à ta collection.", fN, Gold, new RectangleF(vp.X, big.Bottom + 8, vp.Width, 24), sfCM);
        int by = big.Bottom + 40;
        var bl = new List<KeyValuePair<string, Action>>();
        if (chRefund == 0)
        {
            string s2 = wslot; int i2 = widx;
            bl.Add(new KeyValuePair<string, Action>("Équiper", delegate { OlShopEquip(s2, i2); chPhase = 0; }));
        }
        int ci2 = chCi;
        bl.Add(new KeyValuePair<string, Action>("Rouvrir (" + ChestPrice[ci2].ToString("N0") + ")", delegate { chPhase = 0; OlChestOpen(ci2); }));
        bl.Add(new KeyValuePair<string, Action>("Fermer", delegate { chPhase = 0; }));
        int bw = 150, bx = mx - (bl.Count * bw + (bl.Count - 1) * 10) / 2;
        for (int i = 0; i < bl.Count; i++) { OlBtn(g, new Rectangle(bx + i * (bw + 10), by, bw, 34), bl[i].Key, bl[i].Value, i == 0); }
    }

    // ================= 0.3.2 : speedrun, mods, tags =================
    List<Dictionary<string, object>> olSrTop = new List<Dictionary<string, object>>();
    int olSrTick, olSrView, olSrAnimT0 = -100000;
    bool olSrBusy, olSrLoaded, olSrRefreshed;
    string olSrMsg, olSrGame;
    List<byte[]> olModImgs = new List<byte[]>();
    List<string> olModKeys;
    static string SrFile { get { return Path.Combine(dir, "srtop.json"); } }
    static long NowMs() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }
    static double Dbl(Dictionary<string, object> d, string k) { object v; if (d != null && d.TryGetValue(k, out v) && v is double) return (double)v; return 0; }
    static readonly Color SrGold = Color.FromArgb(255, 190, 60), SrSilver = Color.FromArgb(200, 208, 222), SrBronze = Color.FromArgb(205, 127, 70);

    static string SrTime(double t)
    {
        long ms = (long)Math.Round(t * 1000), h = ms / 3600000, m = (ms / 60000) % 60, s = (ms / 1000) % 60, c = (ms % 1000) / 10;
        if (h > 0) return h + ":" + m.ToString("00") + ":" + s.ToString("00") + "." + c.ToString("00");
        if (m > 0) return m + ":" + s.ToString("00") + "." + c.ToString("00");
        return s + "." + c.ToString("00") + " s";
    }

    static string TagsOf(object o)
    {
        var l = o as List<object>;
        if (l == null) return o as string ?? "";
        var sb = new System.Text.StringBuilder();
        foreach (object x in l) { string s = x as string; if (s != null) { if (sb.Length > 0) sb.Append(','); sb.Append(s); } }
        return sb.ToString();
    }

    bool OlIsModder
    {
        get
        {
            if (olAdmin) return true;
            if (olMe == null) return false;
            return ("," + TagsOf(olMe.ContainsKey("tags") ? olMe["tags"] : null) + ",").Contains(",modder,");
        }
    }

    Dictionary<string, object> OwnSr() { return olMe != null && olMe.ContainsKey("sr") ? olMe["sr"] as Dictionary<string, object> : null; }

    // pastilles « MODDEUR » / « SPEEDRUNNER » ; retourne la largeur utilisée
    int OlTagPills(Graphics g, string csv, int x, int y)
    {
        int used = 0;
        if (string.IsNullOrEmpty(csv)) return 0;
        foreach (string t in csv.Split(','))
        {
            string label; Color c;
            if (t == "modder") { label = "MODDEUR"; c = Color.FromArgb(176, 120, 255); }
            else if (t == "speedrunner") { label = "SPEEDRUNNER"; c = Color.FromArgb(255, 176, 48); }
            else continue;
            int w = (int)Lang.MS(g, label, fS).Width + 14;
            var r = new Rectangle(x + used, y, w, 18);
            using (var p = RA(r, 9))
            {
                using (var b = new SolidBrush(Color.FromArgb(46, c))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(190, c), 1f)) g.DrawPath(pen, p);
            }
            Txt(g, label, fS, c, r, sfCM);
            used += w + 6;
        }
        return used;
    }

    // ---------- chargement du classement (cache disque 15 min : un seul appel, lecture D1 côté serveur) ----------
    void OlSrParse(byte[] bytes)
    {
        var jo = Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
        var nl = new List<Dictionary<string, object>>();
        foreach (object o in Js.A(jo, "top")) { var d = o as Dictionary<string, object>; if (d != null) nl.Add(d); }
        olSrTop = nl; olSrLoaded = true; olSrTick = Environment.TickCount;
    }

    void OlLoadSr(bool force)
    {
        if (olSrBusy) return;
        if (!force && olSrLoaded && Environment.TickCount - olSrTick < 900000) { OlSrMaybeRefresh(); return; }
        try
        {
            if (!force && File.Exists(SrFile) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(SrFile)).TotalMinutes < 15)
            {
                OlSrParse(File.ReadAllBytes(SrFile)); olSrTick = Environment.TickCount; Invalidate(); OlSrMaybeRefresh(); return;
            }
        }
        catch { }
        olSrBusy = true;
        OlRaw("GET", "/v1/speedrun/top", null, null, null, delegate (int sc, byte[] bytes)
        {
            olSrBusy = false;
            if (sc == 200 && bytes != null)
            {
                try { OlSrParse(bytes); File.WriteAllBytes(SrFile, bytes); } catch { }
                OlSrMaybeRefresh();
            }
            else olSrMsg = OlErr(sc, null);
            Invalidate();
        });
    }

    void OlSrDrop() { olSrLoaded = false; try { File.Delete(SrFile); } catch { } }

    // met à jour automatiquement ses propres temps (au plus une fois par session et si les données ont plus de 6 h)
    void OlSrMaybeRefresh()
    {
        if (olSrRefreshed || !OlLogged) return;
        foreach (var d in olSrTop)
            if (string.Equals(Js.S(d, "u"), OlPseudo, StringComparison.OrdinalIgnoreCase))
            {
                olSrRefreshed = true;
                if (NowMs() - Js.N(d, "at") > 6L * 3600 * 1000) OlSrRefreshNow(false);
                return;
            }
    }

    void OlSrRefreshNow(bool manual)
    {
        OlCall("POST", "/v1/speedrun/refresh", "{}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                if (manual) olSrMsg = Js.B(jo, "cached") ? "Déjà à jour (mise à jour possible toutes les 30 minutes)." : "Tes temps ont été mis à jour.";
                OlSrDrop(); OlLoadSr(true);
            }
            else if (manual) olSrMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlSrLink(string name)
    {
        OlCall("PUT", "/v1/speedrun", "{\"name\":" + Js.Q(name) + "}", delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200)
            {
                long st = Js.N(jo, "state");
                olSrMsg = st == 0 ? "Compte délié." : (st == 2 ? "Compte validé !" : "Demande envoyée : elle doit être validée avant que tu apparaisses au classement.");
                olF[15] = ""; if (tbMode == 10 && olFocus == 15) { tbText = ""; tbPos = 0; }
                OlRefreshMe(); OlSrDrop(); olSrRefreshed = false;
            }
            else olSrMsg = OlErr(sc, jo);
            Invalidate();
        });
    }

    void OlGoProfile(string pseudo) { OlOpenProfile(pseudo); }

    // ---------- page Speedrun ----------
    void DrawFeatureIcon(Graphics g, Rectangle r, bool speed, Color c, float spin = 0f)
    {
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        if (speed)
        {
            var face = new Rectangle(r.X + 6, r.Y + 14, r.Width - 12, r.Width - 12);
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(b, face.X + 3, face.Y + 4, face.Width, face.Height);
            using (var b = new LinearGradientBrush(face, Color.FromArgb(255, 252, 235), Color.FromArgb(255, 214, 120), 60f)) g.FillEllipse(b, face);
            using (var pen = new Pen(Color.FromArgb(120, 60, 10), 4f)) g.DrawEllipse(pen, face);
            using (var b = new SolidBrush(Color.FromArgb(120, 60, 10))) g.FillRectangle(b, cx - 7, r.Y + 3, 14, 11);
            using (var pen = new Pen(Color.FromArgb(120, 60, 10), 3f))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                float fcx = face.X + face.Width / 2f, fcy = face.Y + face.Height / 2f;
                g.DrawLine(pen, fcx, fcy, fcx + face.Width * 0.24f, fcy - face.Height * 0.2f);
                double ha = (-90.0 + spin) * Math.PI / 180.0;
                g.DrawLine(pen, fcx, fcy, fcx + (float)Math.Cos(ha) * face.Height * 0.32f, fcy + (float)Math.Sin(ha) * face.Height * 0.32f);
            }
            for (int i = 0; i < 12; i++)
            {
                double an = i * Math.PI / 6;
                float fcx = face.X + face.Width / 2f, fcy = face.Y + face.Height / 2f, rr = face.Width / 2f - 6f;
                using (var pen = new Pen(Color.FromArgb(150, 120, 60, 10), 2f)) g.DrawLine(pen, fcx + (float)Math.Cos(an) * rr, fcy + (float)Math.Sin(an) * rr, fcx + (float)Math.Cos(an) * (rr - 5f), fcy + (float)Math.Sin(an) * (rr - 5f));
            }
            using (var b = new SolidBrush(Color.FromArgb(120, 60, 10))) g.FillEllipse(b, face.X + face.Width / 2f - 4f, face.Y + face.Height / 2f - 4f, 8f, 8f);
        }
        else
        {
            float R = r.Width * 0.46f, k = 0.866f;
            var top = new PointF[] { new PointF(cx, cy - R), new PointF(cx + R * k, cy - R / 2), new PointF(cx, cy), new PointF(cx - R * k, cy - R / 2) };
            var lf = new PointF[] { new PointF(cx - R * k, cy - R / 2), new PointF(cx, cy), new PointF(cx, cy + R), new PointF(cx - R * k, cy + R / 2) };
            var rt = new PointF[] { new PointF(cx + R * k, cy - R / 2), new PointF(cx, cy), new PointF(cx, cy + R), new PointF(cx + R * k, cy + R / 2) };
            using (var b = new SolidBrush(Color.FromArgb(250, 235, 220, 255))) g.FillPolygon(b, top);
            using (var b = new SolidBrush(Color.FromArgb(250, 176, 130, 255))) g.FillPolygon(b, lf);
            using (var b = new SolidBrush(Color.FromArgb(250, 120, 80, 220))) g.FillPolygon(b, rt);
            using (var pen = new Pen(Color.FromArgb(70, 30, 140), 2.5f)) { pen.LineJoin = LineJoin.Round; g.DrawPolygon(pen, top); g.DrawPolygon(pen, lf); g.DrawPolygon(pen, rt); }
        }
    }

    // grande carte de l'Accueil (Speedrun / Mods)
    void DrawFeatureCard(Graphics g, PlatCard c)
    {
        var R = c.R;
        bool hot = hovPlat == c, sp = c.Name == "@speedrun";
        Color c1 = sp ? Color.FromArgb(255, 176, 40) : Color.FromArgb(150, 96, 255), c2 = sp ? Color.FromArgb(150, 50, 20) : Color.FromArgb(30, 50, 150);
        using (var p = RA(R, 14))
        {
            Sh(g, p);
            using (var br = new LinearGradientBrush(R, Mix(c1, Color.Black, hot ? 0.12f : 0.28f), Mix(c2, Color.Black, 0.45f), 20f)) g.FillPath(br, p);
        }
        var st = g.Save();
        using (var clip = RA(R, 14)) g.SetClip(clip, CombineMode.Intersect);
        using (var b = new SolidBrush(Color.FromArgb(hot ? 40 : 26, 255, 255, 255))) g.FillEllipse(b, R.Right - 190, R.Y - 70, 280, 280);
        using (var b = new SolidBrush(Color.FromArgb(18, 255, 255, 255))) g.FillEllipse(b, R.Right - 90, R.Bottom - 80, 190, 190);
        DrawFeatureIcon(g, new Rectangle(R.X + 24, R.Y + (R.Height - 88) / 2, 88, 88), sp, c1);
        g.Restore(st);
        int tx = R.X + 134;
        Txt(g, sp ? "Speedrun" : "Mods", fH, Color.White, new RectangleF(tx, R.Y + 14, R.Width - tx + R.X - 60, 36), sfLM);
        Txt(g, sp ? "Classement de la communauté" : "Créations des moddeurs", fS, Color.FromArgb(230, 255, 255, 255), new RectangleF(tx, R.Y + 54, R.Width - tx + R.X - 70, 22), sfLM);
        string chip = sp ? "TOP COMMUNAUTÉ" : "NOUVEAU";
        int cwid = (int)Lang.MS(g, chip, fS).Width + 22;
        var cr = new Rectangle(tx, R.Bottom - 36, cwid, 22);
        using (var p = RA(cr, 11)) using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(b, p);
        using (var p = RA(cr, 11)) using (var pen = new Pen(Color.FromArgb(220, 255, 230, 160), 1f)) g.DrawPath(pen, p);
        DrawStar(g, cr.X + 11, cr.Y + 11, 5f, Color.FromArgb(255, 220, 110), true);
        Txt(g, chip, fS, Color.FromArgb(255, 235, 170), new RectangleF(cr.X + 18, cr.Y, cr.Width - 18, cr.Height), sfCM);
        using (var pen = new Pen(Color.FromArgb(230, 255, 255, 255), 3.5f))
        {
            pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            int ax = R.Right - 34 + (hot ? 4 : 0), ay = R.Y + R.Height / 2;
            g.DrawLines(pen, new Point[] { new Point(ax - 6, ay - 12), new Point(ax + 6, ay), new Point(ax - 6, ay + 12) });
        }
        using (var p = RA(R, 14)) using (var pen = new Pen(Color.FromArgb(hot ? 255 : 170, c1), hot ? 2.6f : 1.6f)) g.DrawPath(pen, p);
    }

    void OpenFeature(string key)
    {
        hovPlat = null;
        if (key == "speedrun") { SetTab(2); OlSetSub(7); }
        else { olPTab = 3; olFeed.Clear(); olFeedNext = 0; SetTab(2); OlSetSub(1); }
        Invalidate();
    }

    void SrMedalRing(Graphics g, Rectangle av, int rank, string cs)
    {
        Color mc = rank == 1 ? SrGold : (rank == 2 ? SrSilver : SrBronze);
        using (var pen = new Pen(mc, 4f)) g.DrawEllipse(pen, Rectangle.Inflate(av, 5, 5));
    }

    void DrawSrRow(Graphics g, Rectangle row, int rank, Dictionary<string, object> d)
    {
        string u = Js.S(d, "u") ?? "?", cs = Js.S(d, "cs");
        OlCard(g, row);
        bool hot = row.Contains(mouse);
        if (hot) using (var p = RA(row, 8)) using (var b = new SolidBrush(Color.FromArgb(14, tint))) g.FillPath(b, p);
        Txt(g, "#" + rank, fB, cSub, new RectangleF(row.X + 12, row.Y, 46, row.Height), sfCM);
        var av = new Rectangle(row.X + 64, row.Y + 11, 42, 42);
        OlDrawAvC(g, av, u, cs);
        int nx = row.X + 122;
        if (CosmGet(cs, "text") >= 0) CosmText(g, u, fB, CosmGet(cs, "text"), new RectangleF(nx, row.Y + 8, 220, 22), sfLM);
        else Txt(g, u, fB, cText, new RectangleF(nx, row.Y + 8, 220, 22), sfLM);
        int uw = Math.Min(220, (int)Lang.MS(g, u, fB).Width) + 8;
        OlTagPills(g, Js.S(d, "tg"), nx + uw, row.Y + 10);
        var pbs = Js.A(d, "pb");
        string best = "";
        if (pbs.Count > 0) { var b0 = pbs[0] as Dictionary<string, object>; if (b0 != null) best = (Js.S(b0, "g") ?? "") + " · " + (Js.S(b0, "c") ?? "") + "  " + SrTime(Dbl(b0, "t")) + "  (#" + Js.N(b0, "p") + ")"; }
        Txt(g, best, fS, cSub, new RectangleF(nx, row.Y + 34, row.Width - 122 - 130, 20), sfLM);
        Txt(g, Js.N(d, "s") + " pts", fB, SrGold, new RectangleF(row.Right - 120, row.Y, 106, row.Height), sfRM);
        string pu = u;
        OlAdd(row, delegate { OlGoProfile(pu); });
    }

    void DrawOlSpeedrun(Graphics g, Rectangle a)
    {
        int w = Math.Min(860, a.Width - 40), x = OlColX(a, w), y = a.Y + 16 - olSy;
        // bandeau
        var hero = new Rectangle(x, y, w, 118);
        using (var p = RA(hero, 14))
        {
            using (var br = new LinearGradientBrush(hero, Color.FromArgb(150, 90, 20), Color.FromArgb(24, 30, 70), 15f)) g.FillPath(br, p);
            using (var pen = new Pen(Color.FromArgb(200, SrGold), 1.6f)) g.DrawPath(pen, p);
        }
        var stc = g.Save();
        using (var clip = RA(hero, 14)) g.SetClip(clip, CombineMode.Intersect);
        using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillEllipse(b, hero.Right - 200, hero.Y - 80, 300, 300);
        float spn = 0f; int sel = Environment.TickCount - olSrAnimT0;
        if (sel >= 0 && sel < 1700) { float tt = sel / 1700f, ee = 1f - (1f - tt) * (1f - tt) * (1f - tt); spn = 360f * 5f * (1f - ee); Kick(); Invalidate(); }
        DrawFeatureIcon(g, new Rectangle(hero.X + 22, hero.Y + 15, 88, 88), true, SrGold, spn);
        g.Restore(stc);
        Txt(g, "Speedrun", fH, Color.White, new RectangleF(hero.X + 130, hero.Y + 12, w - 160, 36), sfLM);
        Txt(g, "Le classement de la communauté, avec les temps de speedrun.com.", fS, Color.FromArgb(235, 255, 255, 255), new RectangleF(hero.X + 130, hero.Y + 52, w - 160, 54), sfLW);
        y += 132;
        // onglets
        string[] tn = { "Classement", "Par jeu", "Mon compte" };
        int px0 = x;
        for (int ti = 0; ti < 3; ti++)
        {
            int pw = (int)Lang.MS(g, tn[ti], fB).Width + 32;
            var pr = new Rectangle(px0, y, pw, 32);
            bool on = olSrView == ti;
            using (var pp = RA(pr, 16)) using (var pb = new SolidBrush(on ? SrGold : Color.FromArgb(30, tint))) g.FillPath(pb, pp);
            Txt(g, tn[ti], fB, on ? Color.FromArgb(40, 30, 0) : cText, pr, sfCM);
            int tj = ti;
            OlAdd(pr, delegate { olSrView = tj; olSy = 0; });
            px0 += pw + 8;
        }
        OlBtn(g, new Rectangle(x + w - 120, y, 120, 32), "Actualiser", delegate { OlSrDrop(); OlLoadSr(true); }, false);
        y += 46;
        if (olSrMsg != null) { Txt(g, olSrMsg, fN, Gold, new RectangleF(x, y, w, 24), sfLM); y += 30; }
        { var own0 = OwnSr(); if (!olSrAsked && own0 != null && Js.N(own0, "st") == 2) { olSrAsked = true; if (Js.A(own0, "pick").Count == 0 && Js.A(own0, "pb").Count > 0) { olSrView = 2; olSrMsg = "Choisis les records à afficher sur ton profil."; } } }
        if (olSrView == 2) { y = DrawSrAccount(g, x, y, w); olMax = Math.Max(0, y + olSy - a.Bottom + 24); }
        else if (olSrTop.Count == 0)
        {
            var ec = new Rectangle(x, y, w, 110);
            OlCard(g, ec);
            Txt(g, olSrBusy ? "Chargement du classement…" : "Aucun speedrunner validé pour l'instant. Sois le premier : lie ton compte speedrun.com dans « Mon compte ».", fN, cSub, new RectangleF(ec.X + 20, ec.Y, ec.Width - 40, ec.Height), sfCM);
            y += 122;
        }
        else if (olSrView == 0)
        {
            int n3 = Math.Min(3, olSrTop.Count);
            int cw3 = (w - 24) / 3;
            int[] order = n3 >= 3 ? new int[] { 1, 0, 2 } : (n3 == 2 ? new int[] { 1, 0 } : new int[] { 0 });
            int baseY = y + 214;
            for (int oi = 0; oi < order.Length; oi++)
            {
                int ri = order[oi];
                var d = olSrTop[ri];
                int hh = ri == 0 ? 204 : 178;
                var cd = new Rectangle(x + oi * (cw3 + 12), baseY - hh, cw3, hh);
                Color mc = ri == 0 ? SrGold : (ri == 1 ? SrSilver : SrBronze);
                using (var p = RA(cd, 12))
                {
                    using (var br = new LinearGradientBrush(cd, Mix(mc, Color.Black, 0.55f), Mix(mc, Color.Black, 0.86f), 90f)) g.FillPath(br, p);
                    using (var pen = new Pen(Color.FromArgb(220, mc), cd.Contains(mouse) ? 2.6f : 1.6f)) g.DrawPath(pen, p);
                }
                string u = Js.S(d, "u") ?? "?", cs = Js.S(d, "cs");
                var av = new Rectangle(cd.X + cd.Width / 2 - 34, cd.Y + 22, 68, 68);
                if (CosmGet(cs, "ring") < 0) SrMedalRing(g, av, ri + 1, cs);
                OlDrawAvC(g, av, u, cs);
                var badge = new Rectangle(cd.X + cd.Width / 2 - 14, av.Bottom - 6, 28, 22);
                using (var p = RA(badge, 11)) using (var b = new SolidBrush(mc)) g.FillPath(b, p);
                Txt(g, (ri + 1).ToString(), fB, Color.FromArgb(40, 30, 0), badge, sfCM);
                if (CosmGet(cs, "text") >= 0) CosmText(g, u, fB, CosmGet(cs, "text"), new RectangleF(cd.X + 6, av.Bottom + 22, cd.Width - 12, 22), sfCM);
                else Txt(g, u, fB, Color.White, new RectangleF(cd.X + 6, av.Bottom + 22, cd.Width - 12, 22), sfCM);
                Txt(g, Js.N(d, "s") + " pts", fB, mc, new RectangleF(cd.X + 6, av.Bottom + 44, cd.Width - 12, 20), sfCM);
                var pbs = Js.A(d, "pb");
                if (pbs.Count > 0)
                {
                    var b0 = pbs[0] as Dictionary<string, object>;
                    if (b0 != null) Txt(g, (Js.S(b0, "g") ?? "") + " · " + SrTime(Dbl(b0, "t")), fS, Color.FromArgb(220, 255, 255, 255), new RectangleF(cd.X + 8, av.Bottom + 64, cd.Width - 16, 20), sfCM);
                }
                string pu = u;
                OlAdd(cd, delegate { OlGoProfile(pu); });
            }
            y = baseY + 16;
            for (int i = 3; i < olSrTop.Count; i++)
            {
                var row = new Rectangle(x, y, w, 64);
                if (row.Bottom >= olView.Y && row.Y <= olView.Bottom) DrawSrRow(g, row, i + 1, olSrTop[i]);
                y += 72;
            }
            Txt(g, "Score : 100 pts pour une 1re place mondiale, moins ensuite.", fS, cSub, new RectangleF(x, y + 4, w, 36), sfLW);
            y += 44;
        }
        else
        {
            // « Par jeu » : les jeux présents dans le classement, puis les meilleurs temps de la communauté
            var cnt = new Dictionary<string, int>();
            foreach (var d in olSrTop) foreach (object po in Js.A(d, "pb")) { var pd = po as Dictionary<string, object>; if (pd == null) continue; string gn = Js.S(pd, "g") ?? ""; int c0; cnt.TryGetValue(gn, out c0); cnt[gn] = c0 + 1; }
            var games = new List<string>(cnt.Keys);
            games.Sort(delegate (string p, string q) { int r = cnt[q].CompareTo(cnt[p]); return r != 0 ? r : string.Compare(p, q, StringComparison.OrdinalIgnoreCase); });
            if (games.Count > 0 && (olSrGame == null || !cnt.ContainsKey(olSrGame))) olSrGame = games[0];
            int gx = x, gy = y;
            for (int i = 0; i < games.Count && i < 24; i++)
            {
                string gn = games[i];
                int gw = Math.Min(260, (int)Lang.MS(g, gn, fS).Width + 22);
                if (gx + gw > x + w) { gx = x; gy += 34; }
                var gr = new Rectangle(gx, gy, gw, 28);
                bool on = gn == olSrGame;
                using (var pp = RA(gr, 14)) using (var pb = new SolidBrush(on ? SrGold : Color.FromArgb(34, tint))) g.FillPath(pb, pp);
                Txt(g, gn, fS, on ? Color.FromArgb(40, 30, 0) : cText, gr, sfCM);
                string gk = gn;
                OlAdd(gr, delegate { olSrGame = gk; });
                gx += gw + 6;
            }
            y = gy + 44;
            var cats = new Dictionary<string, List<KeyValuePair<double, string[]>>>();
            foreach (var d in olSrTop)
                foreach (object po in Js.A(d, "pb"))
                {
                    var pd = po as Dictionary<string, object>;
                    if (pd == null || (Js.S(pd, "g") ?? "") != olSrGame) continue;
                    string cn = Js.S(pd, "c") ?? "?";
                    List<KeyValuePair<double, string[]>> lst;
                    if (!cats.TryGetValue(cn, out lst)) { lst = new List<KeyValuePair<double, string[]>>(); cats[cn] = lst; }
                    lst.Add(new KeyValuePair<double, string[]>(Dbl(pd, "t"), new string[] { Js.S(d, "u") ?? "?", Js.N(pd, "p").ToString(), Js.S(d, "cs") ?? "" }));
                }
            var cl = new List<string>(cats.Keys);
            cl.Sort(delegate (string p, string q) { return cats[q].Count.CompareTo(cats[p].Count); });
            foreach (string cn in cl)
            {
                var lst = cats[cn];
                lst.Sort(delegate (KeyValuePair<double, string[]> p, KeyValuePair<double, string[]> q) { return p.Key.CompareTo(q.Key); });
                Txt(g, olSrGame + "  ·  " + cn, fT, cText, new RectangleF(x, y, w, 28), sfLM); y += 34;
                for (int i = 0; i < lst.Count && i < 10; i++)
                {
                    var row = new Rectangle(x, y, w, 46);
                    if (row.Bottom >= olView.Y && row.Y <= olView.Bottom)
                    {
                        OlCard(g, row);
                        Color mc = i == 0 ? SrGold : (i == 1 ? SrSilver : (i == 2 ? SrBronze : cSub));
                        Txt(g, "#" + (i + 1), fB, mc, new RectangleF(row.X + 12, row.Y, 44, row.Height), sfCM);
                        OlDrawAvC(g, new Rectangle(row.X + 62, row.Y + 7, 32, 32), lst[i].Value[0], lst[i].Value[2]);
                        Txt(g, lst[i].Value[0], fB, cText, new RectangleF(row.X + 106, row.Y, 260, row.Height), sfLM);
                        Txt(g, "#" + lst[i].Value[1] + " sur speedrun.com", fS, cSub, new RectangleF(row.Right - 330, row.Y, 190, row.Height), sfRM);
                        Txt(g, SrTime(lst[i].Key), fB, SrGold, new RectangleF(row.Right - 140, row.Y, 126, row.Height), sfRM);
                        string pu = lst[i].Value[0];
                        OlAdd(row, delegate { OlGoProfile(pu); });
                    }
                    y += 52;
                }
                y += 10;
            }
            if (cl.Count == 0) { Txt(g, "Aucun temps pour ce jeu.", fN, cSub, new RectangleF(x, y, w, 30), sfLM); y += 36; }
            Txt(g, "Meilleurs temps des membres validés.", fS, cSub, new RectangleF(x, y, w, 24), sfLM); y += 30;
        }
        olMax = Math.Max(0, y + olSy - a.Bottom + 24);
    }

    int DrawSrAccount(Graphics g, int x, int y, int w)
    {
        var sr = OwnSr();
        long st = sr != null ? Js.N(sr, "st") : 0;
        var card = new Rectangle(x, y, w, st == 2 ? 190 : 210);
        OlCard(g, card);
        Txt(g, "Ton compte speedrun.com", fT, cText, new RectangleF(card.X + 18, card.Y + 10, card.Width - 36, 28), sfLM);
        if (st == 0)
        {
            Txt(g, "Entre ton pseudo speedrun.com. Après validation, tes records apparaissent ici.", fS, cSub, new RectangleF(card.X + 18, card.Y + 42, card.Width - 36, 60), sfLW);
            OlFld(g, new Rectangle(card.X + 18, card.Y + 118, card.Width - 190, 38), 15, "Pseudo speedrun.com", false);
            OlBtn(g, new Rectangle(card.Right - 160, card.Y + 118, 142, 38), "Envoyer", delegate { OlSrLink(OlVal(15).Trim()); }, true);
            Txt(g, "speedrun.com/users/TonPseudo", fS, cSub, new RectangleF(card.X + 18, card.Y + 166, card.Width - 36, 20), sfLM);
        }
        else if (st == 1)
        {
            Txt(g, "Demande envoyée pour « " + (Js.S(sr, "n") ?? "?") + " ». Elle est en attente de validation : tu apparaîtras au classement dès qu'elle sera acceptée.", fN, cText, new RectangleF(card.X + 18, card.Y + 46, card.Width - 36, 60), sfLW);
            OlBtn(g, new Rectangle(card.X + 18, card.Y + 124, 160, 36), "Annuler la demande", delegate { OlSrLink(""); }, false);
        }
        else
        {
            Txt(g, "Compte validé : " + (Js.S(sr, "n") ?? "?") + "  ·  " + Js.N(sr, "s") + " pts  ·  " + Js.A(sr, "pb").Count + " records", fN, SrGold, new RectangleF(card.X + 18, card.Y + 46, card.Width - 36, 24), sfLM);
            Txt(g, "Dernière mise à jour : " + (Js.N(sr, "at") > 0 ? OlAgo(Js.N(sr, "at")) : "jamais") + ". Les temps se mettent à jour automatiquement (au plus toutes les 6 h) ; tu peux forcer la mise à jour.", fS, cSub, new RectangleF(card.X + 18, card.Y + 76, card.Width - 36, 40), sfLW);
            OlBtn(g, new Rectangle(card.X + 18, card.Y + 126, 190, 36), "Actualiser mes temps", delegate { OlSrRefreshNow(true); }, true);
            OlBtn(g, new Rectangle(card.X + 218, card.Y + 126, 130, 36), "Délier", delegate { OlSrLink(""); }, false);
        }
        y += card.Height + 14;
        if (st == 2) y = DrawSrPicker(g, sr, x, y, w);
        return y;
    }

    int DrawSrPicker(Graphics g, Dictionary<string, object> sr, int x, int y, int w)
    {
        var pbs = Js.A(sr, "pb");
        if (olSrSel == null)
        {
            olSrSel = new HashSet<string>();
            foreach (object k in Js.A(sr, "pick")) { string ks = k as string; if (ks != null) olSrSel.Add(ks); }
        }
        var card = new Rectangle(x, y, w, 96 + pbs.Count * 34);
        OlCard(g, card);
        Txt(g, "Records affichés sur ton profil", fT, cText, new RectangleF(card.X + 18, card.Y + 10, card.Width - 36, 28), sfLM);
        Txt(g, "Choisis 6 records au maximum. Tu peux changer ce choix quand tu veux.", fS, cSub, new RectangleF(card.X + 18, card.Y + 40, card.Width - 200, 22), sfLM);
        OlBtn(g, new Rectangle(card.Right - 178, card.Y + 14, 160, 34), (Lang.En ? "Save (" : "Enregistrer (") + olSrSel.Count + "/6)", delegate { OlSrPickSave(); }, olSrSel.Count > 0);
        for (int i = 0; i < pbs.Count; i++)
        {
            var pd = pbs[i] as Dictionary<string, object>; if (pd == null) continue;
            int ry = card.Y + 76 + i * 34;
            string key = SrKey(pd);
            bool on = olSrSel.Contains(key);
            var rr = new Rectangle(card.X + 10, ry, card.Width - 20, 32);
            if (rr.Contains(mouse)) using (var p = RA(rr, 6)) using (var b = new SolidBrush(Color.FromArgb(14, tint))) g.FillPath(b, p);
            Txt(g, on ? "☑" : "☐", fB, on ? SrGold : cSub, new RectangleF(rr.X + 8, ry, 30, 32), sfCM);
            Txt(g, (Js.S(pd, "g") ?? "?") + "  ·  " + (Js.S(pd, "c") ?? ""), fN, cText, new RectangleF(rr.X + 46, ry, rr.Width - 46 - 200, 32), sfLM);
            Txt(g, "#" + Js.N(pd, "p") + "   " + SrTime(Dbl(pd, "t")), fS, cSub, new RectangleF(rr.Right - 190, ry, 180, 32), sfRM);
            string kk = key;
            OlAdd(rr, delegate { if (olSrSel.Contains(kk)) olSrSel.Remove(kk); else if (olSrSel.Count < 6) olSrSel.Add(kk); else olSrMsg = "6 records maximum : décoche-en un d'abord."; Invalidate(); });
        }
        return y + card.Height + 14;
    }

    // records sur le profil
    bool olSrAll, olSrAsked;
    HashSet<string> olSrSel;
    static string SrKey(Dictionary<string, object> pd) { return (Js.S(pd, "g") ?? "") + "|" + (Js.S(pd, "c") ?? ""); }
    // records à afficher : ceux choisis par l'utilisateur, sinon les 6 premiers ; all = tous
    List<object> SrShown(Dictionary<string, object> sr, bool all)
    {
        var pbs = Js.A(sr, "pb");
        if (all) return pbs;
        var res = new List<object>();
        foreach (object k in Js.A(sr, "pick"))
            foreach (object po in pbs) { var pd = po as Dictionary<string, object>; if (pd != null && SrKey(pd) == (k as string)) { res.Add(po); break; } }
        if (res.Count == 0) for (int i = 0; i < pbs.Count && i < 6; i++) res.Add(pbs[i]);
        return res;
    }
    void OlSrPickSave()
    {
        if (olSrSel == null || olSrSel.Count == 0) { olSrMsg = "Choisis au moins un record."; Invalidate(); return; }
        var sb = new StringBuilder("{\"keys\":[");
        bool first = true;
        foreach (string k in olSrSel) { if (!first) sb.Append(','); first = false; sb.Append(Js.Q(k)); }
        sb.Append("]}");
        OlCall("POST", "/v1/speedrun/pick", sb.ToString(), delegate (int sc, Dictionary<string, object> jo)
        {
            if (sc == 200) { olSrMsg = "Records enregistrés."; olSrSel = null; OlRefreshMe(); OlSrDrop(); OlLoadSr(true); }
            else olSrMsg = OlErr(sc, jo);
            Invalidate();
        });
    }
    int DrawProfSr(Graphics g, Dictionary<string, object> P, int x, int y, int w, bool self)
    {
        Dictionary<string, object> sr = P.ContainsKey("sr") ? P["sr"] as Dictionary<string, object> : null;
        if (sr == null || Js.N(sr, "st") != 2)
        {
            if (!self) return y;
            var c0 = new Rectangle(x, y, w, 70);
            OlCard(g, c0);
            Txt(g, sr != null ? "Demande speedrun.com en attente de validation." : "Speedrunner ? Lie ton compte speedrun.com pour afficher tes records ici.", fN, cSub, new RectangleF(c0.X + 18, c0.Y, c0.Width - 190, c0.Height), sfLM);
            OlBtn(g, new Rectangle(c0.Right - 160, c0.Y + 17, 142, 36), "Speedrun", delegate { olSrView = 2; OlSetSub(7); }, true);
            return y + 82;
        }
        var pbs = SrShown(sr, olSrAll);
        int n = pbs.Count;
        bool more = Js.A(sr, "pb").Count > SrShown(sr, false).Count;
        var sc = new Rectangle(x, y, w, 84 + n * 34 + (more ? 44 : 0));
        OlCard(g, sc);
        using (var p = RA(sc, 8)) using (var pen = new Pen(Color.FromArgb(120, SrGold), 1.2f)) g.DrawPath(pen, p);
        Txt(g, "Speedrun", fT, SrGold, new RectangleF(sc.X + 18, sc.Y + 10, 200, 28), sfLM);
        Txt(g, "speedrun.com/" + (Js.S(sr, "n") ?? "?") + "  ·  " + Js.N(sr, "s") + " pts  ·  " + Js.A(sr, "pb").Count + " records", fS, cSub, new RectangleF(sc.X + 18, sc.Y + 42, sc.Width - 190, 20), sfLM);
        OlBtn(g, new Rectangle(sc.Right - 168, sc.Y + 14, 150, 30), "Classement", delegate { olSrView = 0; OlSetSub(7); }, false);
        for (int i = 0; i < n; i++)
        {
            var pd = pbs[i] as Dictionary<string, object>; if (pd == null) continue;
            int ry = sc.Y + 72 + i * 34;
            long pl = Js.N(pd, "p");
            Color mc = pl == 1 ? SrGold : (pl == 2 ? SrSilver : (pl == 3 ? SrBronze : Color.FromArgb(120, tint)));
            var mr = new Rectangle(sc.X + 18, ry + 3, 36, 24);
            using (var p = RA(mr, 12)) using (var b = new SolidBrush(mc)) g.FillPath(b, p);
            Txt(g, "#" + pl, fS, pl <= 3 ? Color.FromArgb(40, 30, 0) : Color.White, mr, sfCM);
            Txt(g, (Js.S(pd, "g") ?? "?") + "  ·  " + (Js.S(pd, "c") ?? ""), fN, cText, new RectangleF(sc.X + 64, ry, sc.Width - 64 - 180, 30), sfLM);
            Txt(g, SrTime(Dbl(pd, "t")), fB, SrGold, new RectangleF(sc.Right - 140, ry, 124, 30), sfRM);
            string ru = Js.S(pd, "u");
            if (!string.IsNullOrEmpty(ru))
            {
                var pr = new Rectangle(sc.Right - 168, ry + 7, 18, 18);       // petit logo « play » rouge : le record est un lien vers la vidéo
                using (var b = new SolidBrush(Color.FromArgb(225, 40, 40))) g.FillEllipse(b, pr);
                using (var b = new SolidBrush(Color.White)) g.FillPolygon(b, new Point[] { new Point(pr.X + 7, pr.Y + 4), new Point(pr.X + 7, pr.Y + 14), new Point(pr.X + 14, pr.Y + 9) });
            }
            if (!string.IsNullOrEmpty(ru)) OlAdd(new Rectangle(sc.X + 10, ry, sc.Width - 20, 30), delegate { OlOpenLink(ru); });
        }
        if (more) OlBtn(g, new Rectangle(sc.X + 18, sc.Bottom - 40, 220, 30), olSrAll ? (Lang.En ? "Collapse" : "Réduire") : (Lang.En ? "See all (" : "Voir tout (") + Js.A(sr, "pb").Count + ")", delegate { olSrAll = !olSrAll; Invalidate(); }, false);
        return y + sc.Height + 12;
    }

    // ---------- mods ----------
    const string ModsLegal = "Avertissement : PLauncher n'héberge, ne distribue et ne vérifie aucun mod ni aucun fichier. Les publications, images et liens appartiennent à leurs auteurs, seuls responsables de leur contenu et du respect des droits d'auteur et des conditions d'utilisation des jeux concernés. PLauncher n'est affilié à aucun éditeur de jeux. Télécharge et installe un mod à tes propres risques : il peut être contraire aux règles d'un jeu (sanctions possibles, bannissement en ligne) ou contenir des programmes dangereux. Ne partage jamais de fichiers piratés ou protégés. Pour signaler un contenu, contacte l'administrateur.";

    int DrawModsHeader(Graphics g, int x, int y, int w)
    {
        var hero = new Rectangle(x, y, w, 96);
        using (var p = RA(hero, 14))
        {
            using (var br = new LinearGradientBrush(hero, Color.FromArgb(110, 60, 200), Color.FromArgb(24, 30, 90), 15f)) g.FillPath(br, p);
            using (var pen = new Pen(Color.FromArgb(200, 176, 120, 255), 1.6f)) g.DrawPath(pen, p);
        }
        var stc = g.Save();
        using (var clip = RA(hero, 14)) g.SetClip(clip, CombineMode.Intersect);
        using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillEllipse(b, hero.Right - 180, hero.Y - 80, 280, 280);
        DrawFeatureIcon(g, new Rectangle(hero.X + 20, hero.Y + 10, 76, 76), false, Color.White);
        g.Restore(stc);
        Txt(g, "Mods de la communauté", fH, Color.White, new RectangleF(hero.X + 112, hero.Y + 10, w - 130, 34), sfLM);
        Txt(g, "Créations, captures et liens des moddeurs.", fS, Color.FromArgb(235, 255, 255, 255), new RectangleF(hero.X + 112, hero.Y + 48, w - 130, 40), sfLW);
        y += 106;
        int th = OlTextH(g, ModsLegal, fS, w - 36);
        var lg = new Rectangle(x, y, w, th + 24);
        using (var p = RA(lg, 10))
        {
            using (var b = new SolidBrush(Color.FromArgb(26, 255, 190, 60))) g.FillPath(b, p);
            using (var pen = new Pen(Color.FromArgb(150, 255, 190, 60), 1f)) g.DrawPath(pen, p);
        }
        Txt(g, ModsLegal, fS, cText, new RectangleF(lg.X + 18, lg.Y + 12, lg.Width - 36, th + 4), sfLW);
        return y + lg.Height + 12;
    }

    static string ImgFilter()
    {
        return "Images (JPG, PNG, GIF, BMP)|*.jpg;*.jpeg;*.jpe;*.jfif;*.png;*.gif;*.bmp;*.tif;*.tiff|JPG|*.jpg;*.jpeg;*.jpe;*.jfif|PNG|*.png|" + (Lang.En ? "All files" : "Tous les fichiers") + "|*.*";
    }

    void OlPickModImage()
    {
        if (olModImgs.Count >= 3) { olPostMsg = "3 images au maximum par publication."; return; }
        using (var d = new OpenFileDialog())
        {
            d.Title = Lang.T("Ajouter une image (3 maximum)");
            d.Filter = ImgFilter();
            d.Multiselect = true;
            if (d.ShowDialog() != DialogResult.OK) return;
            foreach (string fn in d.FileNames)
            {
                if (olModImgs.Count >= 3) { olPostMsg = "3 images au maximum par publication."; break; }
                try
                {
                    byte[] jp = OlJpeg(fn);
                    if (jp == null || jp.Length > 400 * 1024) { olPostMsg = "Image trop lourde même après réduction."; continue; }
                    olModImgs.Add(jp);
                }
                catch { olPostMsg = "Image illisible."; }
            }
        }
    }

    void OlUploadMod(int i, List<string> keys, Action<string> send)
    {
        OlRaw("PUT", "/v1/media", olModImgs[i], "application/octet-stream", null, delegate (int sc, byte[] bytes)
        {
            var jo = bytes == null ? null : Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
            string key = Js.S(jo, "key");
            if (sc != 200 || key == null) { olBusy = false; olPostMsg = OlErr(sc, jo); Invalidate(); return; }
            keys.Add(key);
            if (i + 1 < olModImgs.Count) OlUploadMod(i + 1, keys, send);
            else { olModKeys = keys.GetRange(1, keys.Count - 1); send(keys[0]); }
        });
    }

    static string OlHost(string u) { try { return new Uri(u).Host; } catch { return u; } }

    void OlOpenModLink(string url)
    {
        try
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return;
            string msg = "Tu vas quitter PLauncher pour ouvrir un lien externe :\n\n" + u.Host + "\n" + url + "\n\n" +
                "PLauncher ne vérifie pas ce lien ni les fichiers qu'il contient et n'est pas responsable de son contenu. Un mod peut être contraire aux règles d'un jeu ou contenir des programmes dangereux : continue à tes propres risques.\n\nOuvrir le lien ?";
            if (Lang.Show(msg, "Lien externe - PLauncher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes) Process.Start(u.AbsoluteUri);
        }
        catch { }
    }


    // ================= 0.5.0 : bannière du site, brouillons de profil =================
    Dictionary<string, object> sbCfg; Image sbImg; long sbV, sbHid; bool sbBusy, sbDisk;
    byte[] olDraftAv, olDraftBn;
    int olChatN;
    static string SbFile { get { return Path.Combine(dir, "site.json"); } }
    static string SbImgFile { get { return Path.Combine(dir, "site.jpg"); } }
    static string SbHidFile { get { return Path.Combine(dir, "site.x"); } }

    static Image SbDecode(byte[] b) { using (var ms = new MemoryStream(b)) using (var src = Image.FromStream(ms)) return new Bitmap(src); }

    void SbLoadDisk()
    {
        if (sbDisk) return;
        sbDisk = true;
        try
        {
            if (File.Exists(SbFile))
            {
                var jo = Js.Parse(File.ReadAllText(SbFile, Encoding.UTF8)) as Dictionary<string, object>;
                object so;
                if (jo != null && jo.TryGetValue("sb", out so)) { sbCfg = so as Dictionary<string, object>; if (sbCfg != null) sbV = Js.N(sbCfg, "v"); }
            }
            if (File.Exists(SbImgFile)) sbImg = SbDecode(File.ReadAllBytes(SbImgFile));
            if (File.Exists(SbHidFile)) long.TryParse(File.ReadAllText(SbHidFile).Trim(), out sbHid);
        }
        catch { }
    }

    // appelé avec la version indiquée par la synchro : un téléchargement seulement si elle a changé
    bool sbTried;
    void SbCheck(long bv)
    {
        SbLoadDisk();
        if (sbBusy || (bv == sbV && sbTried)) return;
        sbTried = true;      // une vérification par session même si la version locale semble à jour
        SbFetch();
    }

    void SbFetch()
    {
        sbBusy = true;
        OlRaw("GET", "/v1/site", null, null, null, delegate (int sc, byte[] bytes)
        {
            Dictionary<string, object> cfg = null;
            try
            {
                if (sc == 200 && bytes != null)
                {
                    var jo = Js.Parse(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>;
                    object so;
                    if (jo != null && jo.TryGetValue("sb", out so)) cfg = so as Dictionary<string, object>;
                }
            }
            catch { }
            if (cfg == null) { sbBusy = false; return; }
            try { File.WriteAllBytes(SbFile, bytes); } catch { }
            if (Js.N(cfg, "img") != 1)
            {
                sbImg = null; try { File.Delete(SbImgFile); } catch { }
                sbCfg = cfg; sbV = Js.N(cfg, "v"); sbBusy = false; Invalidate(); return;
            }
            OlRaw("GET", "/v1/site/img", null, null, null, delegate (int sc2, byte[] ib)
            {
                if (sc2 == 200 && ib != null) { try { File.WriteAllBytes(SbImgFile, ib); sbImg = SbDecode(ib); } catch { } }
                sbCfg = cfg; sbV = Js.N(cfg, "v"); sbBusy = false; Invalidate();
            });
        });
    }

    // image de bannière (JPEG de 95 Ko maximum) à partir d'un fichier
    static byte[] SbJpeg(string path)
    {
        ImageCodecInfo codec = null;
        foreach (var cd in ImageCodecInfo.GetImageEncoders()) if (cd.MimeType == "image/jpeg") codec = cd;
        if (codec == null) return null;
        using (var src = Image.FromFile(path))
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                int bw = 480 - attempt * 80, bh = 240 - attempt * 40;
                using (var bm = new Bitmap(bw, bh))
                {
                    using (var gg = Graphics.FromImage(bm))
                    {
                        gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        float s = Math.Max((float)bw / src.Width, (float)bh / src.Height);
                        float w2 = src.Width * s, h2 = src.Height * s;
                        gg.DrawImage(src, (bw - w2) / 2f, (bh - h2) / 2f, w2, h2);
                    }
                    using (var ms = new MemoryStream())
                    using (var ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, attempt == 0 ? 78L : 60L);
                        bm.Save(ms, codec, ep);
                        if (ms.Length <= 95000) return ms.ToArray();
                    }
                }
            }
        }
        return null;
    }

    void SbCover(Graphics g, Image im, Rectangle r, int rad)
    {
        var st = g.Save();
        using (var p = RA(r, rad)) g.SetClip(p, CombineMode.Intersect);
        float s = Math.Max((float)r.Width / im.Width, (float)r.Height / im.Height);
        float w = im.Width * s, h = im.Height * s;
        g.DrawImage(im, r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h);
        g.Restore(st);
    }

    void SbHide() { sbHid = sbV; try { File.WriteAllText(SbHidFile, sbV.ToString()); } catch { } Invalidate(); }

    // bannière modifiable par l'administrateur : sur le côté si la fenêtre est large, en bas sinon ; retourne la hauteur à réserver en bas
    int DrawSiteBanner(Graphics g, Rectangle a)
    {
        SbLoadDisk();
        if (sbCfg == null || Js.N(sbCfg, "on") != 1 || sbHid == sbV) return 0;
        string title = Js.S(sbCfg, "title") ?? "", text = Js.S(sbCfg, "text") ?? "", btn = Js.S(sbCfg, "btn") ?? "", link = Js.S(sbCfg, "link") ?? "";
        long goal = Js.N(sbCfg, "goal"), have = Js.N(sbCfg, "have");
        if (title.Length == 0 && text.Length == 0 && sbImg == null) return 0;
        if (btn.Length == 0) btn = "Ouvrir";
        if (false)   // la carte latérale pouvait sortir de l'écran : on utilise toujours la barre du bas
        {
            int w = 246, x = a.Right - w - 16, y = a.Y + 16;
            int ih = sbImg != null ? 110 : 0;
            int th = title.Length > 0 ? OlTextH(g, title, fB, w - 28) + 6 : 0;
            int xh = text.Length > 0 ? OlTextH(g, text, fS, w - 28) + 10 : 0;
            int gh = goal > 0 ? 40 : 0, bh = link.Length > 0 ? 46 : 0;
            int h = 14 + ih + (ih > 0 ? 10 : 0) + th + xh + gh + bh + 4;
            var card = new Rectangle(x, y, w, h);
            OlCard(g, card);
            int cy = y + 12;
            if (ih > 0) { SbCover(g, sbImg, new Rectangle(x + 10, cy - 2, w - 20, ih), 8); cy += ih + 10; }
            if (th > 0) { Txt(g, title, fB, cText, new RectangleF(x + 14, cy, w - 28, th), sfLW); cy += th; }
            if (xh > 0) { Txt(g, text, fS, cSub, new RectangleF(x + 14, cy, w - 28, xh), sfLW); cy += xh; }
            if (goal > 0)
            {
                var bar = new Rectangle(x + 14, cy + 6, w - 28, 8);
                using (var pb = RA(bar, 4)) using (var bb = new SolidBrush(Color.FromArgb(40, tint))) g.FillPath(bb, pb);
                var fl = new Rectangle(bar.X, bar.Y, Math.Max(8, (int)(bar.Width * Math.Min(1.0, (double)have / goal))), bar.Height);
                using (var pb = RA(fl, 4)) using (var bb = new SolidBrush(Gold)) g.FillPath(bb, pb);
                Txt(g, have + " / " + goal + " € ce mois-ci", fS, Gold, new RectangleF(x + 14, cy + 16, w - 28, 20), sfLM);
                cy += gh;
            }
            if (link.Length > 0) OlBtn(g, new Rectangle(x + 14, cy + 2, w - 28, 34), btn, delegate { OlOpenLink(link); }, true);
            var xr = new Rectangle(x + w - 28, y + 6, 22, 22);
            using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillEllipse(b, xr);
            Txt(g, "×", fB, Color.White, xr, sfCM);
            OlAdd(xr, delegate { SbHide(); });
            return 0;
        }
        else
        {
            int h = 64;
            var bar = new Rectangle(a.X + 16, a.Bottom - h - 8, a.Width - 32, h);
            OlCard(g, bar);
            int tx = bar.X + 12;
            if (sbImg != null) { SbCover(g, sbImg, new Rectangle(tx, bar.Y + 10, 44, 44), 8); tx += 56; }
            int bw = link.Length > 0 ? 130 : 0;
            int tw = Math.Max(40, bar.Right - tx - bw - 54);
            string line2 = text + (goal > 0 ? (text.Length > 0 ? "  ·  " : "") + have + " / " + goal + " €" : "");
            Txt(g, title, fB, cText, new RectangleF(tx, bar.Y + 8, tw, 22), sfLM);
            Txt(g, line2, fS, cSub, new RectangleF(tx, bar.Y + 32, tw, 24), sfLM);
            if (link.Length > 0) OlBtn(g, new Rectangle(bar.Right - bw - 44, bar.Y + 14, bw, 36), btn, delegate { OlOpenLink(link); }, true);
            var xr = new Rectangle(bar.Right - 32, bar.Y + 8, 22, 22);
            Txt(g, "×", fB, cSub, xr, sfCM);
            OlAdd(xr, delegate { SbHide(); });
            return h + 16;
        }
    }

    // photo et bannière : on prépare puis on valide tout d'un coup (moins de requêtes)
    void OlCommitDrafts()
    {
        if (olDraftAv == null && olDraftBn == null) return;
        byte[] av = olDraftAv, bn = olDraftBn;
        olMsg = "Envoi…"; Invalidate();
        string key = OlPseudo.ToLowerInvariant();
        Action sendBn = delegate
        {
            if (bn == null) return;
            OlRaw("PUT", "/v1/banner", bn, "image/jpeg", null, delegate (int sc, byte[] bytes)
            {
                if (sc == 200) { olDraftBn = null; ImgCacheDrop("bn", key); olBn.Remove(key); olTried.Remove("bn:" + key); olProfJ = null; OlLoadProfile(); olMsg = "Modifications appliquées."; Toast(olMsg, null); }
                else if (sc == 429) olMsg = "3 changements de bannière par jour maximum.";
                else olMsg = "Bannière refusée (code " + sc + ").";
                Toast(olMsg, null);
                Invalidate();
            });
        };
        if (av != null)
            OlRaw("PUT", "/v1/avatar", av, "image/jpeg", null, delegate (int sc, byte[] bytes)
            {
                if (sc == 200) { olDraftAv = null; ImgCacheDrop("av", key); olAv.Remove(key); olTried.Remove("av:" + key); olMsg = "Modifications appliquées."; Toast(olMsg, null); OlRefreshMe(); sendBn(); }
                else { olMsg = sc == 429 ? "Une seule photo de profil par jour : réessaie demain." : "Photo refusée (code " + sc + ")."; Toast(olMsg, null); }
                Invalidate();
            });
        else sendBn();
    }

}
