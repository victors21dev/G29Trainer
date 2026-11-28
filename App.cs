using System.Numerics;
using Raylib_cs;
using G29Trainer.Input;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer;

enum Scene { Menu, Calibration, Play, Result }

/// <summary>Loop principal e cenas (menu, calibração, jogo, resultado).</summary>
public sealed class App
{
    const int W = 1280, H = 800;
    readonly Settings settings = Settings.Load();
    readonly Records records = Records.Load();
    WheelDevice device = null!;
    GameContext ctx = null!;

    Scene scene = Scene.Menu;
    GameMode? mode;
    GameResult? result;
    bool newRecord, paused;
    int menuFocus, resultFocus;
    string testKind = "";
    float testTimer;
    // volatile: escrito pela thread do Ctrl+C e lido pela thread do jogo
    volatile bool quitRequested;

    public void Run()
    {
        Raylib.SetConfigFlags(ConfigFlags.Msaa4xHint | ConfigFlags.VSyncHint);
        Raylib.InitWindow(W, H, "G29 Trainer");
        Raylib.SetExitKey(KeyboardKey.Null);
        Raylib.SetTargetFPS(144);
        Ui.LoadFonts();

        device = new WheelDevice(settings);
        unsafe { device.Init((IntPtr)Raylib.GetWindowHandle()); }
        ctx = new GameContext(settings, device);

        // Ctrl+C no terminal do `dotnet run`: em vez de matar o processo na hora,
        // pede para sair do loop e passar pelo finally (que desliga o FFB).
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; quitRequested = true; };

