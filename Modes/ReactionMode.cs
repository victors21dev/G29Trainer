using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>Reflexo de largada: 5 luzes estilo F1, acelerar quando apagarem. 5 rodadas.</summary>
public sealed class ReactionMode : GameMode
{
    enum Phase { Gap, Lights, Hold, Go }
    /// <summary>Como terminou a última rodada (mostrado entre as rodadas).</summary>
    enum Outcome { Ready, Time, Jumped, Slow }

    public override string Key => "react";
    public override string Title => "Reflexo de largada";
    public override string Hint => "Acelere quando as luzes apagarem";
    public override string KeyboardHint => "Segure W ou ↑ para acelerar";
    public override Color Accent => Theme.Orange;
    public override bool HasCountdown => false;

    const int Rounds = 5;
    readonly Random rng = new();
    readonly List<int?> log = new(); // null = queimou, 1500 = lento
    Phase phase = Phase.Gap;
    float pt = 0.6f, hold = 1f, score, thr;
    int round, falses, lit;
    Outcome outcome = Outcome.Ready;
    int lastMs;

    public override void Update(float dt, GameContext c)
    {
        T += dt;
        pt += dt;
        thr = c.In.Throttle;

        switch (phase)
        {
            case Phase.Lights:
                if (thr > 0.3f) Fail(c);
                else if (pt >= 3f) { phase = Phase.Hold; pt = 0f; hold = 0.4f + (float)rng.NextDouble() * 2f; }
                break;
            case Phase.Hold:
                if (thr > 0.3f) Fail(c);
                else if (pt >= hold) { phase = Phase.Go; pt = 0f; }
                break;
            case Phase.Go:
                if (thr >= 0.8f)
                {
                    int ms = (int)MathF.Round(pt * 1000f);
                    log.Add(ms);
                    lastMs = ms;
                    outcome = Outcome.Time;
                    score += Math.Max(0, 1200 - ms);
                    c.Audio.Play(ms < 250 ? Sfx.Perfect : Sfx.Hit);
                    phase = Phase.Gap; pt = 0f;
                }
                else if (pt > 1.5f) { log.Add(1500); outcome = Outcome.Slow; phase = Phase.Gap; pt = 0f; c.Audio.Play(Sfx.Miss); }
                break;
            case Phase.Gap:
                if (pt > 1.4f && thr < 0.1f)
                {
                    if (round >= Rounds) Finished = true;
                    else { round++; phase = Phase.Lights; pt = 0f; }
                }
                break;
        }

        int prevLit = lit;
        lit = phase switch
        {
            Phase.Lights => Math.Min(5, (int)(pt / 0.6f) + 1),
            Phase.Hold => 5,
            _ => 0
        };
        // um bipe grave por luz acesa; quando apagam, silêncio (a largada é no olho)
        if (lit > prevLit) c.Audio.Play(Sfx.Light, pitch: 1f + 0.04f * lit);
        c.Ffb.Center(35);
        c.Ffb.Leds(lit / 5f); // os LEDs do G29 viram o semáforo
    }

    void Fail(GameContext c)
    {
        falses++;
        log.Add(null);
        outcome = Outcome.Jumped;
        score = MathF.Max(0f, score - 200f);
        phase = Phase.Gap; pt = 0f;
        c.Ffb.Bump(45);
        c.Audio.Play(Sfx.Error);
    }

