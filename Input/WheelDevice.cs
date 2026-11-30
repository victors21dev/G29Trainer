using Raylib_cs;
using G29Trainer.Native;

namespace G29Trainer.Input;

/// <summary>Navegação de menus (borda de subida: true só no frame em que foi pressionado).</summary>
public struct NavInput
{
    public bool Select, Back, Up, Down, Left, Right;
}

/// <summary>Entrada já normalizada: volante em graus, pedais de 0 a 1.</summary>
public sealed class WheelState
{
    public bool Connected;
    public float WheelDeg;
    public float Throttle, Brake, Clutch;
    public readonly float[] Axes = new float[8];
    /// <summary>Botões brutos do SDK (0..31), para diagnóstico na calibração.</summary>
    public readonly bool[] Buttons = new bool[32];
    /// <summary>D-pad em centésimos de grau (0 = cima, 9000 = direita); outro valor = solto.</summary>
    public uint Pov = uint.MaxValue;
    public NavInput Nav;
    /// <summary>Borboletas (borda de subida: true só no frame em que foram puxadas).</summary>
    public bool ShiftUp, ShiftDown;
    /// <summary>Posição do câmbio H: 0 = neutro, 1..6 = marcha, -1 = ré.</summary>
    public int HGear;
}

/// <summary>O que os modos de jogo podem pedir ao motor do volante.</summary>
public interface IForceFeedback
{
    /// <summary>Mola que puxa o volante até o ângulo-alvo.</summary>
    void Guide(float targetDeg, float wheelDeg, float gain);
    /// <summary>Mola de centralização (0–100).</summary>
    void Center(int strength);
    /// <summary>Tranco lateral único (-100..100).</summary>
    void Bump(int magnitude);
    /// <summary>Vibração de estrada de terra enquanto on = true.</summary>
    void Rumble(bool on, int magnitude);
    /// <summary>LEDs de RPM do G29 (0..1).</summary>
    void Leds(float fraction);
    /// <summary>Para todos os efeitos de força.</summary>
    void Release();
    void StopAll();
    float LastForce { get; }
    string LastEffect { get; }
}

/// <summary>
/// G29 via Logitech Steering Wheel SDK, com teclado como reserva.
/// Teclado: A/D ou setas = volante, W/↑ = acelerador, S/↓ = freio, C = embreagem,
/// E/Q = borboletas, 1 a 6, R e N (ou 0) = câmbio H.
/// </summary>
public sealed class WheelDevice : IForceFeedback, IDisposable
{
    const int Index = 0;
    readonly Settings s;
    readonly WheelState st = new();
    bool sdkOk, rumbling;
    int appliedRange = -1;
    float kbWheel, kbThr, kbBrk, kbClutch;
    int kbGear;
    bool prevSelect, prevBack, prevUp, prevDown, prevFocused = true;
    uint prevPov = uint.MaxValue;

    public string SdkStatus { get; private set; } = "SDK não iniciado";
    public float LastForce { get; private set; }
    public string LastEffect { get; private set; } = "-";
    public bool SdkReady => sdkOk;

    public WheelDevice(Settings settings) => s = settings;

    public void Init(IntPtr hwnd)
    {
        try
        {
            sdkOk = LogitechGSDK.LogiSteeringInitializeWithWindow(false, hwnd);
            SdkStatus = sdkOk ? "SDK Logitech ativo" : "SDK não iniciou (G HUB aberto?)";
        }
        catch (DllNotFoundException) { SdkStatus = "DLL do SDK não encontrada"; }
        catch (EntryPointNotFoundException) { SdkStatus = "DLL do SDK incompatível"; }
        catch (BadImageFormatException) { SdkStatus = "DLL do SDK é 32 bits (use a x64)"; }
    }

    /// <summary>Força reaplicar a faixa de operação no próximo frame.</summary>
    public void RequestRangeApply() => appliedRange = -1;

    bool Active => sdkOk && st.Connected && s.FfbEnabled && Raylib.IsWindowFocused();
    int Sign => s.InvertFfb ? -1 : 1;
    int Max => Math.Clamp(s.MaxForce, 0, 100);

