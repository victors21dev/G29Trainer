using System.Numerics;
using Raylib_cs;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>Treino de freio: copiar uma curva de pressão (pico, sustentação e soltura gradual).</summary>
public sealed class BrakeMode : GameMode
{
    public override string Key => "brake";
    public override string Title => "Treino de freio";
    public override string Hint => "Copie a curva âmbar com o pedal de freio";
    public override string KeyboardHint => "Segure S ou ↓ para frear (soltar alivia)";
    public override Color Accent => Theme.Magenta;

    readonly ScoreTracker sc = new();
    readonly List<(float t, float v)> hist = new();
    float target, brake;

    static float TargetAt(float t, GameContext c)
    {
        if (t < 0f) return 0f;
        float sp = c.Speed;
        float period = 3.4f / sp;
        int cycle = (int)(t / period);
        float u = t - cycle * period;
        float[] peaks = { 0.9f, 0.7f, 1.0f, 0.6f, 0.8f };
        float[] rels = { 1.3f, 0.9f, 1.6f, 1.0f, 1.2f };
        float peak = peaks[cycle % 5];
        float rel = rels[cycle % 5] / sp;
        const float up = 0.15f;
        float hold = 0.3f / sp;
        if (u < up) return peak * u / up;
        if (u < up + hold) return peak;
        if (u < up + hold + rel) return peak * (1f - (u - up - hold) / rel);
        return 0f;
    }

    public override void Update(float dt, GameContext c)
    {
        T += dt;
        brake = c.In.Brake;
        target = TargetAt(T, c);
        hist.Add((T, brake));
        while (hist.Count > 0 && hist[0].t < T - 1.3f) hist.RemoveAt(0);

        c.Ffb.Center(25);
        c.Ffb.Leds(target); // os LEDs mostram a pressão-alvo
        if (T < 0f) return;

        float err = MathF.Abs(brake - target) * 100f;
        bool active = target > 0.01f || brake > 0.05f;
        if (active) sc.Tick(err <= c.S.BrakeTolerance, err, dt);
        MultSounds(c, sc.Mult);
        // vibra quando a pressão está muito fora da curva
        c.Ffb.Rumble(active && err > c.S.BrakeTolerance * 2f, 25);
        if (T >= c.S.Duration) Finished = true;
    }

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float left = a.X + 46f;
        float right = a.X + a.Width - 10f;
        float top = a.Y + 30f;
        float bottom = a.Y + a.Height - 46f;
        float nowX = left + (right - left) * 0.25f;
        float pxPerSec = (right - nowX) / 3f;
        float Y(float v) => bottom - v * (bottom - top);
        float X(float tau) => MathF.Max(left, nowX + (tau - T) * pxPerSec);

        for (int i = 0; i <= 4; i++)
        {
            float v = i / 4f;
            Raylib.DrawLineEx(new Vector2(left, Y(v)), new Vector2(right, Y(v)), i == 0 ? 1.5f : 1f, i == 0 ? Theme.Border2 : Theme.Grid);
            Ui.TextRight((i * 25).ToString(), left - 8, Y(v) - 8, 14, Theme.Muted);
        }
        Ui.DashedV(nowX, top - 14, bottom + 8, Raylib.ColorAlpha(Theme.Cyan, 0.35f));
        Ui.Text("AGORA", nowX + 8, top - 22, 13, Raylib.ColorAlpha(Theme.Cyan, 0.75f), true);

        var tgt = new List<Vector2>();
        for (int k = 0; k <= 100; k++)
        {
            float tau = (T - 1.2f) + 4.2f * k / 100f;
            tgt.Add(new Vector2(X(tau), Y(TargetAt(tau, c))));
        }
        float band = c.S.BrakeTolerance / 100f * (bottom - top) * 2f;
        Ui.Polyline(tgt, band, Theme.AmberBand, true);
        Ui.Polyline(tgt, 4f, Theme.Amber, true);

        if (hist.Count > 1)
        {
            var trace = hist.Select(h => new Vector2(X(h.t), Y(h.v))).ToList();
            Ui.Polyline(trace, 3.5f, Theme.Cyan, true);
        }

        bool ok = T >= 0f && MathF.Abs(brake - target) * 100f <= c.S.BrakeTolerance;
        var p = new Vector2(nowX, Y(brake));
        Raylib.DrawCircleV(p, 9f, Theme.Bg);
        Ui.Ring(p, 10f, 4f, ok ? Theme.Cyan : Theme.Text);

        float ly = bottom + 18;
        Raylib.DrawRectangleRec(new Rectangle(left, ly + 7, 22, 4), Theme.Amber);
        Ui.Text("Curva ideal", left + 30, ly, 15, Theme.Soft);
        Raylib.DrawRectangleRec(new Rectangle(left + 150, ly + 7, 22, 4), Theme.Cyan);
        Ui.Text("Seu freio", left + 180, ly, 15, Theme.Soft);
    }

    public override float DrawAside(Rectangle area, GameContext c)
    {
        var r = new Rectangle(area.X, area.Y, area.Width, 200);
        Ui.Panel(r, radius: 10);
        var gauge = new Rectangle(r.X + 18, r.Y + 16, 36, 168);
        Ui.RoundRect(gauge, 4, Theme.Grid);
        float h = gauge.Height * brake;
        Raylib.DrawRectangleRec(new Rectangle(gauge.X, gauge.Y + gauge.Height - h, gauge.Width, h), Theme.Cyan);
        float ty = gauge.Y + gauge.Height - gauge.Height * target;
        Raylib.DrawRectangleRec(new Rectangle(gauge.X - 5, ty - 1.5f, gauge.Width + 10, 3), Theme.Amber);
        Ui.Text("PRESSÃO", r.X + 74, r.Y + 20, 13, Theme.Muted, true);
        Ui.Text(Fmt.Pct(brake), r.X + 74, r.Y + 44, 40, Theme.Cyan, true);
        Ui.Text("Alvo " + Fmt.Pct(target), r.X + 74, r.Y + 150, 17, Theme.Amber, true);
        return r.Height;
    }

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(sc.Score), Theme.Text),
        new HudItem("Multiplicador", "x" + sc.Mult, Theme.Amber),
        new HudItem("Precisão", (int)sc.Accuracy + "%", Theme.Cyan),
        new HudItem("Tempo", TimeLeft(c), Theme.Text),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c) => new[]
    {
        new HudItem("Freio", Fmt.Pct(brake), Theme.Cyan),
        new HudItem("Alvo", Fmt.Pct(target), Theme.Amber),
        new HudItem("Sequência", Fmt.F1(sc.Streak) + "s", Theme.Text),
    };

    public override GameResult Result(GameContext c) => new(Key, Title, Accent, (int)MathF.Round(sc.Score),
        StarRating.FromAccuracy(sc.Accuracy), new[]
        {
            new HudItem("Precisão", (int)MathF.Round(sc.Accuracy) + "%", Theme.Text),
            new HudItem("Melhor sequência", Fmt.F1(sc.BestStreak) + "s", Theme.Text),
            new HudItem("Erro médio", Fmt.F1(sc.AvgErr) + "%", Theme.Text),
        });
}
