using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.Modes;
using Xunit;
using Phase = G29Trainer.Modes.ReactionMode.Phase;

namespace G29Trainer.Tests;

sealed class ReactionRig
{
    public const float Dt = 1f / 120f;
    public readonly Settings S = new();
    public readonly FakeFfb Ffb = new();
    public readonly FakeAudio Audio = new();
    public readonly WheelState In = new() { Connected = true };
    public readonly GameContext C;
    public readonly ReactionMode M;

    public ReactionRig(bool clutch = false, bool shift = false, int seed = 1)
    {
        S.LaunchWithClutch = clutch;
        S.LaunchShift = shift;
        C = new GameContext(S, Ffb, Audio) { In = In };
        M = new ReactionMode(seed);
        if (clutch) In.Clutch = 1f; // pronto para a primeira rodada
    }

    public string? Last => M.History.Count > 0 ? M.History[^1] : null;

    public void Step(int n = 1)
    {
        for (int i = 0; i < n; i++)
        {
            M.Update(Dt, C);
            In.ShiftUp = false;
        }
    }

    public void Run(float s) => Step(Math.Max(1, (int)(s / Dt)));

    public void Until(Func<bool> done, float max = 15f)
    {
        for (int i = 0; i < (int)(max / Dt) && !done(); i++) Step();
        Assert.True(done(), "condição não aconteceu");
    }

    public void UntilGo() => Until(() => M.CurrentPhase == Phase.Go);
}

public class ReactionModeTests
{
    [Fact]
    public void So_acelerador_reage_e_marca_o_tempo()
    {
        var r = new ReactionRig();
        r.UntilGo();
        r.Run(0.2f);
        r.In.Throttle = 1f;
        r.Step();

        int ms = r.M.Log[^1]!.Value;
        Assert.InRange(ms, 190, 220);
        Assert.Contains(Sfx.Perfect, r.Audio.Played);
        Assert.Contains(Sfx.Light, r.Audio.Played);
    }

    [Fact]
    public void Acelerar_com_as_luzes_acesas_queima()
    {
        var r = new ReactionRig();
        r.Until(() => r.M.CurrentPhase == Phase.Lights);
        r.Run(1f);
        r.In.Throttle = 1f;
        r.Step();

        Assert.Equal("QUEIMOU!", r.Last);
        Assert.Null(r.M.Log[^1]);
        Assert.Contains(45, r.Ffb.Bumps);
    }

    [Theory]
    [InlineData(0.49f, ReactionMode.Launch.Perfect)] // giro ~55%
    [InlineData(0.05f, ReactionMode.Launch.Stall)]   // quase marcha lenta: morre
    [InlineData(0.80f, ReactionMode.Launch.Spin)]
    [InlineData(1.00f, ReactionMode.Launch.BigSpin)]
    public void Com_embreagem_o_giro_na_hora_de_soltar_decide_a_largada(float throttle, ReactionMode.Launch expected)
    {
        var r = new ReactionRig(clutch: true);
        r.In.Throttle = throttle; // o giro sobe em vazio enquanto as luzes acendem
        r.UntilGo();
        r.Run(0.2f);
        r.In.Clutch = 0f;
        r.Step();

        Assert.Equal(expected, r.M.LastLaunch);
        if (expected is ReactionMode.Launch.Spin or ReactionMode.Launch.BigSpin)
        {
            r.Step(2);
            Assert.True(r.Audio.Skid > 0f);
            Assert.Equal(20, r.Ffb.Rumble);
        }
        if (expected == ReactionMode.Launch.Stall)
        {
            r.Run(0.5f);
            Assert.Equal(0f, r.M.Speed);
        }
    }

    [Fact]
    public void Com_embreagem_soltar_antes_da_hora_queima()
    {
        var r = new ReactionRig(clutch: true);
        r.In.Throttle = 0.5f;
        r.Until(() => r.M.CurrentPhase == Phase.Lights);
        r.Run(1f);
        r.In.Clutch = 0.2f;
        r.Step();

        Assert.Equal("QUEIMOU!", r.Last);
    }

    [Fact]
    public void Piscada_falsa_apaga_as_luzes_e_quem_larga_nela_queima()
    {
        // procura uma rodada com piscada falsa
        for (int seed = 1; seed < 60; seed++)
        {
            var r = new ReactionRig(seed: seed);
            r.Until(() => r.M.CurrentPhase == Phase.Hold);
            if (r.M.FlickerAt < 0f) continue;

            r.Until(() => r.M.CurrentPhase == Phase.Hold && r.M.Lit == 0, 3f);
            Assert.Equal(Phase.Hold, r.M.CurrentPhase); // apagou, mas ainda não é a largada
            r.In.Throttle = 1f;
            r.Step();
            Assert.Equal("QUEIMOU!", r.Last);
            return;
        }
        Assert.Fail("nenhuma semente com piscada falsa");
    }

    [Fact]
    public void Subir_para_a_2a_com_giro_alto_e_perfeito()
    {
        var r = new ReactionRig(shift: true);
        r.UntilGo();
        r.Run(0.2f);
        r.In.Throttle = 1f;
        r.Step();
        r.Until(() => r.M.Rpm >= 0.9f, 3f);
        r.In.ShiftUp = true;
        r.Step();

        Assert.Equal(2, r.M.Gear);
        Assert.Equal("2ª PERFEITO", r.Last);
    }

    [Fact]
    public void Com_embreagem_trocar_sem_ela_arranha()
    {
        var r = new ReactionRig(clutch: true, shift: true);
        r.In.Throttle = 0.49f;
        r.UntilGo();
        r.In.Clutch = 0f;
        r.In.Throttle = 1f;
        r.Step();
        r.Run(0.5f);
        r.In.ShiftUp = true;
        r.Step();

        Assert.Equal("ARRANHOU! EMBREAGEM", r.Last);
        Assert.Contains(Sfx.Grind, r.Audio.Played);
    }

    [Fact]
    public void Partida_completa_calcula_consistencia_e_usa_a_chave_da_combinacao()
    {
        var r = new ReactionRig(clutch: true);
        r.In.Throttle = 0.49f;
        for (int round = 0; round < 5; round++)
        {
            r.UntilGo();
            r.Run(0.18f + 0.02f * round);
            r.In.Clutch = 0f;
            r.Step();
            r.Until(() => r.M.CurrentPhase == Phase.Gap);
            r.In.Clutch = 1f; // pronto para a próxima
        }
        r.Until(() => r.M.Finished);

        Assert.InRange(r.M.Consistency, 26f, 31f); // tempos de 180 a 260 ms: desvio padrão √800 ≈ 28,3
        GameResult res = r.M.Result(r.C);
        Assert.Equal("react-v2-embreagem", res.ModeKey);
        Assert.Equal(ReactionMode.RecordKey(r.S), ModeCatalog.Get("react").RecordKeyFor(r.S));
    }

    [Fact]
    public void Chaves_de_recorde_por_combinacao()
    {
        Assert.Equal("react-v2", ReactionMode.RecordKey(new Settings()));
        Assert.Equal("react-v2-2a", ReactionMode.RecordKey(new Settings { LaunchShift = true }));
        Assert.Equal("react-v2-embreagem-2a", ReactionMode.RecordKey(new Settings { LaunchWithClutch = true, LaunchShift = true }));
    }
}
