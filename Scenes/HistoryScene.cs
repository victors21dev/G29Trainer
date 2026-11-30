using System.Numerics;
using Raylib_cs;
using G29Trainer.Modes;
using G29Trainer.UI;

namespace G29Trainer.Scenes;

/// <summary>
/// Histórico: evolução da pontuação por modo e combinação de opções (gráfico de linha, uma série),
/// com recorde, média, tendência e a lista das últimas partidas.
/// ← → trocam o modo; ↑ ↓ trocam a combinação.
/// </summary>
public sealed class HistoryScene : Scene
{
    const int ChartGames = 30; // partidas no gráfico
    int mode, variant;

    public HistoryScene(SceneContext ctx, string? key = null) : base(ctx)
    {
        if (key == null) return;
        for (int i = 0; i < ModeCatalog.All.Length; i++)
        {
            if (!History.BelongsTo(key, ModeCatalog.All[i].Key)) continue;
            mode = i;
            variant = Math.Max(0, Ctx.History.KeysOf(ModeCatalog.All[i]).IndexOf(key));
        }
    }

    ModeInfo Mode => ModeCatalog.All[mode];
    List<string> Keys => Ctx.History.KeysOf(Mode);

    public override void Update(float dt)
    {
        Device.Center(20);
        var nav = In.Nav;
        if (nav.Back || nav.Select) { Ctx.Go(Ctx.Menu); return; }
        int n = ModeCatalog.All.Length;
        if (nav.Right) { mode = (mode + 1) % n; variant = 0; }
        if (nav.Left) { mode = (mode + n - 1) % n; variant = 0; }
        int vk = Math.Max(1, Keys.Count);
        if (nav.Down) variant = (variant + 1) % vk;
        if (nav.Up) variant = (variant + vk - 1) % vk;
    }

    public override void Draw()
    {
        Ui.Pixel("STATS", 40, 96, 12, Theme.Cyan);
        Ui.Text("HISTÓRICO", 40, 114, 38, Theme.Text, true);
        Ui.Text("← → trocam o modo · ↑ ↓ trocam a combinação de opções · Esc / O volta", 40, 160, 17, Theme.Soft);

        // modos
        float cw = (Screen.W - 80 - 4 * 12) / 5f;
        for (int i = 0; i < ModeCatalog.All.Length; i++)
        {
            ModeInfo m = ModeCatalog.All[i];
            int idx = i;
            var r = new Rectangle(40 + i * (cw + 12), 196, cw, 44);
            bool sel = i == mode;
            if (Ui.Button(r, m.Title.ToUpperInvariant(), sel ? Theme.Panel : Theme.PanelDark, sel ? Theme.Text : Theme.Muted,
                    sel ? m.Accent : Theme.Border, false, 14))
                Defer(() => { mode = idx; variant = 0; });
        }

        List<string> keys = Keys;
        if (keys.Count == 0)
        {
            var empty = new Rectangle(40, 256, Screen.W - 80, 470);
            Ui.Panel(empty);
            Ui.TextCentered("Nenhuma partida de " + Mode.Title.ToLowerInvariant() + " ainda.", Screen.W / 2f, empty.Y + 200, 22, Theme.Soft, true);
            Ui.TextCentered("Jogue uma partida e ela aparece aqui.", Screen.W / 2f, empty.Y + 236, 17, Theme.Muted);
            DrawBack();
            return;
        }
        variant = Math.Clamp(variant, 0, keys.Count - 1);
        string key = keys[variant];
        List<HistoryEntry> all = Ctx.History.For(key);

        string label = History.VariantLabel(key, Mode.Key);
        Ui.Text(keys.Count > 1 ? "COMBINAÇÃO  ↑ " + label.ToUpperInvariant() + " ↓   (" + (variant + 1) + " de " + keys.Count + ")"
                               : "COMBINAÇÃO: " + label.ToUpperInvariant(), 40, 254, 15, Theme.Soft, true);

        DrawChart(new Rectangle(40, 284, 820, 442), all.TakeLast(ChartGames).ToList(), Mode.Accent);
        DrawStats(new Rectangle(876, 284, 364, 442), all);
        DrawBack();
    }

    void DrawBack()
    {
        if (Ui.GhostButton(new Rectangle(40, 740, 200, 44), "VOLTAR (ESC)")) Defer(() => Ctx.Go(Ctx.Menu));
    }