        try
        {
            while (!quitRequested && !Raylib.WindowShouldClose())
            {
                float dt = MathF.Min(0.05f, Raylib.GetFrameTime());
                ctx.In = device.Poll(dt);
                Update(dt);

                Raylib.BeginDrawing();
                Raylib.ClearBackground(Theme.Bg);
                DrawHeader();
                switch (scene)
                {
                    case Scene.Menu: DrawMenu(); break;
                    case Scene.Calibration: DrawCalibration(); break;
                    case Scene.Play: DrawPlay(); break;
                    case Scene.Result: DrawResult(); break;
                }
                Raylib.EndDrawing();
            }
        }
        finally
        {
            // roda até se o jogo lançar uma exceção: o volante nunca fica com força ligada
            device.Dispose();
            settings.Save();
            Raylib.CloseWindow();
        }
    }

    // =====================================================================
    // Update
    // =====================================================================

    void Update(float dt)
    {
        NavInput nav = ctx.In.Nav;
        switch (scene)
        {
            case Scene.Menu:
                device.Center(20);
                device.Leds(0f);
                if (nav.Right) menuFocus = (menuFocus + 1) % 8;
                if (nav.Left) menuFocus = (menuFocus + 7) % 8;
                if (nav.Down && menuFocus < 4) menuFocus = 4;
                if (nav.Up && menuFocus >= 4) menuFocus = 0;
                if (nav.Select) ActivateMenu(menuFocus);
                break;

            case Scene.Calibration:
                UpdateCalibrationTests(dt);
                if (nav.Back) { settings.Save(); scene = Scene.Menu; }
                break;

            case Scene.Play:
                UpdatePlay(dt, nav);
                break;

            case Scene.Result:
                device.Center(20);
                if (nav.Left || nav.Right) resultFocus = 1 - resultFocus;
                if (nav.Back) scene = Scene.Menu;
                else if (nav.Select)
                {
                    if (resultFocus == 0 && result != null) StartGame(ModeCatalog.Get(result.ModeKey));
                    else scene = Scene.Menu;
                }
                break;
        }
    }

    void ActivateMenu(int i)
    {
        menuFocus = i;
        if (i < 4) StartGame(ModeCatalog.All[i]);
        else if (i == 4) { scene = Scene.Calibration; testKind = ""; testTimer = 0f; }
        else if (i == 5) { settings.CycleDifficulty(); settings.Save(); }
        else if (i == 6) { settings.CycleDuration(); settings.Save(); }
        else if (i == 7) { settings.FfbEnabled = !settings.FfbEnabled; if (!settings.FfbEnabled) device.Release(); settings.Save(); }
    }

    void StartGame(ModeInfo info)
    {
        device.Release();
        mode = info.Create();
        paused = false;
        scene = Scene.Play;
    }

    void UpdatePlay(float dt, NavInput nav)
    {
        if (mode == null) { scene = Scene.Menu; return; }

        if (!paused && (!Raylib.IsWindowFocused() || nav.Back))
        {
            paused = true;
            device.Release();
            return;
        }
        if (paused)
        {
            if (nav.Select) paused = false;
            else if (nav.Back) EndGame();
            return;
        }

        mode.Update(dt, ctx);
        if (mode.Finished) EndGame();
    }

    void EndGame()
    {
        if (mode == null) return;
        result = mode.Result(ctx);
        newRecord = records.Submit(result.ModeKey, result.Score);
        device.StopAll();
        paused = false;
        resultFocus = 0;
        scene = Scene.Result;
    }

    void UpdateCalibrationTests(float dt)
    {
        if (testTimer <= 0f) { device.Center(15); return; }
        testTimer -= dt;
        float half = settings.Range / 2f;
        switch (testKind)
        {
            case "mola":
                // puxa até +45% da faixa por 2 s e depois volta
                device.Guide(MathF.Min(90f, half * 0.45f), ctx.In.WheelDeg, settings.FfbGain);
                break;
            case "leds":
                device.Leds(1f - testTimer / 2f);
                break;
        }
        if (testTimer <= 0f)
        {
            device.Release();
            device.Leds(0f);
            testKind = "";
        }
    }

    // =====================================================================
    // Desenho
    // =====================================================================

    void DrawHeader()
    {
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

        bool conn = ctx.In.Connected;
        string label = conn ? "VOLANTE CONECTADO" : device.SdkStatus.ToUpperInvariant() + " · TECLADO";
        float w = Ui.Measure(label, 14, true).X + 44;
        var chip = new Rectangle(W - 32 - w, 18, w, 36);
        Ui.Panel(chip, Theme.Panel, Theme.Border, 8);
        Color dot = conn ? Theme.Cyan : Theme.Muted;
        Raylib.DrawRectangle((int)chip.X + 16, (int)chip.Y + 14, 8, 8, dot);
        Ui.Text(label, chip.X + 32, chip.Y + 9, 14, Theme.Text, true);
    }

    // ---------- Menu ----------

    void DrawMenu()
    {
        if (Ui.Blink()) Ui.Pixel("PLAYER 1 - SELECT MODE", 40, 98, 12, Theme.Amber);
        Ui.Text("ESCOLHA O TREINO", 40, 118, 46, Theme.Text, true);
        Ui.Text("Quatro modos para treinar suavidade, frenagem, reflexo e precisão. Cada um guarda o seu recorde.", 40, 172, 18, Theme.Soft);

        const float gap = 16f;
        float cw = (W - 80 - 3 * gap) / 4f;
        for (int i = 0; i < 4; i++)
        {
            var r = new Rectangle(40 + i * (cw + gap), 214, cw, 420);
            if (DrawModeCard(r, ModeCatalog.All[i], menuFocus == i)) ActivateMenu(i);
        }

        float y = 656, bh = 54;
        var b0 = new Rectangle(40, y, 290, bh);
        var b1 = new Rectangle(346, y, 290, bh);
        var b2 = new Rectangle(652, y, 270, bh);
        var b3 = new Rectangle(938, y, 302, bh);
        if (Ui.Button(b0, "CALIBRAR CONTROLES", new Color(10, 30, 40, 255), Theme.Cyan, Theme.Cyan, menuFocus == 4)) ActivateMenu(4);
        if (Ui.GhostButton(b1, "DIFICULDADE: " + settings.DifficultyLabel.ToUpperInvariant(), menuFocus == 5)) ActivateMenu(5);
        if (Ui.GhostButton(b2, "DURAÇÃO: " + settings.Duration + "s", menuFocus == 6)) ActivateMenu(6);
        if (Ui.GhostButton(b3, "FORCE FEEDBACK: " + (settings.FfbEnabled ? "LIGADO" : "DESLIGADO"), menuFocus == 7)) ActivateMenu(7);

        Ui.Text("Setas / D-pad navegam · Enter / X confirma · Esc / O volta", 40, 730, 15, Theme.Muted);
    }

    bool DrawModeCard(Rectangle r, ModeInfo m, bool focused)
    {
        bool hover = Ui.Hover(r);
        Ui.Panel(r, Theme.Panel, focused || hover ? m.Accent : Theme.Border, 12);
        Raylib.DrawRectangleRec(new Rectangle(r.X + 12, r.Y, r.Width - 24, 4), m.Accent);

        float x = r.X + 22, y = r.Y + 26;
        DrawModeIcon(m.Key, new Vector2(x + 20, y + 20), m.Accent);
        Ui.Pixel(m.Num, r.X + r.Width - 22 - Ui.PixelWidth(m.Num, 10), y + 4, 10, Theme.Muted);
        y += 58;
        Ui.Text(m.Title.ToUpperInvariant(), x, y, 23, Theme.Text, true);
        y += 32;
        Ui.Text(m.Tag.ToUpperInvariant(), x, y, 14, m.Accent, true);
        y += 30;
        Ui.Wrapped(m.Desc, x, y, r.Width - 44, 16, Theme.Soft);

        var rec = new Rectangle(x, r.Y + r.Height - 126, r.Width - 44, 44);
        Ui.Panel(rec, Theme.PanelDark, Theme.Border, 8);
        Ui.Text("RECORDE", rec.X + 12, rec.Y + 13, 13, Theme.Muted, true);
        int best = records.Get(m.Key);
        string bs = best > 0 ? Fmt.Score(best) : "---";
        Ui.Pixel(bs, rec.X + rec.Width - 12 - Ui.PixelWidth(bs, 14), rec.Y + 15, 14, Theme.Text);

        var play = new Rectangle(x, r.Y + r.Height - 68, r.Width - 44, 48);
        return Ui.PrimaryButton(play, "JOGAR", m.Accent, focused);
    }

    static void DrawModeIcon(string key, Vector2 c, Color col)
    {
        switch (key)
        {
            case "line":
                var pts = new List<Vector2>();
                for (int i = 0; i <= 20; i++)
                {
                    float t = i / 20f;
                    pts.Add(new Vector2(c.X - 18 + t * 36, c.Y + 14 - t * 28 + MathF.Sin(t * 9f) * 5));
                }
                Ui.Polyline(pts, 3f, col, true);
                break;
            case "brake":
                Ui.RoundRectLines(new Rectangle(c.X - 10, c.Y - 18, 20, 36), 4, 3, col);
                Raylib.DrawLineEx(new Vector2(c.X - 5, c.Y - 8), new Vector2(c.X + 5, c.Y - 8), 2, col);
                Raylib.DrawLineEx(new Vector2(c.X - 5, c.Y), new Vector2(c.X + 5, c.Y), 2, col);
                Raylib.DrawLineEx(new Vector2(c.X - 5, c.Y + 8), new Vector2(c.X + 5, c.Y + 8), 2, col);
                break;
            case "react":
                Ui.RoundRectLines(new Rectangle(c.X - 11, c.Y - 20, 22, 40), 5, 3, col);
                for (int i = -1; i <= 1; i++) Raylib.DrawCircleV(new Vector2(c.X, c.Y + i * 11), 3.5f, col);
                break;
            default:
                Raylib.DrawCircleV(new Vector2(c.X - 8, c.Y + 12), 6, col);
                Raylib.DrawCircleV(new Vector2(c.X + 12, c.Y + 8), 6, col);
                Raylib.DrawLineEx(new Vector2(c.X - 3, c.Y + 12), new Vector2(c.X - 3, c.Y - 16), 3, col);
                Raylib.DrawLineEx(new Vector2(c.X + 17, c.Y + 8), new Vector2(c.X + 17, c.Y - 20), 3, col);
                Raylib.DrawLineEx(new Vector2(c.X - 3, c.Y - 16), new Vector2(c.X + 17, c.Y - 20), 3, col);
                break;
        }
    }

    // ---------- Calibração ----------

    void DrawCalibration()
    {
        Ui.Pixel("SETUP", 40, 96, 12, Theme.Amber);
        Ui.Text("CALIBRAÇÃO", 40, 114, 38, Theme.Text, true);
        Ui.Text("Gire o volante e pise nos pedais. Se algo não mexer, troque o eixo à direita.", 40, 160, 17, Theme.Soft);

        // painel esquerdo
        var lp = new Rectangle(40, 196, 560, 590);
        Ui.Panel(lp);
        var wc = new Vector2(lp.X + 100, lp.Y + 96);
        DrawWheelGraphic(wc, 66, ctx.In.WheelDeg);
        Ui.Text("ÂNGULO ATUAL", lp.X + 196, lp.Y + 44, 13, Theme.Muted, true);
        Ui.Text(Fmt.Deg(ctx.In.WheelDeg), lp.X + 196, lp.Y + 64, 48, Theme.Cyan, true);
        Ui.Text("Faixa: " + settings.Range + "°", lp.X + 196, lp.Y + 122, 16, Theme.Soft);
        Ui.Text(ButtonsText(), lp.X + 196, lp.Y + 148, 14, Theme.Muted);

        float y = lp.Y + 186;
        Ui.Text("FAIXA DE OPERAÇÃO (IGUAL À DO G HUB)", lp.X + 24, y, 13, Theme.Muted, true);
        int[] ranges = { 360, 540, 900 };
        for (int i = 0; i < ranges.Length; i++)
        {
            var b = new Rectangle(lp.X + 24 + i * 96, y + 24, 86, 44);
            bool sel = settings.Range == ranges[i];
            if (Ui.Button(b, ranges[i] + "°", sel ? new Color(10, 36, 48, 255) : Theme.Panel, sel ? Theme.Cyan : Theme.Text, sel ? Theme.Cyan : Theme.Border2))
            {
                settings.Range = ranges[i];
                device.RequestRangeApply();
            }
        }

        y += 90;
        DrawPedal(lp.X + 24, y, lp.Width - 48, "ACELERADOR", ctx.In.Throttle, Theme.Cyan);
        DrawPedal(lp.X + 24, y + 46, lp.Width - 48, "FREIO", ctx.In.Brake, Theme.Amber);
        DrawPedal(lp.X + 24, y + 92, lp.Width - 48, "EMBREAGEM", ctx.In.Clutch, Theme.Violet);

        y += 146;
        float tw = (lp.Width - 48 - 16) / 2f;
        if (Ui.GhostButton(new Rectangle(lp.X + 24, y, tw, 44), "PEDAIS INVERTIDOS: " + (settings.InvertPedals ? "SIM" : "NÃO"), size: 15))
            settings.InvertPedals = !settings.InvertPedals;
        if (Ui.GhostButton(new Rectangle(lp.X + 40 + tw, y, tw, 44), "INVERTER FFB: " + (settings.InvertFfb ? "SIM" : "NÃO"), size: 15))
            settings.InvertFfb = !settings.InvertFfb;

        y += 60;
        Ui.Text("TESTAR FORCE FEEDBACK", lp.X + 24, y, 13, Theme.Muted, true);
        float bw = (lp.Width - 48 - 32) / 3f;
        if (Ui.GhostButton(new Rectangle(lp.X + 24, y + 24, bw, 44), "MOLA", testKind == "mola", 15)) { testKind = "mola"; testTimer = 2f; }
        if (Ui.GhostButton(new Rectangle(lp.X + 40 + bw, y + 24, bw, 44), "TRANCO", false, 15)) { device.Bump(50); }
        if (Ui.GhostButton(new Rectangle(lp.X + 56 + 2 * bw, y + 24, bw, 44), "LEDS", testKind == "leds", 15)) { testKind = "leds"; testTimer = 2f; }
        Ui.Text("A mola deve puxar o volante para a DIREITA. Se puxar para a esquerda, ligue \"Inverter FFB\".",
            lp.X + 24, y + 78, 13, Theme.Muted);

        // painel direito: eixos
        var rp = new Rectangle(620, 196, 620, 590);
        Ui.Panel(rp);
        Ui.Text("EIXOS DO SDK", rp.X + 24, rp.Y + 20, 19, Theme.Text, true);
        Ui.TextRight(ctx.In.Connected ? "G29 conectado" : device.SdkStatus, rp.X + rp.Width - 24, rp.Y + 23, 14, Theme.Muted);

        string[] names = { "lX", "lY", "lZ", "lRx", "lRy", "lRz", "Slider 0", "Slider 1" };
        for (int i = 0; i < 8; i++)
        {
            var row = new Rectangle(rp.X + 24, rp.Y + 58 + i * 58, rp.Width - 48, 50);
            Ui.RoundRect(row, 8, Theme.PanelDark);
            string role = (i == settings.WheelAxis ? " · volante" : "") + (i == settings.ThrottleAxis ? " · acelerador" : "")
                        + (i == settings.BrakeAxis ? " · freio" : "") + (i == settings.ClutchAxis ? " · embreagem" : "");
            Ui.Text("EIXO " + i + " (" + names[i] + ")", row.X + 12, row.Y + 7, 14, Theme.Text, true);
            Ui.Text(role, row.X + 12 + Ui.Measure("EIXO " + i + " (" + names[i] + ")", 14, true).X + 4, row.Y + 7, 14, Theme.Cyan, true);
            float v = ctx.In.Axes[i];
            var bar = new Rectangle(row.X + 12, row.Y + 32, 230, 6);
            Ui.RoundRect(bar, 3, Theme.Grid);
            Raylib.DrawRectangleRec(new Rectangle(bar.X + (v + 1f) / 2f * bar.Width - 2, bar.Y - 3, 4, 12), Theme.Text);
            Ui.Text(v.ToString("0.000"), row.X + 252, row.Y + 25, 14, Theme.Soft);

            float bx = row.X + row.Width - 4 * 66 - 6;
            if (SmallButton(new Rectangle(bx, row.Y + 9, 62, 32), "VOL")) settings.WheelAxis = i;
            if (SmallButton(new Rectangle(bx + 66, row.Y + 9, 62, 32), "ACEL")) settings.ThrottleAxis = i;
            if (SmallButton(new Rectangle(bx + 132, row.Y + 9, 62, 32), "FREIO")) settings.BrakeAxis = i;
            if (SmallButton(new Rectangle(bx + 198, row.Y + 9, 62, 32), "EMBR")) settings.ClutchAxis = i;
        }
        if (Ui.PrimaryButton(new Rectangle(rp.X + 24, rp.Y + rp.Height - 62, rp.Width - 48, 46), "SALVAR E VOLTAR", Theme.Cyan))
        {
            settings.Save();
            scene = Scene.Menu;
        }
    }

    /// <summary>Diagnóstico: quais botões do SDK estão apertados e a direção do D-pad.</summary>
    string ButtonsText()
    {
        var pressed = Enumerable.Range(0, ctx.In.Buttons.Length).Where(i => ctx.In.Buttons[i]);
        string b = pressed.Any() ? string.Join(", ", pressed) : "nenhum";
        uint p = ctx.In.Pov;
        string pov = p is 0 or 4500 or 9000 or 13500 or 18000 or 22500 or 27000 or 31500 ? p / 100 + "°" : "solto";
        return "Botões: " + b + "   ·   D-pad: " + pov;
    }

    static bool SmallButton(Rectangle r, string label) =>
        Ui.Button(r, label, Theme.Panel, Theme.Soft, Theme.Border2, false, 12);

    static void DrawPedal(float x, float y, float w, string label, float v, Color c)
    {
        Ui.Text(label, x, y, 14, Theme.Text, true);
        Ui.TextRight(Fmt.Pct(v), x + w, y, 14, Theme.Soft, true);
        Ui.Bar(new Rectangle(x, y + 22, w, 12), v, c);
    }

    static void DrawWheelGraphic(Vector2 c, float r, float deg)
    {
        float a = deg * MathF.PI / 180f;
        Vector2 Rot(Vector2 v) => c + new Vector2(v.X * MathF.Cos(a) - v.Y * MathF.Sin(a), v.X * MathF.Sin(a) + v.Y * MathF.Cos(a));
        Ui.Ring(c, r, 12, new Color(35, 40, 66, 255));
        Raylib.DrawLineEx(Rot(new Vector2(-r + 8, 6)), Rot(new Vector2(-14, 12)), 7, new Color(58, 65, 96, 255));
        Raylib.DrawLineEx(Rot(new Vector2(r - 8, 6)), Rot(new Vector2(14, 12)), 7, new Color(58, 65, 96, 255));
        Raylib.DrawLineEx(Rot(new Vector2(0, 18)), Rot(new Vector2(0, r - 8)), 7, new Color(58, 65, 96, 255));
        Raylib.DrawCircleV(c, 16, new Color(21, 24, 39, 255));
        Raylib.DrawLineEx(Rot(new Vector2(0, -r + 1)), Rot(new Vector2(0, -r + 13)), 8, Theme.Cyan);
    }

    // ---------- Jogo ----------

    void DrawPlay()
    {
        if (mode == null) return;
        GameMode m = mode;

        Raylib.DrawRectangle(40, 98, 10, 10, m.Accent);
        Ui.Text(m.Title.ToUpperInvariant(), 60, 90, 24, Theme.Text, true);
        Ui.TextRight(m.Hint, W - 40, 94, 17, Theme.Soft);

        IReadOnlyList<HudItem> hud = m.Hud(ctx);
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
        m.Draw(inner, ctx);
        Ui.Scanlines(inner);
        Raylib.EndScissorMode();

        if (m.HasCountdown && m.T < 0f)
        {
            Raylib.DrawRectangleRec(inner, new Color(7, 8, 13, 150));
            float cx = inner.X + inner.Width / 2f;
            Ui.PixelCentered(((int)MathF.Ceiling(-m.T)).ToString(), cx, inner.Y + inner.Height / 2f - 80, 110, Theme.Amber, glow: true);
            Ui.PixelCentered("GET READY", cx, inner.Y + inner.Height / 2f + 50, 16, Theme.Text);
        }

        DrawAside(m, new Rectangle(916, 224, 324, 556));

        if (paused)
        {
            Raylib.DrawRectangle(0, 0, W, H, new Color(4, 5, 8, 200));
            Ui.PixelCentered("PAUSADO", W / 2f, 300, 48, Theme.Text, glow: true);
            Ui.TextCentered("Enter / X: continuar      Esc / O: encerrar a partida", W / 2f, 380, 20, Theme.Soft);
            if (!Raylib.IsWindowFocused())
                Ui.TextCentered("A janela perdeu o foco: o force feedback fica desligado até você voltar.", W / 2f, 420, 16, Theme.Muted);
        }
    }

    void DrawAside(GameMode m, Rectangle a)
    {
        float y = a.Y;

        IReadOnlyList<HudItem> info = m.Info(ctx);
        var ib = new Rectangle(a.X, y, a.Width, 28 + info.Count * 32);
        Ui.Panel(ib, radius: 10);
        for (int i = 0; i < info.Count; i++)
        {
            Ui.Text(info[i].Label, ib.X + 18, ib.Y + 16 + i * 32, 17, Theme.Soft);
            Ui.TextRight(info[i].Value, ib.X + ib.Width - 18, ib.Y + 16 + i * 32, 17, info[i].Color, true);
        }
        y += ib.Height + 12;

        float extra = m.DrawAside(new Rectangle(a.X, y, a.Width, 220), ctx);
        if (extra > 0) y += extra + 12;

        if (m.ShowsGuideForce)
        {
            var fb = new Rectangle(a.X, y, a.Width, 150);
            Ui.Panel(fb, radius: 10);
            Ui.Text("FORCE FEEDBACK · MOLA-GUIA", fb.X + 18, fb.Y + 16, 13, Theme.Muted, true);
            Ui.CenterBar(new Rectangle(fb.X + 18, fb.Y + 44, fb.Width - 36, 14), device.LastForce / 100f, Theme.Cyan);
            Ui.Text("Força", fb.X + 18, fb.Y + 72, 16, Theme.Soft);
            Ui.TextRight((device.LastForce > 0 ? "+" : "") + (int)MathF.Round(device.LastForce) + "%", fb.X + fb.Width - 18, fb.Y + 72, 16, Theme.Text, true);
            string st = !settings.FfbEnabled ? "Desligado no menu" : ctx.In.Connected ? "Ativo no G29 (máx. " + settings.MaxForce + "%)" : "Sem volante: só simulado";
            Ui.Text(st, fb.X + 18, fb.Y + 106, 14, Theme.Muted);
            y += fb.Height + 12;
        }

        if (!ctx.In.Connected)
        {
            var kb = new Rectangle(a.X, y, a.Width, 70);
            Ui.Panel(kb, Theme.PanelDark, Theme.Border2, 10);
            Ui.Text("TECLADO", kb.X + 18, kb.Y + 13, 12, Theme.Muted, true);
            Ui.Text(m.KeyboardHint, kb.X + 18, kb.Y + 36, 15, Theme.Text);
            y += kb.Height + 12;
        }

        if (Ui.GhostButton(new Rectangle(a.X, a.Y + a.Height - 48, a.Width, 48), "ENCERRAR (ESC)"))
            EndGame();
    }

    // ---------- Resultado ----------

    void DrawResult()
    {
        if (result == null) return;
        GameResult r = result;
        var card = new Rectangle((W - 660) / 2f, 104, 660, 650);
        Ui.Panel(card, radius: 14);
        Raylib.DrawRectangleRec(new Rectangle(card.X + 14, card.Y, card.Width - 28, 4), r.Accent);
        float cx = card.X + card.Width / 2f;

        Ui.PixelCentered(RemoveAccents(r.Title).ToUpperInvariant() + " - RESULTADO", cx, card.Y + 34, 12, Theme.Muted);
        if (newRecord && Ui.Blink(1.4)) Ui.PixelCentered("NEW RECORD!", cx, card.Y + 64, 16, Theme.Amber, glow: true);

        for (int i = 0; i < 3; i++)
        {
            var c = new Vector2(cx - 76 + i * 76, card.Y + 140);
            Ui.Star(c, 30, 13, i < r.Stars ? Theme.Amber : new Color(0, 0, 0, 0), Theme.Amber);
        }

        Ui.TextCentered("PONTUAÇÃO", cx, card.Y + 196, 14, Theme.Muted, true);
        Ui.PixelCentered(Fmt.Score(r.Score), cx, card.Y + 224, 50, Theme.Text, glow: true);

        float bw = (card.Width - 48 - 24) / 3f;
        for (int i = 0; i < r.Stats.Count && i < 3; i++)
        {
            var b = new Rectangle(card.X + 24 + i * (bw + 12), card.Y + 320, bw, 96);
            Ui.Panel(b, Theme.PanelDark, Theme.Border, 10);
            Ui.TextCentered(r.Stats[i].Label.ToUpperInvariant(), b.X + b.Width / 2f, b.Y + 18, 13, Theme.Muted, true);
            Ui.TextCentered(r.Stats[i].Value, b.X + b.Width / 2f, b.Y + 46, 28, Theme.Text, true);
        }

        int best = records.Get(r.ModeKey);
        Ui.TextCentered("Recorde do modo: " + (best > 0 ? Fmt.Score(best) : "---"), cx, card.Y + 446, 17, Theme.Soft);

        var b0 = new Rectangle(cx - 250, card.Y + 500, 240, 54);
        var b1 = new Rectangle(cx + 10, card.Y + 500, 240, 54);
        if (Ui.PrimaryButton(b0, "JOGAR DE NOVO", Theme.Cyan, resultFocus == 0)) StartGame(ModeCatalog.Get(r.ModeKey));
        if (Ui.GhostButton(b1, "TROCAR DE MODO", resultFocus == 1)) scene = Scene.Menu;
        Ui.TextCentered("← → escolhem · Enter / X confirma", cx, card.Y + 580, 15, Theme.Muted);
    }

    /// <summary>A fonte pixelada só tem ASCII.</summary>
    static string RemoveAccents(string s)
    {
        string norm = s.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (char ch in norm)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        return sb.ToString();
    }
}
