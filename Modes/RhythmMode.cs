using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Ritmo no volante, com música: as notas caem nas batidas da trilha (MusicSynth). Três tipos:
/// segurar (fique no ângulo até a nota passar), deslizar (acompanhe o alvo de um ângulo a outro)
/// e toque (curtinha, no tempo). O volante dá um tranco leve no primeiro tempo de cada compasso.
/// </summary>
public sealed class RhythmMode : GameMode
{
    public const string ModeKey = "rhythm";
    /// <summary>Recorde da versão com música. O "rhythm" antigo fica guardado, sem uso.</summary>
    public const string RecordId = "rhythm-v2";
    const int SongSeed = 1337; // mesma "música" sempre, para comparar recordes

    public enum NoteKind { Hold, Slide, Tap }
    enum Judgement { None, Perfect, Good, Ok, Miss }

    static string Label(Judgement j) => j switch
    {
        Judgement.Perfect => "PERFEITO",
        Judgement.Good => "BOM",
        Judgement.Ok => "OK",
        Judgement.Miss => "ERROU",
        _ => ""
    };

    internal sealed class Note
    {
        public NoteKind Kind;
        public float Time, Dur, Angle, Angle2, Held;
        public bool Judged;

        /// <summary>Ângulo-alvo no instante t (deslizar: vai de Angle a Angle2 suavemente).</summary>
        public float AngleAt(float t)
        {
            if (Kind != NoteKind.Slide) return Angle;
            float u = Math.Clamp((t - Time) / Dur, 0f, 1f);
            u = u * u * (3f - 2f * u);
            return Angle + (Angle2 - Angle) * u;
        }
    }

    public override string Key => ModeKey;
    public override string Title => "Ritmo no volante";
    public override string Hint => "Siga as notas no ritmo da música";
    public override string KeyboardHint => "A / D ou ← → giram o volante";
    public override Color Accent => Theme.Violet;
    public override bool ShowsGuideForce => true;

    static readonly float[] Angles = { -120, -90, -60, -30, 0, 30, 60, 90, 120 };
    readonly int seed;
    List<Note>? notes;
    float bpm;
    float wheel, target, score, fracSum, judgeAt = -9f;
    int combo, maxCombo, judged, perfect, good, ok, miss, lastBar = -1;
    Judgement judge = Judgement.None;

    public RhythmMode(int? seed = null) => this.seed = seed ?? SongSeed;

    /// <summary>Andamento por dificuldade.</summary>
    internal static float BpmFor(Difficulty d) => d switch { Difficulty.Facil => 100f, Difficulty.Dificil => 140f, _ => 120f };

    /// <summary>Intervalo entre notas, em tempos, por dificuldade (o difícil usa colcheias).</summary>
    static float[] GapsFor(Difficulty d) => d switch
    {
        Difficulty.Facil => new[] { 2f, 2f, 3f },
        Difficulty.Dificil => new[] { 0.5f, 1f, 1f },
        _ => new[] { 1f, 1f, 2f },
    };

    /// <summary>Notas em cima da grade de tempos da música, do tempo 2 até o fim da partida.</summary>
    internal static List<Note> Generate(Settings s, float halfRange, int seed)
    {
        float bpm = BpmFor(s.Difficulty);
        float spb = 60f / bpm;
        float sc = MathF.Min(halfRange, 180f) / 180f;
        float[] gaps = GapsFor(s.Difficulty);
        var rnd = new Random(seed);
        var list = new List<Note>();
        float beat = 2f;
        int prev = -1;
        while ((beat + 2f) * spb < s.Duration)
        {
            int i = rnd.Next(Angles.Length);
            if (i == prev) i = (i + 3) % Angles.Length;
            prev = i;
            double roll = rnd.NextDouble();
            Note n;
            if (roll < 0.2) // toque: meio tempo
                n = new Note { Kind = NoteKind.Tap, Dur = 0.5f * spb };
            else if (roll < 0.45) // deslizar: dois tempos até outro ângulo
            {
                int j = (i + 2 + rnd.Next(4)) % Angles.Length;
                n = new Note { Kind = NoteKind.Slide, Dur = 2f * spb, Angle2 = Angles[j] * sc };
                prev = j;
            }
            else // segurar: 1 ou 2 tempos
                n = new Note { Kind = NoteKind.Hold, Dur = (1 + rnd.Next(2)) * spb };
            n.Time = beat * spb;
            n.Angle = Angles[i] * sc;
            list.Add(n);
            float durBeats = n.Dur / spb;
            beat += MathF.Max(1f, MathF.Ceiling(durBeats)) + gaps[rnd.Next(gaps.Length)];
        }
        return list;
    }

