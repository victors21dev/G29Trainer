using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>Ritmo no volante: notas descem em ângulos-alvo; segure o volante na posição até a nota passar.</summary>
public sealed class RhythmMode : GameMode
{
    enum Judgement { None, Perfect, Good, Ok, Miss }

    static string Label(Judgement j) => j switch
    {
        Judgement.Perfect => "PERFEITO",
        Judgement.Good => "BOM",
        Judgement.Ok => "OK",
        Judgement.Miss => "ERROU",
        _ => ""
    };

    sealed class Note
    {
        public float Time, Dur, Angle, Held;
        public bool Judged;
    }

    public override string Key => "rhythm";
    public override string Title => "Ritmo no volante";
    public override string Hint => "Segure o volante no ângulo de cada nota";
    public override string KeyboardHint => "A / D ou ← → giram o volante";
    public override Color Accent => Theme.Violet;
    public override bool ShowsGuideForce => true;

    static readonly float[] Angles = { -120, -90, -60, -30, 0, 30, 60, 90, 120 };
    List<Note>? notes;
    float wheel, target, score, fracSum, judgeAt = -9f;
    int combo, maxCombo, judged, perfect, good, ok, miss;
    Judgement judge = Judgement.None;

    List<Note> Generate(GameContext c)
    {
        float sp = c.Speed;
        float sc = MathF.Min(c.Half, 180f) / 180f;
        var rnd = new Random(1337); // mesma "música" sempre, para comparar recordes
        var list = new List<Note>();
        float time = 0.6f;
        int prev = -1;
        while (time < c.S.Duration)
        {
            float dur = (0.45f + (float)rnd.NextDouble() * 0.9f) / sp;
            int i = rnd.Next(Angles.Length);
            if (i == prev) i = (i + 3) % Angles.Length;
            prev = i;
            list.Add(new Note { Time = time, Dur = dur, Angle = Angles[i] * sc });
            time += dur + (0.45f + (float)rnd.NextDouble() * 0.5f) / sp;
        }
        return list;
    }

    public override void Update(float dt, GameContext c)
    {
        notes ??= Generate(c);
        T += dt;
        wheel = c.In.WheelDeg;
        float tol = c.S.ToleranceDeg;
        Note? active = null;

        foreach (Note n in notes)
        {
            if (n.Judged) continue;
            if (T >= n.Time && T <= n.Time + n.Dur)
            {
                active = n;
                if (MathF.Abs(wheel - n.Angle) <= tol) n.Held += dt;
            }
            else if (T > n.Time + n.Dur)
            {
                n.Judged = true;
                float f = MathF.Min(1f, n.Held / n.Dur);
                if (f >= 0.9f) { judge = Judgement.Perfect; perfect++; }
                else if (f >= 0.6f) { judge = Judgement.Good; good++; }
                else if (f >= 0.3f) { judge = Judgement.Ok; ok++; }
                else { judge = Judgement.Miss; miss++; c.Ffb.Bump(n.Angle > wheel ? 40 : -40); }
                c.Audio.Play(judge switch
                {
                    Judgement.Perfect => Sfx.Perfect,
                    Judgement.Good => Sfx.Good,
                    Judgement.Ok => Sfx.Hit,
                    _ => Sfx.Miss,
                });
                combo = f >= 0.6f ? combo + 1 : 0;
                if (combo > 0 && combo % 8 == 0) c.Audio.Play(Sfx.Combo);
                maxCombo = Math.Max(maxCombo, combo);
                score += MathF.Round(f * 300f * (1 + Math.Min(3, combo / 4)));
                judged++;
                fracSum += f;
                judgeAt = T;
            }
        }

        target = active?.Angle ?? notes.FirstOrDefault(n => !n.Judged && n.Time > T)?.Angle ?? 0f;
        if (T < 0f) c.Ffb.Center(25);
        else c.Ffb.Guide(target, wheel, c.S.FfbGain * 0.7f);
        c.Ffb.Leds(MathF.Min(1f, combo / 12f));

        Note last = notes[^1];
        if (T > last.Time + last.Dur + 0.6f) Finished = true;
    }

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        if (notes == null) return;
        float cx = a.X + a.Width / 2f;
        float span = a.Width / 2f - 50f;
        float hitY = a.Y + a.Height * 0.84f;
        float topY = a.Y + 10f;
        float bottom = a.Y + a.Height - 28f;
        float k = (hitY - topY) / 2.5f;
        float tol = c.S.ToleranceDeg;
        float X(float deg) => cx + Math.Clamp(deg / c.Half, -1.1f, 1.1f) * span;
        float sc = MathF.Min(c.Half, 180f) / 180f;

