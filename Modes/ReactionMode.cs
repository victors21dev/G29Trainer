using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Modes.Car;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Reflexo de largada: 5 luzes estilo F1; quando apagam, larga. 5 rodadas.
/// Só acelerador: pisa fundo. Com embreagem: segura o giro na faixa com a embreagem pisada e solta
/// no apagar das luzes; giro baixo morre, giro alto patina. Opcional: subir para a 2ª na luz de troca.
/// Às vezes as luzes dão uma piscada falsa para pegar quem larga no susto.
/// </summary>
public sealed class ReactionMode : GameMode
{
    public const string ModeKey = "react";

    /// <summary>Recorde por combinação: "react-v2", "react-v2-embreagem", "react-v2-embreagem-2a"...</summary>
    public static string RecordKey(Settings s) =>
        "react-v2" + (s.LaunchWithClutch ? "-embreagem" : "") + (s.LaunchShift ? "-2a" : "");

    internal enum Phase { Gap, Lights, Hold, Go, Launch }
    /// <summary>Qualidade da largada com embreagem (giro na hora de soltar).</summary>
    public enum Launch { None, Perfect, Low, Spin, BigSpin, Stall }

    public override string Key => ModeKey;
    public override string Title => "Reflexo de largada";
    public override string Hint => clutchMode ? "Giro na faixa, solte a embreagem quando as luzes apagarem" : "Acelere quando as luzes apagarem";
    public override string KeyboardHint => clutchMode ? "Segure C (embreagem) e W · solte C no apagar" : "Segure W ou ↑ para acelerar";
    public override Color Accent => Theme.Orange;
    public override bool HasCountdown => false;

    const int Rounds = 5;
    const float SlowMs = 1500f;
    // faixa de giro para soltar a embreagem
    internal const float StallRpm = 0.30f, LaunchLo = 0.45f, LaunchHi = 0.65f, SpinHi = 0.85f;
    const float LaunchSeconds = 2.5f;  // carro arrancando (e a troca para a 2ª, se ligada)
    const float FlickerChance = 0.3f, FlickerSeconds = 0.12f;

    readonly Random rng;
    readonly CarSim car = new();
    readonly CarFeedback feel = new();
    readonly List<int?> log = new(); // null = queimou, 1500 = lento
    readonly List<string> history = new();
    GameContext ctx = null!;
    bool started, clutchMode, shiftMode, hMode;

    Phase phase = Phase.Gap;
    float pt = 0.6f, hold = 1f, flickerAt = -1f, score;
    int round, falses, stalls, lit;
    string headline = "PREPARE-SE";
    Color headColor = Theme.Amber;
    Launch launch;
    float spinLeft, launchRpm;
    bool shifted;
    int leverPrev;

    public ReactionMode(int? seed = null) => rng = seed is int s ? new Random(s) : new Random();

