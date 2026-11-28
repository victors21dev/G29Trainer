using System.Numerics;
using Raylib_cs;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>Calibração: faixa de operação, eixos, inversões e testes de force feedback.</summary>
public sealed class CalibrationScene(SceneContext ctx) : Scene(ctx)
{
    enum FfbTest { None, Spring, Leds }

    const float TestSeconds = 2f;
    FfbTest test = FfbTest.None;
    float testTimer;

    public override void Exit()
    {
        Device.Release();
        Device.Leds(0f);
    }

    public override void Update(float dt)
    {
        UpdateTests(dt);
        if (In.Nav.Back) SaveAndLeave();
    }

    void SaveAndLeave()
    {
        S.Save();
        Ctx.Go(Ctx.Menu);
    }

    void StartTest(FfbTest t)
    {
        test = t;
        testTimer = TestSeconds;
    }

    void UpdateTests(float dt)
    {
        if (testTimer <= 0f) { Device.Center(15); return; }
        testTimer -= dt;
        float half = S.Range / 2f;
        switch (test)
        {
            case FfbTest.Spring:
                // puxa até +45% da faixa (no máximo 90°) enquanto o teste dura
                Device.Guide(MathF.Min(90f, half * 0.45f), In.WheelDeg, S.FfbGain);
                break;
            case FfbTest.Leds:
                Device.Leds(1f - testTimer / TestSeconds);
                break;
        }
        if (testTimer <= 0f)
        {
            Device.Release();
            Device.Leds(0f);
            test = FfbTest.None;
        }
    }

    public override void Draw()
    {
        Ui.Pixel("SETUP", 40, 96, 12, Theme.Amber);
        Ui.Text("CALIBRAÇÃO", 40, 114, 38, Theme.Text, true);
        Ui.Text("Gire o volante e pise nos pedais. Se algo não mexer, troque o eixo à direita.", 40, 160, 17, Theme.Soft);
        DrawLeftPanel(new Rectangle(40, 196, 560, 590));
        DrawAxesPanel(new Rectangle(620, 196, 620, 590));
    }

    void DrawLeftPanel(Rectangle lp)
    {
        Ui.Panel(lp);
        var wc = new Vector2(lp.X + 100, lp.Y + 96);
        DrawWheelGraphic(wc, 66, In.WheelDeg);
        Ui.Text("ÂNGULO ATUAL", lp.X + 196, lp.Y + 44, 13, Theme.Muted, true);
        Ui.Text(Fmt.Deg(In.WheelDeg), lp.X + 196, lp.Y + 64, 48, Theme.Cyan, true);
        Ui.Text("Faixa: " + S.Range + "°", lp.X + 196, lp.Y + 122, 16, Theme.Soft);
        Ui.Text(ButtonsText(), lp.X + 196, lp.Y + 148, 14, Theme.Muted);

        float y = lp.Y + 186;
        Ui.Text("FAIXA DE OPERAÇÃO (IGUAL À DO G HUB)", lp.X + 24, y, 13, Theme.Muted, true);
        int[] ranges = { 360, 540, 900 };
        for (int i = 0; i < ranges.Length; i++)
        {
            int range = ranges[i];
            var b = new Rectangle(lp.X + 24 + i * 96, y + 24, 86, 44);
            bool sel = S.Range == range;
            if (Ui.Button(b, range + "°", sel ? new Color(10, 36, 48, 255) : Theme.Panel, sel ? Theme.Cyan : Theme.Text, sel ? Theme.Cyan : Theme.Border2))
                Defer(() => { S.Range = range; Device.RequestRangeApply(); });
        }

        y += 90;
        DrawPedal(lp.X + 24, y, lp.Width - 48, "ACELERADOR", In.Throttle, Theme.Cyan);
        DrawPedal(lp.X + 24, y + 46, lp.Width - 48, "FREIO", In.Brake, Theme.Amber);
        DrawPedal(lp.X + 24, y + 92, lp.Width - 48, "EMBREAGEM", In.Clutch, Theme.Violet);

        y += 146;
        float tw = (lp.Width - 48 - 16) / 2f;
        if (Ui.GhostButton(new Rectangle(lp.X + 24, y, tw, 44), "PEDAIS INVERTIDOS: " + (S.InvertPedals ? "SIM" : "NÃO"), size: 15))
            Defer(() => S.InvertPedals = !S.InvertPedals);
        if (Ui.GhostButton(new Rectangle(lp.X + 40 + tw, y, tw, 44), "INVERTER FFB: " + (S.InvertFfb ? "SIM" : "NÃO"), size: 15))
            Defer(() => S.InvertFfb = !S.InvertFfb);

        y += 60;
        Ui.Text("TESTAR FORCE FEEDBACK", lp.X + 24, y, 13, Theme.Muted, true);
        float bw = (lp.Width - 48 - 32) / 3f;
        if (Ui.GhostButton(new Rectangle(lp.X + 24, y + 24, bw, 44), "MOLA", test == FfbTest.Spring, 15))
            Defer(() => StartTest(FfbTest.Spring));
        if (Ui.GhostButton(new Rectangle(lp.X + 40 + bw, y + 24, bw, 44), "TRANCO", false, 15))
            Defer(() => Device.Bump(50));
        if (Ui.GhostButton(new Rectangle(lp.X + 56 + 2 * bw, y + 24, bw, 44), "LEDS", test == FfbTest.Leds, 15))
            Defer(() => StartTest(FfbTest.Leds));
        Ui.Text("A mola deve puxar o volante para a DIREITA. Se puxar para a esquerda, ligue \"Inverter FFB\".",
            lp.X + 24, y + 78, 13, Theme.Muted);
    }

