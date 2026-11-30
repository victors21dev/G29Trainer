using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Modes.Car;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Treino de freio: reta (câmbio automático, você acelera), placas 3-2-1, "FREIE!" e uma curva de
/// pressão ideal calculada para o carro chegar na curva na velocidade certa. Cada freada tem nota
/// de pico (rapidez), sustentação (no limite, sem travar), soltura (aos poucos) e da curva.
/// </summary>
public sealed class BrakeMode : GameMode
{
    public const string ModeKey = "brake";
    /// <summary>Recorde da versão com carro. O "brake" antigo (copiar a curva) fica guardado, sem uso.</summary>
    public const string RecordId = "brake-v2";

    internal enum Leg { Straight, Approach, Braking, Exit }

    public override string Key => ModeKey;
    public override string Title => "Treino de freio";
    public override string Hint => "Freie na placa, segure no limite e solte aos poucos";
    public override string KeyboardHint => "W acelera · segure S para frear (soltar alivia)";
    public override Color Accent => Theme.Magenta;

    const float ApproachSeconds = 2.4f;
    const float ExitSeconds = 0.9f;   // depois da curva, antes de voltar a acelerar
    const float StartSpeed = 80f;
    const int ZonePointsScale = 3;    // cada componente vale até 100; a freada vale até 1.200

    readonly Random rng;
    readonly CarSim car = new();
    readonly CarFeedback feel = new();
    readonly List<(float t, float v)> hist = new();
    readonly List<string> history = new();
    readonly List<ZoneResult> zones = new();
    GameContext ctx = null!;
    bool started, live;

    // tarefa
    Leg task = Leg.Straight;
    float taskClock, straightLen;
    int board;
    CornerKind nextKind;
    BrakePlan? plan;
    float brakeStartT; // T do "FREIE!"
    float target;      // pressão ideal agora
    int lastSegment;
    bool earlyBrake;

    // medições da freada em andamento
    readonly List<(int Seg, float Delay)> attacks = new(); // delay = -1 enquanto não chegou no pico
    int holdFrames, holdOk, lockFrames, relFrames, relOk;
    float holdSigned, relSigned;

    float score;
    string msg = "";
    Color msgColor = Theme.Text;
    float msgClock;

    /// <summary>Resultado de uma freada (o painel de baixo e o resultado final usam).</summary>
    internal sealed record ZoneResult(CornerKind Kind, int Pico, int Hold, int Release, int Outcome, string OutcomeText, string Tip, int Points);

    public BrakeMode(int? seed = null) => rng = seed is int s ? new Random(s) : new Random();

    public override void Update(float dt, GameContext c)
    {
        ctx = c;
        T += dt;
        live = T >= 0f;
        if (!started) Start();

        car.Throttle = c.In.Throttle;
        car.Brake = c.In.Brake;
        car.Clutch = 0f;
        if (live)
        {
            car.Step(dt, c.Speed);
            car.AutoShift();
            UpdateTask(dt);
        }

        target = task == Leg.Braking && plan != null ? plan.At(T - brakeStartT) : 0f;
        hist.Add((T, car.Brake));
        while (hist.Count > 0 && hist[0].t < T - 1.3f) hist.RemoveAt(0);

        feel.Update(c, car, live);
        c.Ffb.Leds(target); // os LEDs mostram a pressão-alvo
        msgClock -= dt;

        bool overtime = T >= c.S.Duration + 15f;
        if ((T >= c.S.Duration && task == Leg.Straight) || overtime) Finished = true;
    }

    void Start()
    {
        started = true;
        car.Speed = StartSpeed;
        car.Gear = 3;
        car.AutoShift();
        feel.SyncGear(car.Gear);
        StartStraight();
    }

    // ---------- Tarefas ----------

    void StartStraight()
    {
        task = Leg.Straight;
        taskClock = 0f;
        nextKind = (CornerKind)rng.Next(3);
        straightLen = BrakePlan.StraightSeconds(nextKind) / ctx.Speed;
        plan = null;
    }

