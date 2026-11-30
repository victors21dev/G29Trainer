using Raylib_cs;
using G29Trainer.UI;
using Row = G29Trainer.SettingsEditor.Row;

namespace G29Trainer.Scenes;

/// <summary>Configurações dentro do jogo: tolerâncias, força da mola, força máxima, FFB e volume.</summary>
public sealed class SettingsScene(SceneContext ctx) : Scene(ctx)
{
    int focus;
    static Row[] Rows => SettingsEditor.Rows;

    public override void Update(float dt)
    {
        Device.Center(20);
        var nav = In.Nav;
        if (nav.Back) { Leave(); return; }
        if (nav.Up) focus = (focus + Rows.Length - 1) % Rows.Length;
        if (nav.Down) focus = (focus + 1) % Rows.Length;
        Row r = Rows[focus];
        if (SettingsEditor.Adjustable(r))
        {
            if (nav.Left) Change(r, -1);
            if (nav.Right) Change(r, +1);
        }
        if (nav.Select) Activate(r);
    }

    void Change(Row r, int dir)
    {
        SettingsEditor.Step(S, r, dir);
        if (r == Row.Ffb && !S.FfbEnabled) Device.Release();
    }

    void Activate(Row r)
    {
        switch (r)
        {
            case Row.Ffb: Change(r, 1); break;
            case Row.Defaults: SettingsEditor.RestoreDefaults(S); break;
            case Row.Back: Leave(); break;
        }
    }

    void Leave()
    {
        S.Save();
        Ctx.Go(Ctx.Menu);
    }

    public override void Draw()
    {
        Ui.Pixel("SETUP", 40, 96, 12, Theme.Amber);
        Ui.Text("CONFIGURAÇÕES", 40, 114, 38, Theme.Text, true);
        Ui.Text("↑ ↓ escolhem · ← → mudam o valor · Esc / O salva e volta. Tudo fica salvo em settings.json.", 40, 160, 17, Theme.Soft);

        var p = new Rectangle(240, 196, 800, 590);
        Ui.Panel(p);
        float y = p.Y + 20;
        for (int i = 0; i < Rows.Length; i++)
        {
            Row r = Rows[i];
            int idx = i; // cópia para as lambdas (veja MenuScene)
            bool f = focus == i;
            var row = new Rectangle(p.X + 20, y, p.Width - 40, 62);
            if (SettingsEditor.Adjustable(r))
            {
                Ui.RoundRect(row, 8, f ? new Color(16, 22, 36, 255) : Theme.PanelDark);
                if (f) Ui.RoundRectLines(row, 8, 2f, Theme.Cyan);
                Ui.Text(SettingsEditor.Label(r), row.X + 16, row.Y + 9, 18, Theme.Text, true);
                bool warn = r == Row.MaxForce && S.MaxForce > SettingsEditor.MaxForceWarn;
                string help = warn ? "Acima de " + SettingsEditor.MaxForceWarn + "%: o G29 pode puxar forte. Cuidado com as mãos." : SettingsEditor.Help(r);
                Ui.Text(help, row.X + 16, row.Y + 36, 13, warn ? Theme.Amber : Theme.Muted);

                var minus = new Rectangle(row.X + row.Width - 220, row.Y + 13, 40, 36);
                var plus = new Rectangle(row.X + row.Width - 56, row.Y + 13, 40, 36);
                if (Ui.GhostButton(minus, "-", false, 20)) Defer(() => { focus = idx; Change(r, -1); });
                Ui.TextCentered(SettingsEditor.Value(S, r), row.X + row.Width - 118, row.Y + 19, 20, warn ? Theme.Amber : Theme.Cyan, true);
                if (Ui.GhostButton(plus, "+", false, 20)) Defer(() => { focus = idx; Change(r, +1); });
                y += 70;
            }
            else
            {
                var b = new Rectangle(row.X, y + 4, row.Width, 48);
                bool clicked = r == Row.Back
                    ? Ui.PrimaryButton(b, SettingsEditor.Label(r).ToUpperInvariant(), Theme.Cyan, f)
                    : Ui.GhostButton(b, SettingsEditor.Label(r).ToUpperInvariant(), f);
                if (clicked) Defer(() => { focus = idx; Activate(r); });
                if (r == Row.Defaults && f) Ui.TextCentered(SettingsEditor.Help(r), p.X + p.Width / 2f, b.Y + b.Height + 4, 13, Theme.Muted);
                y += 64;
            }
        }
    }
}
