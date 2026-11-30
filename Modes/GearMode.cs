using System.Numerics;
using Raylib_cs;
using G29Trainer.Input;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Treino de marcha: um carro simulado com conta-giros. Nas retas, suba marcha quando a luz de
/// troca acender; nas frenagens, freie e reduza para a marcha pedida sem passar do giro máximo.
/// Funciona com borboletas ou câmbio H, com ou sem embreagem (escolhidos em GearSetupScene).
/// </summary>
public sealed class GearMode : GameMode
{
    public const string ModeKey = "gear";

    /// <summary>Um recorde por combinação: "gear-borboleta", "gear-h-embreagem" etc.</summary>
    public static string RecordKey(Settings s) =>
        ModeKey + (s.ShiftMethod == ShiftMethod.CambioH ? "-h" : "-borboleta") + (s.UseClutch ? "-embreagem" : "");

    public static string ConfigLabel(Settings s) =>
        (s.ShiftMethod == ShiftMethod.CambioH ? "Câmbio H" : "Borboletas") + " · " + (s.UseClutch ? "com embreagem" : "sem embreagem");

    public static string GearName(int g) => g switch { 0 => "N", < 0 => "R", _ => g + "ª" };

    enum Leg { Straight, Braking }

    public override string Key => ModeKey;
    public override string Title => "Treino de marcha";
    public override string Hint => "Suba na luz de troca, freie e reduza na marcha pedida";
    public override string KeyboardHint => kbHint;
    public override Color Accent => Theme.Green;

    // Carro: velocidade (km/h) no giro máximo e aceleração com o pé no fundo, por marcha (índice 0 = neutro)
    static readonly float[] Top = { 0, 60, 95, 130, 165, 200, 240 };
    static readonly float[] Accel = { 0, 38, 28, 21, 16, 12.5f, 10 };
    const float Idle = 0.12f;       // giro de marcha lenta (fração do máximo)
    const float ClutchIn = 0.5f;    // embreagem a partir daqui desacopla o motor
    const float PerfectLo = 0.88f;  // faixa verde: a luz de troca acende toda aqui
    const float GoodLo = 0.78f;
    const float LateLimiter = 0.3f; // segundos no limitador para a troca contar como tarde
    const int MaxRpm = 8000;
    const int LogSize = 6;

    readonly Random rng = new();
    GameContext ctx = null!;
    string kbHint = "";
    bool started, live, hMode;

    // estado do carro
    float speed, rpm = Idle, thr, brk, clutch, limiter;
    int gear;              // marcha engatada (0 = neutro)
    int lever;             // posição do câmbio H no frame anterior
    bool grindLock;        // câmbio H: arranhou ou engatou ré; a marcha só entra com a embreagem
    bool spoiled;          // a troca em andamento já foi penalizada: não ganha pontos
    float upFlash, downFlash;

    // troca em andamento (do momento em que o motor desacopla até acoplar de novo)
    bool wasDrive, shifting;
    int driveGear, fromGear;
    float shiftRpm, shiftClock;

    // tarefa atual
    Leg task = Leg.Straight;
    int target;
    float taskClock, reached, brakeLimit;

    // placar
    float score;
    int clean, total, perfect, errors, timedShifts;
    float shiftTimeSum;
    string msg = "";
    Color msgColor = Theme.Text;
    float msgClock;
    readonly List<(string Text, int Points, Color Color)> log = new();

    bool Drive => gear > 0 && clutch < ClutchIn;
    float ShiftLight => Math.Clamp((rpm - 0.55f) / (PerfectLo - 0.55f), 0f, 1f);