    void UpdateTask(float dt)
    {
        taskClock += dt;
        switch (task)
        {
            case Leg.Straight:
                if (taskClock >= straightLen) StartApproach();
                break;

            case Leg.Approach:
                float len = ApproachSeconds / ctx.Speed;
                int b = 3 - (int)(taskClock / (len / 3f));
                if (b < board && b >= 1) { board = b; ctx.Audio.Play(Sfx.Tick); }
                // freou na última placa, antes do "FREIE!"
                if (taskClock > len * 0.5f && car.Brake > 0.3f) earlyBrake = true;
                if (taskClock >= len) StartBraking();
                break;

            case Leg.Braking:
                UpdateBraking();
                break;

            case Leg.Exit:
                if (taskClock >= ExitSeconds) StartStraight();
                break;
        }
    }

    void StartApproach()
    {
        task = Leg.Approach;
        taskClock = 0f;
        board = 3;
        earlyBrake = false;
        ctx.Audio.Play(Sfx.Tick);
    }

    void StartBraking()
    {
        task = Leg.Braking;
        taskClock = 0f;
        brakeStartT = T;
        plan = BrakePlan.For(nextKind, car, ctx.Speed);
        lastSegment = 0;
        attacks.Clear();
        holdFrames = holdOk = lockFrames = relFrames = relOk = 0;
        holdSigned = relSigned = 0f;
        ctx.Audio.Play(Sfx.Brake);
    }

    void UpdateBraking()
    {
        BrakePlan p = plan!;
        float tb = T - brakeStartT;
        float want = p.At(tb);
        float b = car.Brake;
        int seg = p.SegmentAt(tb);

        // trecho novo: avisa com som (freie de novo, segure, solte)
        if (seg != lastSegment && seg < p.Keys.Count)
        {
            BrakeSeg kind = p.Keys[seg].Seg;
            if (kind == BrakeSeg.Attack)
            {
                attacks.Add((seg, -1f));
                if (attacks.Count > 1) ctx.Audio.Play(Sfx.Brake);
            }
            else if (kind == BrakeSeg.Release) ctx.Audio.Play(Sfx.Down);
            lastSegment = seg;
        }

        // pico: quanto tempo depois da rampa a pressão chegou perto do pico
        for (int i = 0; i < attacks.Count; i++)
        {
            if (attacks[i].Delay >= 0f) continue;
            BrakePlan.Key peak = p.Keys[attacks[i].Seg];
            float delay = tb - peak.T;
            if (b >= peak.B * 0.9f) attacks[i] = (attacks[i].Seg, MathF.Max(0f, delay));
            else if (delay > 0.8f) attacks[i] = (attacks[i].Seg, 0.8f); // demorou demais: nota zero
        }

        float tol = ctx.S.BrakeTolerance / 100f;
        switch (p.SegAt(tb))
        {
            case BrakeSeg.Hold:
                holdFrames++;
                holdSigned += b - want;
                if (car.Lockup > 0f) lockFrames++;
                else if (MathF.Abs(b - want) <= tol) holdOk++;
                break;
            case BrakeSeg.Release:
                relFrames++;
                relSigned += b - want;
                if (MathF.Abs(b - want) <= tol && car.Lockup <= 0f) relOk++;
                break;
        }

        if (tb >= p.Corner) FinishZone(p);
    }

    void FinishZone(BrakePlan p)
    {
        int pico = attacks.Count == 0 ? 0 : (int)MathF.Round(attacks.Average(a => PicoScore(a.Delay)));
        if (earlyBrake) pico = Math.Min(pico, 50);
        int hold = holdFrames > 0 ? (int)MathF.Round(holdOk * 100f / holdFrames) : 100;
        int rel = relFrames > 0 ? (int)MathF.Round(relOk * 100f / relFrames) : 100;

        float dv = car.Speed - p.CornerSpeed;
        (int outcome, string outText) = MathF.Abs(dv) <= 8f ? (100, "NA MEDIDA")
            : dv > 0 ? (dv <= 20f ? 50 : 0, "RÁPIDO +" + (int)MathF.Round(dv))
            : (dv >= -20f ? 50 : 0, "LENTO " + (int)MathF.Round(dv));

        string tip = Tip(pico, hold, rel, outcome, dv);
        int points = (pico + hold + rel + outcome) * ZonePointsScale;
        score += points;
        var z = new ZoneResult(p.Kind, pico, hold, rel, outcome, outText, tip, points);
        zones.Add(z);

        Color col = outcome == 100 ? Theme.Green : outcome == 50 ? Theme.Amber : Theme.Red;
        Flash("CURVA " + outText, col);
        ctx.Audio.Play(outcome == 100 ? Sfx.Perfect : outcome == 50 ? Sfx.Good : Sfx.Miss);
        if (outcome == 0) ctx.Ffb.Bump(dv > 0 ? 35 : -35); // passou reto / quase parou

        task = Leg.Exit;
        taskClock = 0f;
    }