    IEnumerable<int> Valid => log.Where(v => v.HasValue && v.Value < 1500).Select(v => v!.Value);

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float cx = a.X + a.Width / 2f;
        const float podW = 78f, gap = 16f;
        float totalW = 5 * podW + 4 * gap;
        var frame = new Rectangle(cx - totalW / 2f - 22, a.Y + 70, totalW + 44, 196);
        Ui.Panel(frame, new Color(13, 14, 22, 255), Theme.Border, 14);
        for (int i = 0; i < 5; i++)
        {
            var pod = new Rectangle(cx - totalW / 2f + i * (podW + gap), frame.Y + 18, podW, 160);
            Ui.RoundRect(pod, 10, new Color(5, 6, 8, 255));
            var top = new Vector2(pod.X + podW / 2f, pod.Y + 42);
            var bot = new Vector2(pod.X + podW / 2f, pod.Y + 118);
            Raylib.DrawCircleV(top, 28, new Color(16, 18, 25, 255));
            bool on = i < lit;
            if (on) Raylib.DrawCircleV(bot, 38, Raylib.ColorAlpha(Theme.Red, 0.25f));
            Raylib.DrawCircleV(bot, 28, on ? Theme.Red : Theme.RedOff);
        }

        string text;
        Color col;
        string sub;
        if (phase is Phase.Lights or Phase.Hold) { text = "AGUARDE"; col = Theme.Muted; sub = "Pé fora do acelerador até as luzes apagarem"; }
        else if (phase == Phase.Go) { text = "VAI!"; col = Theme.Cyan; sub = "Acelere!"; }
        else
        {
            (text, col) = outcome switch
            {
                Outcome.Ready => ("PREPARE-SE", Theme.Amber),
                Outcome.Jumped => ("QUEIMOU!", Theme.Orange),
                Outcome.Slow => ("LENTO", Theme.Cyan),
                _ => (lastMs + " MS", Theme.Cyan),
            };
            sub = round >= Rounds ? "Solte o acelerador para ver o resultado" : "Solte o acelerador para a próxima rodada";
        }
        Ui.PixelCentered(text, cx, frame.Y + frame.Height + 50, 40, col, glow: true);
        Ui.TextCentered(sub, cx, frame.Y + frame.Height + 112, 18, Theme.Soft);

        // histórico das rodadas
        float bx = cx - (Rounds * 96f + (Rounds - 1) * 10f) / 2f;
        for (int i = 0; i < Rounds; i++)
        {
            var b = new Rectangle(bx + i * 106f, a.Y + a.Height - 70, 96, 46);
            Ui.Panel(b, Theme.PanelDark, Theme.Border, 8);
            string v = i < log.Count ? (log[i] is int ms ? (ms >= 1500 ? "lento" : ms + " ms") : "queimou") : "-";
            Color vc = i < log.Count && log[i] == null ? Theme.Orange : Theme.Text;
            Ui.TextCentered(v, b.X + b.Width / 2f, b.Y + 13, 17, vc, true);
        }
    }

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(score), Theme.Text),
        new HudItem("Rodada", Math.Max(1, round) + "/" + Rounds, Theme.Amber),
        new HudItem("Melhor", Valid.Any() ? Valid.Min() + " ms" : "-", Theme.Cyan),
        new HudItem("Queimadas", falses.ToString(), Theme.Orange),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c)
    {
        string last = log.Count == 0 ? "-" : log[^1] is int ms ? ms + " ms" : "queimou";
        return new[]
        {
            new HudItem("Última", last, Theme.Cyan),
            new HudItem("Acelerador", Fmt.Pct(thr), Theme.Text),
            new HudItem("Meta", "< 250 ms", Theme.Amber),
        };
    }

    public override GameResult Result(GameContext c)
    {
        var v = Valid.ToList();
        float avg = v.Count > 0 ? (float)v.Average() : 0f;
        int stars = v.Count == 0 ? 0 : avg < 250 ? 3 : avg < 350 ? 2 : avg < 500 ? 1 : 0;
        if (falses > 1) stars = Math.Max(0, stars - 1);
        return new GameResult(Key, Title, Accent, (int)MathF.Round(score), stars, new[]
        {
            new HudItem("Média", v.Count > 0 ? (int)MathF.Round(avg) + " ms" : "-", Theme.Text),
            new HudItem("Melhor", v.Count > 0 ? v.Min() + " ms" : "-", Theme.Text),
            new HudItem("Queimadas", falses.ToString(), Theme.Text),
        });
    }
}
