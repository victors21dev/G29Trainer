using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>Partida de um modo, com pausa. Pausa sozinha quando a janela perde o foco.</summary>
public sealed class PlayScene(SceneContext ctx, ModeInfo info) : Scene(ctx)
{
    readonly GameMode mode = info.Create();
    bool paused, ended;
    int lastCount = int.MaxValue, lastTick = int.MaxValue;

    // as setas também dirigem no teclado: a partida toca os próprios sons
    public override bool NavSounds => false;

    public override void Enter() => Device.Release();

    // Segurança: qualquer saída da partida desliga força e LEDs.
    public override void Exit() => Device.StopAll();

    public override void Update(float dt)
    {
        if (ended) return;
        var nav = In.Nav;

        if (!paused && (!Raylib.IsWindowFocused() || nav.Back))
        {
            paused = true;
            Device.Release();
            Audio.Play(Sfx.Back);
            return;
        }
        if (paused)
        {
            if (nav.Select) { paused = false; Audio.Play(Sfx.Select); }
            else if (nav.Back) { Audio.Play(Sfx.Back); EndGame(); }
            return;
        }

        mode.Update(dt, Ctx.Game);
        CountdownSounds();
        if (mode.Finished) EndGame();
    }

    /// <summary>Bipe em 3, 2, 1, som de largada e um tique em cada um dos 3 últimos segundos.</summary>
    void CountdownSounds()
    {
        if (!mode.HasCountdown) return;
        if (mode.T < 0f)
        {
            int n = (int)MathF.Ceiling(-mode.T);
            if (n < lastCount) Audio.Play(Sfx.Count);
            lastCount = n;
            return;
        }
        if (lastCount > 0)
        {
            Audio.Play(Sfx.Go);
            lastCount = 0;
        }
        int left = (int)MathF.Ceiling(S.Duration - mode.T);
        if (left is >= 1 and <= 3 && left < lastTick) Audio.Play(Sfx.Tick);
        lastTick = left;
    }

    void EndGame()
    {
        if (ended) return; // evita registrar a partida duas vezes
        ended = true;
        Device.StopAll();
        GameResult result = mode.Result(Ctx.Game);
        bool newRecord = Ctx.Records.Submit(result.ModeKey, result.Score);
        Ctx.History.Add(new HistoryEntry(result.ModeKey, DateTime.Now, result.Score, result.Stars));
        Ctx.Go(new ResultScene(Ctx, info, result, newRecord));
    }

    public override void Draw()
    {
        const int W = Screen.W, H = Screen.H;
        GameContext g = Ctx.Game;

        Raylib.DrawRectangle(40, 98, 10, 10, mode.Accent);
        Ui.Text(mode.Title.ToUpperInvariant(), 60, 90, 24, Theme.Text, true);
        Ui.TextRight(mode.Hint, W - 40, 94, 17, Theme.Soft);

        IReadOnlyList<HudItem> hud = mode.Hud(g);
        float hw = (W - 80 - 3 * 12) / 4f;
        for (int i = 0; i < hud.Count && i < 4; i++)
        {
            var r = new Rectangle(40 + i * (hw + 12), 128, hw, 80);
            Ui.Panel(r, radius: 10);
            Ui.Text(hud[i].Label.ToUpperInvariant(), r.X + 18, r.Y + 13, 13, Theme.Muted, true);
            Ui.Text(hud[i].Value, r.X + 18, r.Y + 33, 34, hud[i].Color, true);
        }

        var stage = new Rectangle(40, 224, 860, 556);
        Ui.Panel(stage, new Color(10, 11, 18, 255), Theme.Border, 12);
        Rectangle inner = Ui.Shrink(stage, 12);
        Raylib.BeginScissorMode((int)inner.X, (int)inner.Y, (int)inner.Width, (int)inner.Height);
        mode.Draw(inner, g);
        Ui.Scanlines(inner);
        Raylib.EndScissorMode();

        if (mode.HasCountdown && mode.T < 0f)
        {
            Raylib.DrawRectangleRec(inner, new Color(7, 8, 13, 150));
            float cx = inner.X + inner.Width / 2f;
            Ui.PixelCentered(((int)MathF.Ceiling(-mode.T)).ToString(), cx, inner.Y + inner.Height / 2f - 80, 110, Theme.Amber, glow: true);
            Ui.PixelCentered("GET READY", cx, inner.Y + inner.Height / 2f + 50, 16, Theme.Text);
        }

        DrawAside(new Rectangle(916, 224, 324, 556));

        if (paused)
        {
            Raylib.DrawRectangle(0, 0, W, H, new Color(4, 5, 8, 200));
            Ui.PixelCentered("PAUSADO", W / 2f, 300, 48, Theme.Text, glow: true);
            Ui.TextCentered("Enter / X: continuar      Esc / O: encerrar a partida", W / 2f, 380, 20, Theme.Soft);
            if (!Raylib.IsWindowFocused())
                Ui.TextCentered("A janela perdeu o foco: o force feedback fica desligado até você voltar.", W / 2f, 420, 16, Theme.Muted);
        }
    }

