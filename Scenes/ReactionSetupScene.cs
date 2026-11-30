using Raylib_cs;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>
/// Antes do reflexo de largada: só acelerador ou com embreagem, subir para a 2ª ou não,
/// e o câmbio da troca (o mesmo do treino de marcha).
/// Foco: 0 = largada, 1 = troca para 2ª, 2 = câmbio, 3 = jogar, 4 = voltar.
/// </summary>
public sealed class ReactionSetupScene(SceneContext ctx) : Scene(ctx)
{
    const int Items = 5;
    int focus = 3;

    public override void Update(float dt)
    {
        Device.Center(20);
        Device.Leds(0f);
        var nav = In.Nav;
        if (nav.Back) { Leave(); return; }
        if (nav.Up) focus = (focus + Items - 1) % Items;
        if (nav.Down) focus = (focus + 1) % Items;
        if ((nav.Left || nav.Right) && focus <= 2) Activate(focus);
        if (nav.Select) Activate(focus);
    }

    void Activate(int i)
    {
        focus = i;
        switch (i)
        {
            case 0: S.LaunchWithClutch = !S.LaunchWithClutch; S.Save(); break;
            case 1: S.LaunchShift = !S.LaunchShift; S.Save(); break;
            case 2:
                S.ShiftMethod = S.ShiftMethod == ShiftMethod.CambioH ? ShiftMethod.Borboleta : ShiftMethod.CambioH;
                S.Save();
                break;
            case 3:
                S.Save();
                Ctx.Go(new PlayScene(Ctx, ModeCatalog.Get(ReactionMode.ModeKey)));
                break;
            default: Leave(); break;
        }
    }

    void Leave()
    {
        S.Save();
        Ctx.Go(Ctx.Menu);
    }

    public override void Draw()
    {
        Ui.Pixel("03 - SETUP", 40, 96, 12, Theme.Orange);
        Ui.Text("REFLEXO DE LARGADA", 40, 114, 38, Theme.Text, true);
        Ui.Text("Escolha como largar. Cada combinação guarda o seu recorde.", 40, 160, 17, Theme.Soft);

        var p = new Rectangle(280, 196, 720, 590);
        Ui.Panel(p);
        float x = p.X + 24, w = (p.Width - 48 - 16) / 2f, y = p.Y + 24;

        Row(ref y, x, w, 0, "LARGADA", "SÓ ACELERADOR", "COM EMBREAGEM", S.LaunchWithClutch);
        Row(ref y, x, w, 1, "DEPOIS DE LARGAR", "SÓ LARGAR", "SUBIR PARA A 2ª", S.LaunchShift);
        Row(ref y, x, w, 2, "CÂMBIO DA TROCA (O MESMO DO TREINO DE MARCHA)", "BORBOLETAS", "CÂMBIO H",
            S.ShiftMethod == ShiftMethod.CambioH, enabled: S.LaunchShift);

        var box = new Rectangle(x, y, p.Width - 48, 150);
        Ui.Panel(box, Theme.PanelDark, Theme.Border, 8);
        string how = S.LaunchWithClutch
            ? "Com a embreagem pisada, acelere até o giro ficar na faixa verde. Quando as luzes apagarem, solte a embreagem: giro baixo morre, giro alto patina."
            : "Pé fora do acelerador enquanto as luzes acendem. Quando apagarem, pise fundo.";
        float ty = box.Y + 14 + Ui.Wrapped(how, box.X + 16, box.Y + 14, box.Width - 32, 16, Theme.Text) + 6;
        if (S.LaunchShift)
            Ui.Wrapped("Depois de largar, suba para a 2ª quando os LEDs acenderem" + (S.LaunchWithClutch ? ", com a embreagem." : "."),
                box.X + 16, ty, box.Width - 32, 16, Theme.Soft);
        Ui.Text("Às vezes as luzes dão uma piscada falsa: não caia nessa.", box.X + 16, box.Y + box.Height - 30, 15, Theme.Amber);

        int best = Ctx.Records.Get(ReactionMode.RecordKey(S));
        Ui.Text("Recorde desta combinação: " + (best > 0 ? Fmt.Score(best) : "---"), x, box.Y + box.Height + 16, 16, Theme.Soft);

        if (Ui.PrimaryButton(new Rectangle(x, p.Y + p.Height - 122, p.Width - 48, 52), "JOGAR", Theme.Orange, focus == 3))
            Defer(() => Activate(3));
        if (Ui.GhostButton(new Rectangle(x, p.Y + p.Height - 60, p.Width - 48, 44), "VOLTAR", focus == 4))
            Defer(() => Activate(4));
    }

    /// <summary>Uma linha de opção com dois botões (o selecionado fica aceso).</summary>
    void Row(ref float y, float x, float w, int index, string title, string off, string on, bool value, bool enabled = true)
    {
        Ui.Text(title, x, y, 13, enabled ? Theme.Muted : Theme.Border2, true);
        if (Toggle(new Rectangle(x, y + 22, w, 48), off, !value, enabled, focus == index && !value) && value && enabled)
            Defer(() => Activate(index));
        if (Toggle(new Rectangle(x + w + 16, y + 22, w, 48), on, value, enabled, focus == index && value) && !value && enabled)
            Defer(() => Activate(index));
        y += 90;
    }

    static bool Toggle(Rectangle r, string label, bool selected, bool enabled, bool focused)
    {
        Color text = !enabled ? Theme.Border2 : selected ? Theme.Orange : Theme.Soft;
        return Ui.Button(r, label, selected && enabled ? new Color(48, 22, 12, 255) : Theme.Panel,
            text, selected && enabled ? Theme.Orange : Theme.Border2, focused, 16);
    }
}
