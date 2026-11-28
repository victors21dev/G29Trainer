using System.Text.Json;
using System.Text.Json.Serialization;

namespace G29Trainer;

/// <summary>Configurações salvas em %AppData%\G29Trainer\settings.json.</summary>
public sealed class Settings
{
    // Volante
    public int Range { get; set; } = 360;          // faixa de operação em graus (igual ao G HUB)
    public int WheelAxis { get; set; } = 0;        // índices em WheelState.Axes (0=lX, 1=lY, ... 5=lRz, 6=slider0)
    public int ThrottleAxis { get; set; } = 1;
    public int BrakeAxis { get; set; } = 5;
    public int ClutchAxis { get; set; } = 6;
    public bool InvertPedals { get; set; } = true;  // G29: solto = +1, pisado = -1
    public int ButtonSelect { get; set; } = 0;     // X (Cross) no G29
    public int ButtonBack { get; set; } = 2;       // O (Circle) no G29

    // Jogo
    public float ToleranceDeg { get; set; } = 15f;
    public float BrakeTolerance { get; set; } = 12f;  // em pontos percentuais
    public int Duration { get; set; } = 30;
    public string Difficulty { get; set; } = "normal"; // facil | normal | dificil

    // Force feedback
    public bool FfbEnabled { get; set; } = true;
    public float FfbGain { get; set; } = 1.5f;
    public int MaxForce { get; set; } = 60;         // teto de segurança (%)
    public bool InvertFfb { get; set; } = false;    // troque se a mola puxar para o lado errado

    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G29Trainer");

    static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            string p = Path.Combine(Dir, "settings.json");
            if (File.Exists(p))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)) ?? new Settings();
        }
        catch { /* arquivo corrompido: volta ao padrão */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "settings.json"), JsonSerializer.Serialize(this, Opts));
        }
        catch { }
    }

    [JsonIgnore]
    public string DifficultyLabel => Difficulty switch
    {
        "facil" => "Fácil",
        "dificil" => "Difícil",
        _ => "Normal"
    };

    public void CycleDifficulty() => Difficulty = Difficulty switch
    {
        "facil" => "normal",
        "normal" => "dificil",
        _ => "facil"
    };

    public void CycleDuration() => Duration = Duration switch
    {
        30 => 60,
        60 => 90,
        _ => 30
    };
}

/// <summary>Recordes por modo em %AppData%\G29Trainer\records.json.</summary>
public sealed class Records
{
    public Dictionary<string, int> Best { get; set; } = new();

    static string FilePath => Path.Combine(Settings.Dir, "records.json");

    public static Records Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Records>(File.ReadAllText(FilePath)) ?? new Records();
        }
        catch { }
        return new Records();
    }

    public int Get(string key) => Best.TryGetValue(key, out int v) ? v : 0;

    /// <summary>Registra a pontuação. Retorna true se for recorde novo.</summary>
    public bool Submit(string key, int score)
    {
        if (score <= 0 || score <= Get(key)) return false;
        Best[key] = score;
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { }
        return true;
    }
}