    void DrawAside(Rectangle a)
    {
        GameContext g = Ctx.Game;
        float y = a.Y;

        IReadOnlyList<HudItem> items = mode.Info(g);
        var ib = new Rectangle(a.X, y, a.Width, 28 + items.Count * 32);
        Ui.Panel(ib, radius: 10);
        for (int i = 0; i < items.Count; i++)
        {
            Ui.Text(items[i].Label, ib.X + 18, ib.Y + 16 + i * 32, 17, Theme.Soft);
            Ui.TextRight(items[i].Value, ib.X + ib.Width - 18, ib.Y + 16 + i * 32, 17, items[i].Color, true);
        }
        y += ib.Height + 12;

        float extra = mode.DrawAside(new Rectangle(a.X, y, a.Width, 220), g);
        if (extra > 0) y += extra + 12;

        if (mode.ShowsGuideForce)
        {
            var fb = new Rectangle(a.X, y, a.Width, 150);
            Ui.Panel(fb, radius: 10);
            Ui.Text("FORCE FEEDBACK · MOLA-GUIA", fb.X + 18, fb.Y + 16, 13, Theme.Muted, true);
            Ui.CenterBar(new Rectangle(fb.X + 18, fb.Y + 44, fb.Width - 36, 14), Device.LastForce / 100f, Theme.Cyan);
            Ui.Text("Força", fb.X + 18, fb.Y + 72, 16, Theme.Soft);
            Ui.TextRight((Device.LastForce > 0 ? "+" : "") + (int)MathF.Round(Device.LastForce) + "%", fb.X + fb.Width - 18, fb.Y + 72, 16, Theme.Text, true);
            string st = !S.FfbEnabled ? "Desligado no menu" : In.Connected ? "Ativo no G29 (máx. " + S.MaxForce + "%)" : "Sem volante: só simulado";
            Ui.Text(st, fb.X + 18, fb.Y + 106, 14, Theme.Muted);
            y += fb.Height + 12;
        }

        if (!In.Connected)
        {
            // dica longa (treino de marcha) quebra em duas linhas
            bool twoLines = Ui.Measure(mode.KeyboardHint, 15).X > a.Width - 36;
            var kb = new Rectangle(a.X, y, a.Width, twoLines ? 92 : 70);
            Ui.Panel(kb, Theme.PanelDark, Theme.Border2, 10);
            Ui.Text("TECLADO", kb.X + 18, kb.Y + 13, 12, Theme.Muted, true);
            Ui.Wrapped(mode.KeyboardHint, kb.X + 18, kb.Y + 36, a.Width - 36, 15, Theme.Text);
        }

        if (Ui.GhostButton(new Rectangle(a.X, a.Y + a.Height - 48, a.Width, 48), "ENCERRAR (ESC)"))
            Defer(EndGame);
    }
}
