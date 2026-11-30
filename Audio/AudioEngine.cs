using Raylib_cs;

namespace G29Trainer.Audio;

/// <summary>Efeitos sonoros. Todos são sintetizados no início do jogo: não há arquivos de áudio.</summary>
public enum Sfx
{
    Move, Select, Back,        // menus
    Count, Go, Tick,           // contagem e últimos segundos
    Light,                     // luzes da largada
    Hit, Good, Perfect, Miss,  // acertos e erros
    Combo, Break,              // multiplicador subiu / sequência perdida
    Error, Grind, OverRev,     // erros do treino de marcha
    Shift,                     // marcha entrando
    Down, Brake,               // "reduza agora" e alarme do ponto de freada
    Finish, Record,            // fim de partida
}

/// <summary>O que cenas e modos podem pedir ao áudio.</summary>
public interface IAudio
{
    void Play(Sfx sfx, float volume = 1f, float pitch = 1f);

    /// <summary>
    /// Som do motor (treino de marcha). Chame a cada frame em que o motor deve soar;
    /// sem chamadas, ele some sozinho (pausa, fim de partida, outra tela).
    /// </summary>
    /// <param name="rpm01">Giro de 0 a 1 (1 = 8.000 rpm).</param>
    /// <param name="load">Carga de 0 a 1 (quanto acelerador com a marcha engatada).</param>
    /// <param name="limiter">Batendo no corte de giro.</param>
    /// <param name="speed01">Velocidade de 0 a 1, para o ruído de vento e rodagem.</param>
    /// <param name="skid">Pneu chiando na frenagem forte (0 a 1).</param>
    void Engine(float rpm01, float load, bool limiter, float speed01 = 0f, float skid = 0f);

    /// <summary>
    /// Som de zebra (pneu batendo na faixa listrada). Chame a cada frame em que estiver na zebra,
    /// com a intensidade de 0 a 1; sem chamadas, some sozinho.
    /// </summary>
    void Zebra(float amount);

    /// <summary>
    /// Trilha do modo ritmo (<see cref="MusicSynth"/>). Chame a cada frame com a posição na música
    /// (o relógio da partida); o áudio segue esse relógio. Sem chamadas, a música some.
    /// </summary>
    void Music(float songTime, float bpm);
}

/// <summary>Áudio via raylib. Se não houver dispositivo de som, tudo vira no-op.</summary>
public sealed unsafe class AudioEngine : IAudio, IDisposable
{
    const int Rate = 44100;
    const int Chunk = 1024; // ~23 ms por bloco do motor
    const int EngineMaxRpm = 8000;

    readonly Settings s;
    readonly Dictionary<Sfx, (Sound Snd, float Vol)> sounds = new();
    readonly Random rng = new(7);
    readonly short[] engineBuf = new short[Chunk];
    bool ready;
    int appliedVolume = -1;

    AudioStream engine;
    bool engineCalled, limiterOn;
    float tgtRpm = 0.12f, tgtLoad, tgtVol, tgtSpeed, tgtSkid;
    float curRpm = 0.12f, curLoad, curVol, curSpeed, curSkid;
    float road, skidPhase, skidLfo;
    bool zebraCalled;
    float tgtZebra, curZebra, zebraPhase;
    bool musicCalled;
    double musicPos;   // posição na música no fim do que já foi gerado
    float musicBpm = 120f, tgtMusic, curMusic;
    double phase;
    bool halfCycle;
    float popGain = 1f, lp, lpPrev, hp, gateClock;

    public AudioEngine(Settings settings) => s = settings;

    public void Init()
    {
        Raylib.SetAudioStreamBufferSizeDefault(Chunk);
        Raylib.InitAudioDevice();
        ready = Raylib.IsAudioDeviceReady();
        if (!ready) return;

        foreach ((Sfx id, short[] data, float vol) in SfxBank.Build())
            sounds[id] = (Load(data), vol);

        engine = Raylib.LoadAudioStream(Rate, 16, 1);
        Raylib.PlayAudioStream(engine);
    }

    static Sound Load(short[] data)
    {
        fixed (short* p = data)
        {
            var w = new Wave { SampleCount = (uint)data.Length, SampleRate = Rate, SampleSize = 16, Channels = 1, Data = p };
            return Raylib.LoadSoundFromWave(w); // a raylib copia os dados
        }
    }

    public void Play(Sfx sfx, float volume = 1f, float pitch = 1f)
    {
        if (!ready || !sounds.TryGetValue(sfx, out var e)) return;
        Raylib.SetSoundVolume(e.Snd, Math.Clamp(e.Vol * volume, 0f, 1f));
        Raylib.SetSoundPitch(e.Snd, pitch);
        Raylib.PlaySound(e.Snd);
    }

    public void Engine(float rpm01, float load, bool limiter, float speed01 = 0f, float skid = 0f)
    {
        tgtSpeed = Math.Clamp(speed01, 0f, 1f);
        tgtSkid = Math.Clamp(skid, 0f, 1f);
        engineCalled = true;
        tgtRpm = Math.Clamp(rpm01, 0.05f, 1.05f);
        tgtLoad = Math.Clamp(load, 0f, 1f);
        tgtVol = 0.55f;
        limiterOn = limiter;
    }

    public void Music(float songTime, float bpm)
    {
        // o bloco que vamos gerar agora toca depois do que já está na fila (~1 bloco)
        double expected = songTime + Chunk / (double)Rate;
        if (!musicCalled && (tgtMusic <= 0f || Math.Abs(musicPos - expected) > 0.08))
            musicPos = expected; // começou agora, ou o jogo engasgou: ressincroniza
        musicCalled = true;
        musicBpm = bpm;
        tgtMusic = 1f;
    }

