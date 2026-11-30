using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.Modes;
using G29Trainer.Modes.Car;
using Xunit;

namespace G29Trainer.Tests;

/// <summary>Bancada do treino de freio, no mesmo esquema da do treino de marcha.</summary>
sealed class BrakeRig
{
    public const float Dt = 1f / 120f;
    public readonly Settings S = new() { Difficulty = Difficulty.Normal, Duration = 120 };
    public readonly FakeFfb Ffb = new();
    public readonly FakeAudio Audio = new();
    public readonly WheelState In = new() { Connected = true };
    public readonly GameContext C;
    public readonly BrakeMode M;

    public BrakeRig(int seed = 1)
    {
        C = new GameContext(S, Ffb, Audio) { In = In };
        M = new BrakeMode(seed);
    }

    public void Step() => M.Update(Dt, C);

    /// <summary>Pé no fundo na reta, sem frear, até o "FREIE!".</summary>
    public void DriveToBraking()
    {
        In.Throttle = 1f;
        In.Brake = 0f;
        for (int i = 0; i < (int)(30f / Dt) && M.Task != BrakeMode.Leg.Braking; i++) Step();
        Assert.Equal(BrakeMode.Leg.Braking, M.Task);
        In.Throttle = 0f;
    }

    /// <summary>Roda a freada até a curva; <paramref name="pedal"/> decide o freio a partir da pressão ideal.</summary>
    public BrakeMode.ZoneResult BrakeWith(Func<float, float> pedal)
    {
        int before = M.Zones.Count;
        for (int i = 0; i < (int)(10f / Dt) && M.Zones.Count == before; i++)
        {
            In.Brake = pedal(M.Target);
            Step();
        }
        Assert.Equal(before + 1, M.Zones.Count);
        return M.Zones[^1];
    }
}

public class BrakeModeTests
{
    [Fact]
    public void Seguir_a_curva_ideal_da_nota_alta_e_chega_na_velocidade_da_curva()
    {
        // vários tipos de curva (a semente sorteia a ordem)
        for (int seed = 1; seed <= 6; seed++)
        {
            var r = new BrakeRig(seed);
            r.DriveToBraking();
            BrakeMode.ZoneResult z = r.BrakeWith(ideal => ideal);

            Assert.Equal(100, z.Outcome);
            Assert.True(z.Pico >= 85, $"{z.Kind}: pico {z.Pico}");
            Assert.True(z.Hold >= 85, $"{z.Kind}: sustentação {z.Hold}");
            Assert.True(z.Release >= 85, $"{z.Kind}: soltura {z.Release}");
        }
    }

    [Fact]
    public void Sem_frear_entra_rapido_na_curva()
    {
        var r = new BrakeRig();
        r.DriveToBraking();
        BrakeMode.ZoneResult z = r.BrakeWith(_ => 0f);

        Assert.StartsWith("RÁPIDO", z.OutcomeText);
        Assert.Equal(0, z.Pico);
        Assert.Contains(Sfx.Miss, r.Audio.Played);
    }

    [Fact]
    public void Freio_no_fundo_trava_o_pneu_e_a_dica_fala_disso()
    {
        var r = new BrakeRig(seed: GrampoSeed());
        r.DriveToBraking();
        Assert.Equal(CornerKind.Grampo, r.M.Plan!.Kind);
        BrakeMode.ZoneResult z = r.BrakeWith(ideal => ideal > 0.3f ? 1f : ideal);

        Assert.True(z.Hold < 50, "sustentação " + z.Hold);
        Assert.Contains("Travou", z.Tip);
    }

    [Fact]
    public void Soltar_de_uma_vez_estraga_a_soltura()
    {
        var r = new BrakeRig(seed: GrampoSeed());
        r.DriveToBraking();
        float peak = 0f;
        BrakeMode.ZoneResult z = r.BrakeWith(ideal =>
        {
            peak = MathF.Max(peak, ideal);
            return ideal < peak - 0.01f ? 0f : ideal; // começou a soltar: tira o pé
        });

        Assert.True(z.Release < 50, "soltura " + z.Release);
        Assert.Contains("Soltou cedo", z.Tip);
    }

