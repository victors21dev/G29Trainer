using System.Numerics;
using Raylib_cs;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>Menu: 5 cartões de modo (foco 0..4) e a linha de opções (foco 5..9).</summary>
public sealed class MenuScene(SceneContext ctx) : Scene(ctx)
{
    const int Items = 10, FirstOption = 5;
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
                ModeInfo m = ModeCatalog.All[i];
                // treino de marcha e largada passam antes pela tela de escolhas
                Scene next = m.Key switch
                {
                    GearMode.ModeKey => new GearSetupScene(Ctx),
                    ReactionMode.ModeKey => new ReactionSetupScene(Ctx),
                    _ => new PlayScene(Ctx, m),
                };
                Ctx.Go(next);
                break;
            case FirstOption:
                Ctx.Go(new CalibrationScene(Ctx));
                break;
            case FirstOption + 1:
                S.CycleDifficulty();
                S.Save();
                break;
            case FirstOption + 2:
                S.CycleDuration();
                S.Save();
                break;
            case FirstOption + 3:
                S.FfbEnabled = !S.FfbEnabled;
                if (!S.FfbEnabled) Device.Release();
                S.Save();
                break;
            case FirstOption + 4:
                S.CycleVolume();
                S.Save();
                break;
        }
    }

    public override void Draw()
    {
        const int W = Screen.W;
        if (Ui.Blink()) Ui.Pixel("PLAYER 1 - SELECT MODE", 40, 98, 12, Theme.Amber);
        Ui.Text("ESCOLHA O TREINO", 40, 118, 46, Theme.Text, true);
        Ui.Text("Cinco modos para treinar suavidade, frenagem, reflexo, precisão e troca de marcha. Cada um guarda o seu recorde.", 40, 172, 18, Theme.Soft);

        const float gap = 16f;
        float cw = (W - 80 - (FirstOption - 1) * gap) / FirstOption;
        for (int i = 0; i < FirstOption; i++)
        {
            // Cuidado: a variável de um `for` é UMA só para o laço inteiro. Se a lambda
            // capturasse `i`, todas rodariam com o valor final (5). Por isso a cópia.
            int idx = i;
            var r = new Rectangle(40 + i * (cw + gap), 214, cw, 420);
            if (DrawModeCard(r, ModeCatalog.All[i], focus == i)) Defer(() => Activate(idx));
        }

        const int options = Items - FirstOption;
        float y = 656, bh = 54;
        float bw = (W - 80 - (options - 1) * gap) / options;
        Rectangle B(int k) => new(40 + k * (bw + gap), y, bw, bh);
        const float fs = 14f;
        if (Ui.Button(B(0), "CALIBRAR CONTROLES", new Color(10, 30, 40, 255), Theme.Cyan, Theme.Cyan, focus == FirstOption, fs)) Defer(() => Activate(FirstOption));
        if (Ui.GhostButton(B(1), "DIFICULDADE: " + S.DifficultyLabel.ToUpperInvariant(), focus == FirstOption + 1, fs)) Defer(() => Activate(FirstOption + 1));
        if (Ui.GhostButton(B(2), "DURAÇÃO: " + S.Duration + "s", focus == FirstOption + 2, fs)) Defer(() => Activate(FirstOption + 2));
        if (Ui.GhostButton(B(3), "FORCE FEEDBACK: " + (S.FfbEnabled ? "LIGADO" : "DESLIGADO"), focus == FirstOption + 3, fs)) Defer(() => Activate(FirstOption + 3));
        if (Ui.GhostButton(B(4), "SOM: " + S.VolumeLabel, focus == FirstOption + 4, fs)) Defer(() => Activate(FirstOption + 4));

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
        // com cinco cartões, títulos longos encolhem até caber
        string title = m.Title.ToUpperInvariant();
        float ts = 23f;
        while (ts > 15f && Ui.Measure(title, ts, true).X > r.Width - 44) ts -= 1f;
        Ui.Text(title, x, y + (23f - ts) / 2f, ts, Theme.Text, true);
        y += 32;
        Ui.Text(m.Tag.ToUpperInvariant(), x, y, 14, m.Accent, true);
        y += 30;
        Ui.Wrapped(m.Desc, x, y, r.Width - 44, 15, Theme.Soft);

        var rec = new Rectangle(x, r.Y + r.Height - 126, r.Width - 44, 44);
        Ui.Panel(rec, Theme.PanelDark, Theme.Border, 8);
        Ui.Text("RECORDE", rec.X + 12, rec.Y + 13, 13, Theme.Muted, true);
        int best = Ctx.Records.Get(m.RecordKeyFor(S));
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
            case GearMode.ModeKey:
                // grade do câmbio H com a bola na 5ª
                foreach (float gx in new[] { -14f, 0f, 14f })
                    Raylib.DrawLineEx(new Vector2(c.X + gx, c.Y - 16), new Vector2(c.X + gx, c.Y + 16), 3, col);
                Raylib.DrawLineEx(new Vector2(c.X - 14, c.Y), new Vector2(c.X + 14, c.Y), 3, col);
                Raylib.DrawCircleV(new Vector2(c.X + 14, c.Y - 16), 5, col);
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
