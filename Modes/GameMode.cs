using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.UI;

namespace G29Trainer.Modes;

public readonly record struct HudItem(string Label, string Value, Color Color);

public sealed record GameResult(string ModeKey, string Title, Color Accent, int Score, int Stars, IReadOnlyList<HudItem> Stats);

public sealed class GameContext
{
    public GameContext(Settings settings, IForceFeedback ffb, IAudio audio)
    {
        S = settings;
        Ffb = ffb;
        Audio = audio;
    }

    public Settings S { get; }
    public IForceFeedback Ffb { get; }
    public IAudio Audio { get; }
    public WheelState In { get; set; } = new();
    public float Half => S.Range / 2f;
    public float Speed => S.Difficulty switch { Difficulty.Facil => 0.65f, Difficulty.Dificil => 1.45f, _ => 1f };
}

/// <summary>Base de todos os modos. Update e Draw são chamados a cada frame.</summary>
public abstract class GameMode
{
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Hint { get; }
    public abstract string KeyboardHint { get; }
    public abstract Color Accent { get; }

    /// <summary>Tempo de jogo em segundos (negativo durante a contagem).</summary>
    public float T { get; protected set; } = -3f;
    public bool Finished { get; protected set; }
    public virtual bool HasCountdown => true;
    public virtual bool ShowsGuideForce => false;

    public abstract void Update(float dt, GameContext c);
    public abstract void Draw(Rectangle area, GameContext c);
    public abstract IReadOnlyList<HudItem> Hud(GameContext c);
    public abstract IReadOnlyList<HudItem> Info(GameContext c);
    public abstract GameResult Result(GameContext c);

    /// <summary>Painel extra na lateral. Retorna a altura usada.</summary>
    public virtual float DrawAside(Rectangle area, GameContext c) => 0f;

    int lastMult = 1;

    /// <summary>Som quando o multiplicador sobe e quando a sequência quebra (modos com ScoreTracker).</summary>
    protected void MultSounds(GameContext c, int mult)
    {
        if (mult > lastMult) c.Audio.Play(Sfx.Combo, pitch: 1f + 0.12f * (mult - 2));
        else if (mult < lastMult && lastMult > 1) c.Audio.Play(Sfx.Break);
        lastMult = mult;
    }

    protected string TimeLeft(GameContext c) => Fmt.F1(MathF.Max(0f, c.S.Duration - MathF.Max(0f, T))) + "s";
}

/// <summary>Pontuação por tempo dentro da faixa, com multiplicador por sequência.</summary>
public sealed class ScoreTracker
{
    public float Score, InBand, Streak, BestStreak, Elapsed, ErrSum;

    public int Mult => 1 + Math.Min(3, (int)(Streak / 2f));
    public float Accuracy => Elapsed > 0 ? InBand / Elapsed * 100f : 0f;
    public float AvgErr => Elapsed > 0 ? ErrSum / Elapsed : 0f;

    public void Tick(bool ok, float err, float dt)
    {
        Elapsed += dt;
        ErrSum += err * dt;
        if (ok)
        {
            Streak += dt;
            InBand += dt;
            Score += dt * 100f * Mult;
            BestStreak = MathF.Max(BestStreak, Streak);
        }
        else Streak = 0f;
    }
}

public static class StarRating
{
    public static int FromAccuracy(float acc) => acc >= 85 ? 3 : acc >= 65 ? 2 : acc >= 40 ? 1 : 0;
}

/// <param name="RecordKey">
/// Chave do recorde quando ela depende das configurações (o treino de marcha guarda um recorde
/// por combinação de câmbio e embreagem). Sem ela, o recorde usa a própria Key.
/// </param>
public sealed record ModeInfo(string Key, string Num, string Title, string Tag, string Desc, Color Accent, Func<GameMode> Create,
    Func<Settings, string>? RecordKey = null)
{
    public string RecordKeyFor(Settings s) => RecordKey?.Invoke(s) ?? Key;
}

public static class ModeCatalog
{
    public static readonly ModeInfo[] All =
    {
        new(LineMode.ModeKey, "01", "Siga a linha", "Suavidade",
            "Retas, grampos e chicanes descem pela tela. Fique na faixa sem trancos no volante.",
            Theme.Amber, () => new LineMode(), _ => LineMode.RecordId),
        new(BrakeMode.ModeKey, "02", "Treino de freio", "Trail braking",
            "Freie na placa, segure no limite sem travar e solte aos poucos até a curva.",
            Theme.Magenta, () => new BrakeMode(), _ => BrakeMode.RecordId),
        new(ReactionMode.ModeKey, "03", "Reflexo de largada", "Largada",
            "Cinco luzes acendem e apagam. Largue no instante certo, só no acelerador ou soltando a embreagem.",
            Theme.Orange, () => new ReactionMode(), ReactionMode.RecordKey),
        new(RhythmMode.ModeKey, "04", "Ritmo no volante", "Música e precisão",
            "Notas caem no ritmo da música: segure, deslize e toque no ângulo de cada uma.",
            Theme.Violet, () => new RhythmMode(), _ => RhythmMode.RecordId),
        new(GearMode.ModeKey, "05", "Treino de marcha", "Câmbio e embreagem",
            "Suba marcha na luz de troca e reduza nas frenagens sem passar do giro. Borboleta ou câmbio H.",
            Theme.Green, () => new GearMode(), GearMode.RecordKey),
    };

    public static ModeInfo Get(string key) => All.First(m => m.Key == key);
}
