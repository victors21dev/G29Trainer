using G29Trainer.Input;
using G29Trainer.Modes;
using Xunit;

namespace G29Trainer.Tests;

/// <summary>Bancada do siga a linha: o "jogador" é uma função (tempo, alvo do frame anterior) → ângulo do volante.</summary>
sealed class LineRig
{
    public const float Dt = 1f / 120f;
    public readonly Settings S;
    public readonly FakeFfb Ffb = new();
    public readonly FakeAudio Audio = new();
    public readonly WheelState In = new() { Connected = true };
    public readonly GameContext C;
    public readonly LineMode M = new();

    public LineRig(Difficulty d = Difficulty.Normal, int duration = 30)
    {
        S = new Settings { Difficulty = d, Duration = duration };
        C = new GameContext(S, Ffb, Audio) { In = In };
    }

    /// <summary>Joga a partida inteira com o volante dado por <paramref name="driver"/>(t, alvo).</summary>
    public void Play(Func<float, float, float> driver)
    {
        for (int i = 0; i < (int)((S.Duration + 4f) / Dt) && !M.Finished; i++)
        {
            In.WheelDeg = driver(M.T, M.Target);
            M.Update(Dt, C);
        }
        Assert.True(M.Finished);
    }
}

public class LineModeTests
{
    [Fact]
    public void Seguir_a_linha_certinho_da_precisao_e_suavidade_altas()
    {
        var r = new LineRig();
        r.Play((_, target) => target); // um frame de atraso, como um jogador perfeito

        Assert.True(r.M.AccuracyPct >= 95f, "precisão " + r.M.AccuracyPct);
        Assert.True(r.M.SmoothnessPct >= 95f, "suavidade " + r.M.SmoothnessPct);
    }

    [Fact]
    public void Tremer_o_volante_dentro_da_faixa_derruba_so_a_suavidade()
    {
        var r = new LineRig();
        // ±10° a 6 Hz: continua dentro da faixa (15°), mas aos trancos
        r.Play((t, target) => target + 10f * MathF.Sin(t * MathF.Tau * 6f));

        Assert.True(r.M.AccuracyPct >= 90f, "precisão " + r.M.AccuracyPct);
        Assert.True(r.M.SmoothnessPct < 60f, "suavidade " + r.M.SmoothnessPct);
    }

    [Fact]
    public void Tremer_vale_menos_pontos_que_seguir_suave()
    {
        var suave = new LineRig();
        suave.Play((_, target) => target);
        var tremendo = new LineRig();
        tremendo.Play((t, target) => target + 10f * MathF.Sin(t * MathF.Tau * 6f));

        Assert.True(tremendo.M.Result(tremendo.C).Score < suave.M.Result(suave.C).Score * 0.8f);
    }

    [Fact]
    public void Fora_da_faixa_e_zebra_no_volante_e_no_som()
    {
        var r = new LineRig();
        for (int i = 0; i < (int)(4f / LineRig.Dt); i++)
        {
            r.In.WheelDeg = r.M.Target + 40f;
            r.M.Update(LineRig.Dt, r.C);
        }

        Assert.True(r.M.ZebraAmount > 0f);
        Assert.True(r.Audio.ZebraAmount > 0f);
        Assert.True(r.Ffb.Rumble > 0);

        r.In.WheelDeg = r.M.Target;
        r.M.Update(LineRig.Dt, r.C);
        Assert.Equal(0f, r.Audio.ZebraAmount);
        Assert.Equal(0, r.Ffb.Rumble);
    }

    [Theory]
    [InlineData(Difficulty.Facil, true)]
    [InlineData(Difficulty.Normal, true)]
    [InlineData(Difficulty.Dificil, false)]
    public void Mola_guia_depende_da_dificuldade(Difficulty d, bool guides)
    {
        var r = new LineRig(d);
        r.Play((_, target) => target);

        Assert.Equal(guides, r.Ffb.GuideCalls > 0);
        if (guides) Assert.Equal(r.S.FfbGain * LineMode.Assist(d), r.Ffb.LastGuideGain, 3);
    }

    [Fact]
    public void Resultado_usa_a_chave_nova()
    {
        var r = new LineRig();
        r.Play((_, target) => target);

        Assert.Equal("line-v2", r.M.Result(r.C).ModeKey);
        Assert.Equal("line-v2", ModeCatalog.Get("line").RecordKeyFor(r.S));
    }
}

public class LineTrackTests
{
    [Fact]
    public void Pista_cobre_a_partida_tem_curvas_variadas_e_fica_dentro_da_amplitude()
    {
        var t = LineTrack.Generate(135f, 90f, 2024);

        Assert.True(t.Pieces[^1].End >= 90f);
        Assert.True(t.Pieces.Select(p => p.Kind).Distinct().Count() >= 4);
        for (float x = 0f; x < 90f; x += 0.01f)
            Assert.InRange(t.At(x), -135f, 135f);
    }

    [Fact]
    public void Pista_e_continua_e_nunca_pede_virar_rapido_demais()
    {
        // até 480°/s no ritmo normal (no difícil, x anda 1,45x: ~700°/s, ainda possível no G29)
        const float maxDegPerSec = 480f;
        var t = LineTrack.Generate(135f, 60f, 7);
        const float h = 1f / 240f;
        for (float x = 0f; x < 60f; x += h)
            Assert.True(MathF.Abs(t.At(x + h) - t.At(x)) / h < maxDegPerSec, "rápido demais em x=" + x);
    }

    [Fact]
    public void Mesma_semente_mesma_pista()
    {
        var a = LineTrack.Generate(135f, 30f, 2024);
        var b = LineTrack.Generate(135f, 30f, 2024);
        Assert.Equal(a.Pieces, b.Pieces);
    }

    [Fact]
    public void Aviso_da_proxima_curva_pula_as_retas()
    {
        var t = LineTrack.Generate(135f, 60f, 2024);
        LineTrack.Piece? next = t.NextCorner(0f);

        Assert.NotNull(next);
        Assert.NotEqual(PieceKind.Reta, next!.Value.Kind);
        Assert.False(string.IsNullOrEmpty(LineTrack.Name(next.Value)));
    }
}
