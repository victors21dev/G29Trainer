using System.Globalization;

namespace G29Trainer;

/// <summary>
/// As linhas da tela de configurações: o que cada uma mostra e como muda com ← →.
/// Separado da tela para dar para testar sem janela.
/// </summary>
public static class SettingsEditor
{
    public enum Row { Tolerance, BrakeTolerance, FfbGain, MaxForce, Ffb, Volume, Defaults, Back }

    public static readonly Row[] Rows = Enum.GetValues<Row>();

    /// <summary>Linhas que mudam com ← → (as outras são botões).</summary>
    public static bool Adjustable(Row r) => r is not (Row.Defaults or Row.Back);

    public const int MaxForceWarn = 80; // acima disso a tela avisa

    static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static string Label(Row r) => r switch
    {
        Row.Tolerance => "Tolerância do volante",
        Row.BrakeTolerance => "Tolerância do freio",
        Row.FfbGain => "Força da mola-guia",
        Row.MaxForce => "Força máxima do volante",
        Row.Ffb => "Force feedback",
        Row.Volume => "Volume",
        Row.Defaults => "Restaurar padrões",
        _ => "Salvar e voltar",
    };

    public static string Help(Row r) => r switch
    {
        Row.Tolerance => "Tamanho da faixa de acerto no siga a linha e no ritmo",
        Row.BrakeTolerance => "Quanto a pressão pode fugir da curva ideal no treino de freio",
        Row.FfbGain => "Quanto a mola puxa o volante até a linha (siga a linha e ritmo)",
        Row.MaxForce => "Teto de segurança: a soma de todos os efeitos nunca passa disso",
        Row.Ffb => "Liga ou desliga todos os efeitos de força",
        Row.Volume => "Volume geral do jogo",
        Row.Defaults => "Volta só estes ajustes ao padrão (a calibração fica como está)",
        _ => "",
    };

    public static string Value(Settings s, Row r) => r switch
    {
        Row.Tolerance => (int)MathF.Round(s.ToleranceDeg) + "°",
        Row.BrakeTolerance => (int)MathF.Round(s.BrakeTolerance) + " pontos",
        Row.FfbGain => s.FfbGain.ToString("0.0", Br) + "x",
        Row.MaxForce => s.MaxForce + "%",
        Row.Ffb => s.FfbEnabled ? "LIGADO" : "DESLIGADO",
        Row.Volume => s.Volume <= 0 ? "DESLIGADO" : s.Volume + "%",
        _ => "",
    };

    /// <summary>Muda a linha um passo para a direita (+1) ou para a esquerda (-1), dentro dos limites.</summary>
    public static void Step(Settings s, Row r, int dir)
    {
        switch (r)
        {
            case Row.Tolerance: s.ToleranceDeg = Math.Clamp(MathF.Round(s.ToleranceDeg) + dir, 5f, 30f); break;
            case Row.BrakeTolerance: s.BrakeTolerance = Math.Clamp(MathF.Round(s.BrakeTolerance) + dir, 5f, 25f); break;
            case Row.FfbGain: s.FfbGain = MathF.Round(Math.Clamp(s.FfbGain + 0.1f * dir, 0f, 3f) * 10f) / 10f; break;
            case Row.MaxForce: s.MaxForce = Math.Clamp(s.MaxForce / 5 * 5 + 5 * dir, 10, 100); break;
            case Row.Ffb: s.FfbEnabled = !s.FfbEnabled; break;
            case Row.Volume: s.Volume = Math.Clamp(s.Volume / 5 * 5 + 5 * dir, 0, 100); break;
        }
    }

    /// <summary>Volta os ajustes desta tela ao padrão. Eixos, botões e faixa do volante não mudam.</summary>
    public static void RestoreDefaults(Settings s)
    {
        var d = new Settings();
        s.ToleranceDeg = d.ToleranceDeg;
        s.BrakeTolerance = d.BrakeTolerance;
        s.FfbGain = d.FfbGain;
        s.MaxForce = d.MaxForce;
        s.FfbEnabled = d.FfbEnabled;
        s.Volume = d.Volume;
    }
}