    public WheelState Poll(float dt)
    {
        bool connected = false, padSelect = false, padBack = false, padUp = false, padDown = false;
        int shifter = 0;
        uint pov = uint.MaxValue;

        if (sdkOk && LogitechGSDK.LogiUpdate() && LogitechGSDK.LogiIsConnected(Index))
        {
            connected = true;
            DIJOYSTATE2ENGINES js = LogitechGSDK.GetState(Index);
            int[] raw = { js.lX, js.lY, js.lZ, js.lRx, js.lRy, js.lRz, js.rglSlider[0], js.rglSlider[1] };
            for (int i = 0; i < raw.Length; i++)
                st.Axes[i] = Math.Clamp(raw[i] / 32767f, -1f, 1f);
            padSelect = Button(js, s.ButtonSelect);
            padBack = Button(js, s.ButtonBack);
            padUp = Button(js, s.ButtonShiftUp);
            padDown = Button(js, s.ButtonShiftDown);
            shifter = ShifterGear(js);
            pov = js.rgdwPOV[0];
            for (int i = 0; i < st.Buttons.Length; i++) st.Buttons[i] = Button(js, i);

            if (appliedRange != s.Range)
            {
                LogitechGSDK.LogiSetOperatingRange(Index, Math.Clamp(s.Range, 40, 900));
                appliedRange = s.Range;
            }
        }
        else
        {
            Array.Clear(st.Axes);
            Array.Clear(st.Buttons);
            appliedRange = -1;
        }
        st.Connected = connected;
        st.Pov = pov;

        // Segurança: no instante em que a janela perde o foco, para tudo.
        // (Active já bloqueia efeitos novos, mas um efeito em andamento continuaria.)
        bool focused = Raylib.IsWindowFocused();
        if (prevFocused && !focused) StopAll();
        prevFocused = focused;

        // Teclado (reserva e testes sem volante)
        float half = s.Range / 2f;
        bool left = Raylib.IsKeyDown(KeyboardKey.A) || Raylib.IsKeyDown(KeyboardKey.Left);
        bool right = Raylib.IsKeyDown(KeyboardKey.D) || Raylib.IsKeyDown(KeyboardKey.Right);
        if (left ^ right) kbWheel += (right ? 1f : -1f) * 260f * dt;
        else kbWheel = MoveTowards(kbWheel, 0f, 200f * dt);
        kbWheel = Math.Clamp(kbWheel, -half, half);
        bool gas = Raylib.IsKeyDown(KeyboardKey.W) || Raylib.IsKeyDown(KeyboardKey.Up);
        bool brake = Raylib.IsKeyDown(KeyboardKey.S) || Raylib.IsKeyDown(KeyboardKey.Down);
        kbThr = MoveTowards(kbThr, gas ? 1f : 0f, 6f * dt);
        kbBrk = brake ? MoveTowards(kbBrk, 1f, 1.6f * dt) : MoveTowards(kbBrk, 0f, 1.2f * dt);
        kbClutch = MoveTowards(kbClutch, Raylib.IsKeyDown(KeyboardKey.C) ? 1f : 0f, 8f * dt);
        kbGear = KeyboardGear(kbGear);

        if (connected)
        {
            st.WheelDeg = Axis(s.WheelAxis) * half;
            st.Throttle = Pedal(Axis(s.ThrottleAxis));
            st.Brake = Pedal(Axis(s.BrakeAxis));
            st.Clutch = Pedal(Axis(s.ClutchAxis));
        }
        else
        {
            st.WheelDeg = kbWheel;
            st.Throttle = kbThr;
            st.Brake = kbBrk;
            st.Clutch = kbClutch;
        }

        st.ShiftUp = Raylib.IsKeyPressed(KeyboardKey.E) || (padUp && !prevUp);
        st.ShiftDown = Raylib.IsKeyPressed(KeyboardKey.Q) || (padDown && !prevDown);
        // a alavanca de verdade tem prioridade; sem ela, vale a marcha escolhida no teclado
        st.HGear = shifter != 0 ? shifter : kbGear;

        st.Nav = new NavInput
        {
            Select = Raylib.IsKeyPressed(KeyboardKey.Enter) || (padSelect && !prevSelect),
            Back = Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsKeyPressed(KeyboardKey.Backspace) || (padBack && !prevBack),
            Up = Raylib.IsKeyPressed(KeyboardKey.Up) || PovPressed(pov, 0),
            Right = Raylib.IsKeyPressed(KeyboardKey.Right) || PovPressed(pov, 9000),
            Down = Raylib.IsKeyPressed(KeyboardKey.Down) || PovPressed(pov, 18000),
            Left = Raylib.IsKeyPressed(KeyboardKey.Left) || PovPressed(pov, 27000),
        };
        prevSelect = padSelect;
        prevBack = padBack;
        prevUp = padUp;
        prevDown = padDown;
        prevPov = pov;
        return st;
    }

    /// <summary>Marcha do Driving Force Shifter: cada posição da alavanca é um botão.</summary>
    int ShifterGear(DIJOYSTATE2ENGINES js)
    {
        for (int slot = 0; slot < Settings.ShifterSlots; slot++)
            if (Button(js, s.ShifterButtons[slot]))
                return slot == Settings.ShifterSlots - 1 ? -1 : slot + 1;
        return 0;
    }

    /// <summary>Câmbio H no teclado: a última tecla apertada fica "engatada".</summary>
    static int KeyboardGear(int current)
    {
        KeyboardKey[] keys = { KeyboardKey.One, KeyboardKey.Two, KeyboardKey.Three, KeyboardKey.Four, KeyboardKey.Five, KeyboardKey.Six };
        for (int i = 0; i < keys.Length; i++)
            if (Raylib.IsKeyPressed(keys[i])) return i + 1;
        if (Raylib.IsKeyPressed(KeyboardKey.R)) return -1;
        if (Raylib.IsKeyPressed(KeyboardKey.N) || Raylib.IsKeyPressed(KeyboardKey.Zero)) return 0;
        return current;
    }

