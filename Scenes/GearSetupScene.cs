using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>
/// Antes do treino de marcha: escolhe borboleta ou câmbio H, com ou sem embreagem,
/// e confere (ou regrava) os botões das borboletas e de cada marcha.
/// Foco: 0 = câmbio, 1 = embreagem, 2 = jogar, 3 = voltar, 4.. = botões GRAVAR.
/// </summary>
public sealed class GearSetupScene(SceneContext ctx) : Scene(ctx)
{
    const int FirstRow = 4;
    const float LearnSeconds = 6f;
    static readonly string[] RowNames =
    {
        "Borboleta direita (sobe)", "Borboleta esquerda (reduz)",
        "1ª marcha", "2ª marcha", "3ª marcha", "4ª marcha", "5ª marcha", "6ª marcha", "Ré",
    };
    static int Rows => RowNames.Length;

    int focus = 2;
    int learning = -1; // linha esperando um botão; -1 = nenhuma
    float learnTimer;
    readonly bool[] prevButtons = new bool[32];
    bool shifterSeen;

    public override void Update(float dt)
    {
        Device.Center(20);
        Device.Leds(0f);
        for (int slot = 0; slot < Settings.ShifterSlots; slot++)
            if (Pressed(S.ShifterButtons[slot])) shifterSeen = true;

        if (learning >= 0)
        {
            UpdateLearning(dt);
            return; // enquanto grava, os botões do volante não navegam
        }

        var nav = In.Nav;
        if (nav.Back) { Leave(); return; }
        if (nav.Up && focus != 0 && focus != FirstRow) focus--;
        if (nav.Down && focus != 3 && focus != FirstRow + Rows - 1) focus++;
        if (nav.Left || nav.Right)
        {
            if (focus is 0 or 1) Activate(focus);
            else focus = focus < FirstRow ? FirstRow : 2;
        }
        if (nav.Select) Activate(focus);
    }

    void Activate(int i)
    {
        focus = i;
        switch (i)
        {
            case 0:
                S.ShiftMethod = S.ShiftMethod == ShiftMethod.CambioH ? ShiftMethod.Borboleta : ShiftMethod.CambioH;
                S.Save();
                break;
            case 1:
                S.UseClutch = !S.UseClutch;
                S.Save();
                break;
            case 2:
                S.Save();
                Ctx.Go(new PlayScene(Ctx, ModeCatalog.Get(GearMode.ModeKey)));
                break;
            case 3:
                Leave();
                break;
            default:
                StartLearning(i - FirstRow);
                break;
        }
    }

    void Leave()
    {
        S.Save();
        Ctx.Go(Ctx.Menu);
    }

    // ---------- Gravar botão ----------

    void StartLearning(int row)
    {
        if (!In.Connected) return;
        learning = row;
        learnTimer = LearnSeconds;
        // o que já está apertado agora (por exemplo o X que abriu a gravação) não conta
        Array.Copy(In.Buttons, prevButtons, prevButtons.Length);
    }

    void UpdateLearning(float dt)
    {
        learnTimer -= dt;
        if (learnTimer <= 0f || Raylib.IsKeyPressed(KeyboardKey.Escape) || !In.Connected)
        {
            learning = -1;
            return;
        }
        for (int b = 0; b < In.Buttons.Length; b++)
        {
            if (In.Buttons[b] && !prevButtons[b])
            {
                Assign(learning, b);
                Audio.Play(Sfx.Good);
                learning = -1;
                S.Save();
                return;
            }
        }
        Array.Copy(In.Buttons, prevButtons, prevButtons.Length);
    }

    int ButtonOf(int row) => row switch
    {
        0 => S.ButtonShiftUp,
        1 => S.ButtonShiftDown,
        _ => S.ShifterButtons[row - 2],
    };

    void Assign(int row, int button)
    {
        if (row == 0) S.ButtonShiftUp = button;
        else if (row == 1) S.ButtonShiftDown = button;
        else S.ShifterButtons[row - 2] = button;
    }

    bool Pressed(int button) => button >= 0 && button < In.Buttons.Length && In.Buttons[button];

    // ---------- Desenho ----------

    public override void Draw()
    {
        Ui.Pixel("05 - SETUP", 40, 96, 12, Theme.Green);
        Ui.Text("TREINO DE MARCHA", 40, 114, 38, Theme.Text, true);
        Ui.Text("Escolha como vai trocar de marcha. Ao lado dá para conferir os botões do câmbio.", 40, 160, 17, Theme.Soft);
        DrawOptions(new Rectangle(40, 196, 560, 590));
        DrawButtons(new Rectangle(620, 196, 620, 590));
    }

