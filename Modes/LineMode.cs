using System.Numerics;
using Raylib_cs;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Siga a linha: um traçado de pista (retas, curvas longas, grampos, chicanes e S) desce pela tela e
/// o volante precisa acompanhar. Duas notas: precisão (dentro da faixa) e suavidade (sem trancos).
/// Sair da faixa é pisar na zebra: o volante vibra e o pneu "bate". A mola-guia ajuda no fácil,
/// ajuda pouco no normal e some no difícil.
/// </summary>
public sealed class LineMode : GameMode
{
    public const string ModeKey = "line";
    /// <summary>Recorde da versão com suavidade. O "line" antigo fica guardado, sem uso.</summary>
    public const string RecordId = "line-v2";
    /// <summary>Pista fixa (como a música do ritmo): todo mundo corre a mesma, e os recordes comparam.</summary>
    const int TrackSeed = 2024;

    const float SmoothTau = 0.06f;      // filtro da velocidade do volante (tira ruído do sensor)
    const float AlphaTol = 1500f;       // °/s² de diferença aceitos na aceleração do volante...
    const float AlphaTolPerTarget = 0.5f; // ...mais metade da aceleração que a própria linha pede
    const float PreviewSeconds = 3f;

    public override string Key => ModeKey;
    public override string Title => "Siga a linha";
    public override string Hint => "Fique na faixa âmbar, sem trancos no volante";
    public override string KeyboardHint => "A / D ou ← → giram o volante";
    public override Color Accent => Theme.Amber;
    public override bool ShowsGuideForce => true;

    readonly int seed;
    readonly ScoreTracker sc = new();
    LineTrack? track;
    float target, wheel, zebra;

    // suavidade
    bool primed;
    float wPrev, tPrev, wVel, tVel, wVelPrev, tVelPrev;
    int frames, smoothFrames;
    float smoothLive = 1f, bruscoClock;

    public LineMode(int? seed = null) => this.seed = seed ?? TrackSeed;

    /// <summary>Força da mola-guia por dificuldade (1 = a do ajuste FfbGain).</summary>
    internal static float Assist(Difficulty d) => d switch
    {
        Difficulty.Facil => 1f,
        Difficulty.Dificil => 0f,
        _ => 0.45f,
    };

    static string AssistLabel(Difficulty d) => d switch
    {
        Difficulty.Facil => "FORTE",
        Difficulty.Dificil => "DESLIGADA",
        _ => "FRACA",
    };

    float TrackX(float t, GameContext c) => MathF.Max(t, 0f) * c.Speed;

    public override void Update(float dt, GameContext c)
    {
        track ??= LineTrack.Generate(MathF.Min(c.Half, 180f) * 0.75f, c.S.Duration * c.Speed, seed);
        T += dt;
        wheel = c.In.WheelDeg;
        target = track.At(TrackX(T, c));
        bruscoClock -= dt;
        if (T < 0f)
        {
            c.Ffb.Center(25);
            c.Audio.Zebra(0f);
            primed = false;
            return;
        }

        float tol = c.S.ToleranceDeg;
        float err = MathF.Abs(wheel - target);
        bool inBand = err <= tol;
        bool smooth = TrackSmoothness(dt);
        sc.Tick(inBand, err, dt);
        // movimento brusco dentro da faixa vale metade (o ScoreTracker já somou a pontuação cheia)
        if (inBand && !smooth) sc.Score -= dt * 50f * sc.Mult;
        MultSounds(c, sc.Mult);

        float assist = Assist(c.S.Difficulty);
        if (assist > 0f) c.Ffb.Guide(target, wheel, c.S.FfbGain * assist);
        else c.Ffb.Center(8); // sem ajuda: só um leve retorno ao centro, como num carro

        // zebra: vibra e "bate" mais quanto mais longe da faixa
        float over = err - tol;
        zebra = over > 0f ? Math.Clamp(0.4f + over / (tol * 2f) * 0.6f, 0f, 1f) : 0f;
        c.Ffb.Rumble(zebra > 0f, (int)MathF.Round(10f + 15f * zebra));
        c.Audio.Zebra(zebra);

        c.Ffb.Leds(MathF.Min(1f, sc.Streak / 8f));
        if (T >= c.S.Duration) Finished = true;
    }

