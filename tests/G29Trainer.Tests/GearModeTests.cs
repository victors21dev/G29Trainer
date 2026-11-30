using G29Trainer.Audio;
using G29Trainer.Modes;
using Xunit;

namespace G29Trainer.Tests;

public class GearModeUpshiftTests
{
    [Fact]
    public void Subir_com_giro_alto_e_perfeito()
    {
        var r = new GearRig();
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.9f);
        r.Up();

        Assert.Equal(2, r.M.Gear);
        Assert.Equal("PERFEITO", r.Last);
        Assert.Contains(Sfx.Perfect, r.Audio.Played);
        Assert.Equal(0, r.M.Errors);
    }

    [Fact]
    public void Subir_com_giro_baixo_e_cedo()
    {
        var r = new GearRig();
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.6f);
        r.Up();

        Assert.Equal("CEDO", r.Last);
        Assert.Equal(0, r.M.Clean);
    }

    [Fact]
    public void Ficar_no_limitador_deixa_a_troca_tarde_e_vibra()
    {
        var r = new GearRig();
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.999f);
        r.Run(0.5f);
        Assert.True(r.Audio.Limiter);
        Assert.True(r.Ffb.Rumble > 0);

        r.Up();
        Assert.Equal("TARDE", r.Last);
    }

    [Fact]
    public void Trocas_na_contagem_nao_valem_pontos()
    {
        var r = new GearRig();
        r.In.Throttle = 1f;
        r.Step(10);
        Assert.True(r.M.T < 0f);
        r.Up();

        Assert.Equal(2, r.M.Gear);
        Assert.Empty(r.M.History);
    }

    [Fact]
    public void Borboleta_nao_passa_da_6a_nem_desce_da_1a()
    {
        var r = new GearRig();
        r.Down();
        Assert.Equal(1, r.M.Gear);
        for (int i = 0; i < 8; i++) r.Up();
        Assert.Equal(6, r.M.Gear);
    }
}

public class GearModeClutchTests
{
    [Fact]
    public void Borboleta_sem_embreagem_no_modo_com_embreagem_arranha()
    {
        var r = new GearRig(clutch: true);
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.Run(1f);
        r.Up();

        Assert.Equal(1, r.M.Gear); // a marcha não entra
        Assert.Equal("ARRANHOU! EMBREAGEM", r.Last);
        Assert.Contains(Sfx.Grind, r.Audio.Played);
        Assert.Contains(40, r.Ffb.Bumps);
    }

    [Fact]
    public void Borboleta_com_embreagem_troca_e_mede_o_tempo()
    {
        var r = new GearRig(clutch: true);
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.9f);
        r.In.Clutch = 1f;
        r.Step();
        r.Up();
        r.Run(0.1f);
        r.In.Clutch = 0f;
        r.Step();

        Assert.Equal(2, r.M.Gear);
        Assert.Equal(0, r.M.Errors);
        Assert.StartsWith("PERFEITO", r.Last); // giro de quando a embreagem foi pisada
        Assert.EndsWith("RÁPIDA", r.Last);     // troca em ~0,1 s
    }

    [Fact]
    public void Cambio_H_arranha_sem_embreagem_e_entra_quando_pisa()
    {
        var r = new GearRig(ShiftMethod.CambioH, clutch: true);
        r.In.HGear = 1; // engatar na contagem não exige embreagem
        r.SkipCountdown();
        Assert.Equal(1, r.M.Gear);

        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.9f);
        r.In.HGear = 0;
        r.Step();
        r.In.HGear = 2; // sem embreagem
        r.Step();
        Assert.Equal(0, r.M.Gear);
        Assert.Equal("ARRANHOU! EMBREAGEM", r.Last);

        r.In.Clutch = 1f; // alavanca ainda na 2ª: agora entra
        r.Step();
        Assert.Equal(2, r.M.Gear);
        r.In.Clutch = 0f;
        r.Step();

        // a troca já foi penalizada: não ganha nota depois
        Assert.Single(r.M.History);
        Assert.Equal(1, r.M.Errors);
    }

    [Fact]
    public void Cambio_H_sem_modo_embreagem_mede_o_tempo_no_neutro()
    {
        var r = new GearRig(ShiftMethod.CambioH);
        r.In.HGear = 1;
        r.SkipCountdown();
        r.In.Throttle = 1f;
        r.RunUntil(() => r.M.Rpm >= 0.9f);
        r.In.HGear = 0;
        r.Run(0.8f); // devagar no neutro
        r.In.HGear = 2;
        r.Step();

        Assert.Equal("PERFEITO", r.Last); // sem bônus de rapidez
    }
}

