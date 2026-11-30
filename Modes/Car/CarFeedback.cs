using G29Trainer.Audio;

namespace G29Trainer.Modes.Car;

/// <summary>
/// O que o carro faz o jogador sentir e ouvir: volante, vibrações, som do motor e "clunk" de marcha.
/// Os LEDs ficam com o modo (cada treino dá um significado a eles).
/// </summary>
public sealed class CarFeedback
{
    int lastGear;

    /// <summary>Marcha atual sem tocar o "clunk" (início da partida).</summary>
    public void SyncGear(int gear) => lastGear = gear;

    /// <param name="live">Valendo (fora da contagem): só aí vibra.</param>
    public void Update(GameContext c, CarSim car, bool live)
    {
        bool atLimiter = live && car.AtLimiter;

        // Frenagem: o peso vai para a frente e o volante fica mais pesado
        // (quanto mais freio e mais velocidade, mais pesado). Perto de travar, uma vibração leve;
        // pneu travado, vibração forte. No limitador, vibra como motor batendo no corte.
        c.Ffb.Center(25 + (int)MathF.Round(40f * car.Brake * car.Speed01));
        bool nearLock = live && car.NearLock;
        int rumble = car.Lockup > 0f ? 30 : atLimiter ? 18 : nearLock ? 8 : 0;
        c.Ffb.Rumble(rumble > 0, rumble);

        // Som: motor (com vento e pneu chiando) e o "clunk" de cada marcha que entra
        c.Audio.Engine(car.Rpm, car.Drive ? car.Throttle : car.Throttle * 0.5f, atLimiter, car.Speed01, car.Lockup);
        if (car.Gear != lastGear)
        {
            if (car.Gear > 0) c.Audio.Play(Sfx.Shift);
            lastGear = car.Gear;
        }
    }
}