    /// <summary>
    /// Suavidade: compara a aceleração angular do volante com a da linha. As duas velocidades passam
    /// pelo mesmo filtro, então seguir a linha certinho dá erro zero; trancos e correções bruscas não.
    /// </summary>
    bool TrackSmoothness(float dt)
    {
        if (!primed)
        {
            (wPrev, tPrev) = (wheel, target);
            wVel = tVel = wVelPrev = tVelPrev = 0f;
            primed = true;
            return true;
        }
        float k = dt / (SmoothTau + dt);
        wVel += ((wheel - wPrev) / dt - wVel) * k;
        tVel += ((target - tPrev) / dt - tVel) * k;
        float tAlpha = (tVel - tVelPrev) / dt;
        float alphaErr = MathF.Abs((wVel - wVelPrev) / dt - tAlpha);
        (wPrev, tPrev, wVelPrev, tVelPrev) = (wheel, target, wVel, tVel);

        float tol = AlphaTol + AlphaTolPerTarget * MathF.Abs(tAlpha);
        bool smooth = alphaErr <= tol;
        frames++;
        if (smooth) smoothFrames++;
        smoothLive += ((smooth ? 1f : 0f) - smoothLive) * MathF.Min(1f, dt / 1.5f); // média dos últimos ~1,5 s
        if (alphaErr > tol * 2f) bruscoClock = 0.5f;
        return smooth;
    }

    float Smoothness => frames > 0 ? smoothFrames * 100f / frames : 100f;

    // ---------- Leitura para os testes ----------
    internal float Target => target;
    internal float SmoothnessPct => Smoothness;
    internal float AccuracyPct => sc.Accuracy;
    internal float ZebraAmount => zebra;
    internal LineTrack? Track => track;

    // ---------- Desenho ----------

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        if (track == null) return;
        float cx = a.X + a.Width / 2f;
        float span = a.Width / 2f - 50f;
        float hitY = a.Y + a.Height * 0.84f;
        float topY = a.Y + 10f;
        float bottom = a.Y + a.Height - 28f;
        float X(float deg) => cx + Math.Clamp(deg / c.Half, -1.1f, 1.1f) * span;
        float YAt(float tau) => hitY - (tau - T) / PreviewSeconds * (hitY - topY);

        Raylib.DrawLineEx(new Vector2(cx, a.Y), new Vector2(cx, bottom), 2f, Theme.Grid);
        Raylib.DrawLineEx(new Vector2(cx - span, a.Y), new Vector2(cx - span, bottom), 1f, Theme.Grid);
        Raylib.DrawLineEx(new Vector2(cx + span, a.Y), new Vector2(cx + span, bottom), 1f, Theme.Grid);
        Ui.DashedH(a.X, a.X + a.Width, hitY, Raylib.ColorAlpha(Theme.Cyan, 0.3f));

        // traçado à frente
        var future = new List<Vector2>();
        float t0 = MathF.Max(0f, T), t1 = T + PreviewSeconds;
        for (int k = 0; k <= 90; k++)
        {
            float tau = t0 + (t1 - t0) * k / 90f;
            future.Add(new Vector2(X(track.At(TrackX(tau, c))), YAt(tau)));
        }
        float band = c.S.ToleranceDeg / c.Half * span * 2f;
        Ui.Polyline(future, band, Theme.AmberBand, true);
        Ui.Polyline(future, 4f, Theme.Amber, true);

        // nome de cada trecho onde ele começa
        foreach (LineTrack.Piece p in track.Pieces)
        {
            if (p.Kind == PieceKind.Reta) continue;
            float ts = p.Start / c.Speed;
            if (ts <= T || ts > t1) continue;
            float y = YAt(ts);
            Raylib.DrawLineEx(new Vector2(cx + span - 120, y), new Vector2(cx + span, y), 1f, Theme.Border2);
            Ui.TextRight(LineTrack.Name(p).ToUpperInvariant(), cx + span, y - 18, 13, Theme.Soft, true);
        }

        if (T > 0.05f)
        {
            var past = new List<Vector2>();
            float p0 = MathF.Max(0f, T - 0.6f);
            for (int k = 0; k <= 12; k++)
            {
                float tau = p0 + (T - p0) * k / 12f;
                past.Add(new Vector2(X(track.At(TrackX(tau, c))), hitY + (T - tau) / 0.6f * (bottom - hitY)));
            }
            Ui.Polyline(past, 3f, Raylib.ColorAlpha(Theme.Amber, 0.35f), false);
        }