    /// <summary>Pontuação por partida: linha de 2 px, marcadores de 8 px, recorde tracejado, dica ao passar o mouse.</summary>
    static void DrawChart(Rectangle panel, List<HistoryEntry> games, Color accent)
    {
        Ui.Panel(panel);
        Ui.Text("PONTUAÇÃO NAS ÚLTIMAS " + games.Count + " PARTIDAS", panel.X + 20, panel.Y + 16, 14, Theme.Muted, true);
        var plot = new Rectangle(panel.X + 70, panel.Y + 50, panel.Width - 100, panel.Height - 100);

        int max = Math.Max(1, games.Max(g => g.Score));
        float top = NiceCeiling(max * 1.1f);
        float X(int i) => games.Count == 1 ? plot.X + plot.Width / 2f : plot.X + plot.Width * i / (games.Count - 1);
        float Y(float v) => plot.Y + plot.Height - v / top * plot.Height;

        // grade e eixo, recessivos
        for (int k = 0; k <= 4; k++)
        {
            float v = top * k / 4f;
            float y = Y(v);
            Raylib.DrawLineEx(new Vector2(plot.X, y), new Vector2(plot.X + plot.Width, y), 1f, k == 0 ? Theme.Border2 : Theme.Grid);
            Ui.TextRight(Fmt.Score(v), plot.X - 10, y - 8, 13, Theme.Muted);
        }
        Ui.Text("mais antiga", plot.X, plot.Y + plot.Height + 10, 13, Theme.Muted);
        Ui.TextRight("mais recente", plot.X + plot.Width, plot.Y + plot.Height + 10, 13, Theme.Muted);

        // recorde (tracejado, cor de texto: não é uma segunda série)
        int bestI = games.FindIndex(g => g.Score == max);
        Ui.DashedH(plot.X, plot.X + plot.Width, Y(max), Raylib.ColorAlpha(Theme.Soft, 0.6f));

        var pts = games.Select((g, i) => new Vector2(X(i), Y(g.Score))).ToList();
        if (pts.Count > 1) Ui.Polyline(pts, 2f, accent, false);
        foreach (Vector2 p in pts)
        {
            Raylib.DrawCircleV(p, 6f, Theme.Panel); // anel da cor da superfície separa os pontos da linha
            Raylib.DrawCircleV(p, 4f, accent);
        }

        // rótulos diretos só no recorde e na última
        Ui.TextCentered("recorde " + Fmt.Score(max), pts[bestI].X, pts[bestI].Y - 26, 13, Theme.Text, true);
        if (bestI != pts.Count - 1)
            Ui.TextCentered(Fmt.Score(games[^1].Score), pts[^1].X, pts[^1].Y - 24, 13, Theme.Text, true);

        // dica: partida mais perto do mouse na horizontal
        Vector2 m = Raylib.GetMousePosition();
        if (!Raylib.CheckCollisionPointRec(m, new Rectangle(plot.X - 12, plot.Y - 12, plot.Width + 24, plot.Height + 24))) return;
        int hi = 0;
        for (int i = 1; i < pts.Count; i++)
            if (MathF.Abs(pts[i].X - m.X) < MathF.Abs(pts[hi].X - m.X)) hi = i;
        Raylib.DrawLineEx(new Vector2(pts[hi].X, plot.Y), new Vector2(pts[hi].X, plot.Y + plot.Height), 1f, Theme.Border2);
        Raylib.DrawCircleV(pts[hi], 7f, accent);
        HistoryEntry e = games[hi];
        string l1 = e.When.ToString("dd/MM HH:mm"), l2 = Fmt.Score(e.Score) + " pontos", l3 = new string('*', e.Stars) + new string('-', 3 - e.Stars);
        float tw = 150f, th = 72f;
        float tx = Math.Clamp(pts[hi].X + 12, plot.X, plot.X + plot.Width - tw);
        float ty = Math.Clamp(pts[hi].Y - th - 12, plot.Y, plot.Y + plot.Height - th);
        Ui.Panel(new Rectangle(tx, ty, tw, th), Theme.PanelDark, Theme.Border2, 8);
        Ui.Text(l1, tx + 12, ty + 8, 13, Theme.Muted, true);
        Ui.Text(l2, tx + 12, ty + 26, 17, Theme.Text, true);
        Ui.Text("estrelas " + l3, tx + 12, ty + 48, 13, Theme.Soft);
    }

    /// <summary>Números da combinação e a lista das últimas partidas (a "tabela" do gráfico).</summary>
    static void DrawStats(Rectangle r, List<HistoryEntry> all)
    {
        Ui.Panel(r);
        float x = r.X + 20, y = r.Y + 16;
        var last10 = all.TakeLast(10).ToList();
        var prev10 = all.SkipLast(10).TakeLast(10).ToList();
        float avg = (float)last10.Average(e => e.Score);
        string trend = prev10.Count == 0 ? "-"
            : TrendText((avg - (float)prev10.Average(e => e.Score)) / MathF.Max(1f, (float)prev10.Average(e => e.Score)));

        (string, string)[] stats =
        {
            ("Partidas", all.Count.ToString()),
            ("Recorde", Fmt.Score(all.Max(e => e.Score))),
            ("Média (últimas 10)", Fmt.Score(avg)),
            ("Tendência", trend),
        };
        foreach ((string k, string v) in stats)
        {
            Ui.Text(k, x, y, 15, Theme.Soft);
            Ui.TextRight(v, r.X + r.Width - 20, y, 15, Theme.Text, true);
            y += 28;
        }
        Ui.Text("Tendência: média das últimas 10 contra as 10 anteriores", x, y, 12, Theme.Muted);

        y += 34;
        Ui.Text("ÚLTIMAS PARTIDAS", x, y, 13, Theme.Muted, true);
        y += 24;
        foreach (HistoryEntry e in Enumerable.Reverse(all).Take(8))
        {
            Ui.Text(e.When.ToString("dd/MM HH:mm"), x, y, 14, Theme.Soft);
            Ui.Text(new string('*', e.Stars), x + 130, y, 14, Theme.Amber, true);
            Ui.TextRight(Fmt.Score(e.Score), r.X + r.Width - 20, y, 14, Theme.Text, true);
            y += 24;
        }
    }

    static string TrendText(float rel)
    {
        int pct = (int)MathF.Round(rel * 100f);
        return pct > 0 ? "+" + pct + "%" : pct + "%";
    }

    /// <summary>Topo "redondo" para o eixo: 1, 2, 2,5 ou 5 vezes uma potência de 10.</summary>
    static float NiceCeiling(float v)
    {
        float p = MathF.Pow(10f, MathF.Floor(MathF.Log10(MathF.Max(1f, v))));
        foreach (float m in new[] { 1f, 2f, 2.5f, 5f, 10f })
            if (v <= m * p) return m * p;
        return 10f * p;
    }
}