public class GearModeBrakingTests
{
    [Fact]
    public void Frenagem_comeca_com_FREIE_e_premia_quem_freia_logo()
    {
        var r = new GearRig();
        r.DriveToBraking();
        Assert.Contains(Sfx.Brake, r.Audio.Played);

        r.In.Brake = 0.8f;
        r.Step();
        Assert.Equal("FREOU NA HORA", r.Last);
    }

    [Fact]
    public void Reduzir_com_o_carro_rapido_da_sobregiro()
    {
        var r = new GearRig();
        r.DriveToBraking();
        r.Down();

        Assert.Equal("SOBREGIRO! FREIE ANTES", r.Last);
        Assert.Contains(Sfx.OverRev, r.Audio.Played);
        Assert.Contains(60, r.Ffb.Bumps);
    }

    [Fact]
    public void Reducao_so_e_pedida_quando_a_velocidade_cabe_e_vale_na_hora()
    {
        var r = new GearRig();
        r.DriveToBraking();
        int from = r.M.Gear;
        r.In.Brake = 0.8f;
        Assert.Equal(0, r.M.Prompt);

        r.RunUntil(() => r.M.Prompt > 0, 6f);
        Assert.Equal(from - 1, r.M.Prompt);
        Assert.True(r.M.Speed <= GearMode.TopSpeed(from - 1) * 0.9f + 0.01f);
        Assert.Contains(Sfx.Down, r.Audio.Played);

        r.Down();
        Assert.Equal("REDUÇÃO NA HORA", r.Last);
    }

    [Fact]
    public void Reduzir_antes_de_liberar_conta_como_cedo()
    {
        var r = new GearRig();
        r.DriveToBraking();
        int below = r.M.Gear - 1;
        r.In.Brake = 0.8f;
        // entre 98% e 90% do máximo da marcha de baixo: não passa do giro, mas ainda não liberou
        r.RunUntil(() => r.M.Speed <= GearMode.TopSpeed(below) * 0.98f, 6f);
        Assert.Equal(0, r.M.Prompt);
        r.Down();

        Assert.Equal("REDUZIU CEDO", r.Last);
    }

    [Fact]
    public void Curva_feita_direito_termina_limpa_e_volta_para_a_reta()
    {
        var r = new GearRig();
        r.DriveToBraking();
        r.In.Brake = 0.8f;
        int max = (int)(8f / GearRig.Dt);
        for (int i = 0; i < max && r.M.Task == GearMode.Leg.Braking; i++)
        {
            if (r.M.Prompt > 0) r.Down();
            else r.Step();
        }

        Assert.Equal(GearMode.Leg.Straight, r.M.Task);
        Assert.Contains("CURVA LIMPA", r.M.History);
        Assert.Equal(0, r.M.Errors);
    }

    [Fact]
    public void Sem_reduzir_perde_a_curva()
    {
        var r = new GearRig();
        r.DriveToBraking();
        r.In.Brake = 0.8f;
        r.RunUntil(() => r.M.Task == GearMode.Leg.Straight, 8f);

        Assert.Equal("NÃO REDUZIU A TEMPO", r.Last);
    }
}

public class GearModeBrakeFeelTests
{
    [Fact]
    public void Freio_acima_de_85_trava_o_pneu_vibra_e_chia()
    {
        var r = new GearRig();
        r.DriveToBraking();
        r.In.Brake = 1f;
        r.Step();

        Assert.True(r.M.Lockup > 0f);
        Assert.Equal(30, r.Ffb.Rumble);
        Assert.True(r.Audio.Skid > 0f);

        r.In.Brake = 0.8f;
        r.Step();
        Assert.Equal(0f, r.M.Lockup);
        Assert.Equal(8, r.Ffb.Rumble); // freio no limite: vibração leve
    }

    [Fact]
    public void Pneu_travado_freia_menos_que_no_limite()
    {
        float Decel(float brake)
        {
            var r = new GearRig();
            r.DriveToBraking();
            r.In.Brake = brake;
            float v0 = r.M.Speed;
            r.Run(0.5f);
            return v0 - r.M.Speed;
        }
        Assert.True(Decel(1f) < Decel(0.85f));
    }

    [Fact]
    public void Volante_fica_mais_pesado_freando()
    {
        var r = new GearRig();
        r.DriveToBraking();
        r.Step();
        int solto = r.Ffb.Center;
        r.In.Brake = 0.8f;
        r.Step();

        Assert.True(r.Ffb.Center > solto + 10);
    }
}