        // zebra nas bordas da faixa quando sai dela
        if (zebra > 0f)
        {
            float tx = X(target);
            for (int i = -5; i < 5; i++)
            {
                Color sc2 = (i & 1) == 0 ? Theme.Red : Theme.Text;
                float y = hitY + i * 8f;
                Raylib.DrawRectangleRec(new Rectangle(tx - band / 2f - 10, y, 10, 8), sc2);
                Raylib.DrawRectangleRec(new Rectangle(tx + band / 2f, y, 10, 8), sc2);
            }
        }

        bool ok = T >= 0f && MathF.Abs(wheel - target) <= c.S.ToleranceDeg;
        Color cc = ok ? Theme.Cyan : Theme.Text;
        var cur = new Vector2(X(wheel), hitY);
        Ui.Ring(cur, 17f, 4f, cc);
        Raylib.DrawCircleV(cur, 5f, cc);
        if (bruscoClock > 0f) Ui.TextCentered("BRUSCO!", cur.X, hitY - 46, 18, Theme.Orange, true);

        // trecho atual e o próximo (com fundo: ficam por cima da pista)
        float x = TrackX(T, c);
        Ui.RoundRect(new Rectangle(a.X + 6, a.Y + 6, 440, 46), 6, Raylib.ColorAlpha(Theme.Bg, 0.8f));
        Ui.Text("AGORA: " + LineTrack.Name(track.PieceAt(x)).ToUpperInvariant(), a.X + 14, a.Y + 12, 14, Theme.Text, true);
        if (track.NextCorner(x) is LineTrack.Piece next)
        {
            float inSec = (next.Start - x) / c.Speed;
            Ui.Text("PRÓXIMA: " + LineTrack.Name(next).ToUpperInvariant() + " EM " + Fmt.F1(inSec) + "s",
                a.X + 14, a.Y + 32, 14, Theme.Amber, true);
        }

        Ui.Text("-" + c.Half + "°", cx - span - 16, bottom + 6, 14, Theme.Muted);
        Ui.TextCentered("0°", cx, bottom + 6, 14, Theme.Muted);
        Ui.TextRight("+" + c.Half + "°", cx + span + 16, bottom + 6, 14, Theme.Muted);
    }

    public override float DrawAside(Rectangle area, GameContext c)
    {
        var r = new Rectangle(area.X, area.Y, area.Width, 118);
        Ui.Panel(r, radius: 10);
        Ui.Text("SUAVIDADE (AGORA)", r.X + 18, r.Y + 14, 13, Theme.Muted, true);
        Color sc2 = smoothLive >= 0.85f ? Theme.Green : smoothLive >= 0.6f ? Theme.Amber : Theme.Orange;
        Ui.Bar(new Rectangle(r.X + 18, r.Y + 38, r.Width - 100, 12), smoothLive, sc2);
        Ui.TextRight(Fmt.Pct(smoothLive), r.X + r.Width - 18, r.Y + 34, 18, sc2, true);
        Ui.Text("AJUDA DO VOLANTE: " + AssistLabel(c.S.Difficulty), r.X + 18, r.Y + 64, 13, Theme.Soft, true);
        Ui.Text("Trancos dentro da faixa valem metade", r.X + 18, r.Y + 88, 13, Theme.Muted);
        return r.Height;
    }

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(sc.Score), Theme.Text),
        new HudItem("Precisão", (int)sc.Accuracy + "%", Theme.Cyan),
        new HudItem("Suavidade", (int)Smoothness + "%", Theme.Green),
        new HudItem("Tempo", TimeLeft(c), Theme.Text),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c) => new[]
    {
        new HudItem("Volante", Fmt.Deg(wheel), Theme.Cyan),
        new HudItem("Alvo", Fmt.Deg(target), Theme.Amber),
        new HudItem("Multiplicador", "x" + sc.Mult, Theme.Amber),
    };

    public override GameResult Result(GameContext c) => new(RecordId, Title, Accent, (int)MathF.Round(MathF.Max(0f, sc.Score)),
        StarRating.FromAccuracy((sc.Accuracy + Smoothness) / 2f), new[]
        {
            new HudItem("Precisão", (int)MathF.Round(sc.Accuracy) + "%", Theme.Text),
            new HudItem("Suavidade", (int)MathF.Round(Smoothness) + "%", Theme.Text),
            new HudItem("Melhor sequência", Fmt.F1(sc.BestStreak) + "s", Theme.Text),
        });
}
