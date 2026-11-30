using G29Trainer.Audio;
using G29Trainer.Input;

namespace G29Trainer.Tests;

/// <summary>Volante de mentira: guarda o que o modo pediu, sem SDK nem hardware.</summary>
sealed class FakeFfb : IForceFeedback
{
    public readonly List<int> Bumps = new();
    public int GuideCalls { get; private set; }
    public float LastGuideGain { get; private set; }
    public int Center { get; private set; }
    public int Rumble { get; private set; } // 0 = parada
    public float LedFraction { get; private set; }

    public void Guide(float targetDeg, float wheelDeg, float gain)
    {
        GuideCalls++;
        LastGuideGain = gain;
    }
    void IForceFeedback.Center(int strength) => Center = strength;
    public void Bump(int magnitude) => Bumps.Add(magnitude);
    void IForceFeedback.Rumble(bool on, int magnitude) => Rumble = on ? magnitude : 0;
    public void Leds(float fraction) => LedFraction = fraction;
    public void Release() { }
    public void StopAll() { }
    public float LastForce => 0f;
    public string LastEffect => "-";
}

/// <summary>Áudio de mentira: guarda os efeitos tocados e o último estado do motor.</summary>
sealed class FakeAudio : IAudio
{
    public readonly List<Sfx> Played = new();
    public float EngineRpm { get; private set; }
    public float Skid { get; private set; }
    public bool Limiter { get; private set; }
    public float ZebraAmount { get; private set; }

    public void Zebra(float amount) => ZebraAmount = amount;

    public readonly List<(float SongTime, float Bpm)> MusicCalls = new();
    public void Music(float songTime, float bpm) => MusicCalls.Add((songTime, bpm));

    public void Play(Sfx sfx, float volume = 1f, float pitch = 1f) => Played.Add(sfx);

    public void Engine(float rpm01, float load, bool limiter, float speed01 = 0f, float skid = 0f)
    {
        EngineRpm = rpm01;
        Limiter = limiter;
        Skid = skid;
    }
}