    public override void Update(float dt, GameContext c)
    {
        ctx = c;
        T += dt;
        live = T >= 0f;
        thr = c.In.Throttle;
        brk = c.In.Brake;
        clutch = c.In.Clutch;
        if (!started) Start(c);

        // 1) alavanca ou borboletas mudam a marcha  2) troca começa/termina  3) física
        if (hMode) UpdateLever(c.In.HGear);
        else UpdatePaddles(c.In);
        TrackShift(dt);
        Physics(dt);
        UpdateTask(dt);

        upFlash -= dt;
        downFlash -= dt;
        msgClock -= dt;

        c.Ffb.Center(25);
        // vibra no limitador, como um motor batendo no corte
        c.Ffb.Rumble(live && Drive && rpm >= 0.995f && thr > 0.3f, 18);
        c.Ffb.Leds(ShiftLight); // os LEDs do G29 viram a luz de troca
        if (T >= c.S.Duration) Finished = true;
    }

    void Start(GameContext c)
    {
        started = true;
        hMode = c.S.ShiftMethod == ShiftMethod.CambioH;
        kbHint = (hMode ? "W/S pedais · 1 a 6 e N trocam" : "W/S pedais · E sobe, Q reduz")
               + (c.S.UseClutch ? " · segure C para a embreagem" : "");
        brakeLimit = 5f / c.Speed;
        lever = c.In.HGear;
        gear = hMode ? Math.Max(0, lever) : 1;
        driveGear = gear;
        wasDrive = Drive;
        // parado em neutro: a primeira marcha engatada é a largada, sem nota
        shifting = !wasDrive;
        fromGear = 0;
        StartStraight();
    }

    // ---------- Entrada ----------

    void UpdatePaddles(WheelState i)
    {
        int dir = (i.ShiftUp ? 1 : 0) - (i.ShiftDown ? 1 : 0);
        if (i.ShiftUp) upFlash = 0.2f;
        if (i.ShiftDown) downFlash = 0.2f;
        if (dir == 0) return;
        int next = Math.Clamp(gear + dir, 1, 6);
        if (next == gear) return;
        if (NeedClutch && clutch < ClutchIn)
        {
            Error("ARRANHOU! PISE NA EMBREAGEM", 100, 40);
            return;
        }
        gear = next;
    }

    void UpdateLever(int now)
    {
        if (now == lever)
        {
            // arranhando com a alavanca na marcha: pisar na embreagem deixa entrar
            if (grindLock && now > 0 && clutch >= ClutchIn)
            {
                grindLock = false;
                gear = now;
            }
            return;
        }
        lever = now;
        grindLock = false;
        if (now == 0) { gear = 0; return; }
        if (now < 0)
        {
            gear = 0;
            grindLock = true;
            Error("RÉ COM O CARRO ANDANDO", 80, 30);
            return;
        }
        if (NeedClutch && clutch < ClutchIn)
        {
            gear = 0;
            grindLock = true;
            Error("ARRANHOU! PISE NA EMBREAGEM", 100, 40);
            return;
        }
        gear = now;
    }

    /// <summary>Na contagem dá para engatar à vontade; a embreagem só é cobrada valendo pontos.</summary>
    bool NeedClutch => ctx.S.UseClutch && live;

    /// <summary>
    /// Uma troca vai do instante em que o motor desacopla (embreagem pisada ou alavanca no neutro)
    /// até acoplar de novo. Borboleta sem embreagem troca no mesmo frame.
    /// </summary>
    void TrackShift(float dt)
    {
        bool drive = Drive;
        if (wasDrive && !drive)
        {
            shifting = true;
            fromGear = driveGear;
            shiftRpm = rpm;
            shiftClock = 0f;
        }
        else if (!wasDrive && drive)
        {
            if (shifting) Evaluate(fromGear, gear, shiftRpm, shiftClock, timed: true);
            shifting = false;
        }
        else if (drive && gear != driveGear)
        {
            Evaluate(driveGear, gear, rpm, 0f, timed: false);
        }
        if (shifting && !drive) shiftClock += dt;
        if (drive) driveGear = gear;
        wasDrive = drive;
    }

    // ---------- Física ----------

