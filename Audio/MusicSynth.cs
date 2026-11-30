namespace G29Trainer.Audio;

/// <summary>
/// Trilha do modo ritmo, gerada amostra por amostra a partir da posição na música (segundos).
/// Bumbo em todo tempo, caixa no 2 e no 4, chimbal em colcheias, baixo em colcheias e arpejo em
/// semicolcheias sobre Lá menor, Fá, Dó e Sol (um acorde por compasso). Pura: roda nos testes.
/// </summary>
public static class MusicSynth
{
    // tônica do baixo e notas do arpejo de cada acorde (Hz)
    static readonly float[] Bass = { 110f, 87.31f, 130.81f, 98f };
    static readonly float[][] Arp =
    {
        new[] { 220f, 261.63f, 329.63f, 440f },   // Lá menor
        new[] { 174.61f, 220f, 261.63f, 349.23f }, // Fá
        new[] { 261.63f, 329.63f, 392f, 523.25f }, // Dó
        new[] { 196f, 246.94f, 293.66f, 392f },    // Sol
    };

    /// <summary>Amostra (-1..1) no instante <paramref name="t"/> da música. Antes de 0 é silêncio.</summary>
    /// <param name="noise">Ruído branco de -1 a 1 (o chamador sorteia; assim a função não guarda estado).</param>
    public static float Sample(double t, float bpm, float noise)
    {
        if (t < 0) return 0f;
        double beat = t * bpm / 60.0;
        int bi = (int)beat;
        float spb = 60f / bpm;                       // segundos por tempo
        float tk = (float)(beat - bi) * spb;         // segundos desde o tempo
        int chord = (bi / 4) % 4;

        // bumbo: senoide que cai de 120 para 50 Hz
        float kick = MathF.Sin(MathF.Tau * (50f * tk + 70f * (1f - MathF.Exp(-30f * tk)) / 30f)) * MathF.Exp(-8f * tk);

        // caixa no 2 e no 4 (tempos ímpares contando do zero)
        float snare = (bi % 2 == 1)
            ? (noise * 0.6f + MathF.Sin(MathF.Tau * 190f * tk) * 0.4f) * MathF.Exp(-22f * tk)
            : 0f;

        // colcheias: chimbal e baixo
        double e8 = beat * 2.0;
        int i8 = (int)e8;
        float t8 = (float)(e8 - i8) * spb / 2f;
        float hat = noise * MathF.Exp(-90f * t8);
        float bf = Bass[chord] * (i8 % 2 == 1 ? 2f : 1f);
        float bass = Saw(bf * t8) * MathF.Exp(-5f * t8);

        // semicolcheias: arpejo sobe pelas 4 notas do acorde
        double e16 = beat * 4.0;
        int i16 = (int)e16;
        float t16 = (float)(e16 - i16) * spb / 4f;
        float af = Arp[chord][i16 % 4];
        float arp = Tri(af * t16) * MathF.Exp(-10f * t16);

        float mix = kick * 0.55f + snare * 0.3f + hat * 0.08f + bass * 0.22f + arp * 0.14f;
        return Math.Clamp(mix, -1f, 1f);
    }

    static float Saw(float cycles) => 2f * (cycles - MathF.Floor(cycles)) - 1f;
    static float Tri(float cycles) => 4f * MathF.Abs(cycles - MathF.Floor(cycles) - 0.5f) - 1f;
}
