using System.Globalization;
using System.Numerics;
using Raylib_cs;

namespace G29Trainer.UI;

public static class Theme
{
    public static readonly Color Bg = new(7, 8, 13, 255);
    public static readonly Color Header = new(9, 10, 17, 255);
    public static readonly Color Panel = new(14, 16, 24, 255);
    public static readonly Color PanelDark = new(9, 10, 17, 255);
    public static readonly Color Stage = new(8, 9, 15, 255);
    public static readonly Color Grid = new(22, 25, 40, 255);
    public static readonly Color Border = new(28, 32, 48, 255);
    public static readonly Color Border2 = new(42, 48, 70, 255);
    public static readonly Color Text = new(234, 240, 255, 255);
    public static readonly Color Soft = new(169, 177, 198, 255);
    public static readonly Color Muted = new(140, 149, 173, 255);
    public static readonly Color Cyan = new(39, 224, 255, 255);
    public static readonly Color Amber = new(255, 176, 32, 255);
    public static readonly Color AmberBand = new(58, 42, 12, 255);
    public static readonly Color Magenta = new(255, 61, 154, 255);
    public static readonly Color Orange = new(255, 106, 61, 255);
    public static readonly Color Violet = new(167, 123, 255, 255);
    public static readonly Color Green = new(70, 230, 130, 255);
    public static readonly Color Red = new(255, 59, 59, 255);
    public static readonly Color RedOff = new(26, 12, 15, 255);
}

public static class Fmt
{
    static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    public static string Score(float v) => ((int)MathF.Round(v)).ToString("N0", Br);
    public static string F1(float v) => v.ToString("0.0", Br);
    public static string Deg(float d)
    {
        int r = (int)MathF.Round(d);
        return (r > 0 ? "+" : "") + r + "°";
    }
    public static string Pct(float v01) => (int)MathF.Round(v01 * 100f) + "%";

    /// <summary>Remove acentos: a fonte pixelada só tem ASCII.</summary>
    public static string Ascii(string s)
    {
        string norm = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(norm.Length);
        foreach (char ch in norm)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        return sb.ToString();
    }
}

/// <summary>Tamanho fixo da janela; o layout das cenas é desenhado nessa resolução.</summary>
public static class Screen
{
    public const int W = 1280, H = 800;
}

/// <summary>Helpers de desenho em modo imediato.</summary>
public static class Ui
{
    /// <summary>Disparado quando um botão é clicado com o mouse (o App toca o som de confirmar).</summary>
    public static event Action? Clicked;

    public static Font Body;
    public static Font Bold;

    public static void LoadFonts()
    {
        // ASCII + Latin-1 (acentos do português) + setas ← ↑ → ↓ usadas nas dicas de teclado
        int[] cps = Enumerable.Range(32, 224).Concat(Enumerable.Range(0x2190, 4)).ToArray();
        Body = TryLoad(cps, "assets/fonts/ChakraPetch-Medium.ttf", @"C:\Windows\Fonts\segoeui.ttf");
        Bold = TryLoad(cps, "assets/fonts/ChakraPetch-Bold.ttf", @"C:\Windows\Fonts\segoeuib.ttf");
    }

    static Font TryLoad(int[] cps, params string[] paths)
    {
        foreach (string p in paths)
        {
            string full = Path.IsPathRooted(p) ? p : Path.Combine(AppContext.BaseDirectory, p);
            if (!File.Exists(full)) continue;
            Font f = Raylib.LoadFontEx(full, 64, cps, cps.Length);
            Raylib.SetTextureFilter(f.Texture, TextureFilter.Bilinear);
            return f;
        }
        return Raylib.GetFontDefault();
    }

    // ---------- Texto ----------
    public static void Text(string s, float x, float y, float size, Color c, bool bold = false) =>
        Raylib.DrawTextEx(bold ? Bold : Body, s, new Vector2(x, y), size, 0.5f, c);

    public static Vector2 Measure(string s, float size, bool bold = false) =>
        Raylib.MeasureTextEx(bold ? Bold : Body, s, size, 0.5f);

    public static void TextCentered(string s, float cx, float y, float size, Color c, bool bold = false) =>
        Text(s, cx - Measure(s, size, bold).X / 2f, y, size, c, bold);

    public static void TextRight(string s, float right, float y, float size, Color c, bool bold = false) =>
        Text(s, right - Measure(s, size, bold).X, y, size, c, bold);

    /// <summary>Quebra de linha por palavra. Retorna a altura usada.</summary>
    public static float Wrapped(string s, float x, float y, float width, float size, Color c, float lineGap = 1.35f)
    {
        string line = "";
        float yy = y;
        foreach (string word in s.Split(' '))
        {
            string test = line.Length == 0 ? word : line + " " + word;
            if (Measure(test, size).X > width && line.Length > 0)
            {
                Text(line, x, yy, size, c);
                yy += size * lineGap;
                line = word;
            }
            else line = test;
        }
        if (line.Length > 0) { Text(line, x, yy, size, c); yy += size * lineGap; }
        return yy - y;
    }

    /// <summary>Fonte pixelada padrão do raylib (só ASCII): números e letreiros arcade.</summary>
    public static void Pixel(string s, float x, float y, int size, Color c) =>
        Raylib.DrawTextEx(Raylib.GetFontDefault(), s, new Vector2(x, y), size, size / 10f, c);

    public static float PixelWidth(string s, int size) =>
        Raylib.MeasureTextEx(Raylib.GetFontDefault(), s, size, size / 10f).X;