    [Fact]
    public void Reagir_tarde_ao_FREIE_derruba_o_pico()
    {
        var r = new BrakeRig(seed: GrampoSeed());
        r.DriveToBraking();
        int frames = 0;
        BrakeMode.ZoneResult z = r.BrakeWith(ideal => ++frames < (int)(0.7f / BrakeRig.Dt) ? 0f : ideal);

        Assert.True(z.Pico < 30, "pico " + z.Pico);
    }

    [Fact]
    public void Placas_e_FREIE_tocam_som()
    {
        var r = new BrakeRig();
        r.DriveToBraking();
        Assert.Contains(Sfx.Tick, r.Audio.Played);
        Assert.Contains(Sfx.Brake, r.Audio.Played);
    }

    [Fact]
    public void Volta_para_a_reta_depois_da_curva_e_o_resultado_usa_a_chave_nova()
    {
        var r = new BrakeRig();
        r.DriveToBraking();
        r.BrakeWith(ideal => ideal);
        for (int i = 0; i < 200 && r.M.Task != BrakeMode.Leg.Straight; i++) r.Step();

        Assert.Equal(BrakeMode.Leg.Straight, r.M.Task);
        GameResult res = r.M.Result(r.C);
        Assert.Equal("brake-v2", res.ModeKey);
        Assert.True(res.Score > 0);
        Assert.Equal("brake-v2", ModeCatalog.Get("brake").RecordKeyFor(r.S));
    }

    /// <summary>Uma semente cuja primeira curva é um grampo (freada longa, boa para os testes de fase).</summary>
    static int GrampoSeed()
    {
        for (int seed = 1; seed < 100; seed++)
        {
            var r = new BrakeRig(seed);
            r.DriveToBraking();
            if (r.M.Plan!.Kind == CornerKind.Grampo) return seed;
        }
        throw new InvalidOperationException("nenhuma semente com grampo");
    }
}

public class BrakePlanTests
{
    [Theory]
    [InlineData(CornerKind.Grampo, 180f, 5)]
    [InlineData(CornerKind.Rapida, 150f, 4)]
    [InlineData(CornerKind.Chicane, 160f, 5)]
    public void Seguir_o_plano_chega_na_velocidade_da_curva(CornerKind kind, float v0, int gear)
    {
        var car = new CarSim { Speed = v0, Gear = gear };
        BrakePlan p = BrakePlan.For(kind, car, 1f);

        Assert.True(p.CornerSpeed < v0);
        float end = BrakePlan.Simulate(kind, HoldOf(p), car, 1f);
        Assert.InRange(end, p.CornerSpeed - 1f, p.CornerSpeed + 1f);
    }

    [Fact]
    public void Grampo_segura_abaixo_do_travamento()
    {
        var p = BrakePlan.For(CornerKind.Grampo, new CarSim { Speed = 200f, Gear = 5 }, 1f);
        Assert.True(p.Keys.Max(k => k.B) < CarSim.LockBrake);
    }

    [Fact]
    public void Pressao_e_zero_antes_do_FREIE_e_depois_da_curva()
    {
        var p = BrakePlan.For(CornerKind.Rapida, new CarSim { Speed = 150f, Gear = 4 }, 1f);
        Assert.Equal(0f, p.At(-0.1f));
        Assert.Equal(0f, p.At(p.Corner + 0.1f));
        Assert.Equal(BrakeSeg.Attack, p.SegAt(0.05f));
    }

    /// <summary>Tempo de sustentação do trecho Hold principal (o último).</summary>
    static float HoldOf(BrakePlan p)
    {
        int i = p.Keys.ToList().FindLastIndex(k => k.Seg == BrakeSeg.Hold);
        return p.Keys[i].T - p.Keys[i - 1].T;
    }
}

public class AutoShiftTests
{
    [Fact]
    public void Sobe_com_giro_alto_e_desce_freando()
    {
        var car = new CarSim { Gear = 1, Throttle = 1f };
        for (int i = 0; i < 120 * 8; i++) { car.Step(1f / 120f); car.AutoShift(); }
        Assert.True(car.Gear >= 4);

        car.Throttle = 0f;
        car.Brake = 0.8f;
        for (int i = 0; i < 120 * 3 && car.Speed > 30f; i++) { car.Step(1f / 120f); car.AutoShift(); }
        Assert.True(car.Gear <= 2);
    }
}
