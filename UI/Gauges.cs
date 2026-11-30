using System.Numerics;
using Raylib_cs;

namespace G29Trainer.UI;

/// <summary>Mostradores do carro: luz de troca, conta-giros e velocímetro (arco de 270°).</summary>
public static class Gauges
{
    public const float SpeedoMax = 260f; // fundo de escala do velocímetro (km/h)

    /// <summary>10 luzes (verde, âmbar, vermelho); cheias, piscam.</summary>
    public static void ShiftLights(Vector2 c, float fraction)
    {
        const int n = 10;
        const float gap = 34f;
        int lit = (int)MathF.Round(fraction * n);
        bool full = fraction >= 1f;
        for (int i = 0; i < n; i++)
        {
            var p = new Vector2(c.X + (i - (n - 1) / 2f) * gap, c.Y);
            Color on = i < 4 ? Theme.Green : i < 7 ? Theme.Amber : Theme.Red;
            bool isOn = i < lit && (!full || Ui.Blink(4));
            if (isOn) Raylib.DrawCircleV(p, 15f, Raylib.ColorAlpha(on, 0.25f));
            Raylib.DrawCircleV(p, 10f, isOn ? on : Theme.Grid);
        }
    }

    /// <param name="rpm01">Giro de 0 a 1.</param>
    /// <param name="gear">Marcha no centro (0 = N).</param>
    /// <param name="goodLo">Início da faixa âmbar (troca boa).</param>
    /// <param name="perfectLo">Início da faixa verde (troca perfeita).</param>
    public static void Tach(Vector2 c, float r, float rpm01, int gear, float goodLo, float perfectLo, int maxRpm)
    {
        Arc(c, r, 16f, 0f, 1f, Theme.Grid);
        Arc(c, r, 16f, goodLo, perfectLo, Raylib.ColorAlpha(Theme.Amber, 0.55f));
        Arc(c, r, 16f, perfectLo, 0.985f, Theme.Green);
        Arc(c, r, 16f, 0.985f, 1f, Theme.Red);

        int marks = maxRpm / 1000;
        for (int k = 0; k <= marks; k++)
        {
            float ang = Ang(k / (float)marks);
            Raylib.DrawLineEx(Polar(c, ang, r - 20), Polar(c, ang, r - 30), 2f, Theme.Border2);
            Vector2 lp = Polar(c, ang, r - 44);
            Ui.TextCentered(k.ToString(), lp.X, lp.Y - 9, 18, k == marks ? Theme.Red : Theme.Muted, true);
        }
        Ui.TextCentered("x1000 RPM", c.X, c.Y - 52, 12, Theme.Muted, true);

        Needle(c, rpm01, r);
        string g = gear == 0 ? "N" : gear.ToString();
        Ui.PixelCentered(g, c.X, c.Y + 18, 52, gear == 0 ? Theme.Muted : Theme.Text, glow: true);
        Ui.TextCentered(Fmt.Score(MathF.Round(rpm01 * maxRpm / 100f) * 100f) + " rpm", c.X, c.Y + 88, 15, Theme.Muted, true);
    }

    /// <param name="greenUpTo">Faixa verde de 0 até esta velocidade (null = sem faixa). O número fica verde dentro dela e laranja fora.</param>
    /// <param name="warning">Aviso embaixo do número (ex.: "PNEU TRAVANDO"); null = nenhum.</param>
    public static void Speedo(Vector2 c, float r, float kmh, float? greenUpTo = null,
        string? warning = null, Color? warningColor = null, bool blinkWarning = false)
    {
        static float V(float v) => v / SpeedoMax;
        Arc(c, r, 16f, 0f, 1f, Theme.Grid);
        if (greenUpTo is float safe) Arc(c, r, 16f, 0f, V(safe), Raylib.ColorAlpha(Theme.Green, 0.6f));
        // velocidade atual preenchendo o arco
        Arc(c, r - 20f, 5f, 0f, Math.Clamp(V(kmh), 0f, 1f), Theme.Cyan);

        for (int k = 0; k <= SpeedoMax; k += 20)
        {
            float ang = Ang(V(k));
            bool major = k % 40 == 0;
            Raylib.DrawLineEx(Polar(c, ang, r - 26), Polar(c, ang, r - (major ? 36 : 31)), 2f, Theme.Border2);
            if (!major) continue;
            Vector2 lp = Polar(c, ang, r - 52);
            Ui.TextCentered(k.ToString(), lp.X, lp.Y - 8, 15, Theme.Muted, true);
        }
        Ui.TextCentered("KM/H", c.X, c.Y - 52, 12, Theme.Muted, true);

        Needle(c, V(kmh), r);
        Color sc = greenUpTo is float s2 ? (kmh <= s2 ? Theme.Green : Theme.Orange) : Theme.Text;
        Ui.PixelCentered(((int)MathF.Round(kmh)).ToString(), c.X, c.Y + 22, 40, sc, glow: true);

        if (warning != null && (!blinkWarning || Ui.Blink(3)))
            Ui.TextCentered(warning, c.X, c.Y + 88, 15, warningColor ?? Theme.Amber, true);
    }

    /// <summary>Ângulo (radianos) no arco: 0 → 135°, 1 → 405° (sentido horário na tela).</summary>
    public static float Ang(float v01) => (135f + Math.Clamp(v01, 0f, 1.05f) * 270f) * MathF.PI / 180f;

    static Vector2 Polar(Vector2 c, float rad, float radius) => c + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * radius;

    static void Arc(Vector2 c, float r, float thick, float from, float to, Color col) =>
        Raylib.DrawRing(c, r - thick, r, 135f + from * 270f, 135f + to * 270f, 64, col);

    static void Needle(Vector2 c, float v01, float r)
    {
        float na = Ang(v01);
        Raylib.DrawLineEx(Polar(c, na, 18f), Polar(c, na, r - 8), 4f, Theme.Text);
        Ui.Ring(c, 9f, 3f, Theme.Text);
    }
}