    /// <summary>
    /// Nota do pico pelo atraso (segundos depois do pico ideal) até chegar a 90% da pressão:
    /// até 0,1 s vale 100 e cai até zero em 0,6 s. Reação humana normal (~0,25 s) fica perto de 80.
    /// </summary>
    internal static float PicoScore(float delay)
    {
        if (delay < 0f) return 0f; // não chegou no pico
        return Math.Clamp(100f - MathF.Max(0f, delay - 0.1f) / 0.5f * 100f, 0f, 100f);
    }

    /// <summary>
    /// Dica da falha que causou o resto: a primeira fase ruim, na ordem da freada
    /// (soltar cedo também faz entrar rápido, mas a dica certa é a da soltura).
    /// </summary>
    string Tip(int pico, int hold, int rel, int outcome, float dv)
    {
        float lockFrac = holdFrames > 0 ? lockFrames / (float)holdFrames : 0f;
        var parts = new List<(int Score, string Text)>
        {
            (pico, earlyBrake ? "Freou antes da placa: espere o FREIE!" : "Pise mais rápido quando aparecer FREIE!"),
            (hold, lockFrac > 0.3f ? "Travou o pneu: segure um pouco abaixo do limite"
                 : holdSigned < 0f ? "Pise mais forte enquanto segura" : "Pressão alta demais enquanto segura"),
            (rel, relSigned < 0f ? "Soltou cedo demais: alivie aos poucos até a curva" : "Soltou tarde: comece a aliviar antes"),
            (outcome, dv > 0 ? "Entrou rápido: freie mais forte ou mais cedo" : "Freou demais: solte antes"),
        };
        foreach (var part in parts)
            if (part.Score < 70) return part.Text;
        var worst = parts.MinBy(x => x.Score);
        return worst.Score >= 85 ? "Freada perfeita!" : worst.Text;
    }

    void Flash(string label, Color col)
    {
        msg = label;
        msgColor = col;
        msgClock = 1.4f;
        history.Add(label);
    }

    // ---------- Leitura para os testes ----------
    internal Leg Task => task;
    internal float Target => target;
    internal float Speed => car.Speed;
    internal float Lockup => car.Lockup;
    internal BrakePlan? Plan => plan;
    internal IReadOnlyList<ZoneResult> Zones => zones;
    internal IReadOnlyList<string> History => history;

    // ---------- Desenho ----------

    (string, string, Color) Banner()
    {
        string corner = plan != null ? BrakePlan.Name(plan.Kind) : BrakePlan.Name(nextKind);
        switch (task)
        {
            case Leg.Approach:
                return ("FREADA EM " + board, corner + " à frente. Continue acelerando até a placa", Theme.Amber);
            case Leg.Braking when plan != null:
                string sub = "Curva a " + (int)plan.CornerSpeed + " km/h";
                return plan.SegAt(T - brakeStartT) switch
                {
                    BrakeSeg.Attack => ("FREIE!", "Pise rápido até a linha âmbar · " + sub, Theme.Red),
                    BrakeSeg.Hold => ("SEGURE NO LIMITE", "Sem travar o pneu · " + sub, Theme.Magenta),
                    BrakeSeg.Release => ("SOLTE AOS POUCOS", "Alivie até a curva · " + sub, Theme.Cyan),
                    _ => ("SOLTE... E FREIE DE NOVO", "Chicane: a segunda freada vem já · " + sub, Theme.Amber),
                };
            case Leg.Exit:
                return ("CURVA!", "Acelere para a próxima reta", Theme.Green);
        }
        return ("ACELERE", "Próxima: " + corner.ToLowerInvariant() + " · o câmbio é automático", Theme.Green);
    }

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float cx = a.X + a.Width / 2f;
        (string title, string sub, Color col) = Banner();
        Ui.TextCentered(title, cx, a.Y + 16, 32, col, true);
        Ui.TextCentered(sub, cx, a.Y + 56, 17, Theme.Soft);
        if (msgClock > 0f) Ui.TextCentered(msg, a.X + 300, a.Y + 84, 20, msgColor, true);

