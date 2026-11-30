using G29Trainer.Input;
using G29Trainer.Modes;

namespace G29Trainer.Tests;

/// <summary>
/// Bancada do treino de marcha: monta o modo com volante e áudio falsos e roda frame a frame
/// a 120 fps. Os testes mexem em <see cref="In"/> (pedais, borboletas, alavanca) entre os passos.
/// </summary>
sealed class GearRig
{
    public const float Dt = 1f / 120f;

    public readonly Settings S = new() { Difficulty = Difficulty.Normal, Duration = 120 };
    public readonly FakeFfb Ffb = new();
    public readonly FakeAudio Audio = new();
    public readonly WheelState In = new() { Connected = true };
    public readonly GameContext C;
    public readonly GearMode M;

    public GearRig(ShiftMethod method = ShiftMethod.Borboleta, bool clutch = false, int seed = 1)
    {
        S.ShiftMethod = method;
        S.UseClutch = clutch;
        C = new GameContext(S, Ffb, Audio) { In = In };
        M = new GearMode(seed);
    }

    public string? Last => M.History.Count > 0 ? M.History[^1] : null;

    /// <summary>Roda frames. Borboletas são "apertou neste frame": voltam a false depois do primeiro.</summary>
    public void Step(int frames = 1)
    {
        for (int i = 0; i < frames; i++)
        {
            M.Update(Dt, C);
            In.ShiftUp = In.ShiftDown = false;
        }
    }

    public void Run(float seconds) => Step(Math.Max(1, (int)MathF.Round(seconds / Dt)));

    public void Up() { In.ShiftUp = true; Step(); }
    public void Down() { In.ShiftDown = true; Step(); }

    /// <summary>Passa a contagem de 3 segundos.</summary>
    public void SkipCountdown() => RunUntil(() => M.T >= 0f, 4f);

    public void RunUntil(Func<bool> done, float maxSeconds = 30f)
    {
        int max = (int)(maxSeconds / Dt);
        for (int i = 0; i < max; i++)
        {
            if (done()) return;
            Step();
        }
        if (!done()) throw new TimeoutException("condição não aconteceu em " + maxSeconds + " s");
    }

    /// <summary>
    /// Joga a reta direito (pé no fundo, sobe com giro alto) até começar a frenagem.
    /// Termina com o pé fora do acelerador, no frame do "FREIE!".
    /// </summary>
    public void DriveToBraking()
    {
        SkipCountdown();
        In.Throttle = 1f;
        int max = (int)(40f / Dt);
        for (int i = 0; i < max && M.Task != GearMode.Leg.Braking; i++)
        {
            if (M.Task == GearMode.Leg.Straight && M.Rpm >= 0.9f && M.Gear < M.Target) Up();
            else Step();
        }
        if (M.Task != GearMode.Leg.Braking) throw new TimeoutException("não chegou na frenagem");
        In.Throttle = 0f;
    }
}
