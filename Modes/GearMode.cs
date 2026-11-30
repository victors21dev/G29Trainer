using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.UI;

namespace G29Trainer.Modes;

/// <summary>
/// Treino de marcha: um carro simulado com conta-giros e velocímetro. Nas retas, suba marcha quando
/// a luz de troca acender. Depois vêm as placas de freada (3, 2, 1), o ponto de freada ("FREIE!")
/// e as reduções: cada uma só é liberada quando a velocidade cabe na marcha de baixo, e o jogo
/// avisa na hora ("REDUZA AGORA", bipe e LEDs piscando). Chegue na curva na marcha pedida.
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

    /// <summary>Reta (subir marcha) → placas de freada → frenagem com reduções até a curva.</summary>
    enum Leg { Straight, Approach, Braking }

    public override string Key => ModeKey;
    public override string Title => "Treino de marcha";
    public override string Hint => "Suba na luz de troca; na frenagem, reduza quando o jogo avisar";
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
    const int LogSize = 3;
    const float SpeedoMax = 260f;   // fundo de escala do velocímetro (km/h)
    const float LockBrake = 0.85f;  // freio acima disso trava o pneu (com o carro andando)
    const float LimitBrake = 0.65f; // daqui até LockBrake: frenagem forte, no limite
    const float DownRpm = 0.9f;     // a redução para g libera quando o giro em g fica até aqui
    const float OnTime = 0.9f;      // segundos depois de liberar para a redução contar "na hora"
    const float CornerRpm = 0.8f;   // velocidade da curva: giro da marcha pedida até aqui
    const float BrakeReact = 0.45f; // segundos depois do "FREIE!" para contar "freou na hora"

    readonly Random rng = new();
    GameContext ctx = null!;
    string kbHint = "";
    bool started, live, hMode;

    // estado do carro
    float speed, rpm = Idle, thr, brk, clutch, limiter;
    float lockup;          // 0..1: quanto o pneu está travando
    int soundGear;         // última marcha que tocou o "clunk"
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
    int target;            // reta: marcha até onde subir; placas e frenagem: marcha da curva
    float taskClock, reached, brakeLimit, approachLen;
    int board;             // placa de freada da vez (3, 2, 1)
    int brakeFrom;         // marcha no início da frenagem (topo do plano de reduções)
    float brakeAt;         // quando o jogador pisou no freio depois do "FREIE!" (-1 = ainda não)
    readonly float[] openAt = new float[7]; // quando a redução para cada marcha liberou (-1 = ainda não)
    int prompt;            // marcha que o jogo está mandando reduzir agora (0 = nenhuma)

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

        float sp01 = Math.Clamp(speed / Top[6], 0f, 1f);
        bool atLimiter = live && Drive && rpm >= 0.995f && thr > 0.3f;

        // Force feedback. Frenagem: o peso vai para a frente e o volante fica mais pesado
        // (quanto mais freio e mais velocidade, mais pesado). Perto de travar, uma vibração leve;
        // pneu travado, vibração forte. No limitador, vibra como motor batendo no corte.
        c.Ffb.Center(25 + (int)MathF.Round(40f * brk * sp01));
        bool nearLock = live && speed > 25f && brk > LimitBrake;
        int rumble = lockup > 0f ? 30 : atLimiter ? 18 : nearLock ? 8 : 0;
        c.Ffb.Rumble(rumble > 0, rumble);
        // os LEDs do G29 viram a luz de troca; na frenagem, piscam todos quando é hora de reduzir
        c.Ffb.Leds(prompt > 0 ? (Ui.Blink(5) ? 1f : 0f) : ShiftLight);

        // Som: motor (com vento e pneu chiando) e o "clunk" de cada marcha que entra
        c.Audio.Engine(rpm, Drive ? thr : thr * 0.5f, atLimiter, sp01, lockup);
        if (gear != soundGear)
        {
            if (gear > 0) c.Audio.Play(Sfx.Shift);
            soundGear = gear;
        }
        if (T >= c.S.Duration) Finished = true;
    }

    void Start(GameContext c)
    {
        started = true;
        hMode = c.S.ShiftMethod == ShiftMethod.CambioH;
        kbHint = (hMode ? "W/S pedais · 1 a 6 e N trocam" : "W/S pedais · E sobe, Q reduz")
               + (c.S.UseClutch ? " · segure C para a embreagem" : "");
        brakeLimit = 4.5f / c.Speed;
        approachLen = 2.4f / c.Speed;
        lever = c.In.HGear;
        gear = hMode ? Math.Max(0, lever) : 1;
        driveGear = gear;
        soundGear = gear;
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
            Error("ARRANHOU! EMBREAGEM", 100, 40, Sfx.Grind);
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
            Error("RÉ COM O CARRO ANDANDO", 80, 30, Sfx.Grind);
            return;
        }
        if (NeedClutch && clutch < ClutchIn)
        {
            gear = 0;
            grindLock = true;
            Error("ARRANHOU! EMBREAGEM", 100, 40, Sfx.Grind);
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
            lockup = 0f;
            return;
        }
        float sp = ctx.Speed;
        float drag = 1.5f + speed * 0.02f;
        // pneu travado freia menos: o melhor é frear forte sem passar de LockBrake
        lockup = speed > 25f ? Math.Clamp((brk - LockBrake) / (1f - LockBrake), 0f, 1f) : 0f;
        float braking = brk * 70f * sp * (1f - 0.35f * lockup);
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

    /// <summary>Placas de freada: avisa a marcha da curva e conta 3, 2, 1 até o ponto de freada.</summary>
    void StartApproach()
    {
        task = Leg.Approach;
        taskClock = 0f;
        board = 3;
        brakeFrom = gear;
        int hi = Math.Max(1, gear - 1);
        int lo = Math.Clamp(gear - 3, 2, hi);
        target = rng.Next(lo, hi + 1);
        ctx.Audio.Play(Sfx.Tick);
    }

    void StartBraking()
    {
        task = Leg.Braking;
        taskClock = 0f;
        brakeFrom = Math.Max(gear, driveGear);
        brakeAt = -1f;
        prompt = 0;
        Array.Fill(openAt, -1f);
        ctx.Audio.Play(Sfx.Brake);
    }

    static float OpenSpeed(int g) => Top[g] * DownRpm;
    static float CornerSpeed(int g) => Top[g] * CornerRpm;

    /// <summary>Marcha engatada, ou a última engatada se a alavanca está no neutro no meio da troca.</summary>
    int CurrentGear => gear > 0 ? gear : driveGear;

    /// <summary>
    /// Para qual marcha reduzir agora. Borboleta: a de baixo, quando liberar.
    /// Câmbio H: a mais baixa já liberada (dá para pular marcha).
    /// </summary>
    int NextDown()
    {
        int cur = CurrentGear;
        if (cur <= target) return 0;
        if (!hMode) return openAt[cur - 1] >= 0f ? cur - 1 : 0;
        for (int g = target; g < cur; g++)
            if (openAt[g] >= 0f) return g;
        return 0;
    }

    void UpdateTask(float dt)
    {
        if (!live) return;
        taskClock += dt;
        switch (task)
        {
            case Leg.Straight:
                if (!Drive || gear < target) return;
                // chegou na marcha da reta: deixa o carro embalar e chama as placas
                reached += dt;
                if (rpm >= 0.75f || reached > 1.5f) StartApproach();
                break;

            case Leg.Approach:
                int b = 3 - (int)(taskClock / (approachLen / 3f));
                if (b < board && b >= 1) { board = b; ctx.Audio.Play(Sfx.Tick); }
                if (taskClock >= approachLen) StartBraking();
                break;

            case Leg.Braking:
                UpdateBraking();
                break;
        }
    }

    void UpdateBraking()
    {
        // pisou no freio: na hora ou atrasado
        if (brakeAt < 0f && brk > 0.3f)
        {
            brakeAt = taskClock;
            if (brakeAt <= BrakeReact) Award("FREOU NA HORA", 80, Theme.Green, true, Sfx.Good);
            else Award("FREOU ATRASADO", 20, Theme.Orange, false, Sfx.Hit);
        }

        // libera as reduções conforme a velocidade cai
        for (int g = target; g < 7; g++)
            if (openAt[g] < 0f && speed <= OpenSpeed(g)) openAt[g] = taskClock;

        int next = NextDown();
        if (next != prompt)
        {
            if (next > 0) ctx.Audio.Play(Sfx.Down); // "reduza agora"
            prompt = next;
        }

        bool inGear = CurrentGear == target && !shifting;
        if (inGear && speed <= CornerSpeed(target))
        {
            float left = Math.Clamp(1f - taskClock / brakeLimit, 0f, 1f);
            Award("CURVA LIMPA", 150 + (int)MathF.Round(100f * left), Theme.Green, true, Sfx.Perfect);
            EndBraking();
        }
        else if (taskClock > brakeLimit)
        {
            if (CurrentGear > target) Error("NÃO REDUZIU A TEMPO", 150, 30, Sfx.Miss);
            else Error("ENTROU RÁPIDO DEMAIS", 150, 30, Sfx.Miss);
            EndBraking();
        }
    }

    void EndBraking()
    {
        prompt = 0;
        StartStraight();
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
            Error("SOBREGIRO! FREIE ANTES", 150, 60, Sfx.OverRev);
            return;
        }

        if (task == Leg.Approach)
        {
            if (to < from) Error("REDUZIU ANTES DA FREADA", 80, 25);
            else Error("PASSOU DA " + GearName(from), 80, 25);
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
            Sfx sfx = label == "PERFEITO" ? Sfx.Perfect : good ? Sfx.Good : Sfx.Hit;
            Award(label + (bonus > 0 ? " · RÁPIDA" : ""), pts + bonus, col, good, sfx);
            if (good) ctx.Ffb.Bump(15); // tranquinho de marcha entrando
            return;
        }

        // frenagem: cada redução é julgada pela hora em que foi liberada
        if (to > from) { Error("SUBIU NA FRENAGEM", 80, 25); return; }
        if (to < target) { Error("REDUZIU DEMAIS", 80, 25); return; }
        float open = openAt[to];
        if (open < 0f) Award("REDUZIU CEDO", 40, Theme.Orange, false, Sfx.Hit);
        else if (taskClock - open <= OnTime) Award("REDUÇÃO NA HORA", 150, Theme.Green, true, Sfx.Good);
        else Award("REDUÇÃO ATRASADA", 60, Theme.Amber, false, Sfx.Hit);
        ctx.Ffb.Bump(-12); // freio-motor puxando
    }

    void Award(string label, int pts, Color col, bool good, Sfx sfx)
    {
        total++;
        if (good) clean++;
        score += pts;
        Flash(label, pts, col);
        ctx.Audio.Play(sfx, pitch: good ? 1f : 0.85f);
    }

    void Error(string label, int penalty, int bump, Sfx sfx = Sfx.Error)
    {
        spoiled = shifting; // a troca em andamento não ganha mais pontos
        if (!live) return;
        total++;
        errors++;
        score = MathF.Max(0f, score - penalty);
        Flash(label, -penalty, Theme.Red);
        ctx.Ffb.Bump(bump);
        ctx.Audio.Play(sfx);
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
        {
            // distância até a curva
            Ui.Bar(new Rectangle(cx - 200, a.Y + 94, 400, 8), 1f - taskClock / brakeLimit, Theme.Orange);
            Ui.Text("CURVA", cx + 210, a.Y + 89, 13, Theme.Orange, true);
        }

        DrawShiftLights(new Vector2(cx, a.Y + 126));
        if (msgClock > 0f) Ui.TextCentered(msg, cx, a.Y + 152, 24, msgColor, true);

        DrawTach(new Vector2(cx - 200, a.Y + 340), 140f);
        DrawSpeedo(new Vector2(cx + 200, a.Y + 340), 140f);
        if (task != Leg.Straight && live) DrawPlan(cx, a.Y + 196);
        DrawLog(new Rectangle(a.X + 12, a.Y + a.Height - 52, a.Width - 24, 40));
    }

    (string, string, Color) Banner()
    {
        if (hMode && gear == 0 && fromGear == 0) // ainda não saiu do lugar
            return ("ENGATE A 1ª", "Coloque a alavanca na primeira marcha", Theme.Amber);

        switch (task)
        {
            case Leg.Approach:
                return ("FREADA EM " + board, "Curva na " + GearName(target) + ". Continue acelerando até a placa", Theme.Amber);

            case Leg.Braking:
                if (brakeAt < 0f)
                    return ("FREIE!", "Pise forte no freio, sem travar o pneu", Theme.Red);
                if (prompt > 0)
                    return ("REDUZA PARA A " + GearName(prompt) + " AGORA", "A velocidade já cabe na " + GearName(prompt), Theme.Green);
                if (CurrentGear > target)
                {
                    int nxt = CurrentGear - 1;
                    return ("FREANDO... ESPERE", "A " + GearName(nxt) + " libera abaixo de " + (int)OpenSpeed(nxt) + " km/h (faixa verde)", Theme.Amber);
                }
                return ("CONTINUE FREANDO", "Entre na curva abaixo de " + (int)CornerSpeed(target) + " km/h", Theme.Amber);
        }

        if (gear >= target && Drive)
            return ("ACELERE", "Fique na " + GearName(target) + ": a freada vem aí", Theme.Cyan);
        return ("SUBA ATÉ A " + GearName(target), "Troque quando todos os LEDs acenderem (faixa verde)", Theme.Green);
    }

    /// <summary>
    /// Coluna entre os mostradores: da marcha do início da frenagem até a da curva.
    /// Cada redução mostra a velocidade em que libera; a liberada pisca "AGORA".
    /// </summary>
    void DrawPlan(float cx, float y)
    {
        Ui.TextCentered("REDUÇÕES", cx, y, 13, Theme.Muted, true);
        y += 22;
        const float w = 104f, h = 40f, gap = 8f;
        int cur = CurrentGear;
        for (int g = Math.Max(brakeFrom, cur); g >= target; g--)
        {
            var r = new Rectangle(cx - w / 2f, y, w, h);
            bool done = g > cur;
            bool now = g == cur;
            bool isPrompt = g == prompt;
            bool open = task == Leg.Braking && openAt[g] >= 0f;

            Color fill = isPrompt && Ui.Blink(3) ? new Color(12, 52, 30, 255) : Theme.PanelDark;
            Color border = now ? Theme.Text : isPrompt ? Theme.Green : Theme.Border;
            Ui.RoundRect(r, 8, fill);
            Ui.RoundRectLines(r, 8, now || isPrompt ? 2.5f : 1.5f, border);

            Color gc = done ? Theme.Muted : now ? Theme.Text : open ? Theme.Green : Theme.Soft;
            Ui.Text(GearName(g), r.X + 12, r.Y + 9, 20, gc, true);
            string right = done ? "OK" : now ? "ATUAL" : isPrompt ? "AGORA" : open ? "LIVRE" : "< " + (int)OpenSpeed(g);
            Color rc = isPrompt ? Theme.Green : done ? Theme.Muted : now ? Theme.Text : Theme.Soft;
            Ui.TextRight(right, r.X + r.Width - 10, r.Y + 12, 14, rc, true);
            y += h + gap;
        }
        if (task == Leg.Braking && cur == target)
            Ui.TextCentered("curva < " + (int)CornerSpeed(target), cx, y + 2, 13, Theme.Soft, true);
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
            Vector2 lp = Polar(c, ang, r - 44);
            Ui.TextCentered(k.ToString(), lp.X, lp.Y - 9, 18, k == 8 ? Theme.Red : Theme.Muted, true);
        }
        Ui.TextCentered("x1000 RPM", c.X, c.Y - 52, 12, Theme.Muted, true);

        Needle(c, rpm, r);
        string g = gear == 0 ? "N" : gear.ToString();
        Ui.PixelCentered(g, c.X, c.Y + 18, 52, gear == 0 ? Theme.Muted : Theme.Text, glow: true);
        Ui.TextCentered(Fmt.Score(MathF.Round(rpm * MaxRpm / 100f) * 100f) + " rpm", c.X, c.Y + 88, 15, Theme.Muted, true);
    }

    void DrawSpeedo(Vector2 c, float r)
    {
        float V(float kmh) => kmh / SpeedoMax;
        Arc(c, r, 16f, 0f, 1f, Theme.Grid);

        // nas placas e na frenagem, a faixa verde mostra até onde a próxima redução está liberada
        // (ou, já na marcha da curva, a velocidade de entrada na curva)
        bool braking = task != Leg.Straight && live;
        int cur = CurrentGear;
        float safe = cur > target ? OpenSpeed(cur - 1) : CornerSpeed(target);
        if (braking) Arc(c, r, 16f, 0f, V(safe), Raylib.ColorAlpha(Theme.Green, 0.6f));
        // velocidade atual preenchendo o arco
        Arc(c, r - 20f, 5f, 0f, Math.Clamp(V(speed), 0f, 1f), Theme.Cyan);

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

        Needle(c, V(speed), r);
        Color sc = braking ? (speed <= safe ? Theme.Green : Theme.Orange) : Theme.Text;
        Ui.PixelCentered(((int)MathF.Round(speed)).ToString(), c.X, c.Y + 22, 40, sc, glow: true);

        // aviso de frenagem: no limite (bom) ou travando (perde frenagem)
        if (lockup > 0f)
        {
            if (Ui.Blink(3)) Ui.TextCentered("PNEU TRAVANDO", c.X, c.Y + 88, 15, Theme.Red, true);
        }
        else if (live && speed > 25f && brk > LimitBrake)
            Ui.TextCentered("FREIO NO LIMITE", c.X, c.Y + 88, 15, Theme.Amber, true);
    }

    static void Needle(Vector2 c, float v01, float r)
    {
        float na = Ang(v01);
        Raylib.DrawLineEx(Polar(c, na, 18f), Polar(c, na, r - 8), 4f, Theme.Text);
        Ui.Ring(c, 9f, 3f, Theme.Text);
    }

    /// <summary>As últimas trocas, lado a lado embaixo dos mostradores.</summary>
    void DrawLog(Rectangle r)
    {
        if (log.Count == 0)
        {
            Ui.TextCentered("Suas trocas aparecem aqui", r.X + r.Width / 2f, r.Y + 11, 15, Theme.Muted);
            return;
        }
        const float gap = 10f;
        float w = (r.Width - gap * (LogSize - 1)) / LogSize;
        for (int i = 0; i < log.Count; i++)
        {
            var row = new Rectangle(r.X + i * (w + gap), r.Y, w, r.Height);
            Ui.RoundRect(row, 6, Theme.PanelDark);
            Ui.Text(log[i].Text, row.X + 10, row.Y + 11, 14, i == 0 ? log[i].Color : Theme.Soft, true);
            string p = (log[i].Points > 0 ? "+" : "") + log[i].Points;
            Ui.TextRight(p, row.X + row.Width - 10, row.Y + 11, 14, log[i].Points >= 0 ? Theme.Text : Theme.Red, true);
        }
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
        new HudItem(task == Leg.Straight ? "Suba até" : "Curva na", GearName(target), task == Leg.Straight ? Theme.Green : Theme.Orange),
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