    void Physics(float dt)
    {
        if (!live)
        {
            // parado na largada: dá para acelerar em vazio
            rpm = MoveTowards(rpm, Idle + thr * (1f - Idle), 2.5f * dt);
            return;
        }
        float sp = ctx.Speed;
        float drag = 1.5f + speed * 0.02f;
        float braking = brk * 70f * sp;
        if (Drive)
        {
            float a = thr * Accel[gear] * sp - (thr < 0.05f ? 4f : 0f); // pé fora: freio-motor
            speed = Math.Clamp(speed + (a - drag - braking) * dt, 0f, Top[gear]);
            float r = speed / Top[gear];
            rpm = MathF.Max(Idle, r);
            if (r >= 0.995f && thr > 0.3f) limiter += dt;
        }
        else
        {
            speed = MathF.Max(0f, speed - (drag + braking) * dt);
            rpm = MoveTowards(rpm, Idle + thr * (1f - Idle), 2.5f * dt);
        }
    }

    // ---------- Tarefas ----------

    void StartStraight()
    {
        task = Leg.Straight;
        taskClock = 0f;
        reached = 0f;
        int lo = Math.Clamp(Math.Max(1, gear) + 1, 3, 6);
        target = rng.Next(lo, 7);
    }

    void StartBraking()
    {
        task = Leg.Braking;
        taskClock = 0f;
        int hi = Math.Max(1, gear - 1);
        int lo = Math.Clamp(gear - 3, 2, hi);
        target = rng.Next(lo, hi + 1);
    }

    void UpdateTask(float dt)
    {
        if (!live) return;
        taskClock += dt;
        if (task == Leg.Straight)
        {
            if (!Drive || gear < target) return;
            // chegou na marcha da reta: deixa o carro embalar antes da frenagem
            reached += dt;
            if (rpm >= 0.8f || reached > 2.5f) StartBraking();
        }
        else if (taskClock > brakeLimit)
        {
            Error("PERDEU A CURVA", 150, 30);
            StartStraight();
        }
    }

    // ---------- Pontuação ----------

    void Evaluate(int from, int to, float atRpm, float time, bool timed)
    {
        bool wasSpoiled = spoiled;
        spoiled = false;
        if (to == from) return;
        float lim = limiter;
        limiter = 0f;
        if (!live || from == 0 || wasSpoiled) return;

        if (to < from && speed / Top[to] > 1.02f)
        {
            Error("SOBREGIRO! FREIE ANTES", 150, 60);
            return;
        }

        if (task == Leg.Straight)
        {
            if (to < from) { Error("REDUZIU NA RETA", 80, 25); return; }
            if (to != from + 1) { Error("PULOU MARCHA", 80, 25); return; }
            if (to > target) { Error("PASSOU DA " + GearName(target), 80, 25); return; }

            (string label, int pts, Color col, bool good) =
                lim >= LateLimiter ? ("TARDE", 80, Theme.Orange, false)
                : atRpm >= PerfectLo ? ("PERFEITO", 300, Theme.Green, true)
                : atRpm >= GoodLo ? ("BOA", 180, Theme.Amber, true)
                : ("CEDO", 60, Theme.Orange, false);
            if (label == "PERFEITO") perfect++;

            int bonus = 0;
            if (timed)
            {
                timedShifts++;
                shiftTimeSum += time;
                bonus = time < 0.35f ? 100 : time < 0.7f ? 50 : 0;
            }
            Award(label + (bonus > 0 ? " · RÁPIDA" : ""), pts + bonus, col, good);
            if (good) ctx.Ffb.Bump(15); // tranquinho de marcha entrando
            return;
        }

        // frenagem
        if (to > from) { Error("SUBIU NA FRENAGEM", 80, 25); return; }
        if (to < target) { Error("REDUZIU DEMAIS", 80, 25); return; }
        if (to > target) return; // borboleta descendo uma por uma: ainda não chegou
        float left = Math.Clamp(1f - taskClock / brakeLimit, 0f, 1f);
        Award("REDUÇÃO LIMPA", 200 + (int)MathF.Round(150f * left), Theme.Green, true);
        ctx.Ffb.Bump(-15);
        StartStraight();
    }

    void Award(string label, int pts, Color col, bool good)
    {
        total++;
        if (good) clean++;
        score += pts;
        Flash(label, pts, col);
    }