    public override void Update(float dt, GameContext c)
    {
        if (notes == null)
        {
            notes = Generate(c.S, c.Half, seed);
            bpm = BpmFor(c.S.Difficulty);
        }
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
                if (MathF.Abs(wheel - n.AngleAt(T)) <= tol) n.Held += dt;
            }
            else if (T > n.Time + n.Dur)
            {
                n.Judged = true;
                float f = MathF.Min(1f, n.Held / n.Dur);
                if (f >= 0.9f) { judge = Judgement.Perfect; perfect++; }
                else if (f >= 0.6f) { judge = Judgement.Good; good++; }
                else if (f >= 0.3f) { judge = Judgement.Ok; ok++; }
                else { judge = Judgement.Miss; miss++; c.Ffb.Bump(n.AngleAt(T) > wheel ? 40 : -40); }
                c.Audio.Play(judge switch
                {
                    Judgement.Perfect => Sfx.Perfect,
                    Judgement.Good => Sfx.Good,
                    Judgement.Ok => Sfx.Hit,
                    _ => Sfx.Miss,
                }, volume: 0.6f); // por cima da música, mais baixo
                combo = f >= 0.6f ? combo + 1 : 0;
                if (combo > 0 && combo % 8 == 0) c.Audio.Play(Sfx.Combo, volume: 0.6f);
                maxCombo = Math.Max(maxCombo, combo);
                score += MathF.Round(f * 300f * (1 + Math.Min(3, combo / 4)));
                judged++;
                fracSum += f;
                judgeAt = T;
            }
        }

        Note? next = notes.FirstOrDefault(n => !n.Judged && n.Time > T);
        target = active?.AngleAt(T) ?? next?.Angle ?? 0f;
        if (T < 0f) c.Ffb.Center(25);
        else
        {
            c.Ffb.Guide(target, wheel, c.S.FfbGain * 0.7f);
            c.Audio.Music(T, bpm);
            // tranco leve no primeiro tempo de cada compasso, alternando o lado
            int bar = (int)(T * bpm / 60f) / 4;
            if (bar != lastBar)
            {
                if (lastBar >= 0) c.Ffb.Bump(bar % 2 == 0 ? 8 : -8);
                lastBar = bar;
            }
        }
        c.Ffb.Leds(MathF.Min(1f, combo / 12f));

        Note last = notes[^1];
        if (T > last.Time + last.Dur + 0.6f) Finished = true;
    }

    // ---------- Leitura para os testes ----------
    internal IReadOnlyList<Note>? Notes => notes;
    internal float Target => target;
    internal float Bpm => bpm;
    internal int Perfects => perfect;
    internal int Misses => miss;
    internal float AccuracyPct => Accuracy;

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
        float Y(float t) => hitY - (t - T) * k;
        float sc = MathF.Min(c.Half, 180f) / 180f;

        // grade das batidas (mais forte no começo do compasso) descendo junto com as notas
        float spb = 60f / bpm;
        for (int b = (int)MathF.Floor(MathF.Max(0f, T - 0.4f) / spb); b * spb < T + 2.7f; b++)
        {
            float y = Y(b * spb);
            if (y < a.Y || y > bottom) continue;
            bool barLine = b % 4 == 0;
            Raylib.DrawLineEx(new Vector2(a.X, y), new Vector2(a.X + a.Width, y), barLine ? 1.5f : 1f,
                barLine ? Raylib.ColorAlpha(Theme.Violet, 0.35f) : Theme.Grid);
        }

        foreach (float ang in Angles)
            Raylib.DrawLineEx(new Vector2(X(ang * sc), a.Y), new Vector2(X(ang * sc), bottom), 1f, Raylib.ColorAlpha(Theme.Grid, 0.6f));
        // a linha de acerto pulsa no tempo
        float pulse = T >= 0f ? 1f - (T % spb) / spb : 0f;
        Raylib.DrawRectangleRec(new Rectangle(a.X, hitY - 6, a.Width, 12), Raylib.ColorAlpha(Theme.Cyan, 0.05f + 0.12f * pulse * pulse));
        Raylib.DrawLineEx(new Vector2(a.X, hitY), new Vector2(a.X + a.Width, hitY), 2f, Raylib.ColorAlpha(Theme.Cyan, 0.5f));

        float w = MathF.Max(40f, tol / c.Half * span * 2f);
        foreach (Note n in notes)
        {
            if (n.Time + n.Dur < T - 0.4f || n.Time > T + 2.7f) continue;
            bool on = !n.Judged && T >= n.Time && T <= n.Time + n.Dur;
            bool hit = on && MathF.Abs(wheel - n.AngleAt(T)) <= tol;
            Color col = n.Judged ? Theme.Border2 : hit ? Theme.Cyan : n.Kind == NoteKind.Tap ? Theme.Amber : Theme.Violet;
            float alpha = n.Judged ? 0.25f : on ? 0.55f : 0.32f;

            if (n.Kind == NoteKind.Slide)
            {
                // faixa que anda de um ângulo a outro
                var pts = new List<Vector2>();
                for (int s = 0; s <= 16; s++)
                {
                    float t = n.Time + n.Dur * s / 16f;
                    pts.Add(new Vector2(X(n.AngleAt(t)), Y(t)));
                }
                Ui.Polyline(pts, w, Raylib.ColorAlpha(col, alpha), true);
                Ui.Polyline(pts, 3f, col, true);
            }
            else
            {
                var r = new Rectangle(X(n.Angle) - w / 2f, Y(n.Time + n.Dur), w, n.Dur * k);
                Ui.RoundRect(r, 6, Raylib.ColorAlpha(col, alpha));
                Ui.RoundRectLines(r, 6, n.Kind == NoteKind.Tap ? 3f : 2f, col);
            }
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

        Ui.Text((int)bpm + " BPM", a.X + 14, a.Y + 12, 14, Theme.Muted, true);
        Ui.Text("SEGURAR", a.X + 14, a.Y + 34, 12, Theme.Violet, true);
        Ui.Text("DESLIZAR", a.X + 84, a.Y + 34, 12, Theme.Violet, true);
        Ui.Text("TOQUE", a.X + 160, a.Y + 34, 12, Theme.Amber, true);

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

    public override GameResult Result(GameContext c) => new(RecordId, Title, Accent, (int)score,
        StarRating.FromAccuracy(Accuracy), new[]
        {
            new HudItem("Perfeitos", perfect + " / " + judged, Theme.Text),
            new HudItem("Maior combo", maxCombo.ToString(), Theme.Text),
            new HudItem("Precisão", (int)MathF.Round(Accuracy) + "%", Theme.Text),
        });
}
