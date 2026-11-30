using G29Trainer.Modes.Car;
using Xunit;

namespace G29Trainer.Tests;

public class CarSimTests
{
    const float Dt = 1f / 120f;

    static CarSim Run(CarSim car, float seconds)
    {
        for (int i = 0; i < (int)(seconds / Dt); i++) car.Step(Dt);
        return car;
    }

    [Fact]
    public void Acelera_engatado_e_o_giro_segue_a_velocidade()
    {
        var car = Run(new CarSim { Gear = 2, Speed = 30f, Throttle = 1f }, 0.5f);

        Assert.True(car.Speed > 30f);
        Assert.Equal(car.Speed / CarSim.Top[2], car.Rpm, 3);
    }

    [Fact]
    public void Embreagem_pisada_desacopla_e_o_carro_so_perde_velocidade()
    {
        var car = Run(new CarSim { Gear = 3, Speed = 100f, Throttle = 1f, Clutch = 1f }, 0.5f);

        Assert.False(car.Drive);
        Assert.True(car.Speed < 100f);
        Assert.True(car.Rpm > 0.5f); // acelerando em vazio
    }

    [Fact]
    public void Limitador_segura_a_velocidade_e_conta_o_tempo()
    {
        var car = Run(new CarSim { Gear = 1, Speed = 59f, Throttle = 1f }, 1f);

        Assert.Equal(CarSim.Top[1], car.Speed, 3);
        Assert.True(car.AtLimiter);
        Assert.True(car.LimiterTime > 0.5f);
    }

    [Theory]
    [InlineData(0.80f, 100f, false)] // abaixo de 85%: não trava
    [InlineData(0.95f, 100f, true)]
    [InlineData(1.00f, 20f, false)]  // devagar não trava
    public void Pneu_trava_so_com_freio_forte_e_carro_andando(float brake, float speed, bool locks)
    {
        var car = new CarSim { Gear = 4, Speed = speed, Brake = brake };
        car.Step(Dt);

        Assert.Equal(locks, car.Lockup > 0f);
    }

    [Fact]
    public void Freio_no_limite_e_avisado_entre_65_e_85()
    {
        Assert.True(new CarSim { Speed = 100f, Brake = 0.7f }.NearLock);
        Assert.False(new CarSim { Speed = 100f, Brake = 0.5f }.NearLock);
    }

    [Fact]
    public void Dificuldade_mais_alta_acelera_mais_rapido()
    {
        float Gain(float pace)
        {
            var car = new CarSim { Gear = 2, Speed = 30f, Throttle = 1f };
            for (int i = 0; i < 60; i++) car.Step(Dt, pace);
            return car.Speed - 30f;
        }
        Assert.True(Gain(1.45f) > Gain(0.65f));
    }
}