    void Error(string label, int penalty, int bump)
    {
        spoiled = shifting; // a troca em andamento não ganha mais pontos
        if (!live) return;
        total++;
        errors++;
        score = MathF.Max(0f, score - penalty);
        Flash(label, -penalty, Theme.Red);
        ctx.Ffb.Bump(bump);
    }

    void Flash(string label, int pts, Color col)
    {
        msg = label;
        msgColor = col;
        msgClock = 1.3f;
        log.Insert(0, (label, pts, col));
        if (log.Count > LogSize) log.RemoveAt(log.Count - 1);
    }

    float Accuracy => total > 0 ? clean * 100f / total : 0f;

    // ---------- Desenho ----------

    public override void Draw(Rectangle a, GameContext c)
    {
        Raylib.DrawRectangleRec(a, Theme.Stage);
        float cx = a.X + a.Width / 2f;

        (string title, string sub, Color col) = Banner();
        Ui.TextCentered(title, cx, a.Y + 20, 34, col, true);
        Ui.TextCentered(sub, cx, a.Y + 64, 17, Theme.Soft);
        if (task == Leg.Braking && live)
            Ui.Bar(new Rectangle(cx - 200, a.Y + 94, 400, 8), 1f - taskClock / brakeLimit, Theme.Orange);

        DrawShiftLights(new Vector2(cx, a.Y + 132));
        DrawTach(new Vector2(a.X + 270, a.Y + 345), 150f);
        DrawLog(new Rectangle(a.X + 530, a.Y + 190, a.Width - 550, 320));
    }

    (string, string, Color) Banner()
    {
        if (hMode && gear == 0 && fromGear == 0) // ainda não saiu do lugar
            return ("ENGATE A 1ª", "Coloque a alavanca na primeira marcha", Theme.Amber);
        if (task == Leg.Braking)
            return ("FREIE E REDUZA PARA A " + GearName(target), "Reduzir com o carro rápido demais passa do giro máximo", Theme.Orange);
        if (gear >= target && Drive)
            return ("ACELERE: FREADA CHEGANDO", "Fique na " + GearName(target) + " e prepare a redução", Theme.Cyan);
        return ("SUBA ATÉ A " + GearName(target), "Troque quando todos os LEDs acenderem (faixa verde)", Theme.Green);
    }

    void DrawShiftLights(Vector2 c)
    {
        const int n = 10;
        const float gap = 34f;
        int lit = (int)MathF.Round(ShiftLight * n);
        bool full = ShiftLight >= 1f;
        for (int i = 0; i < n; i++)
        {
            var p = new Vector2(c.X + (i - (n - 1) / 2f) * gap, c.Y);
            Color on = i < 4 ? Theme.Green : i < 7 ? Theme.Amber : Theme.Red;
            bool isOn = i < lit && (!full || Ui.Blink(4));
            if (isOn) Raylib.DrawCircleV(p, 15f, Raylib.ColorAlpha(on, 0.25f));
            Raylib.DrawCircleV(p, 10f, isOn ? on : Theme.Grid);
        }
    }

    static float Ang(float r01) => (135f + Math.Clamp(r01, 0f, 1.05f) * 270f) * MathF.PI / 180f;
    static Vector2 Polar(Vector2 c, float rad, float radius) => c + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * radius;
    static void Arc(Vector2 c, float r, float thick, float from, float to, Color col) =>
        Raylib.DrawRing(c, r - thick, r, 135f + from * 270f, 135f + to * 270f, 64, col);

