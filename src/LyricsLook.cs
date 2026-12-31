// Aussehen der Songtexte: Einstellungen, fertige Stile und das Zeichnen.
// Copyright (C) 2026 Mexipepzi and contributors
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace ScreenMoon
{

// Einstellungen, die nur Songtexte haben. Stehen in der ScreenMoon.ini im letzten Feld des Elements, dort nur, was vom Standard abweicht:
// Versionen ohne diese Einstellungen lesen das Element trotzdem.
class LyricsLook
{
    public const int Glide = 0, Blend = 1, Zoom = 2, Type = 3, Side = 4;              // Move; springend steht in SceneItem.Range
    public const int Plain = 0, Gradient = 1, Moving = 2;                             // Fill
    public const int NoEdge = 0, Outline = 1, Shadow = 2, Glow = 3;                   // Edge
    public const int Note = 0, Dots = 1, Nothing = 2;                                 // Pause
    public const int Top = 0, Middle = 1, Bottom = 2;                                 // Focus

    public Color Now = Color.Empty, Second = Color.FromArgb(234, 128, 252);           // aktuelle Zeile (leer = wie die anderen), zweite Farbe im Verlauf
    public int Fill, Edge, Strength = 5;                                              // Strength 1 bis 10
    public bool Cover, Bold, Italic, Caps, Karaoke, Title;                            // Cover = Farben aus dem Albumbild, Title = am Anfang Titel und Interpret
    public int Letters;                                                               // Buchstabenabstand in Hundertsteln der Schriftgröße
    public int Move, Tempo = 5;                                                       // 1 = langsam bis 10 = schnell
    public int Wide = 22, Gap = 35;                                                   // Breite in Schriftgrößen, Zeilenabstand in Hundertsteln
    public int Focus = Middle, Pale = 55, Pause;                                      // Pale = wie blass die anderen Zeilen sind, Prozent
    public int Clear, Round;                                                          // Hintergrund: wie durchsichtig, Rundung 0 bis 10

    public double Way { get { return 1.6 * Math.Pow(0.76, Tempo); } }                 // Dauer eines Wechsels in Sekunden, bei 5 gut 0,4

    // Buchstabe, Wert; die Farben extra
    static readonly char[] Letter = "fescbikgtlmpwzaurnod".ToCharArray();
    int[] Values
    {
        get
        {
            Func<bool, int> n = v => v ? 1 : 0;
            return new[] { Fill, Edge, Strength, n(Cover), n(Bold), n(Italic), n(Karaoke), n(Caps), n(Title), Letters, Move, Tempo, Wide, Gap, Focus, Pale, Pause, Clear, Round, 0 };
        }
        set
        {
            Func<int, int, int, int> v = (i, lo, hi) => Math.Max(lo, Math.Min(hi, value[i]));
            Fill = v(0, 0, 2); Edge = v(1, 0, 3); Strength = v(2, 1, 10);
            Cover = value[3] == 1; Bold = value[4] == 1; Italic = value[5] == 1; Karaoke = value[6] == 1; Caps = value[7] == 1; Title = value[8] == 1;
            Letters = v(9, 0, 50); Move = v(10, 0, 4); Tempo = v(11, 1, 10); Wide = v(12, 8, 50); Gap = v(13, 0, 200);
            Focus = v(14, 0, 2); Pale = v(15, 0, 100); Pause = v(16, 0, 2); Clear = v(17, 0, 100); Round = v(18, 0, 10);
        }
    }

    // Beginnt mit 0: ältere Versionen erwarten hier 0 oder 1
    public string Line
    {
        get
        {
            var sb = new StringBuilder("0");
            int[] mine = Values, usual = new LyricsLook().Values;
            for (int i = 0; i < mine.Length; i++) if (mine[i] != usual[i]) sb.Append(',').Append(Letter[i]).Append(mine[i]);
            if (Now.A > 0) sb.Append(",N").Append(Scene.Hex(Now));
            if (Second.ToArgb() != new LyricsLook().Second.ToArgb()) sb.Append(",S").Append(Scene.Hex(Second));
            return sb.ToString();
        }
    }

    public static LyricsLook Parse(string line)
    {
        var look = new LyricsLook();
        var values = look.Values;
        foreach (var f in line.Split(','))
        {
            if (f.Length < 2) continue;
            if (f[0] == 'N') look.Now = Scene.ReadHex(f.Substring(1), Color.Empty);
            else if (f[0] == 'S') look.Second = Scene.ReadHex(f.Substring(1), look.Second);
            int i = Array.IndexOf(Letter, f[0]), v;
            if (i >= 0 && int.TryParse(f.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out v)) values[i] = v;
        }
        look.Values = values;
        return look;
    }

    // ---------- fertige Stile. Platz, Größe und Versatz bleiben, wie sie sind
    public static readonly string[] StyleNames = { "SCHLICHT", "KARAOKE", "KINO", "NEON", "ALBUM", "SCHREIBMASCHINE", "GROSS UND FETT" };

    public static void Style(SceneItem it, int n)
    {
        var l = it.Look = new LyricsLook();
        it.Lines = 2; it.Align = 1; it.Form = LyricsPainter.Bigger; it.Range = true;
        it.Font = 1; it.Font2 = -1; it.Fore = Color.White; it.Back = Color.Empty;
        if (n == 1) { it.Lines = 1; it.Form = LyricsPainter.Same; it.Fore = Color.White; l.Now = Color.FromArgb(255, 193, 7); l.Karaoke = true; l.Bold = true; l.Edge = Outline; l.Pause = Dots; l.Title = true; l.Focus = Top; }
        else if (n == 2) { it.Lines = 0; it.Fore = Color.FromArgb(255, 241, 200); l.Move = Blend; l.Edge = Outline; l.Strength = 4; l.Pause = Nothing; l.Wide = 30; }
        else if (n == 3) { it.Lines = 1; it.Fore = Color.FromArgb(234, 128, 252); l.Now = Color.FromArgb(120, 240, 255); l.Edge = Glow; l.Strength = 7; l.Bold = true; l.Caps = true; l.Letters = 8; l.Pause = Dots; }
        else if (n == 4) { it.Lines = 3; it.Align = 0; it.Form = LyricsPainter.Brighter; it.Back = Color.Black; l.Cover = true; l.Bold = true; l.Clear = 45; l.Round = 5; l.Pale = 65; l.Gap = 50; l.Pause = Dots; }
        else if (n == 5) { it.Lines = 1; it.Font = 0; it.Align = 0; it.Form = LyricsPainter.Brighter; it.Fore = Color.FromArgb(0, 200, 83); l.Move = Type; l.Focus = Bottom; }
        else if (n == 6) { it.Lines = 0; l.Bold = true; l.Caps = true; l.Move = Zoom; l.Fill = Moving; l.Wide = 14; l.Edge = Shadow; }
    }
}

// Zeichnet das Element. Alles bleibt innerhalb von Block.Box, und jede sichtbare Änderung steht in Block.Key.
static class LyricsPainter
{
    public static readonly int[] Counts = { 1, 3, 5, 7, 9 };
    public const int Bigger = 0, Brighter = 1, Same = 2;       // SceneItem.Form
    const float Small = 0.72f;

    // ein Stück Text. Sung = Anteil in der Farbe der aktuellen Zeile, von links; Rest >= 0: Punkte einer Pause
    class Bit : ItemPainter.Part { public double Sung, Live, Rest = -1; public Color Color, Bright; public int Style; public float Letters; }
    class Sheet : ItemPainter.Block { public float Left, Wide, Em, Phase; public Color Second; public List<Bit> Bits = new List<Bit>(); }

    // eigene Beispielzeilen, für die Vorschau
    static readonly string[] Example = { "So sieht dein Songtext aus", "Jede Zeile kommt im richtigen Moment", "Schrift, Farbe und Größe wählst du", "", "Links, rechts oder in der Mitte", "Und nach dem letzten Ton ist Ruhe" };
    const double ExampleRow = 2.8;
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    // ändert sich auch zwischen den Zeilen: schneller neu zeichnen
    public static bool Lively(SceneItem it) { return it.Lyrics && (it.Range || it.Look.Karaoke || it.Look.Title || it.Look.Fill == LyricsLook.Moving || it.Look.Pause == LyricsLook.Dots); }

    // example = Vorschau: Statt nichts steht dort ein Beispiel oder woran es liegt. still = ohne Bewegung
    public static ItemPainter.Block Build(SceneItem it, Size stage, NowPlaying m, bool example, bool still)
    {
        var block = new Sheet();
        bool real = m != null && !m.Sample, notice = false;
        if (!real && !example) return block;
        var look = it.Look;
        Song song;
        double at, length = 0;
        string title = Lang.T("Songtitel"), artist = Lang.T("Interpret");
        if (real)
        {
            var slot = LyricsData.Get(m);
            song = slot.Song;
            title = m.Title;
            artist = m.Artist;
            var pick = LyricsData.Picked(m);
            at = m.Position + it.Shift / 10.0 - (pick == null ? 0 : pick.Shift / 10.0);
            length = m.Length;
            if (song == null)
            {
                if (!example) return block;
                notice = true;
                string why = slot.State == LyricsData.State.Off ? "Noch keine Quelle gewählt" : slot.State == LyricsData.State.Searching ? "Songtext wird gesucht …"
                    : slot.State == LyricsData.State.Failed ? "Keine Verbindung zu LRCLIB" : "Kein Songtext gefunden";
                song = new Song { Timed = true };
                song.Rows.Add(new Song.Row { Text = Lang.T(why) });
                at = 9;
            }
            else if (length <= 0) song = song.WithoutTimes();      // das Programm verrät die Stelle nicht
        }
        else
        {
            song = new Song { Timed = true };
            double first = look.Title ? 3 : 0;
            for (int i = 0; i < Example.Length; i++) song.Rows.Add(new Song.Row { At = first + i * ExampleRow, Text = Example[i].Length == 0 ? "" : Lang.T(Example[i]) });
            length = first + Example.Length * ExampleRow;
            at = still ? first + 2.75 * ExampleRow : clock.Elapsed.TotalSeconds % length;
        }

        // ---------- Maße: hängen nur von den Einstellungen ab, damit das Feld nicht springt
        int count = Counts[it.Lines], other = it.SmallFont, style = (look.Bold ? 1 : 0) | (look.Italic ? 2 : 0);
        float em = (float)(it.Size * Math.Min(stage.Height, stage.Width / 1.6)), wide = Math.Min(look.Wide, stage.Width * 0.96f / em), w = em * wide, gap = look.Gap / 100f, letters = look.Letters / 100f;
        float line = Math.Max(ItemPainter.LineHeight(it.Font), ItemPainter.LineHeight(other));
        float high = em * (count == 1 ? 2 * line : (line + gap) * (1 + (count - 1) * (it.Form == Bigger ? Small + 0.05f : 1)));
        float edge = look.Edge == LyricsLook.NoEdge ? 0 : Reach(look.Edge, look.Strength);
        float pad = em * ((it.Back.A > 0 ? 0.4f : 0.1f) + edge);
        float cx = (float)(it.X * stage.Width), cy = (float)(it.Y * stage.Height), left = cx - w / 2;
        block.Box = new RectangleF(left - pad, cy - high / 2 - pad, w + 2 * pad, high + 2 * pad);
        block.Left = left;
        block.Wide = w;
        block.Em = em;

        // ---------- Farben
        Color fore = it.Fore, now = look.Now.A > 0 ? look.Now : it.Fore;
        block.Second = look.Second;
        if (look.Cover)
        {
            Color c = real && m.Cover != null ? m.Cover.Accent : real ? Color.Empty : Color.FromArgb(255, 120, 60);
            if (c.A > 0) { now = Lighter(c, 0.68f); fore = Lighter(c, 0.86f); block.Second = Lighter(Turn(c, 60), 0.7f); }
        }
        if (look.Fill == LyricsLook.Moving && !still) block.Phase = (float)(Math.Floor(clock.Elapsed.TotalSeconds * 15) / 15 / 8 % 1);

        Action<string, float, int, float, float, double, Color, double, double> put = (text, size, font, x, y, alpha, color, sung, live) =>
        {
            var b = new Bit { Kind = 'L', Text = text, Em = size, Font = font, Style = style, Letters = letters, X = x, Y = y, W = size * Width(text, font, style, letters), Value = Math.Round(alpha, 2), Color = color, Bright = Mix(fore, now, live), Sung = Math.Round(sung, 3), Live = live };
            if (b.Value > 0.02 && text.Length > 0) block.Bits.Add(b);
        };
        Func<string, string> cased = s => look.Caps ? s.ToUpperInvariant() : s;
        Func<float, float> along = tw => it.Align == 0 ? left : it.Align == 1 ? cx - tw / 2 : left + w - tw;

        // ---------- am Anfang des Liedes: Titel und Interpret
        double begin = song.Timed ? song.Rows[song.Rows[0].Text.Length == 0 && song.Rows.Count > 1 ? 1 : 0].At : 5;
        double shown = Math.Min(5, Math.Max(2.5, begin - 0.4));
        double cover = look.Title && !notice && !still ? SceneItem.Within(Math.Min(at / 0.5 + 0.2, (shown - at) / 0.5), 0, 1) : 0;
        if (at < shown && look.Title && !notice && !still)
        {
            float a = Fitting(cased(title), it.Font, style, letters, em, w), b = Fitting(cased(artist), other, style, letters, em * 0.6f, w);
            float y = cy - (a + b) * line / 2;
            put(cased(title), a, it.Font, along(a * Width(cased(title), it.Font, style, letters)), y, cover, now, 0, 0);
            put(cased(artist), b, other, along(b * Width(cased(artist), other, style, letters)), y + a * line, cover * 0.8, fore, 0, 0);
            return Finish(block);
        }

        if (song.Timed && !notice && real) song = song.WithLead();
        bool jump = !it.Range || still || notice;
        int move = jump || !song.Timed ? LyricsLook.Glide : look.Move;
        double place = song.Place(at, length, jump ? 0 : look.Way);
        place = Math.Round(place * 40) / 40;                    // sonst wird ständig neu gezeichnet
        if (count == 1 && !song.Timed) place = Math.Round(place);

        // Eine Anordnung der Zeilen um place herum. alpha, zoom und side für die Übergänge, typed = Anteil der aktuellen Zeile, der schon getippt ist
        Action<double, double, float, float, double> lay = (spot, alpha, zoom, side, typed) =>
        {
            int first = Math.Max(0, (int)Math.Floor(spot) - count - 1), last = Math.Min(song.Rows.Count - 1, (int)Math.Ceiling(spot) + count + 1), n = Math.Max(0, last - first + 1);
            var rows = new List<string>[n];
            var size = new float[n];
            var font = new int[n];
            var middle = new float[n];
            var half = new float[n];
            float sum = 0;
            for (int i = 0; i < n; i++)
            {
                string text = cased(song.Rows[first + i].Text);
                double near = song.Timed ? Math.Max(0, 1 - Math.Abs(first + i - spot)) : 0;
                font[i] = near >= 0.5 ? it.Font : other;
                if (text.Length == 0) text = look.Pause == LyricsLook.Note ? "♪" : " ";
                float fit = 1;
                rows[i] = Wrap(text, font[i], style, letters, wide);
                while (count == 1 && rows[i].Count > 2 * fit && fit < 4) { fit *= 1.2f; rows[i] = Wrap(text, font[i], style, letters, wide * fit); }        // passt sonst nicht ins Feld
                float part = it.Form == Bigger && count > 1 ? Small + (1 - Small) * (float)near : 1 / fit;
                size[i] = em * (float)Math.Round(part * 50) / 50 * zoom;
                if (zoom > 1) { float most = 0; foreach (var r in rows[i]) most = Math.Max(most, Width(r.TrimEnd(), font[i], style, letters)); size[i] = Math.Min(size[i], w / Math.Max(0.1f, most)); }
                half[i] = rows[i].Count * size[i] * line / 2;
                middle[i] = sum + half[i] + em * gap / 2;
                sum += 2 * half[i] + em * gap;
            }
            if (n == 0) return;
            // Die Stelle, die an ihrem Platz bleibt: Mitte, Ober- oder Unterkante der aktuellen Zeile
            int stay = count == 1 ? 0 : look.Focus - 1;
            Func<int, float> hold = i => { int j = Math.Max(0, Math.Min(n - 1, i)); float y = middle[j] + stay * half[j]; return i < 0 ? y - em * (line + gap) : y; };
            double p = spot - first;
            int a = (int)Math.Floor(p);
            float anchor = cy + stay * high / 2 - (hold(a) + (hold(a + 1) - hold(a)) * (float)(p - a));

            for (int i0 = 0; i0 < n; i0++)
            {
                int i = i0;
                double away = Math.Abs(first + i - spot), near = song.Timed ? Math.Max(0, 1 - away) : 0;
                var row = song.Rows[first + i];
                float mid = anchor + middle[i], y = mid - half[i];
                double value = count == 1 ? Math.Max(0, 1 - 2 * away) : (it.Form == Same || !song.Timed ? 1 : 1 - look.Pale / 100.0 * (1 - near));
                value *= alpha;
                // zum Rand hin ausblenden, die aktuelle Zeile nur, wo sie nicht mehr ins Feld passt; bei einer einzigen Zeile gibt es nur diese
                Func<float, double> rim = m0 =>
                {
                    double d = Math.Min(m0 - (cy - high / 2), cy + high / 2 - m0), inside = SceneItem.Within(1 + (d - size[i] * line / 2) / (em * 0.3), 0, 1);
                    return count == 1 ? inside : inside * Math.Max(near, SceneItem.Within((d + em * 0.3) / (em * 1.4), 0, 1));
                };
                if (value <= 0.02) continue;
                var color = Mix(fore, now, look.Karaoke && song.Timed && !notice ? 0 : near);
                if (row.Text.Length == 0 && look.Pause == LyricsLook.Dots)
                {
                    float tw = size[i] * 2;
                    double rest = near < 0.5 ? first + i < spot ? 1 : 0 : song.Rest(first + i, at, length);
                    block.Bits.Add(new Bit { Kind = 'L', Text = "", Em = size[i], Font = font[i], X = along(tw) + side, Y = y, W = tw, Value = Math.Round(value * rim(y + size[i] * line / 2), 2), Color = color, Bright = now, Rest = Math.Round(rest, 2) });
                    continue;
                }
                double sung = look.Karaoke && song.Timed && !notice && near > 0 ? song.Sung(first + i, at, length) : 0;
                int all = 0, before = 0;
                foreach (var r in rows[i]) all += r.Length;
                int visible = near >= 0.5 && typed < 1 ? (int)(all * typed) : all;
                foreach (var raw in rows[i])
                {
                    string text = raw.TrimEnd();
                    float tw = size[i] * Width(text, font[i], style, letters), x = along(tw) + side;
                    // gezählt wird nach Zeichen, auch über Umbrüche hinweg
                    double part = raw.Length == 0 ? 0 : SceneItem.Within((sung * all - before) / raw.Length, 0, 1);
                    int cut = Math.Max(0, Math.Min(text.Length, visible - before));
                    if (cut > 0 && cut < text.Length && char.IsHighSurrogate(text[cut - 1])) cut--;
                    double much = part <= 0 || cut == 0 ? 0 : cut < text.Length ? Math.Min(1, part * text.Length / cut) : part;
                    put(text.Substring(0, cut), size[i], font[i], x, y, value * rim(y + size[i] * line / 2), color, much, look.Karaoke && !notice ? near : 0);
                    before += raw.Length;
                    y += size[i] * line;
                }
            }
        };

        if (move == LyricsLook.Glide) lay(place, 1, 1, 0, 1);
        else
        {
            int next = (int)Math.Ceiling(place);
            float u = (float)(place - (next - 1));                  // 0 = alte Zeile, 1 = neue
            if (next < 0) u = 1;
            if (move == LyricsLook.Type) lay(next, 1, 1, 0, next < 0 ? 1 : SceneItem.Within((at - song.Rows[next].At) / (look.Way * 2.5) + 0.2, 0, 1));
            else                                                    // die alte Lage ist fast weg, bevor die neue kommt: sonst liest man beide übereinander
            {
                if (u < 1) lay(next - 1, Math.Max(0, 1 - 1.6 * u), move == LyricsLook.Zoom ? 1 + 0.25f * u : 1, move == LyricsLook.Side ? -u * w / 3 : 0, 1);
                lay(next, Math.Max(0, 1.6 * u - 0.6), move == LyricsLook.Zoom ? 0.75f + 0.25f * u : 1, move == LyricsLook.Side ? (1 - u) * w / 3 : 0, 1);
            }
        }
        return Finish(block);
    }

    static ItemPainter.Block Finish(Sheet block)
    {
        var key = new StringBuilder();
        key.Append(block.Phase).Append('|').Append(block.Second.ToArgb()).Append('\n');
        foreach (var b in block.Bits)
        {
            block.Parts.Add(b);
            key.Append(b.Text).Append('|').Append(Math.Round(b.X * 2)).Append('|').Append(Math.Round(b.Y * 2)).Append('|').Append(b.Em).Append('|').Append(b.Value).Append('|').Append(b.Sung).Append('|').Append(Math.Round(b.Live, 2)).Append('|').Append(b.Rest).Append('|').Append(b.Color.ToArgb()).Append('|').Append(b.Bright.ToArgb()).Append('\n');
        }
        block.Key = key.ToString();
        return block;
    }

    // ---------- Farben
    internal static Color Mix(Color a, Color b, double t) { return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
    static double Light(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }
    // gleicher Farbton, mindestens so hell
    internal static Color Lighter(Color c, float light)
    {
        double l = Light(c);
        return l >= light ? c : Mix(c, Color.White, (light - l) / Math.Max(0.01, 1 - l));
    }
    internal static Color Turn(Color c, float degrees)
    {
        double h = (c.GetHue() + degrees) % 360 / 60, max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)), x = min + (max - min) * (1 - Math.Abs(h % 2 - 1));
        double[] rgb = h < 1 ? new[] { max, x, min } : h < 2 ? new[] { x, max, min } : h < 3 ? new[] { min, max, x } : h < 4 ? new[] { min, x, max } : h < 5 ? new[] { x, min, max } : new[] { max, min, x };
        return Color.FromArgb(255, (int)rgb[0], (int)rgb[1], (int)rgb[2]);
    }

    // ---------- Schrift. Buchstaben sind Umrisse in 100 Punkt Größe, einmal erzeugt und dann nur noch vergrößert
    const float Unit = 100;
    static readonly Dictionary<string, GraphicsPath> shapes = new Dictionary<string, GraphicsPath>();
    static readonly Dictionary<string, float> widths = new Dictionary<string, float>();
    static readonly Dictionary<string, List<string>> wrapped = new Dictionary<string, List<string>>();
    static Bitmap measure;

    static FontStyle Face(FontFamily f, int style)
    {
        var usual = ItemPainter.Style(f);
        var wanted = usual | (FontStyle)style;                  // 1 = fett, 2 = kursiv, wie in FontStyle
        return f.IsStyleAvailable(wanted) ? wanted : usual;
    }

    static float Measure(string s, int font, int style)
    {
        if (measure == null) measure = new Bitmap(1, 1);
        var family = ItemPainter.Family(font);
        using (var f = new Font(family, Unit, Face(family, style), GraphicsUnit.Pixel))
        using (var g = Graphics.FromImage(measure))
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            return g.MeasureString(s, f, PointF.Empty, ItemPainter.Tight).Width / Unit;
        }
    }

    // in Teilen der Schriftgröße
    static float Width(string s, int font, int style, float letters)
    {
        if (s.Length == 0) return 0;
        string key = font + "|" + style + "|" + letters + "|" + s;
        float w;
        if (widths.TryGetValue(key, out w)) return w;
        if (letters <= 0) w = Measure(s, font, style);
        else foreach (var c in Pieces(s)) w += Width(c, font, style, 0) + letters;
        if (letters > 0) w -= letters;
        if (widths.Count > 4000) widths.Clear();
        return widths[key] = w;
    }

    // sichtbare Zeichen, Akzente und Emojis bleiben zusammen
    static IEnumerable<string> Pieces(string s)
    {
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) yield return e.GetTextElement();
    }

    static float Fitting(string s, int font, int style, float letters, float em, float w) { return Math.Min(em, w / Math.Max(0.1f, Width(s, font, style, letters))); }

    // an Leerzeichen umbrechen, zu lange Wörter mittendrin. Nichts fällt weg.
    internal static List<string> Wrap(string text, int font, int style, float letters, float wide)
    {
        string key = font + "|" + style + "|" + letters + "|" + wide + "|" + text;
        List<string> rows;
        if (wrapped.TryGetValue(key, out rows)) return rows;
        rows = new List<string>();
        string row = "";
        foreach (var word in System.Text.RegularExpressions.Regex.Split(text, @"(?<=\s)(?=\S)"))
        {
            if (row.Length > 0 && Width((row + word).TrimEnd(), font, style, letters) > wide) { rows.Add(row); row = ""; }
            if (Width(word.TrimEnd(), font, style, letters) <= wide) { row += word; continue; }
            foreach (var c in Pieces(word))
            {
                if (row.Length > 0 && Width(row + c, font, style, letters) > wide) { rows.Add(row); row = ""; }
                row += c;
            }
        }
        rows.Add(row);
        if (wrapped.Count > 300) wrapped.Clear();
        return wrapped[key] = rows;
    }

    static GraphicsPath Shape(Bit b)
    {
        string key = b.Font + "|" + b.Style + "|" + b.Letters + "|" + b.Text;
        GraphicsPath p;
        if (shapes.TryGetValue(key, out p)) return p;
        p = new GraphicsPath(FillMode.Winding);
        var family = ItemPainter.Family(b.Font);
        int face = (int)Face(family, b.Style);
        if (b.Letters <= 0) p.AddString(b.Text, family, face, Unit, PointF.Empty, ItemPainter.Tight);
        else
        {
            float x = 0;
            foreach (var c in Pieces(b.Text))
            {
                if (c.Trim().Length > 0) p.AddString(c, family, face, Unit, new PointF(x, 0), ItemPainter.Tight);
                x += (Width(c, b.Font, b.Style, 0) + b.Letters) * Unit;
            }
        }
        if (shapes.Count > 200) { foreach (var old in shapes.Values) old.Dispose(); shapes.Clear(); }
        return shapes[key] = p;
    }

    // ---------- Zeichnen
    // so weit ragen Kontur, Schatten und Leuchten über die Schrift hinaus, in Teilen der Schriftgröße
    static float Reach(int edge, int strength) { return edge == LyricsLook.Outline ? strength * 0.012f : edge == LyricsLook.Shadow ? strength * 0.02f : strength * 0.045f; }

    public static void Draw(Graphics g, SceneItem it, ItemPainter.Block block)
    {
        var s = block as Sheet;
        if (s == null || s.Box.Width <= 0) return;
        var look = it.Look;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (it.Back.A > 0)
            using (var b = new SolidBrush(Color.FromArgb(255 - 255 * look.Clear / 100, it.Back)))
            using (var p = Rounded(s.Box, look.Round / 10f * Math.Min(s.Box.Width, s.Box.Height) / 3)) g.FillPath(b, p);
        var state = g.Save();
        g.SetClip(s.Box, CombineMode.Intersect);
        foreach (var b in s.Bits) if (b.Rest >= 0) DrawDots(g, b); else DrawText(g, look, s, b);
        g.Restore(state);
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        if (radius < 1) { p.AddRectangle(r); return p; }
        float d = 2 * radius;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void DrawDots(Graphics g, Bit b)
    {
        float d = b.Em * 0.32f, step = b.Em * 0.64f, y = b.Y + b.Em * ItemPainter.LineHeight(b.Font) / 2 - d / 2, x = b.X + (b.W - 2 * step - d) / 2;
        for (int i = 0; i < 3; i++)
        {
            double full = SceneItem.Within(b.Rest * 3 - i, 0, 1);
            using (var brush = new SolidBrush(Color.FromArgb((int)(255 * b.Value * (0.25 + 0.75 * full)), Mix(b.Color, b.Bright, full)))) g.FillEllipse(brush, x + i * step, y, d, d);
        }
    }

    static void DrawText(Graphics g, LyricsLook look, Sheet s, Bit b)
    {
        using (var shape = (GraphicsPath)Shape(b).Clone())
        using (var m = new Matrix())
        {
            m.Translate(b.X, b.Y + ItemPainter.Lift(b.Font) * b.Em);
            m.Scale(b.Em / Unit, b.Em / Unit);
            shape.Transform(m);
            float reach = Reach(look.Edge, look.Strength) * b.Em;
            bool dark = Light(b.Color) < 0.4;
            if (look.Edge == LyricsLook.Shadow)
                using (var brush = new SolidBrush(Color.FromArgb((int)(190 * b.Value), dark ? Color.White : Color.Black)))
                {
                    var old = g.Save();
                    g.TranslateTransform(reach * 0.7f, reach * 0.7f);
                    g.FillPath(brush, shape);
                    g.Restore(old);
                }
            else if (look.Edge == LyricsLook.Outline) Stroke(g, shape, Color.FromArgb((int)(255 * b.Value), dark ? Color.White : Color.Black), 2 * reach);
            else if (look.Edge == LyricsLook.Glow) DrawGlow(g, look, b, shape, reach);

            // Karaoke ohne eigene Farbe: der noch nicht gesungene Teil der Zeile ist blasser
            double rest = b.Color.ToArgb() == b.Bright.ToArgb() ? 1 - 0.6 * b.Live : 1;
            if (b.Sung < 1)
                using (var brush = Paint(look, s, b.Color, b.Value * rest)) g.FillPath(brush, shape);
            if (b.Sung <= 0) return;
            var clip = g.Save();
            g.SetClip(new RectangleF(b.X - b.Em, b.Y - b.Em, b.Em + (float)(b.W * b.Sung) + (b.Sung >= 1 ? b.Em : 0), b.Em * 4), CombineMode.Intersect);
            using (var brush = Paint(look, s, b.Bright, b.Value)) g.FillPath(brush, shape);
            g.Restore(clip);
        }
    }

    // Die breiten Striche sind teuer, deshalb liegt das Leuchten jeder Zeile fertig als Bild bereit
    class Halo { public Bitmap Image; public int Used; }
    static readonly Dictionary<string, Halo> halos = new Dictionary<string, Halo>();
    static int turn;

    static void DrawGlow(Graphics g, LyricsLook look, Bit b, GraphicsPath shape, float reach)
    {
        var light = b.Sung >= 0.5 ? b.Bright : b.Color;
        var r = shape.GetBounds();
        if (r.Width <= 0 || r.Height <= 0) return;
        r.Inflate(reach + 2, reach + 2);
        int x = (int)Math.Floor(r.X), y = (int)Math.Floor(r.Y);
        string key = b.Font + "|" + b.Style + "|" + b.Letters + "|" + b.Em + "|" + look.Strength + "|" + light.ToArgb() + "|" + b.Text;
        Halo halo;
        if (!halos.TryGetValue(key, out halo))
        {
            if (halos.Count >= 40)
            {
                string oldest = null;
                foreach (var h in halos) if (oldest == null || h.Value.Used < halos[oldest].Used) oldest = h.Key;
                halos[oldest].Image.Dispose();
                halos.Remove(oldest);
            }
            var image = new Bitmap((int)Math.Ceiling(r.Width) + 1, (int)Math.Ceiling(r.Height) + 1, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var to = Graphics.FromImage(image))
            {
                to.SmoothingMode = SmoothingMode.AntiAlias;
                to.PixelOffsetMode = PixelOffsetMode.Half;
                to.TranslateTransform(-x, -y);
                for (int i = 4; i >= 1; i--) Stroke(to, shape, Color.FromArgb(44 - 6 * i, light), 2 * reach * i / 4);
            }
            halos[key] = halo = new Halo { Image = image };
        }
        halo.Used = ++turn;
        var area = new Rectangle(x, y, halo.Image.Width, halo.Image.Height);
        var old = g.Save();
        g.PixelOffsetMode = PixelOffsetMode.Default;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;            // wird nicht vergrößert
        using (var fade = new System.Drawing.Imaging.ImageAttributes())
        {
            if (b.Value < 1) fade.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = (float)b.Value });
            g.DrawImage(halo.Image, area, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel, fade);
        }
        g.Restore(old);
    }

    static void Stroke(Graphics g, GraphicsPath shape, Color c, float width)
    {
        using (var pen = new Pen(c, width) { LineJoin = LineJoin.Round }) g.DrawPath(pen, shape);
    }

    static Brush Paint(LyricsLook look, Sheet s, Color c, double alpha)
    {
        int a = (int)(255 * SceneItem.Within(alpha, 0, 1));
        if (look.Fill == LyricsLook.Plain) return new SolidBrush(Color.FromArgb(a, c));
        // hin und zurück, so ist beim Wandern keine Naht zu sehen
        var brush = new LinearGradientBrush(new RectangleF(s.Left, s.Box.Top, Math.Max(1, s.Wide), Math.Max(1, s.Box.Height)), Color.FromArgb(a, c), Color.FromArgb(a, s.Second), LinearGradientMode.Horizontal);
        brush.WrapMode = WrapMode.TileFlipX;
        if (s.Phase > 0) brush.TranslateTransform(s.Phase * 2 * s.Wide, 0);
        return brush;
    }
}

}
