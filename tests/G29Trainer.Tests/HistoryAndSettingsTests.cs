using G29Trainer.Modes;
using Xunit;
using Row = G29Trainer.SettingsEditor.Row;

namespace G29Trainer.Tests;

public class HistoryTests : IDisposable
{
    // pasta temporária: os testes nunca tocam no %AppData% de quem roda
    readonly string dir = Path.Combine(Path.GetTempPath(), "g29-tests-" + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(dir, "history.json");

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void Salva_e_carrega_as_partidas()
    {
        var h = History.Load(FilePath);
        h.Add(new HistoryEntry("gear-borboleta", new DateTime(2026, 11, 1, 10, 0, 0), 1200, 2));
        h.Add(new HistoryEntry("gear-borboleta", new DateTime(2026, 11, 2, 10, 0, 0), 1500, 3));

        var back = History.Load(FilePath);
        var games = back.For("gear-borboleta");
        Assert.Equal(2, games.Count);
        Assert.Equal(1500, games[^1].Score);
        Assert.True(games[0].When < games[1].When);
    }

    [Fact]
    public void Arquivo_corrompido_vira_historico_vazio()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(FilePath, "{ isso não é json");
        Assert.Empty(History.Load(FilePath).Entries);
    }

    [Fact]
    public void Guarda_no_maximo_200_por_chave_tirando_as_mais_antigas()
    {
        var h = History.Load(FilePath);
        var t0 = new DateTime(2026, 1, 1);
        for (int i = 0; i < History.MaxPerKey + 5; i++) h.Add(new HistoryEntry("line-v2", t0.AddMinutes(i), i, 1));
        h.Add(new HistoryEntry("brake-v2", t0, 99, 1));

        var games = h.For("line-v2");
        Assert.Equal(History.MaxPerKey, games.Count);
        Assert.Equal(5, games[0].Score); // as 5 primeiras saíram
        Assert.Single(h.For("brake-v2"));
    }

    [Fact]
    public void Chaves_sao_agrupadas_por_modo()
    {
        var h = History.Load(FilePath);
        var t = DateTime.Now;
        h.Add(new HistoryEntry("gear-borboleta", t, 1, 1));
        h.Add(new HistoryEntry("gear-h-embreagem", t, 1, 1));
        h.Add(new HistoryEntry("brake-v2", t, 1, 1));

        Assert.Equal(new[] { "gear-borboleta", "gear-h-embreagem" }, h.KeysOf(ModeCatalog.Get("gear")));
        Assert.Equal(new[] { "brake-v2" }, h.KeysOf(ModeCatalog.Get("brake")));
        Assert.Empty(h.KeysOf(ModeCatalog.Get("rhythm")));
        Assert.False(History.BelongsTo("lineup", "line"));
    }

    [Theory]
    [InlineData("gear-h-embreagem", "gear", "Câmbio H · com embreagem")]
    [InlineData("gear-borboleta", "gear", "Borboletas")]
    [InlineData("react-v2", "react", "Padrão")]
    [InlineData("react-v2-embreagem-2a", "react", "com embreagem · subindo para a 2ª")]
    public void Nome_legivel_da_combinacao(string key, string mode, string expected) =>
        Assert.Equal(expected, History.VariantLabel(key, mode));
}

public class SettingsEditorTests
{
    [Fact]
    public void Valores_mudam_um_passo_e_param_nos_limites()
    {
        var s = new Settings { ToleranceDeg = 29f, MaxForce = 95, Volume = 5, FfbGain = 2.95f };
        SettingsEditor.Step(s, Row.Tolerance, +1);
        SettingsEditor.Step(s, Row.Tolerance, +1);
        Assert.Equal(30f, s.ToleranceDeg);

        SettingsEditor.Step(s, Row.MaxForce, +1);
        SettingsEditor.Step(s, Row.MaxForce, +1);
        Assert.Equal(100, s.MaxForce);

        SettingsEditor.Step(s, Row.Volume, -1);
        SettingsEditor.Step(s, Row.Volume, -1);
        Assert.Equal(0, s.Volume);
        Assert.Equal("DESLIGADO", SettingsEditor.Value(s, Row.Volume));

        SettingsEditor.Step(s, Row.FfbGain, +1);
        Assert.Equal(3f, s.FfbGain);
    }

    [Fact]
    public void Forca_maxima_nunca_fica_abaixo_de_10()
    {
        var s = new Settings { MaxForce = 12 };
        for (int i = 0; i < 5; i++) SettingsEditor.Step(s, Row.MaxForce, -1);
        Assert.Equal(10, s.MaxForce);
    }

    [Fact]
    public void Restaurar_padroes_nao_mexe_na_calibracao()
    {
        var s = new Settings { ToleranceDeg = 25f, MaxForce = 100, Volume = 10, FfbEnabled = false, WheelAxis = 3, Range = 900, InvertFfb = true };
        SettingsEditor.RestoreDefaults(s);
        var d = new Settings();

        Assert.Equal(d.ToleranceDeg, s.ToleranceDeg);
        Assert.Equal(d.MaxForce, s.MaxForce);
        Assert.Equal(d.Volume, s.Volume);
        Assert.True(s.FfbEnabled);
        Assert.Equal(3, s.WheelAxis);   // calibração intacta
        Assert.Equal(900, s.Range);
        Assert.True(s.InvertFfb);
    }

    [Fact]
    public void Todas_as_linhas_tem_nome_e_as_ajustaveis_tem_valor()
    {
        var s = new Settings();
        foreach (Row r in SettingsEditor.Rows)
        {
            Assert.False(string.IsNullOrEmpty(SettingsEditor.Label(r)));
            if (SettingsEditor.Adjustable(r)) Assert.False(string.IsNullOrEmpty(SettingsEditor.Value(s, r)));
        }
    }
}