    void DrawAxesPanel(Rectangle rp)
    {
        Ui.Panel(rp);
        Ui.Text("EIXOS DO SDK", rp.X + 24, rp.Y + 20, 19, Theme.Text, true);
        Ui.TextRight(In.Connected ? "G29 conectado" : Device.SdkStatus, rp.X + rp.Width - 24, rp.Y + 23, 14, Theme.Muted);

        string[] names = { "lX", "lY", "lZ", "lRx", "lRy", "lRz", "Slider 0", "Slider 1" };
        for (int i = 0; i < names.Length; i++)
        {
            int axis = i; // cópia para as lambdas (veja MenuScene)
            var row = new Rectangle(rp.X + 24, rp.Y + 58 + i * 58, rp.Width - 48, 50);
            Ui.RoundRect(row, 8, Theme.PanelDark);
            string role = (i == S.WheelAxis ? " · volante" : "") + (i == S.ThrottleAxis ? " · acelerador" : "")
                        + (i == S.BrakeAxis ? " · freio" : "") + (i == S.ClutchAxis ? " · embreagem" : "");
            string title = "EIXO " + i + " (" + names[i] + ")";
            Ui.Text(title, row.X + 12, row.Y + 7, 14, Theme.Text, true);
            Ui.Text(role, row.X + 12 + Ui.Measure(title, 14, true).X + 4, row.Y + 7, 14, Theme.Cyan, true);
            float v = In.Axes[i];
            var bar = new Rectangle(row.X + 12, row.Y + 32, 230, 6);
            Ui.RoundRect(bar, 3, Theme.Grid);
            Raylib.DrawRectangleRec(new Rectangle(bar.X + (v + 1f) / 2f * bar.Width - 2, bar.Y - 3, 4, 12), Theme.Text);
            Ui.Text(v.ToString("0.000"), row.X + 252, row.Y + 25, 14, Theme.Soft);

            float bx = row.X + row.Width - 4 * 66 - 6;
            if (SmallButton(new Rectangle(bx, row.Y + 9, 62, 32), "VOL")) Defer(() => S.WheelAxis = axis);
            if (SmallButton(new Rectangle(bx + 66, row.Y + 9, 62, 32), "ACEL")) Defer(() => S.ThrottleAxis = axis);
            if (SmallButton(new Rectangle(bx + 132, row.Y + 9, 62, 32), "FREIO")) Defer(() => S.BrakeAxis = axis);
            if (SmallButton(new Rectangle(bx + 198, row.Y + 9, 62, 32), "EMBR")) Defer(() => S.ClutchAxis = axis);
        }
        if (Ui.PrimaryButton(new Rectangle(rp.X + 24, rp.Y + rp.Height - 62, rp.Width - 48, 46), "SALVAR E VOLTAR", Theme.Cyan))
            Defer(SaveAndLeave); // method group: passa o método como Action, sem lambda
    }

    /// <summary>Diagnóstico: quais botões do SDK estão apertados e a direção do D-pad.</summary>
    string ButtonsText()
    {
        var pressed = Enumerable.Range(0, In.Buttons.Length).Where(i => In.Buttons[i]);
        string b = pressed.Any() ? string.Join(", ", pressed) : "nenhum";
        uint p = In.Pov;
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
}
