using System.Numerics;
using Raylib_cs;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>Menu: 4 cartões de modo (foco 0..3) e a linha de opções (foco 4..7).</summary>
public sealed class MenuScene(SceneContext ctx) : Scene(ctx)
{
    const int Items = 8, FirstOption = 4;
    int focus;

    public override void Update(float dt)
    {
        Device.Center(20);
        Device.Leds(0f);
        var nav = In.Nav;
        if (nav.Right) focus = (focus + 1) % Items;
        if (nav.Left) focus = (focus + Items - 1) % Items;
        if (nav.Down && focus < FirstOption) focus = FirstOption;
        if (nav.Up && focus >= FirstOption) focus = 0;
        if (nav.Select) Activate(focus);
    }

    void Activate(int i)
    {
        focus = i;
        switch (i)
        {
            case < FirstOption: // pattern matching relacional (C# 9)
                Ctx.Go(new PlayScene(Ctx, ModeCatalog.All[i]));
                break;
            case 4:
                Ctx.Go(new CalibrationScene(Ctx));
                break;
            case 5:
                S.CycleDifficulty();
                S.Save();
                break;
            case 6:
                S.CycleDuration();
                S.Save();
                break;
            case 7:
                S.FfbEnabled = !S.FfbEnabled;
                if (!S.FfbEnabled) Device.Release();
                S.Save();
                break;
        }
    }

    public override void Draw()
    {
        const int W = Screen.W;
        if (Ui.Blink()) Ui.Pixel("PLAYER 1 - SELECT MODE", 40, 98, 12, Theme.Amber);
        Ui.Text("ESCOLHA O TREINO", 40, 118, 46, Theme.Text, true);
        Ui.Text("Quatro modos para treinar suavidade, frenagem, reflexo e precisão. Cada um guarda o seu recorde.", 40, 172, 18, Theme.Soft);

        const float gap = 16f;
        float cw = (W - 80 - 3 * gap) / 4f;
        for (int i = 0; i < FirstOption; i++)
        {
            // Cuidado: a variável de um `for` é UMA só para o laço inteiro. Se a lambda
            // capturasse `i`, todas rodariam com o valor final (4). Por isso a cópia.
            int idx = i;
            var r = new Rectangle(40 + i * (cw + gap), 214, cw, 420);
            if (DrawModeCard(r, ModeCatalog.All[i], focus == i)) Defer(() => Activate(idx));
        }

        float y = 656, bh = 54;
        var b0 = new Rectangle(40, y, 290, bh);
        var b1 = new Rectangle(346, y, 290, bh);
        var b2 = new Rectangle(652, y, 270, bh);
        var b3 = new Rectangle(938, y, 302, bh);
        if (Ui.Button(b0, "CALIBRAR CONTROLES", new Color(10, 30, 40, 255), Theme.Cyan, Theme.Cyan, focus == 4)) Defer(() => Activate(4));
        if (Ui.GhostButton(b1, "DIFICULDADE: " + S.DifficultyLabel.ToUpperInvariant(), focus == 5)) Defer(() => Activate(5));
        if (Ui.GhostButton(b2, "DURAÇÃO: " + S.Duration + "s", focus == 6)) Defer(() => Activate(6));
        if (Ui.GhostButton(b3, "FORCE FEEDBACK: " + (S.FfbEnabled ? "LIGADO" : "DESLIGADO"), focus == 7)) Defer(() => Activate(7));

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
        int best = Ctx.Records.Get(m.Key);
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
}