    public static void PixelCentered(string s, float cx, float y, int size, Color c, bool glow = false)
    {
        float x = cx - PixelWidth(s, size) / 2f;
        if (glow)
        {
            Color g = Raylib.ColorAlpha(c, 0.18f);
            Pixel(s, x - 2, y, size, g); Pixel(s, x + 2, y, size, g);
            Pixel(s, x, y - 2, size, g); Pixel(s, x, y + 2, size, g);
        }
        Pixel(s, x, y, size, c);
    }

    // ---------- Formas ----------
    public static void RoundRect(Rectangle r, float radius, Color c) =>
        Raylib.DrawRectangleRounded(r, Roundness(r, radius), 8, c);

    public static void RoundRectLines(Rectangle r, float radius, float thick, Color c) =>
        Raylib.DrawRectangleRoundedLinesEx(r, Roundness(r, radius), 8, thick, c);

    static float Roundness(Rectangle r, float radius) =>
        Math.Clamp(radius * 2f / MathF.Max(1f, MathF.Min(r.Width, r.Height)), 0f, 1f);

    public static void Panel(Rectangle r, Color? fill = null, Color? border = null, float radius = 12f)
    {
        RoundRect(r, radius, fill ?? Theme.Panel);
        RoundRectLines(r, radius, 1.5f, border ?? Theme.Border);
    }

    public static Rectangle Shrink(Rectangle r, float p) => new(r.X + p, r.Y + p, r.Width - 2 * p, r.Height - 2 * p);

    public static bool Hover(Rectangle r) => Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), r);

    public static bool Button(Rectangle r, string label, Color fill, Color textColor, Color border, bool focused = false, float size = 17f)
    {
        bool hover = Hover(r);
        RoundRect(r, 8f, fill);
        bool hi = hover || focused;
        RoundRectLines(r, 8f, hi ? 2.5f : 1.5f, hi ? Theme.Cyan : border);
        Vector2 m = Measure(label, size, true);
        Text(label, r.X + (r.Width - m.X) / 2f, r.Y + (r.Height - m.Y) / 2f, size, textColor, true);
        bool clicked = hover && Raylib.IsMouseButtonReleased(MouseButton.Left);
        if (clicked) Clicked?.Invoke();
        return clicked;
    }

    public static bool PrimaryButton(Rectangle r, string label, Color accent, bool focused = false, float size = 17f) =>
        Button(r, label, accent, Theme.Bg, accent, focused, size);

    public static bool GhostButton(Rectangle r, string label, bool focused = false, float size = 17f) =>
        Button(r, label, Theme.Panel, Theme.Text, Theme.Border2, focused, size);

    public static void Bar(Rectangle r, float fraction, Color c)
    {
        RoundRect(r, 3f, Theme.Grid);
        float w = r.Width * Math.Clamp(fraction, 0f, 1f);
        if (w > 1f) RoundRect(new Rectangle(r.X, r.Y, w, r.Height), 3f, c);
    }

    /// <summary>Barra centrada em zero (-1..1), usada para a força do FFB.</summary>
    public static void CenterBar(Rectangle r, float value, Color c)
    {
        RoundRect(r, 3f, Theme.Grid);
        float cx = r.X + r.Width / 2f;
        float w = r.Width / 2f * Math.Clamp(MathF.Abs(value), 0f, 1f);
        float x = value >= 0 ? cx : cx - w;
        if (w > 0.5f) Raylib.DrawRectangleRec(new Rectangle(x, r.Y, w, r.Height), c);
        Raylib.DrawRectangleRec(new Rectangle(cx - 1, r.Y, 2, r.Height), Theme.Border2);
    }

    public static void Polyline(IReadOnlyList<Vector2> pts, float thick, Color c, bool roundJoins)
    {
        for (int i = 1; i < pts.Count; i++)
            Raylib.DrawLineEx(pts[i - 1], pts[i], thick, c);
        if (!roundJoins || thick < 3f) return;
        foreach (Vector2 p in pts) Raylib.DrawCircleV(p, thick / 2f, c);
    }

    public static void DashedH(float x0, float x1, float y, Color c, float dash = 8f, float gap = 7f)
    {
        for (float x = x0; x < x1; x += dash + gap)
            Raylib.DrawLineEx(new Vector2(x, y), new Vector2(MathF.Min(x + dash, x1), y), 1.5f, c);
    }

    public static void DashedV(float x, float y0, float y1, Color c, float dash = 8f, float gap = 7f)
    {
        for (float y = y0; y < y1; y += dash + gap)
            Raylib.DrawLineEx(new Vector2(x, y), new Vector2(x, MathF.Min(y + dash, y1)), 1.5f, c);
    }

    public static void Ring(Vector2 center, float radius, float thick, Color c) =>
        Raylib.DrawRing(center, radius - thick, radius, 0f, 360f, 48, c);

    /// <summary>Linhas de varredura estilo monitor CRT.</summary>
    public static void Scanlines(Rectangle r)
    {
        Color c = new(255, 255, 255, 9);
        for (int y = (int)r.Y; y < r.Y + r.Height; y += 3)
            Raylib.DrawRectangle((int)r.X, y, (int)r.Width, 1, c);
    }

    public static void Star(Vector2 center, float rOuter, float rInner, Color fill, Color outline)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -MathF.PI / 2f + i * MathF.PI / 5f;
            float r = i % 2 == 0 ? rOuter : rInner;
            pts[i] = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
        }
        if (fill.A > 0)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % 10];
                // desenha nas duas ordens para não depender do sentido dos vértices
                Raylib.DrawTriangle(center, a, b, fill);
                Raylib.DrawTriangle(center, b, a, fill);
            }
        }
        for (int i = 0; i < 10; i++)
            Raylib.DrawLineEx(pts[i], pts[(i + 1) % 10], 2f, outline);
    }

    public static bool Blink(double hz = 0.9) => ((int)(Raylib.GetTime() * hz * 2)) % 2 == 0;
}