    public void Zebra(float amount)
    {
        zebraCalled = true;
        tgtZebra = Math.Clamp(amount, 0f, 1f);
    }

    /// <summary>Uma vez por frame, depois do Update da cena: volume e blocos novos do motor.</summary>
    public void Update()
    {
        if (!ready) return;
        if (appliedVolume != s.Volume)
        {
            appliedVolume = s.Volume;
            Raylib.SetMasterVolume(Math.Clamp(s.Volume, 0, 100) / 100f);
        }
        if (!engineCalled) { tgtVol = 0f; tgtSkid = 0f; limiterOn = false; }
        engineCalled = false;
        if (!zebraCalled) tgtZebra = 0f;
        zebraCalled = false;
        if (!musicCalled) tgtMusic = 0f;
        musicCalled = false;

        while (Raylib.IsAudioStreamProcessed(engine))
        {
            FillEngine();
            fixed (short* p = engineBuf) Raylib.UpdateAudioStream(engine, p, Chunk);
        }
    }

    /// <summary>
    /// Motor 4 cilindros: um "estouro" por combustão (2 por volta), meia ordem para o ronco grave,
    /// ruído que cresce com a carga e um passa-baixa que abre com giro e acelerador.
    /// </summary>
    void FillEngine()
    {
        for (int i = 0; i < Chunk; i++)
        {
            // suaviza por amostra para não estalar quando o giro pula
            curRpm += (tgtRpm - curRpm) * 0.0015f;
            curLoad += (tgtLoad - curLoad) * 0.001f;
            curVol += (tgtVol - curVol) * 0.0006f;
            curSpeed += (tgtSpeed - curSpeed) * 0.0005f;
            curSkid += (tgtSkid - curSkid) * 0.002f;

            float fire = curRpm * EngineMaxRpm / 60f * 2f;
            phase += fire / Rate;
            if (phase >= 1.0)
            {
                phase -= 1.0;
                halfCycle = !halfCycle;
                popGain = 0.8f + (float)rng.NextDouble() * 0.4f; // combustões nunca são idênticas
            }
            float x = (float)phase;
            float pop = MathF.Exp(-6f * x) * popGain;
            float sub = MathF.Sin(MathF.PI * (x + (halfCycle ? 1f : 0f)));
            float noise = ((float)rng.NextDouble() * 2f - 1f) * pop;
            float raw = 0.7f * pop + 0.35f * sub + (0.15f + 0.35f * curLoad) * noise;

            float a = 0.05f + 0.25f * curLoad + 0.25f * Math.Clamp(curRpm, 0f, 1f);
            lp += (raw - lp) * a;
            hp = lp - lpPrev + 0.995f * hp; // tira o nível DC
            lpPrev = lp;

            float gate = 1f;
            if (limiterOn)
            {
                gateClock += 1f / Rate;
                gate = (gateClock * 16f) % 1f < 0.55f ? 1f : 0.15f; // corte de giro
            }
            float v = hp * curVol * gate * (0.45f + 0.55f * curLoad);

            // vento e rodagem: ruído bem grave que cresce com a velocidade
            road += (((float)rng.NextDouble() * 2f - 1f) - road) * 0.03f;
            float level = curVol / 0.55f; // some junto com o motor
            v += road * curSpeed * 0.9f * level;

            // chiado de pneu: tom agudo que oscila, com um pouco de ruído
            if (curSkid > 0.001f)
            {
                skidLfo += 7f / Rate;
                skidPhase += (1050f + 90f * MathF.Sin(skidLfo * MathF.Tau)) / Rate;
                if (skidPhase >= 1f) skidPhase -= 1f;
                float sq = MathF.Sin(skidPhase * MathF.Tau) * 0.7f + ((float)rng.NextDouble() * 2f - 1f) * 0.3f;
                v += sq * curSkid * 0.22f * level;
            }
            // zebra: 13 batidas graves por segundo, independente do motor
            curZebra += (tgtZebra - curZebra) * 0.003f;
            if (curZebra > 0.001f)
            {
                zebraPhase += 13f / Rate;
                if (zebraPhase >= 1f) zebraPhase -= 1f;
                float tl = zebraPhase / 13f; // segundos desde a última batida
                float thump = MathF.Sin(tl * MathF.Tau * 75f) * MathF.Exp(-tl * 40f);
                float grit = ((float)rng.NextDouble() * 2f - 1f) * MathF.Exp(-tl * 60f) * 0.3f;
                v += (thump + grit) * curZebra * 0.8f;
            }

            // música do modo ritmo
            curMusic += (tgtMusic - curMusic) * 0.0008f;
            if (curMusic > 0.001f)
            {
                v += MusicSynth.Sample(musicPos, musicBpm, (float)rng.NextDouble() * 2f - 1f) * curMusic * 0.7f;
                musicPos += 1.0 / Rate;
            }

            engineBuf[i] = (short)(Math.Clamp(v, -1f, 1f) * 32767f * 0.6f);
        }
    }

    public void Dispose()
    {
        if (!ready) return;
        ready = false;
        foreach (var e in sounds.Values) Raylib.UnloadSound(e.Snd);
        sounds.Clear();
        Raylib.UnloadAudioStream(engine);
        Raylib.CloseAudioDevice();
    }
}
