namespace G29Trainer.Modes.Car;

/// <summary>
/// Carro simulado dos treinos: velocidade, giro, 6 marchas, freio-motor, limitador e pneu travando.
/// Não sabe de pontuação nem de tela; o modo lê o estado e decide o que é acerto ou erro.
/// Sem raylib, então roda nos testes.
/// </summary>
public sealed class CarSim
{
    /// <summary>Velocidade (km/h) no giro máximo, por marcha (índice 0 = neutro).</summary>
    public static readonly float[] Top = { 0, 60, 95, 130, 165, 200, 240 };
    /// <summary>Aceleração (km/h por segundo) com o pé no fundo, por marcha.</summary>
    public static readonly float[] Accel = { 0, 38, 28, 21, 16, 12.5f, 10 };

    public const float Idle = 0.12f;       // marcha lenta (fração do giro máximo)
    public const float ClutchIn = 0.5f;    // embreagem a partir daqui desacopla o motor
    public const float LockBrake = 0.85f;  // freio acima disso trava o pneu (com o carro andando)
    public const float LimitBrake = 0.65f; // daqui até LockBrake: frenagem forte, no limite
    public const float LockMinSpeed = 25f; // abaixo disso o pneu não trava
    public const int MaxRpm = 8000;
    public static float MaxSpeed => Top[6];

    // pedais (0..1) e marcha, escritos pelo modo a cada frame
    public float Throttle { get; set; }
    public float Brake { get; set; }
    public float Clutch { get; set; }
    /// <summary>Marcha engatada: 0 = neutro, 1..6.</summary>
    public int Gear { get; set; }

    public float Speed { get; set; }
    /// <summary>Giro de 0 a 1 (1 = <see cref="MaxRpm"/>).</summary>
    public float Rpm { get; private set; } = Idle;
    /// <summary>0..1: quanto o pneu está travando.</summary>
    public float Lockup { get; private set; }
    /// <summary>Segundos acumulados no limitador. O modo zera quando quiser (ex.: a cada troca).</summary>
    public float LimiterTime { get; set; }

    /// <summary>Motor acoplado às rodas.</summary>
    public bool Drive => Gear is >= 1 and <= 6 && Clutch < ClutchIn;
    public bool AtLimiter => Drive && Rpm >= 0.995f && Throttle > 0.3f;
    /// <summary>Frenagem forte com o carro andando (vibração leve, "freio no limite").</summary>
    public bool NearLock => Speed > LockMinSpeed && Brake > LimitBrake;
    public float Speed01 => Math.Clamp(Speed / MaxSpeed, 0f, 1f);

    /// <summary>Parado (contagem): o motor só acelera em vazio.</summary>
    public void FreeRev(float dt)
    {
        Rpm = MoveTowards(Rpm, Idle + Throttle * (1f - Idle), 2.5f * dt);
        Lockup = 0f;
    }

    /// <param name="pace">Ritmo da dificuldade (GameContext.Speed): acelera e freia mais rápido.</param>
    public void Step(float dt, float pace = 1f)
    {
        float drag = 1.5f + Speed * 0.02f;
        // pneu travado freia menos: o melhor é frear forte sem passar de LockBrake
        Lockup = Speed > LockMinSpeed ? Math.Clamp((Brake - LockBrake) / (1f - LockBrake), 0f, 1f) : 0f;
        float braking = Brake * 70f * pace * (1f - 0.35f * Lockup);
        if (Drive)
        {
            float a = Throttle * Accel[Gear] * pace - (Throttle < 0.05f ? 4f : 0f); // pé fora: freio-motor
            Speed = Math.Clamp(Speed + (a - drag - braking) * dt, 0f, Top[Gear]);
            float r = Speed / Top[Gear];
            Rpm = MathF.Max(Idle, r);
            if (r >= 0.995f && Throttle > 0.3f) LimiterTime += dt;
        }
        else
        {
            Speed = MathF.Max(0f, Speed - (drag + braking) * dt);
            Rpm = MoveTowards(Rpm, Idle + Throttle * (1f - Idle), 2.5f * dt);
        }
    }

    /// <summary>
    /// Câmbio automático, para treinos que não cobram troca: sobe com 90% do giro e desce quando
    /// a marcha de baixo fica com até 60% (a folga entre os dois evita ficar trocando sem parar).
    /// </summary>
    public void AutoShift()
    {
        if (Gear < 1) Gear = 1;
        if (Gear < 6 && Speed / Top[Gear] >= 0.9f) Gear++;
        else if (Gear > 1 && Speed / Top[Gear - 1] <= 0.6f) Gear--;
    }

    /// <summary>Cópia do estado, para simular "e se" sem mexer no carro de verdade.</summary>
    public CarSim Clone() => new()
    {
        Throttle = Throttle, Brake = Brake, Clutch = Clutch, Gear = Gear, Speed = Speed,
        Rpm = Rpm, Lockup = Lockup, LimiterTime = LimiterTime,
    };

    static float MoveTowards(float v, float target, float step) =>
        MathF.Abs(target - v) <= step ? target : v + MathF.Sign(target - v) * step;
}