    float Axis(int i) => st.Axes[Math.Clamp(i, 0, st.Axes.Length - 1)];
    float Pedal(float v) => Math.Clamp(s.InvertPedals ? (1f - v) / 2f : (v + 1f) / 2f, 0f, 1f);
    static bool Button(DIJOYSTATE2ENGINES js, int i) => i >= 0 && i < 128 && (js.rgbButtons[i] & 0x80) != 0;
    bool PovPressed(uint pov, uint dir) => pov == dir && prevPov != dir;

    static float MoveTowards(float v, float target, float step) =>
        MathF.Abs(target - v) <= step ? target : v + MathF.Sign(target - v) * step;

    // ---------- Force feedback ----------
    // Orçamento de força: o volante SOMA os efeitos ativos (mola + tranco + vibração).
    // Para a soma nunca passar de MaxForce, tranco e vibração reservam uma fatia
    // do orçamento e a mola usa só o que sobra.

    const double BumpSeconds = 0.3; // margem para o tranco do SDK terminar
    double bumpUntil;
    int bumpReserve, rumbleReserve;
    bool springOn;
    int springOffset, springSat, springCoef;

    int BumpReserve => Raylib.GetTime() < bumpUntil ? bumpReserve : 0;
    int RumbleReserve => rumbling ? rumbleReserve : 0;

    void PlaySpring(int offset, int saturation, int coef)
    {
        springOn = true;
        (springOffset, springSat, springCoef) = (offset, saturation, coef);
        int room = Math.Max(0, Max - BumpReserve - RumbleReserve);
        LogitechGSDK.LogiPlaySpringForce(Index, offset, Math.Clamp(saturation, 0, room), coef);
    }

    /// <summary>Reaplica a mola com o orçamento novo antes de um efeito extra começar.</summary>
    void ReapplySpring()
    {
        if (springOn) PlaySpring(springOffset, springSat, springCoef);
    }

    public void Guide(float targetDeg, float wheelDeg, float gain)
    {
        float half = s.Range / 2f;
        LastForce = Math.Clamp((targetDeg - wheelDeg) / half * 100f * gain, -Max, Max);
        LastEffect = "Mola-guia";
        if (!Active) return;
        int offset = Math.Clamp((int)MathF.Round(targetDeg / half * 100f) * Sign, -100, 100);
        int coef = Math.Clamp((int)MathF.Round(22f * gain), 0, 100);
        PlaySpring(offset, Max, coef);
    }

    public void Center(int strength)
    {
        LastForce = 0f;
        LastEffect = "Centralização";
        if (!Active) return;
        int v = Math.Clamp(strength, 0, Max);
        PlaySpring(0, v, v);
    }

    public void Bump(int magnitude)
    {
        LastEffect = "Tranco";
        if (!Active) return;
        int m = Math.Clamp(Math.Abs(magnitude), 0, Math.Max(0, Max - RumbleReserve));
        bumpReserve = m;
        bumpUntil = Raylib.GetTime() + BumpSeconds;
        ReapplySpring(); // abre espaço na mola antes do tranco
        LogitechGSDK.LogiPlaySideCollisionForce(Index, Math.Sign(magnitude) * m * Sign);
    }

    public void Rumble(bool on, int magnitude)
    {
        if (!Active) return;
        if (on)
        {
            int m = Math.Clamp(magnitude, 0, Math.Max(0, Max - BumpReserve));
            bool grew = !rumbling || m > rumbleReserve;
            rumbleReserve = m;
            rumbling = true;
            if (grew) ReapplySpring();
            LogitechGSDK.LogiPlayDirtRoadEffect(Index, m);
        }
        else if (rumbling)
        {
            LogitechGSDK.LogiStopDirtRoadEffect(Index);
            rumbling = false;
            rumbleReserve = 0;
        }
    }

    public void Leds(float fraction)
    {
        if (!sdkOk || !st.Connected) return;
        LogitechGSDK.LogiPlayLeds(Index, Math.Clamp(fraction, 0f, 1f) * 100f, 1f, 100f);
    }

    public void Release()
    {
        LastForce = 0f;
        LastEffect = "-";
        springOn = false;
        bumpUntil = 0;
        if (!sdkOk || !st.Connected) return;
        LogitechGSDK.LogiStopSpringForce(Index);
        LogitechGSDK.LogiStopConstantForce(Index);
        LogitechGSDK.LogiStopDamperForce(Index);
        // para sempre (não só se rumbling): não custa nada e cobre estados fora de sincronia
        LogitechGSDK.LogiStopDirtRoadEffect(Index);
        rumbling = false;
        rumbleReserve = 0;
    }

    public void StopAll()
    {
        Release();
        Leds(0f);
    }

    public void Dispose()
    {
        if (!sdkOk) return;
        try
        {
            StopAll();
            LogitechGSDK.LogiSteeringShutdown();
        }
        catch { }
        sdkOk = false;
    }
}