        foreach (float ang in Angles)
            Raylib.DrawLineEx(new Vector2(X(ang * sc), a.Y), new Vector2(X(ang * sc), bottom), 1f, Theme.Grid);
        Raylib.DrawRectangleRec(new Rectangle(a.X, hitY - 6, a.Width, 12), Raylib.ColorAlpha(Theme.Cyan, 0.07f));
        Raylib.DrawLineEx(new Vector2(a.X, hitY), new Vector2(a.X + a.Width, hitY), 2f, Raylib.ColorAlpha(Theme.Cyan, 0.5f));

        float w = MathF.Max(40f, tol / c.Half * span * 2f);
        foreach (Note n in notes)
        {
            if (n.Time + n.Dur < T - 0.4f || n.Time > T + 2.7f) continue;
            bool on = !n.Judged && T >= n.Time && T <= n.Time + n.Dur;
            bool hit = on && MathF.Abs(wheel - n.Angle) <= tol;
            Color col = n.Judged ? Theme.Border2 : hit ? Theme.Cyan : Theme.Violet;
            float alpha = n.Judged ? 0.25f : on ? 0.55f : 0.32f;
            var r = new Rectangle(X(n.Angle) - w / 2f, hitY - (n.Time + n.Dur - T) * k, w, n.Dur * k);
            Ui.RoundRect(r, 6, Raylib.ColorAlpha(col, alpha));
            Ui.RoundRectLines(r, 6, 2f, col);
        }

        bool okNow = T >= 0f && MathF.Abs(wheel - target) <= tol;
        Color cc = okNow ? Theme.Cyan : Theme.Text;
        var p = new Vector2(X(wheel), hitY);
        Ui.Ring(p, 17f, 4f, cc);
        Raylib.DrawCircleV(p, 5f, cc);

        float fade = MathF.Max(0f, 1f - (T - judgeAt) / 0.7f);
        if (fade > 0f && judge != Judgement.None)
        {
            Color jc = judge switch { Judgement.Perfect => Theme.Cyan, Judgement.Miss => Theme.Orange, _ => Theme.Amber };
            Ui.PixelCentered(Label(judge), cx, a.Y + a.Height * 0.38f, 34, Raylib.ColorAlpha(jc, fade), glow: true);
        }

        Ui.Text("-" + c.Half + "°", cx - span - 16, bottom + 6, 14, Theme.Muted);
        Ui.TextCentered("0°", cx, bottom + 6, 14, Theme.Muted);
        Ui.TextRight("+" + c.Half + "°", cx + span + 16, bottom + 6, 14, Theme.Muted);
    }

    float Accuracy => judged > 0 ? fracSum / judged * 100f : 0f;

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(score), Theme.Text),
        new HudItem("Combo", combo.ToString(), Theme.Violet),
        new HudItem("Precisão", (int)Accuracy + "%", Theme.Cyan),
        new HudItem("Tempo", TimeLeft(c), Theme.Text),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c) => new[]
    {
        new HudItem("Perfeitos", perfect.ToString(), Theme.Cyan),
        new HudItem("Bons", (good + ok).ToString(), Theme.Text),
        new HudItem("Errou", miss.ToString(), Theme.Orange),
    };

    public override GameResult Result(GameContext c) => new(Key, Title, Accent, (int)score,
        StarRating.FromAccuracy(Accuracy), new[]
        {
            new HudItem("Perfeitos", perfect + " / " + judged, Theme.Text),
            new HudItem("Maior combo", maxCombo.ToString(), Theme.Text),
            new HudItem("Precisão", (int)MathF.Round(Accuracy) + "%", Theme.Text),
        });
}
