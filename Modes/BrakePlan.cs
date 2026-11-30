using G29Trainer.Modes.Car;

namespace G29Trainer.Modes;

/// <summary>Trecho da curva de pressão ideal (o título da tela muda em cada um).</summary>
public enum BrakeSeg { Gap, Attack, Hold, Release }

/// <summary>Tipos de curva do treino de freio.</summary>
public enum CornerKind { Grampo, Rapida, Chicane }

/// <summary>
/// Curva de pressão ideal de uma freada: pontos (tempo desde o "FREIE!", pressão) ligados por retas.
/// O tempo de sustentação é calculado simulando o próprio carro, para que quem seguir a curva
/// chegue na curva exatamente na velocidade pedida.
/// </summary>
public sealed class BrakePlan
{
    public readonly record struct Key(float T, float B, BrakeSeg Seg); // Seg = trecho que TERMINA neste ponto

    public CornerKind Kind { get; }
    public IReadOnlyList<Key> Keys { get; }
    /// <summary>Velocidade (km/h) de entrada na curva.</summary>
    public float CornerSpeed { get; }
    /// <summary>Segundos do "FREIE!" até a curva.</summary>
    public float Corner => Keys[^1].T;

    BrakePlan(CornerKind kind, List<Key> keys, float cornerSpeed)
    {
        Kind = kind;
        Keys = keys;
        CornerSpeed = cornerSpeed;
    }

    public static string Name(CornerKind k) => k switch
    {
        CornerKind.Grampo => "Grampo",
        CornerKind.Rapida => "Curva rápida",
        _ => "Chicane",
    };

    /// <summary>Segundos de reta antes das placas, por tipo (grampo vem depois de reta longa).</summary>
    public static float StraightSeconds(CornerKind k) => k switch
    {
        CornerKind.Grampo => 4f,
        CornerKind.Rapida => 1.5f,
        _ => 2.5f,
    };

    /// <summary>Pressão ideal no instante t (segundos desde o "FREIE!").</summary>
    public float At(float t)
    {
        if (t <= 0f || t >= Corner) return 0f;
        for (int i = 1; i < Keys.Count; i++)
        {
            if (t > Keys[i].T) continue;
            Key a = Keys[i - 1], b = Keys[i];
            float u = b.T > a.T ? (t - a.T) / (b.T - a.T) : 1f;
            return a.B + (b.B - a.B) * u;
        }
        return 0f;
    }

    /// <summary>Índice do trecho em t (1..Keys.Count-1); 0 antes do "FREIE!", Keys.Count depois da curva.</summary>
    public int SegmentAt(float t)
    {
        if (t < 0f) return 0;
        for (int i = 1; i < Keys.Count; i++)
            if (t <= Keys[i].T) return i;
        return Keys.Count;
    }

    public BrakeSeg SegAt(float t)
    {
        int i = SegmentAt(t);
        return i >= 1 && i < Keys.Count ? Keys[i].Seg : BrakeSeg.Gap;
    }

    static List<Key> Shape(CornerKind kind, float hold) => kind switch
    {
        // freada forte: pico no limite (sem travar), sustenta, soltura longa até a curva
        CornerKind.Grampo => new()
        {
            new(0f, 0f, BrakeSeg.Gap), new(0.15f, 0.8f, BrakeSeg.Attack),
            new(0.15f + hold, 0.8f, BrakeSeg.Hold), new(0.15f + hold + 1.1f, 0.05f, BrakeSeg.Release),
        },
        // freada leve e curta
        CornerKind.Rapida => new()
        {
            new(0f, 0f, BrakeSeg.Gap), new(0.15f, 0.55f, BrakeSeg.Attack),
            new(0.15f + hold, 0.55f, BrakeSeg.Hold), new(0.15f + hold + 0.6f, 0.05f, BrakeSeg.Release),
        },
        // toque curto, solta, e a freada de verdade logo depois
        _ => new()
        {
            new(0f, 0f, BrakeSeg.Gap), new(0.12f, 0.5f, BrakeSeg.Attack), new(0.37f, 0.5f, BrakeSeg.Hold),
            new(0.65f, 0f, BrakeSeg.Release), new(1.15f, 0f, BrakeSeg.Gap),
            new(1.27f, 0.75f, BrakeSeg.Attack), new(1.27f + hold, 0.75f, BrakeSeg.Hold),
            new(1.27f + hold + 0.8f, 0.05f, BrakeSeg.Release),
        },
    };

    /// <summary>Velocidade de curva desejada para cada tipo, a partir da velocidade de entrada.</summary>
    static float WantedCornerSpeed(CornerKind kind, float v0) => kind switch
    {
        CornerKind.Grampo => 65f,
        CornerKind.Rapida => v0 * 0.72f,
        _ => 80f,
    };

    /// <summary>
    /// Monta a freada para o carro como ele está agora (velocidade e marcha no "FREIE!").
    /// Procura (busca binária) o tempo de sustentação que leva à velocidade da curva.
    /// </summary>
    public static BrakePlan For(CornerKind kind, CarSim car, float pace)
    {
        const float maxHold = 5f;
        float want = WantedCornerSpeed(kind, car.Speed);
        float lo = 0f, hi = maxHold;
        float vMin = Simulate(kind, hi, car, pace), vMax = Simulate(kind, lo, car, pace);
        float hold;
        if (want >= vMax) { hold = 0f; want = vMax; }      // devagar demais para frear tudo isso
        else if (want <= vMin) { hold = maxHold; want = vMin; }
        else
        {
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) / 2f;
                if (Simulate(kind, mid, car, pace) > want) lo = mid; else hi = mid;
            }
            hold = (lo + hi) / 2f;
        }
        return new BrakePlan(kind, Shape(kind, hold), want);
    }

    /// <summary>Velocidade na curva se o jogador seguir a curva ideal com este tempo de sustentação.</summary>
    public static float Simulate(CornerKind kind, float hold, CarSim from, float pace, float dt = 1f / 120f)
    {
        var plan = new BrakePlan(kind, Shape(kind, hold), 0f);
        CarSim car = from.Clone();
        car.Throttle = 0f;
        car.Clutch = 0f;
        for (float t = 0f; t < plan.Corner; t += dt)
        {
            car.Brake = plan.At(t);
            car.Step(dt, pace);
            car.AutoShift();
        }
        return car.Speed;
    }
}