    void DrawTach(Vector2 c, float r)
    {
        Arc(c, r, 16f, 0f, 1f, Theme.Grid);
        Arc(c, r, 16f, GoodLo, PerfectLo, Raylib.ColorAlpha(Theme.Amber, 0.55f));
        Arc(c, r, 16f, PerfectLo, 0.985f, Theme.Green);
        Arc(c, r, 16f, 0.985f, 1f, Theme.Red);

        for (int k = 0; k <= 8; k++)
        {
            float ang = Ang(k / 8f);
            Raylib.DrawLineEx(Polar(c, ang, r - 20), Polar(c, ang, r - 30), 2f, Theme.Border2);
            Vector2 lp = Polar(c, ang, r - 46);
            Ui.TextCentered(k.ToString(), lp.X, lp.Y - 9, 18, k == 8 ? Theme.Red : Theme.Muted, true);
        }

        // ponteiro
        float na = Ang(rpm);
        Raylib.DrawLineEx(c, Polar(c, na, r - 8), 4f, Theme.Text);
        Raylib.DrawCircleV(c, 7f, Theme.Text);

        string g = gear == 0 ? "N" : gear.ToString();
        Color gc = gear == 0 ? Theme.Muted : Theme.Text;
        Ui.PixelCentered(g, c.X, c.Y - 92, 64, gc, glow: true);
        Ui.TextCentered((int)MathF.Round(speed) + " km/h", c.X, c.Y + 30, 24, Theme.Text, true);
        Ui.TextCentered(Fmt.Score(MathF.Round(rpm * MaxRpm / 100f) * 100f) + " rpm", c.X, c.Y + 92, 16, Theme.Muted, true);
    }

    void DrawLog(Rectangle r)
    {
        if (msgClock > 0f)
        {
            Ui.Text(msg, r.X, r.Y, 26, msgColor, true);
        }
        float y = r.Y + 60;
        Ui.Text("ÚLTIMAS TROCAS", r.X, y, 13, Theme.Muted, true);
        y += 26;
        for (int i = 0; i < log.Count; i++)
        {
            var row = new Rectangle(r.X, y + i * 38, r.Width, 32);
            Ui.RoundRect(row, 6, Theme.PanelDark);
            Ui.Text(log[i].Text, row.X + 10, row.Y + 7, 15, i == 0 ? log[i].Color : Theme.Soft, true);
            string p = (log[i].Points > 0 ? "+" : "") + log[i].Points;
            Ui.TextRight(p, row.X + row.Width - 10, row.Y + 7, 15, log[i].Points >= 0 ? Theme.Text : Theme.Red, true);
        }
        if (log.Count == 0)
            Ui.Text("Nenhuma troca ainda", r.X, y + 6, 15, Theme.Muted);
    }

    public override float DrawAside(Rectangle area, GameContext c)
    {
        var r = new Rectangle(area.X, area.Y, area.Width, 210);
        Ui.Panel(r, radius: 10);
        Ui.Text(ConfigLabel(c.S).ToUpperInvariant(), r.X + 18, r.Y + 14, 13, Theme.Muted, true);

        var box = new Rectangle(r.X + 18, r.Y + 50, 150, 140);
        if (hMode) DrawGate(box, c.In.HGear);
        else DrawPaddles(box);

        // pedais
        float bx = r.X + 196, by = r.Y + 44, bh = 132;
        (string, float, Color)[] pedals = { ("ACE", thr, Theme.Cyan), ("FRE", brk, Theme.Amber), ("EMB", clutch, Theme.Violet) };
        for (int i = 0; i < pedals.Length; i++)
        {
            var bar = new Rectangle(bx + i * 40, by, 24, bh);
            Ui.RoundRect(bar, 4, Theme.Grid);
            float h = bh * pedals[i].Item2;
            Raylib.DrawRectangleRec(new Rectangle(bar.X, bar.Y + bh - h, bar.Width, h), pedals[i].Item3);
            Ui.TextCentered(pedals[i].Item1, bar.X + bar.Width / 2f, by + bh + 10, 12, Theme.Muted, true);
        }
        if (c.S.UseClutch)
        {
            // linha que a embreagem precisa passar para a marcha entrar
            float ly = by + bh * (1f - ClutchIn);
            Raylib.DrawRectangleRec(new Rectangle(bx + 80 - 4, ly - 1, 32, 2), Theme.Text);
        }
        return r.Height;
    }