    void DrawOptions(Rectangle lp)
    {
        Ui.Panel(lp);
        float x = lp.X + 24, w = (lp.Width - 48 - 16) / 2f;
        float y = lp.Y + 24;
        bool h = S.ShiftMethod == ShiftMethod.CambioH;

        Ui.Text("CÂMBIO", x, y, 13, Theme.Muted, true);
        if (Toggle(new Rectangle(x, y + 22, w, 52), "BORBOLETAS", !h, focus == 0 && !h) && h) Defer(() => Activate(0));
        if (Toggle(new Rectangle(x + w + 16, y + 22, w, 52), "CÂMBIO H", h, focus == 0 && h) && !h) Defer(() => Activate(0));

        y += 100;
        Ui.Text("EMBREAGEM", x, y, 13, Theme.Muted, true);
        bool cl = S.UseClutch;
        if (Toggle(new Rectangle(x, y + 22, w, 52), "COM EMBREAGEM", cl, focus == 1 && cl) && !cl) Defer(() => Activate(1));
        if (Toggle(new Rectangle(x + w + 16, y + 22, w, 52), "SEM EMBREAGEM", !cl, focus == 1 && !cl) && cl) Defer(() => Activate(1));

        y += 100;
        var box = new Rectangle(x, y, lp.Width - 48, 180);
        Ui.Panel(box, Theme.PanelDark, Theme.Border, 8);
        float ty = box.Y + 14;
        ty += Ui.Wrapped(HowTo(h, cl), box.X + 16, ty, box.Width - 32, 16, Theme.Text) + 8;
        Ui.Wrapped("Nas retas, suba quando todos os LEDs acenderem. Nas frenagens, freie antes de reduzir para não passar do giro máximo.",
            box.X + 16, ty, box.Width - 32, 16, Theme.Soft);

        y += 194;
        if (h && !shifterSeen)
            Ui.Wrapped(In.Connected
                    ? "Nenhuma marcha do câmbio H apareceu ainda. Engate uma marcha para conferir."
                    : "Sem volante: use as teclas 1 a 6, N e R como câmbio H.",
                x, y, lp.Width - 48, 15, Theme.Amber);
        else if (!In.Connected)
            Ui.Text("Sem volante: E sobe, Q reduz e C é a embreagem.", x, y, 15, Theme.Amber);

        if (Ui.PrimaryButton(new Rectangle(x, lp.Y + lp.Height - 122, lp.Width - 48, 52), "JOGAR", Theme.Green, focus == 2))
            Defer(() => Activate(2));
        if (Ui.GhostButton(new Rectangle(x, lp.Y + lp.Height - 60, lp.Width - 48, 44), "VOLTAR", focus == 3))
            Defer(() => Activate(3));
    }

    static string HowTo(bool h, bool clutch) => (h, clutch) switch
    {
        (false, false) => "Puxe a borboleta direita para subir e a esquerda para reduzir. Não precisa da embreagem.",
        (false, true) => "Pise na embreagem além da linha, puxe a borboleta e solte a embreagem. Trocar sem ela arranha a marcha.",
        (true, false) => "Passe a alavanca pelo neutro até a próxima marcha. O tempo no neutro conta como tempo de troca.",
        (true, true) => "Pise na embreagem, troque a alavanca e solte a embreagem. Engatar sem ela arranha a marcha.",
    };

    static bool Toggle(Rectangle r, string label, bool selected, bool focused) =>
        Ui.Button(r, label, selected ? new Color(12, 40, 26, 255) : Theme.Panel,
            selected ? Theme.Green : Theme.Soft, selected ? Theme.Green : Theme.Border2, focused, 16);

    void DrawButtons(Rectangle rp)
    {
        Ui.Panel(rp);
        Ui.Text("BOTÕES DO CÂMBIO", rp.X + 24, rp.Y + 20, 19, Theme.Text, true);
        Ui.TextRight(In.Connected ? "G29 conectado" : "Sem volante: gravar fica desligado", rp.X + rp.Width - 24, rp.Y + 23, 14, Theme.Muted);
        Ui.Text("Puxe ou engate: a linha acende. Se não acender, use GRAVAR.",
            rp.X + 24, rp.Y + 52, 14, Theme.Muted);

        for (int i = 0; i < Rows; i++)
        {
            int row = i; // cópia para a lambda (veja MenuScene)
            var r = new Rectangle(rp.X + 24, rp.Y + 82 + i * 52, rp.Width - 48, 46);
            bool on = Pressed(ButtonOf(i));
            Ui.RoundRect(r, 8, on ? new Color(12, 40, 26, 255) : Theme.PanelDark);
            Raylib.DrawCircleV(new Vector2(r.X + 18, r.Y + r.Height / 2f), 6f, on ? Theme.Green : Theme.Grid);
            Ui.Text(RowNames[i], r.X + 36, r.Y + 13, 16, on ? Theme.Green : Theme.Text, true);

            if (learning == i)
            {
                string t = "Aperte agora... " + (int)MathF.Ceiling(learnTimer) + "s (Esc cancela)";
                Ui.TextRight(t, r.X + r.Width - 12, r.Y + 14, 14, Theme.Amber, true);
                continue;
            }
            Ui.TextRight("botão " + ButtonOf(i), r.X + r.Width - 120, r.Y + 14, 14, Theme.Soft);
            var b = new Rectangle(r.X + r.Width - 104, r.Y + 7, 96, 32);
            if (Ui.Button(b, "GRAVAR", Theme.Panel, In.Connected ? Theme.Soft : Theme.Muted, Theme.Border2, focus == FirstRow + i, 12))
                Defer(() => Activate(FirstRow + row));
        }

        string lever = GearMode.GearName(In.HGear);
        Ui.Text("Câmbio H agora: " + lever + "   ·   Embreagem: " + Fmt.Pct(In.Clutch),
            rp.X + 24, rp.Y + rp.Height - 34, 15, Theme.Soft);
    }
}
