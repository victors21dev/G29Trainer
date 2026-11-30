namespace G29Trainer.Audio;

/// <summary>
/// Síntese dos efeitos estilo arcade: ondas quadradas e triangulares, varreduras e ruído.
/// Tudo é gerado uma vez em Init (alguns milissegundos), então o jogo não precisa de arquivos de som.
/// </summary>
internal static class SfxBank
{
    const int Rate = 44100;

    public static IEnumerable<(Sfx Id, short[] Data, float Volume)> Build()
    {
        // menus
        yield return (Sfx.Move, Notes(Square, 60f, (1200, 0.035f)), 0.18f);
        yield return (Sfx.Select, Notes(Square, 25f, (660, 0.05f), (990, 0.08f)), 0.22f);
        yield return (Sfx.Back, Notes(Square, 25f, (660, 0.05f), (440, 0.08f)), 0.22f);

        // contagem
        yield return (Sfx.Count, Notes(Square, 10f, (440, 0.16f)), 0.3f);
        yield return (Sfx.Go, Notes(Square, 4f, (880, 0.45f)), 0.3f);
        yield return (Sfx.Tick, Notes(Sine, 80f, (1500, 0.04f)), 0.35f);
        yield return (Sfx.Light, Notes(Triangle, 12f, (220, 0.14f)), 0.5f);

        // acertos
        yield return (Sfx.Hit, Notes(Triangle, 30f, (880, 0.05f), (1320, 0.07f)), 0.35f);
        yield return (Sfx.Good, Notes(Square, 20f, (659, 0.05f), (880, 0.09f)), 0.22f);
        yield return (Sfx.Perfect, Notes(Square, 12f, (1047, 0.05f), (1319, 0.05f), (1568, 0.12f)), 0.22f);
        yield return (Sfx.Miss, Sweep(Saw, 180, 100, 0.25f, 6f), 0.25f);
        yield return (Sfx.Combo, Sweep(Square, 600, 1250, 0.12f, 8f), 0.18f);
        yield return (Sfx.Break, Sweep(Triangle, 500, 240, 0.16f, 8f), 0.35f);

        // treino de marcha
        yield return (Sfx.Error, Chord(0.3f, 5f, 140f, 149f), 0.22f);
        yield return (Sfx.Grind, Grind(0.45f), 0.5f);
        yield return (Sfx.OverRev, Sweep(Saw, 900, 1500, 0.35f, 4f, noise: 0.35f), 0.25f);
        yield return (Sfx.Shift, Clunk(0.09f), 0.6f);
        yield return (Sfx.Down, Notes(Square, 14f, (988, 0.07f), (740, 0.11f)), 0.26f);
        yield return (Sfx.Brake, Notes(Square, 3f, (523, 0.12f), (523, 0.25f)), 0.3f);

        // fim
        yield return (Sfx.Finish, Notes(Square, 6f, (784, 0.09f), (1047, 0.09f), (1319, 0.3f)), 0.22f);
        yield return (Sfx.Record, Notes(Square, 5f, (523, 0.1f), (659, 0.1f), (784, 0.1f), (1047, 0.12f), (784, 0.08f), (1047, 0.45f)), 0.24f);
    }

    // ---------- Ondas (fase em ciclos) ----------
    static float Square(double ph) => ph % 1.0 < 0.5 ? 1f : -1f;
    static float Triangle(double ph) => (float)(4.0 * Math.Abs(ph % 1.0 - 0.5) - 1.0);
    static float Saw(double ph) => (float)(2.0 * (ph % 1.0) - 1.0);
    static float Sine(double ph) => MathF.Sin((float)(ph % 1.0) * MathF.Tau);

    /// <summary>Ataque curto, decaimento exponencial e soltura curta (evita estalo no fim).</summary>
    static float Env(int i, int n, float decay)
    {
        float t = i / (float)Rate;
        float attack = MathF.Min(1f, t / 0.003f);
        float release = MathF.Min(1f, (n - i) / (Rate * 0.005f));
        return attack * release * MathF.Exp(-t * decay);
    }

    static short S(float v) => (short)(Math.Clamp(v, -1f, 1f) * 32767f * 0.85f);

    /// <summary>Sequência de notas com a mesma onda.</summary>
    static short[] Notes(Func<double, float> wave, float decay, params (float Hz, float Sec)[] notes)
    {
        var o = new List<short>();
        foreach ((float hz, float sec) in notes)
        {
            int n = (int)(sec * Rate);
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                ph += hz / Rate;
                o.Add(S(wave(ph) * Env(i, n, decay)));
            }
        }
        return o.ToArray();
    }

    /// <summary>Varredura de frequência (exponencial), com ruído opcional.</summary>
    static short[] Sweep(Func<double, float> wave, float f0, float f1, float sec, float decay, float noise = 0f)
    {
        var rng = new Random(3);
        int n = (int)(sec * Rate);
        var o = new short[n];
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            ph += f0 * MathF.Pow(f1 / f0, u) / Rate;
            float v = wave(ph) * (1f - noise) + ((float)rng.NextDouble() * 2f - 1f) * noise;
            o[i] = S(v * Env(i, n, decay));
        }
        return o;
    }

    /// <summary>Duas quadradas quase iguais: o batimento dá o "zumbido" de erro.</summary>
    static short[] Chord(float sec, float decay, params float[] hz)
    {
        int n = (int)(sec * Rate);
        var o = new short[n];
        for (int i = 0; i < n; i++)
        {
            float v = 0f;
            foreach (float f in hz) v += Square(i * (double)f / Rate);
            o[i] = S(v / hz.Length * Env(i, n, decay));
        }
        return o;
    }

    /// <summary>Marcha arranhando: ruído áspero modulado rápido + uma serra grave.</summary>
    static short[] Grind(float sec)
    {
        var rng = new Random(11);
        int n = (int)(sec * Rate);
        var o = new short[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.35f;
            float am = 0.55f + 0.45f * MathF.Sin(t * MathF.Tau * 38f);
            float v = lp * am * 1.6f + Saw(t * 95.0) * 0.35f;
            o[i] = S(v * Env(i, n, 3f));
        }
        return o;
    }

    /// <summary>"Clunk" da marcha entrando: pancada grave + estalo curto.</summary>
    static short[] Clunk(float sec)
    {
        var rng = new Random(5);
        int n = (int)(sec * Rate);
        var o = new short[n];
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.2f;
            float thump = MathF.Sin(t * MathF.Tau * (70f - t * 200f)) * MathF.Exp(-t * 45f);
            float click = lp * MathF.Exp(-t * 90f);
            o[i] = S((thump * 0.9f + click * 0.8f) * Env(i, n, 0f));
        }
        return o;
    }
}
