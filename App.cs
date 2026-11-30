using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Input;
using G29Trainer.Modes;
using G29Trainer.Scenes;
using G29Trainer.UI;

namespace G29Trainer;

/// <summary>Janela, loop principal e troca de cenas. Cada tela vive em Scenes/.</summary>
public sealed class App
{
    readonly Settings settings = Settings.Load();
    readonly Records records = Records.Load();
    readonly History history = History.Load();
    WheelDevice device = null!;
    AudioEngine? audio;
    GameContext game = null!;

    Scene current = null!;
    Scene? next;
    // volatile: escrito pela thread do Ctrl+C e lido pela thread do jogo
    volatile bool quitRequested;

    public void Run()
    {
        Raylib.SetConfigFlags(ConfigFlags.Msaa4xHint | ConfigFlags.VSyncHint);
        Raylib.InitWindow(Screen.W, Screen.H, "G29 Trainer");
        Raylib.SetExitKey(KeyboardKey.Null);
        Raylib.SetTargetFPS(144);
        Ui.LoadFonts();

        device = new WheelDevice(settings);
        unsafe { device.Init((IntPtr)Raylib.GetWindowHandle()); }
        audio = new AudioEngine(settings);
        audio.Init();
        Ui.Clicked += () => audio?.Play(Sfx.Select);
        game = new GameContext(settings, device, audio);

        var ctx = new SceneContext(settings, records, history, device, game, s => next = s);
        ctx.Menu = new MenuScene(ctx);
        current = ctx.Menu;
        current.Enter();

        // Ctrl+C no terminal do `dotnet run`: em vez de matar o processo na hora,
        // pede para sair do loop e passar pelo finally (que desliga o FFB).
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; quitRequested = true; };

        try
        {
            while (!quitRequested && !Raylib.WindowShouldClose())
            {
                float dt = MathF.Min(0.05f, Raylib.GetFrameTime());
                game.In = device.Poll(dt);

                current.RunDeferred();
                bool navSounds = current.NavSounds;
                current.Update(dt);
                if (navSounds) PlayNavSound(game.In.Nav);
                SwitchScene();
                audio.Update();

                Raylib.BeginDrawing();
                Raylib.ClearBackground(Theme.Bg);
                DrawHeader();
                current.Draw();
                Raylib.EndDrawing();
            }
        }
        finally
        {
            // roda até se o jogo lançar uma exceção: o volante nunca fica com força ligada
            current?.Exit();
            device.Dispose();
            audio?.Dispose();
            settings.Save();
            Raylib.CloseWindow();
        }
    }

    void PlayNavSound(NavInput nav)
    {
        if (nav.Select) audio!.Play(Sfx.Select);
        else if (nav.Back) audio!.Play(Sfx.Back);
        else if (nav.Up || nav.Down || nav.Left || nav.Right) audio!.Play(Sfx.Move);
    }

    /// <summary>Aplica a troca pedida com Go, sempre entre o Update e o Draw.</summary>
    void SwitchScene()
    {
        // `is { } s`: só entra se não for null, e já dá um nome não anulável ao valor
        while (next is { } s)
        {
            next = null;
            current.Exit();
            current = s;
            current.Enter();
        }
    }

    void DrawHeader()
    {
        const int W = Screen.W;
        Raylib.DrawRectangle(0, 0, W, 72, Theme.Header);
        Raylib.DrawRectangle(0, 72, W, 1, Theme.Border);
        var c = new Vector2(52, 36);
        Ui.Ring(c, 16, 3, Theme.Cyan);
        Raylib.DrawCircleV(c, 4, Theme.Cyan);
        Raylib.DrawLineEx(c, c + new Vector2(0, 14), 3, Theme.Cyan);
        Raylib.DrawLineEx(c, c + new Vector2(-13, -4), 3, Theme.Cyan);
        Raylib.DrawLineEx(c, c + new Vector2(13, -4), 3, Theme.Cyan);
        Ui.Pixel("G29 TRAINER", 82, 18, 20, Theme.Text);
        Ui.Text("ARCADE DE VOLANTE E PEDAIS", 82, 44, 13, Theme.Muted, true);

        bool conn = game.In.Connected;
        string label = conn ? "VOLANTE CONECTADO" : device.SdkStatus.ToUpperInvariant() + " · TECLADO";
        float w = Ui.Measure(label, 14, true).X + 44;
        var chip = new Rectangle(W - 32 - w, 18, w, 36);
        Ui.Panel(chip, Theme.Panel, Theme.Border, 8);
        Color dot = conn ? Theme.Cyan : Theme.Muted;
        Raylib.DrawRectangle((int)chip.X + 16, (int)chip.Y + 14, 8, 8, dot);
        Ui.Text(label, chip.X + 32, chip.Y + 9, 14, Theme.Text, true);
    }
}