    public override void Update(float dt, GameContext c)
    {
        ctx = c;
        if (!started)
        {
            started = true;
            clutchMode = c.S.LaunchWithClutch;
            shiftMode = c.S.LaunchShift;
            hMode = c.S.ShiftMethod == ShiftMethod.CambioH;
            ResetCar();
        }
        T += dt;
        pt += dt;
        float thr = c.In.Throttle, clutch = c.In.Clutch;
        bool jumped = clutchMode ? clutch < CarSim.ClutchIn : thr > 0.3f;

        switch (phase)
        {
            case Phase.Lights:
                if (jumped) Fail();
                else if (pt >= 3f) StartHold();
                break;
            case Phase.Hold:
                if (jumped) Fail();
                else if (pt >= hold) { phase = Phase.Go; pt = 0f; }
                break;
            case Phase.Go:
                if (clutchMode ? clutch < CarSim.ClutchIn : thr >= 0.8f) Launched();
                else if (pt * 1000f > SlowMs)
                {
                    log.Add((int)SlowMs);
                    Say("LENTO", Theme.Cyan);
                    c.Audio.Play(Sfx.Miss);
                    ToGap();
                }
                break;
            case Phase.Launch:
                UpdateLaunch(dt);
                break;
            case Phase.Gap:
                bool ready = clutchMode ? clutch >= 0.8f : thr < 0.1f;
                if (pt > 1.4f && ready)
                {
                    if (round >= Rounds) Finished = true;
                    else { round++; phase = Phase.Lights; pt = 0f; ResetCar(); }
                }
                break;
        }

        int prevLit = lit;
        bool flicker = phase == Phase.Hold && flickerAt >= 0f && pt >= flickerAt && pt < flickerAt + FlickerSeconds;
        lit = phase switch
        {
            Phase.Lights => Math.Min(5, (int)(pt / 0.6f) + 1),
            Phase.Hold => flicker ? 0 : 5,
            _ => 0
        };
        // um bipe grave por luz acesa; quando apagam, silêncio (a largada é no olho)
        if (lit > prevLit && !(phase == Phase.Hold && prevLit == 0)) c.Audio.Play(Sfx.Light, pitch: 1f + 0.04f * lit);

        // carro: parado com a embreagem pisada até largar (no modo só acelerador, ela "solta" sozinha)
        car.Throttle = thr;
        if (phase == Phase.Launch && spinLeft > 0f) car.Throttle *= 0.45f; // patinando: metade da tração
        car.Brake = 0f;
        if (phase != Phase.Launch) car.Clutch = 1f;
        if (phase == Phase.Launch && launch == Launch.Stall)
        {
            c.Ffb.Center(35);
            c.Ffb.Rumble(false, 0); // motor morto: sem som de motor
        }
        else
        {
            if (phase == Phase.Launch) car.Step(dt, c.Speed);
            else car.FreeRev(dt);
            feel.Update(c, car, live: phase == Phase.Launch);
            if (spinLeft > 0f)
            {
                // patinando: giro lá em cima, pneu chiando e volante vibrando
                c.Audio.Engine(MathF.Max(car.Rpm, 0.8f), 1f, false, car.Speed01, 0.7f);
                c.Ffb.Rumble(true, 20);
            }
        }

        c.Ffb.Leds(phase == Phase.Launch && shiftMode && !shifted ? ShiftLight : lit / 5f);
    }

    float ShiftLight => Math.Clamp((car.Rpm - 0.55f) / (0.88f - 0.55f), 0f, 1f);

    void ResetCar()
    {
        car.Speed = 0f;
        car.Gear = 1;
        car.Clutch = 1f;
        car.LimiterTime = 0f;
        feel.SyncGear(1);
        launch = Launch.None;
        spinLeft = 0f;
        shifted = false;
        leverPrev = ctx.In.HGear;
    }

    void StartHold()
    {
        phase = Phase.Hold;
        pt = 0f;
        hold = 0.4f + (float)rng.NextDouble() * 2f;
        // piscada falsa: as luzes apagam por um instante e voltam
        flickerAt = hold > 0.6f && rng.NextDouble() < FlickerChance
            ? 0.2f + (float)rng.NextDouble() * (hold - 0.4f)
            : -1f;
    }

    void Fail()
    {
        falses++;
        log.Add(null);
        Say("QUEIMOU!", Theme.Orange);
        score = MathF.Max(0f, score - 200f);
        ctx.Ffb.Bump(45);
        ctx.Audio.Play(Sfx.Error);
        ToGap();
    }

    void Launched()
    {
        int ms = (int)MathF.Round(pt * 1000f);
        log.Add(ms);
        float factor = 1f;
        if (clutchMode)
        {
            launchRpm = car.Rpm;
            (launch, factor) = launchRpm switch
            {
                < StallRpm => (Launch.Stall, 0f),
                < LaunchLo => (Launch.Low, 0.6f),
                <= LaunchHi => (Launch.Perfect, 1f),
                <= SpinHi => (Launch.Spin, 0.7f),
                _ => (Launch.BigSpin, 0.4f),
            };
            spinLeft = launch == Launch.Spin ? 0.5f : launch == Launch.BigSpin ? 1f : 0f;
            if (launch == Launch.Stall) stalls++;
        }
        score += MathF.Max(0, 1200 - ms) * factor;

        string q = launch switch
        {
            Launch.Perfect => " · PERFEITA",
            Launch.Low => " · GIRO BAIXO",
            Launch.Spin => " · PATINOU",
            Launch.BigSpin => " · PATINOU MUITO",
            Launch.Stall => " · MORREU",
            _ => "",
        };
        Say(ms + " MS" + q, launch == Launch.Stall ? Theme.Red : Theme.Cyan);
        if (launch == Launch.Stall) ctx.Audio.Play(Sfx.Error);
        else ctx.Audio.Play(ms < 250 && launch is Launch.None or Launch.Perfect ? Sfx.Perfect : Sfx.Hit);

        phase = Phase.Launch;
        pt = 0f;
        car.Clutch = 0f;
    }

