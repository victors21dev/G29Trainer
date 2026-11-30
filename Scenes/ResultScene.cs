using System.Numerics;
using Raylib_cs;
using G29Trainer.Audio;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>Resultado da partida: estrelas, pontuação, estatísticas e recorde.</summary>
public sealed class ResultScene(SceneContext ctx, ModeInfo info, GameResult result, bool newRecord) : Scene(ctx)
{
    int focus; // 0 = jogar de novo, 1 = trocar de modo, 2 = histórico

    public override void Enter() => Audio.Play(newRecord ? Sfx.Record : Sfx.Finish);

    public override void Update(float dt)
    {
        Device.Center(20);
        var nav = In.Nav;
        if (nav.Right) focus = (focus + 1) % 3;
        if (nav.Left) focus = (focus + 2) % 3;
        if (nav.Back) Ctx.Go(Ctx.Menu);
        else if (nav.Select)
        {
            if (focus == 0) PlayAgain();
            else if (focus == 1) Ctx.Go(Ctx.Menu);
            else ShowHistory();
        }
    }

    void PlayAgain() => Ctx.Go(new PlayScene(Ctx, info));
    void ShowHistory() => Ctx.Go(new HistoryScene(Ctx, result.ModeKey));

    public override void Draw()
    {
        GameResult r = result;
        var card = new Rectangle((Screen.W - 660) / 2f, 104, 660, 650);
        Ui.Panel(card, radius: 14);
        Raylib.DrawRectangleRec(new Rectangle(card.X + 14, card.Y, card.Width - 28, 4), r.Accent);
        float cx = card.X + card.Width / 2f;

        Ui.PixelCentered(Fmt.Ascii(r.Title).ToUpperInvariant() + " - RESULTADO", cx, card.Y + 34, 12, Theme.Muted);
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

        int best = Ctx.Records.Get(r.ModeKey);
        Ui.TextCentered("Recorde do modo: " + (best > 0 ? Fmt.Score(best) : "---"), cx, card.Y + 446, 17, Theme.Soft);

        var b0 = new Rectangle(cx - 306, card.Y + 500, 196, 54);
        var b1 = new Rectangle(cx - 98, card.Y + 500, 196, 54);
        var b2 = new Rectangle(cx + 110, card.Y + 500, 196, 54);
        if (Ui.PrimaryButton(b0, "JOGAR DE NOVO", Theme.Cyan, focus == 0, 16)) Defer(PlayAgain);
        if (Ui.GhostButton(b1, "TROCAR DE MODO", focus == 1, 16)) Defer(() => Ctx.Go(Ctx.Menu));
        if (Ui.GhostButton(b2, "VER EVOLUÇÃO", focus == 2, 16)) Defer(ShowHistory);
        Ui.TextCentered("← → escolhem · Enter / X confirma", cx, card.Y + 580, 15, Theme.Muted);
    }
}
