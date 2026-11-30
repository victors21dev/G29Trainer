using System.Text.Json;
using System.Text.Json.Serialization;

namespace G29Trainer;

/// <summary>Nível de dificuldade. No JSON é salvo como texto ("facil", "normal", "dificil").</summary>
public enum Difficulty { Facil, Normal, Dificil }

/// <summary>Como o jogador troca de marcha no treino de marcha. No JSON: "borboleta" ou "cambioH".</summary>
public enum ShiftMethod { Borboleta, CambioH }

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

    // Câmbio (os números podem ser regravados na tela do treino de marcha)
    public int ButtonShiftUp { get; set; } = 4;    // borboleta direita no G29
    public int ButtonShiftDown { get; set; } = 5;  // borboleta esquerda no G29
    /// <summary>Botões do Driving Force Shifter, na ordem 1ª a 6ª e ré (sempre 7 valores).</summary>
    public int[] ShifterButtons { get; set; } = DefaultShifterButtons();
    public ShiftMethod ShiftMethod { get; set; } = ShiftMethod.Borboleta;
    public bool UseClutch { get; set; } = false;

    // Reflexo de largada
    public bool LaunchWithClutch { get; set; } = false; // largar soltando a embreagem (em vez de só acelerar)
    public bool LaunchShift { get; set; } = false;      // depois de largar, subir para a 2ª na luz de troca

    public const int ShifterSlots = 7; // 1ª..6ª + ré
    static int[] DefaultShifterButtons() => new[] { 12, 13, 14, 15, 16, 17, 18 };

    // Jogo
    public float ToleranceDeg { get; set; } = 15f;
    public float BrakeTolerance { get; set; } = 12f;  // em pontos percentuais
    public int Duration { get; set; } = 30;
    public Difficulty Difficulty { get; set; } = Difficulty.Normal;

    // Som
    public int Volume { get; set; } = 80;           // volume geral (0 = sem som)

    // Force feedback
    public bool FfbEnabled { get; set; } = true;
    public float FfbGain { get; set; } = 1.5f;
    public int MaxForce { get; set; } = 60;         // teto de segurança (%)
    public bool InvertFfb { get; set; } = false;    // troque se a mola puxar para o lado errado

    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G29Trainer");

    // Enum como texto em camelCase: Difficulty.Facil <-> "facil" (o mesmo formato da versão antiga).
    // A leitura não diferencia maiúsculas, então "Normal" e "normal" funcionam.
    internal static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static Settings Load()
    {
        try
        {
            string p = Path.Combine(Dir, "settings.json");
            if (File.Exists(p))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(p), Opts) ?? new Settings();
                // arquivo editado à mão com a lista do câmbio faltando ou de tamanho errado
                if (s.ShifterButtons is not { Length: ShifterSlots }) s.ShifterButtons = DefaultShifterButtons();
                return s;
            }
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
        Difficulty.Facil => "Fácil",
        Difficulty.Dificil => "Difícil",
        _ => "Normal"
    };

    public void CycleDifficulty() => Difficulty = Difficulty switch
    {
        Difficulty.Facil => Difficulty.Normal,
        Difficulty.Normal => Difficulty.Dificil,
        _ => Difficulty.Facil
    };

    /// <summary>0 → 25 → 50 → 75 → 100 → 0 (valores fora da lista vão para 25).</summary>
    public void CycleVolume() => Volume = Volume switch
    {
        0 => 25,
        25 => 50,
        50 => 75,
        75 => 100,
        100 => 0,
        _ => 25
    };

    [JsonIgnore]
    public string VolumeLabel => Volume <= 0 ? "DESLIGADO" : Volume + "%";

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