        DrawGraph(new Rectangle(a.X + 46, a.Y + 128, 520, 290));

        float? green = task is Leg.Braking or Leg.Approach && plan != null ? plan.CornerSpeed : null;
        var sc = new Vector2(a.X + 706, a.Y + 270);
        if (car.Lockup > 0f) Gauges.Speedo(sc, 116f, car.Speed, green, "PNEU TRAVANDO", Theme.Red, blinkWarning: true);
        else if (live && car.NearLock) Gauges.Speedo(sc, 116f, car.Speed, green, "FREIO NO LIMITE", Theme.Amber);
        else Gauges.Speedo(sc, 116f, car.Speed, green);
        Ui.TextCentered(car.Gear + "ª · automático", sc.X, sc.Y + 132, 14, Theme.Muted, true);

        DrawLastZone(new Rectangle(a.X + 12, a.Y + a.Height - 92, a.Width - 24, 80));
    }

    /// <summary>Pressão ideal (âmbar, com faixa de tolerância) e o seu freio (ciano) no tempo.</summary>
    void DrawGraph(Rectangle g)
    {
        float left = g.X, right = g.X + g.Width, top = g.Y, bottom = g.Y + g.Height;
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
        // faixa de travamento
        float lockY = Y(CarSim.LockBrake);
        Raylib.DrawRectangleRec(new Rectangle(left, top, right - left, lockY - top), Raylib.ColorAlpha(Theme.Red, 0.08f));
        Ui.Text("TRAVA", right - 54, top + 4, 12, Raylib.ColorAlpha(Theme.Red, 0.8f), true);

        Ui.DashedV(nowX, top - 10, bottom + 6, Raylib.ColorAlpha(Theme.Cyan, 0.35f));
        Ui.Text("AGORA", nowX + 8, top - 18, 13, Raylib.ColorAlpha(Theme.Cyan, 0.75f), true);

        // ponto de freada chegando (nas placas) e a curva
        if (task == Leg.Approach)
        {
            float bx = nowX + (ApproachSeconds / ctx.Speed - taskClock) * pxPerSec;
            if (bx < right) { Ui.DashedV(bx, top, bottom, Theme.Red); Ui.Text("FREIE", bx + 6, bottom - 22, 13, Theme.Red, true); }
        }
        if (plan != null && task == Leg.Braking)
        {
            float tx = X(brakeStartT + plan.Corner);
            if (tx < right) { Ui.DashedV(tx, top, bottom, Theme.Green); Ui.Text("CURVA", tx + 6, bottom - 22, 13, Theme.Green, true); }

            var pts = new List<Vector2>();
            for (int k = 0; k <= 120; k++)
            {
                float tau = (T - 1.2f) + 4.2f * k / 120f;
                float tb = tau - brakeStartT;
                if (tb < 0f || tb > plan.Corner) continue;
                pts.Add(new Vector2(X(tau), Y(plan.At(tb))));
            }
            if (pts.Count > 1)
            {
                float band = ctx.S.BrakeTolerance / 100f * (bottom - top) * 2f;
                Ui.Polyline(pts, band, Theme.AmberBand, true);
                Ui.Polyline(pts, 4f, Theme.Amber, true);
            }
        }

        if (hist.Count > 1)
            Ui.Polyline(hist.Select(h => new Vector2(X(h.t), Y(h.v))).ToList(), 3.5f, Theme.Cyan, true);

        bool ok = task == Leg.Braking && MathF.Abs(car.Brake - target) * 100f <= ctx.S.BrakeTolerance;
        var p = new Vector2(nowX, Y(car.Brake));
        Raylib.DrawCircleV(p, 9f, Theme.Bg);
        Ui.Ring(p, 10f, 4f, ok ? Theme.Cyan : Theme.Text);
    }

    /// <summary>Nota da última freada por fase, e a dica.</summary>
    void DrawLastZone(Rectangle r)
    {
        Ui.Panel(r, Theme.PanelDark, Theme.Border, 8);
        if (zones.Count == 0)
        {
            Ui.TextCentered("A nota de cada freada aparece aqui: pico, sustentação, soltura e curva", r.X + r.Width / 2f, r.Y + 30, 16, Theme.Muted);
            return;
        }
        ZoneResult z = zones[^1];
        (string, string, int)[] items =
        {
            ("PICO", z.Pico + "", z.Pico), ("SUSTENTAÇÃO", z.Hold + "", z.Hold),
            ("SOLTURA", z.Release + "", z.Release), ("CURVA", z.OutcomeText, z.Outcome),
        };
        float w = (r.Width - 24) / 4f;
        for (int i = 0; i < items.Length; i++)
        {
            float x = r.X + 12 + i * w;
            Color vc = items[i].Item3 >= 85 ? Theme.Green : items[i].Item3 >= 50 ? Theme.Amber : Theme.Red;
            Ui.Text(items[i].Item1, x, r.Y + 10, 12, Theme.Muted, true);
            Ui.Text(items[i].Item2, x, r.Y + 26, 20, vc, true);
        }
        Ui.Text(BrakePlan.Name(z.Kind) + ": " + z.Tip, r.X + 12, r.Y + 54, 15, Theme.Text);
    }

    public override float DrawAside(Rectangle area, GameContext c)
    {
        var r = new Rectangle(area.X, area.Y, area.Width, 200);
        Ui.Panel(r, radius: 10);
        var gauge = new Rectangle(r.X + 18, r.Y + 16, 36, 168);
        Ui.RoundRect(gauge, 4, Theme.Grid);
        float lockY = gauge.Y + gauge.Height * (1f - CarSim.LockBrake);
        Raylib.DrawRectangleRec(new Rectangle(gauge.X, gauge.Y, gauge.Width, lockY - gauge.Y), Raylib.ColorAlpha(Theme.Red, 0.25f));
        float h = gauge.Height * car.Brake;
        Raylib.DrawRectangleRec(new Rectangle(gauge.X, gauge.Y + gauge.Height - h, gauge.Width, h), car.Lockup > 0f ? Theme.Red : Theme.Cyan);
        float ty = gauge.Y + gauge.Height - gauge.Height * target;
        if (target > 0f) Raylib.DrawRectangleRec(new Rectangle(gauge.X - 5, ty - 1.5f, gauge.Width + 10, 3), Theme.Amber);
        Ui.Text("PRESSÃO", r.X + 74, r.Y + 20, 13, Theme.Muted, true);
        Ui.Text(Fmt.Pct(car.Brake), r.X + 74, r.Y + 44, 40, car.Lockup > 0f ? Theme.Red : Theme.Cyan, true);
        Ui.Text(target > 0f ? "Alvo " + Fmt.Pct(target) : "Alvo -", r.X + 74, r.Y + 120, 17, Theme.Amber, true);
        Ui.Text("Trava acima de " + Fmt.Pct(CarSim.LockBrake), r.X + 74, r.Y + 150, 14, Theme.Muted);
        return r.Height;
    }

    float Avg(Func<ZoneResult, int> f) => zones.Count > 0 ? (float)zones.Average(f) : 0f;

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(score), Theme.Text),
        new HudItem("Freadas", zones.Count.ToString(), Theme.Magenta),
        new HudItem("Curva a", plan != null && task == Leg.Braking ? (int)plan.CornerSpeed + " km/h" : "-", Theme.Green),
        new HudItem("Tempo", TimeLeft(c), Theme.Text),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c) => new[]
    {
        new HudItem("Freio", Fmt.Pct(car.Brake), Theme.Cyan),
        new HudItem("Alvo", target > 0f ? Fmt.Pct(target) : "-", Theme.Amber),
        new HudItem("Velocidade", (int)MathF.Round(car.Speed) + " km/h", Theme.Text),
    };

    public override GameResult Result(GameContext c)
    {
        float overall = zones.Count > 0 ? (float)zones.Average(z => (z.Pico + z.Hold + z.Release + z.Outcome) / 4f) : 0f;
        return new GameResult(RecordId, Title, Accent, (int)MathF.Round(score), StarRating.FromAccuracy(overall), new[]
        {
            new HudItem("Pico", (int)MathF.Round(Avg(z => z.Pico)) + "%", Theme.Text),
            new HudItem("Sustentação", (int)MathF.Round(Avg(z => z.Hold)) + "%", Theme.Text),
            new HudItem("Soltura", (int)MathF.Round(Avg(z => z.Release)) + "%", Theme.Text),
        });
    }
}