    void UpdateLaunch(float dt)
    {
        spinLeft -= dt;
        if (shiftMode && !shifted && launch != Launch.Stall) TryShift();
        bool done = shiftMode && launch != Launch.Stall ? shifted && pt > 0.6f : pt > 1.2f;
        if (pt >= LaunchSeconds || done)
        {
            if (shiftMode && !shifted && launch != Launch.Stall)
            {
                Say("NÃO TROCOU A MARCHA", Theme.Orange);
                ctx.Audio.Play(Sfx.Miss);
            }
            ToGap();
        }
        car.Clutch = clutchMode ? ctx.In.Clutch : 0f;
    }

    /// <summary>Troca para a 2ª: borboleta (+) ou alavanca na 2ª. Com embreagem, sem ela arranha.</summary>
    void TryShift()
    {
        if (!ShiftRequested()) return;
        if (clutchMode && ctx.In.Clutch < CarSim.ClutchIn)
        {
            Say("ARRANHOU! EMBREAGEM", Theme.Red);
            ctx.Audio.Play(Sfx.Grind);
            ctx.Ffb.Bump(40);
            shifted = true;
            return;
        }
        float r = car.Rpm;
        (string label, int pts, Sfx sfx) = car.LimiterTime >= 0.3f ? ("TARDE", 80, Sfx.Hit)
            : r >= 0.88f ? ("PERFEITO", 300, Sfx.Perfect)
            : r >= 0.78f ? ("BOA", 180, Sfx.Good)
            : ("CEDO", 60, Sfx.Hit);
        score += pts;
        car.Gear = 2;
        shifted = true;
        Say("2ª " + label, label == "PERFEITO" ? Theme.Green : Theme.Amber);
        ctx.Audio.Play(sfx);
    }

    bool ShiftRequested()
    {
        int lever = ctx.In.HGear;
        bool want = hMode ? lever == 2 && leverPrev != 2 : ctx.In.ShiftUp;
        leverPrev = lever;
        return want;
    }

    void ToGap()
    {
        phase = Phase.Gap;
        pt = 0f;
        flickerAt = -1f;
    }

    void Say(string text, Color col)
    {
        headline = text;
        headColor = col;
        history.Add(text);
    }

    IEnumerable<int> Valid => log.Where(v => v.HasValue && v.Value < SlowMs).Select(v => v!.Value);

    /// <summary>Desvio padrão dos tempos válidos (ms): quanto menor, mais consistente.</summary>
    internal float Consistency
    {
        get
        {
            var v = Valid.ToList();
            if (v.Count < 2) return -1f;
            double avg = v.Average();
            return (float)Math.Sqrt(v.Sum(x => (x - avg) * (x - avg)) / v.Count);
        }
    }

    // ---------- Leitura para os testes ----------
    internal Phase CurrentPhase => phase;
    internal int Lit => lit;
    internal float FlickerAt => flickerAt;
    internal float Rpm => car.Rpm;
    internal float Speed => car.Speed;
    internal int Gear => car.Gear;
    internal Launch LastLaunch => launch;
    internal IReadOnlyList<string> History => history;
    internal IReadOnlyList<int?> Log => log;

    // ---------- Desenho ----------

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float cx = a.X + a.Width / 2f;
        if (phase == Phase.Launch && shiftMode && !shifted) Gauges.ShiftLights(new Vector2(cx, a.Y + 34), ShiftLight);

        const float podW = 78f, gap = 16f;
        float totalW = 5 * podW + 4 * gap;
        var frame = new Rectangle(cx - totalW / 2f - 22, a.Y + 64, totalW + 44, 196);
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
        if (phase is Phase.Lights or Phase.Hold)
        {
            text = "AGUARDE";
            col = Theme.Muted;
            sub = clutchMode ? "Embreagem pisada e giro na faixa verde" : "Pé fora do acelerador até as luzes apagarem";
        }
        else if (phase == Phase.Go) { text = "VAI!"; col = Theme.Cyan; sub = clutchMode ? "Solte a embreagem!" : "Acelere!"; }
        else if (phase == Phase.Launch)
        {
            text = headline;
            col = headColor;
            sub = launch == Launch.Stall ? "O motor morreu: giro baixo demais"
                : shiftMode && !shifted ? "Suba para a 2ª quando os LEDs acenderem"
                : (int)MathF.Round(car.Speed) + " km/h";
        }
        else
        {
            text = headline;
            col = headColor;
            string next = clutchMode ? "Pise na embreagem para a próxima rodada" : "Solte o acelerador para a próxima rodada";
            sub = round >= Rounds ? (clutchMode ? "Pise na embreagem para ver o resultado" : "Solte o acelerador para ver o resultado") : next;
        }
        Ui.PixelCentered(Fmt.Ascii(text).Replace("ª", "A"), cx, frame.Y + frame.Height + 30, 34, col, glow: true);
        Ui.TextCentered(sub, cx, frame.Y + frame.Height + 80, 18, Theme.Soft);