    void DrawGate(Rectangle b, int pos)
    {
        float[] xs = { b.X + 20, b.X + b.Width / 2f, b.X + b.Width - 20 };
        float top = b.Y + 14, mid = b.Y + b.Height / 2f, bot = b.Y + b.Height - 14;
        foreach (float x in xs) Raylib.DrawLineEx(new Vector2(x, top), new Vector2(x, bot), 4f, Theme.Border2);
        Raylib.DrawLineEx(new Vector2(xs[0], mid), new Vector2(xs[2], mid), 4f, Theme.Border2);
        string[] up = { "1", "3", "5" }, down = { "2", "4", "6/R" };
        for (int i = 0; i < 3; i++)
        {
            Ui.TextCentered(up[i], xs[i], top - 22, 14, Theme.Soft, true);
            Ui.TextCentered(down[i], xs[i], bot + 6, 14, Theme.Soft, true);
        }

        Vector2 knob = pos switch
        {
            0 => new Vector2(xs[1], mid),
            < 0 => new Vector2(xs[2], bot),
            _ => new Vector2(xs[(pos - 1) / 2], pos % 2 == 1 ? top : bot),
        };
        Color kc = grindLock ? Theme.Red : gear > 0 ? Theme.Green : Theme.Text;
        Raylib.DrawCircleV(knob, 11f, kc);
    }

    void DrawPaddles(Rectangle b)
    {
        var l = new Rectangle(b.X, b.Y + 30, 40, 80);
        var r = new Rectangle(b.X + b.Width - 40, b.Y + 30, 40, 80);
        Ui.RoundRect(l, 8, downFlash > 0 ? Theme.Orange : Theme.Grid);
        Ui.RoundRect(r, 8, upFlash > 0 ? Theme.Green : Theme.Grid);
        Ui.TextCentered("-", l.X + 20, l.Y + 26, 26, Theme.Text, true);
        Ui.TextCentered("+", r.X + 20, r.Y + 26, 26, Theme.Text, true);
        Ui.TextCentered("REDUZ", l.X + 20, l.Y + l.Height + 8, 11, Theme.Muted, true);
        Ui.TextCentered("SOBE", r.X + 20, r.Y + r.Height + 8, 11, Theme.Muted, true);
        Ui.PixelCentered(GearName(gear).Replace("ª", ""), b.X + b.Width / 2f, b.Y + 46, 40, Theme.Text);
    }

    public override IReadOnlyList<HudItem> Hud(GameContext c) => new[]
    {
        new HudItem("Pontos", Fmt.Score(score), Theme.Text),
        new HudItem("Marcha", GearName(gear), Theme.Text),
        new HudItem(task == Leg.Braking ? "Reduza para" : "Suba até", GearName(target), task == Leg.Braking ? Theme.Orange : Theme.Green),
        new HudItem("Tempo", TimeLeft(c), Theme.Text),
    };

    public override IReadOnlyList<HudItem> Info(GameContext c) => new[]
    {
        new HudItem("Velocidade", (int)MathF.Round(speed) + " km/h", Theme.Text),
        new HudItem("Embreagem", Fmt.Pct(clutch), Theme.Violet),
        new HudItem("Trocas limpas", clean + "/" + total, Theme.Green),
        new HudItem("Erros", errors.ToString(), errors > 0 ? Theme.Red : Theme.Text),
    };

    public override GameResult Result(GameContext c)
    {
        int stars = total < 3 ? 0 : StarRating.FromAccuracy(Accuracy);
        HudItem third = timedShifts > 0
            ? new HudItem("Troca média", (int)MathF.Round(shiftTimeSum / timedShifts * 1000f) + " ms", Theme.Text)
            : new HudItem("Erros", errors.ToString(), Theme.Text);
        return new GameResult(RecordKey(c.S), Title, Accent, (int)MathF.Round(score), stars, new[]
        {
            new HudItem("Acerto", (int)MathF.Round(Accuracy) + "%", Theme.Text),
            new HudItem("Perfeitas", perfect.ToString(), Theme.Text),
            third,
        });
    }

    static float MoveTowards(float v, float target, float step) =>
        MathF.Abs(target - v) <= step ? target : v + MathF.Sign(target - v) * step;
}
