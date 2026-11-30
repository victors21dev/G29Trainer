using System.Numerics;
using Raylib_cs;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>Siga a linha: manter o volante sobre uma curva que desce pela tela.</summary>
public sealed class LineMode : GameMode
{
    public override string Key => "line";
    public override string Title => "Siga a linha";
    public override string Hint => "Mantenha o cursor ciano dentro da faixa âmbar";
    public override string KeyboardHint => "A / D ou ← → giram o volante";
    public override Color Accent => Theme.Amber;
    public override bool ShowsGuideForce => true;

    readonly ScoreTracker sc = new();
    float target, wheel;

    static float TargetAt(float t, GameContext c)
    {
        float a = MathF.Min(c.Half, 180f) * 0.75f;
        float x = MathF.Max(t, 0f) * c.Speed;
        return a * (0.55f * MathF.Sin(0.9f * x) + 0.3f * MathF.Sin(2.1f * x + 1f) + 0.15f * MathF.Sin(3.7f * x + 2f)
                    - 0.3f * MathF.Sin(1f) - 0.15f * MathF.Sin(2f));
    }

    public override void Update(float dt, GameContext c)
    {
        T += dt;
        wheel = c.In.WheelDeg;
        target = TargetAt(T, c);
        if (T < 0f) { c.Ffb.Center(25); return; }

        float err = MathF.Abs(wheel - target);
        sc.Tick(err <= c.S.ToleranceDeg, err, dt);
        MultSounds(c, sc.Mult);
        c.Ffb.Guide(target, wheel, c.S.FfbGain);
        c.Ffb.Leds(MathF.Min(1f, sc.Streak / 8f));
        if (T >= c.S.Duration) Finished = true;
    }

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float cx = a.X + a.Width / 2f;
        float span = a.Width / 2f - 50f;
        float hitY = a.Y + a.Height * 0.84f;
        float topY = a.Y + 10f;
        float bottom = a.Y + a.Height - 28f;
        float X(float deg) => cx + Math.Clamp(deg / c.Half, -1.1f, 1.1f) * span;

        Raylib.DrawLineEx(new Vector2(cx, a.Y), new Vector2(cx, bottom), 2f, Theme.Grid);
        Raylib.DrawLineEx(new Vector2(cx - span, a.Y), new Vector2(cx - span, bottom), 1f, Theme.Grid);
        Raylib.DrawLineEx(new Vector2(cx + span, a.Y), new Vector2(cx + span, bottom), 1f, Theme.Grid);
        Ui.DashedH(a.X, a.X + a.Width, hitY, Raylib.ColorAlpha(Theme.Cyan, 0.3f));

        var future = new List<Vector2>();
        float t0 = MathF.Max(0f, T), t1 = T + 3f;
        for (int k = 0; k <= 60; k++)
        {
            float tau = t0 + (t1 - t0) * k / 60f;
            future.Add(new Vector2(X(TargetAt(tau, c)), hitY - (tau - T) / 3f * (hitY - topY)));
        }
        float band = c.S.ToleranceDeg / c.Half * span * 2f;
        Ui.Polyline(future, band, Theme.AmberBand, true);
        Ui.Polyline(future, 4f, Theme.Amber, true);

        if (T > 0.05f)
        {
            var past = new List<Vector2>();
            float p0 = MathF.Max(0f, T - 0.6f);
            for (int k = 0; k <= 12; k++)
            {
                float tau = p0 + (T - p0) * k / 12f;
                past.Add(new Vector2(X(TargetAt(tau, c)), hitY + (T - tau) / 0.6f * (bottom - hitY)));
            }
            Ui.Polyline(past, 3f, Raylib.ColorAlpha(Theme.Amber, 0.35f), false);
        }

        bool ok = T >= 0f && MathF.Abs(wheel - target) <= c.S.ToleranceDeg;
        Color cc = ok ? Theme.Cyan : Theme.Text;
        var p = new Vector2(X(wheel), hitY);
        Ui.Ring(p, 17f, 4f, cc);
        Raylib.DrawCircleV(p, 5f, cc);

        Ui.Text("-" + c.Half + "°", cx - span - 16, bottom + 6, 14, Theme.Muted);
        Ui.TextCentered("0°", cx, bottom + 6, 14, Theme.Muted);
        Ui.TextRight("+" + c.Half + "°", cx + span + 16, bottom + 6, 14, Theme.Muted);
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
        new HudItem("Volante", Fmt.Deg(wheel), Theme.Cyan),
        new HudItem("Alvo", Fmt.Deg(target), Theme.Amber),
        new HudItem("Sequência", Fmt.F1(sc.Streak) + "s", Theme.Text),
    };

    public override GameResult Result(GameContext c) => new(Key, Title, Accent, (int)MathF.Round(sc.Score),
        StarRating.FromAccuracy(sc.Accuracy), new[]
        {
            new HudItem("Precisão", (int)MathF.Round(sc.Accuracy) + "%", Theme.Text),
            new HudItem("Melhor sequência", Fmt.F1(sc.BestStreak) + "s", Theme.Text),
            new HudItem("Erro médio", Fmt.F1(sc.AvgErr) + "°", Theme.Text),
        });
}