        if (clutchMode) DrawRpmBand(new Rectangle(cx - 260, a.Y + 390, 520, 18));

        // histórico das rodadas
        float bx = cx - (Rounds * 96f + (Rounds - 1) * 10f) / 2f;
        for (int i = 0; i < Rounds; i++)
        {
            var b = new Rectangle(bx + i * 106f, a.Y + a.Height - 64, 96, 46);
            Ui.Panel(b, Theme.PanelDark, Theme.Border, 8);
            string v = i < log.Count ? (log[i] is int ms ? (ms >= SlowMs ? "lento" : ms + " ms") : "queimou") : "-";
            Color vc = i < log.Count && log[i] == null ? Theme.Orange : Theme.Text;
            Ui.TextCentered(v, b.X + b.Width / 2f, b.Y + 13, 17, vc, true);
        }
    }

    /// <summary>Barra de giro com a faixa de largada: vermelho (morre), âmbar (baixo), verde, âmbar (patina), vermelho.</summary>
    void DrawRpmBand(Rectangle r)
    {
        float X(float v) => r.X + r.Width * v;
        void Zone(float from, float to, Color c) => Raylib.DrawRectangleRec(new Rectangle(X(from), r.Y, X(to) - X(from), r.Height), c);
        Zone(0f, StallRpm, Raylib.ColorAlpha(Theme.Red, 0.45f));
        Zone(StallRpm, LaunchLo, Raylib.ColorAlpha(Theme.Amber, 0.35f));
        Zone(LaunchLo, LaunchHi, Raylib.ColorAlpha(Theme.Green, 0.6f));
        Zone(LaunchHi, SpinHi, Raylib.ColorAlpha(Theme.Amber, 0.35f));
        Zone(SpinHi, 1f, Raylib.ColorAlpha(Theme.Red, 0.45f));
        float rx = X(Math.Clamp(car.Rpm, 0f, 1f));
        Raylib.DrawRectangleRec(new Rectangle(rx - 2, r.Y - 6, 4, r.Height + 12), Theme.Text);
        Ui.Text("GIRO DE LARGADA", r.X, r.Y - 22, 13, Theme.Muted, true);
        Ui.TextRight(Fmt.Score(MathF.Round(car.Rpm * CarSim.MaxRpm / 100f) * 100f) + " rpm", r.X + r.Width, r.Y - 22, 13, Theme.Soft, true);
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
        float cons = Consistency;
        return new[]
        {
            new HudItem("Última", last, Theme.Cyan),
            clutchMode ? new HudItem("Embreagem", Fmt.Pct(c.In.Clutch), Theme.Violet) : new HudItem("Acelerador", Fmt.Pct(c.In.Throttle), Theme.Text),
            new HudItem("Consistência", cons >= 0f ? "±" + (int)MathF.Round(cons) + " ms" : "-", Theme.Amber),
        };
    }

    public override GameResult Result(GameContext c)
    {
        var v = Valid.ToList();
        float avg = v.Count > 0 ? (float)v.Average() : 0f;
        int stars = v.Count == 0 ? 0 : avg < 250 ? 3 : avg < 350 ? 2 : avg < 500 ? 1 : 0;
        if (falses > 1) stars = Math.Max(0, stars - 1);
        if (stalls > 1) stars = Math.Max(0, stars - 1);
        float cons = Consistency;
        return new GameResult(RecordKey(c.S), Title, Accent, (int)MathF.Round(score), stars, new[]
        {
            new HudItem("Média", v.Count > 0 ? (int)MathF.Round(avg) + " ms" : "-", Theme.Text),
            new HudItem("Consistência", cons >= 0f ? "±" + (int)MathF.Round(cons) + " ms" : "-", Theme.Text),
            new HudItem(clutchMode ? "Queimou/morreu" : "Queimadas", clutchMode ? falses + "/" + stalls : falses.ToString(), Theme.Text),
        });
    }
}
