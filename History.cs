using System.Text.Json;
using System.Text.Json.Serialization;
using G29Trainer.Modes;

namespace G29Trainer;

/// <summary>Uma partida jogada. Key é a chave de recorde (o modo com a combinação de opções).</summary>
public sealed record HistoryEntry(string Key, DateTime When, int Score, int Stars);

/// <summary>Histórico de partidas em %AppData%\G29Trainer\history.json, para o gráfico de evolução.</summary>
public sealed class History
{
    /// <summary>Partidas guardadas por chave (as mais antigas saem primeiro).</summary>
    public const int MaxPerKey = 200;

    public List<HistoryEntry> Entries { get; set; } = new();

    [JsonIgnore] string path = DefaultPath;

    static string DefaultPath => Path.Combine(Settings.Dir, "history.json");

    /// <param name="path">Outro arquivo (os testes usam uma pasta temporária).</param>
    public static History Load(string? path = null)
    {
        string p = path ?? DefaultPath;
        History h;
        try
        {
            h = File.Exists(p) ? JsonSerializer.Deserialize<History>(File.ReadAllText(p)) ?? new History() : new History();
        }
        catch { h = new History(); } // arquivo corrompido: começa de novo
        h.path = p;
        return h;
    }

    public void Add(HistoryEntry e)
    {
        Entries.Add(e);
        int extra = Entries.Count(x => x.Key == e.Key) - MaxPerKey;
        for (int i = 0; i < Entries.Count && extra > 0; i++)
            if (Entries[i].Key == e.Key) { Entries.RemoveAt(i--); extra--; }
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    /// <summary>Partidas de uma chave, da mais antiga para a mais nova.</summary>
    public List<HistoryEntry> For(string key) => Entries.Where(e => e.Key == key).OrderBy(e => e.When).ToList();

    /// <summary>Chaves com partidas que pertencem a um modo (ex.: "gear" → "gear-borboleta", "gear-h-embreagem").</summary>
    public List<string> KeysOf(ModeInfo mode) =>
        Entries.Select(e => e.Key).Distinct().Where(k => BelongsTo(k, mode.Key)).OrderBy(k => k).ToList();

    public static bool BelongsTo(string key, string modeKey) => key == modeKey || key.StartsWith(modeKey + "-");

    /// <summary>Nome legível da combinação: "gear-h-embreagem" → "Câmbio H · com embreagem".</summary>
    public static string VariantLabel(string key, string modeKey)
    {
        string rest = key.Length > modeKey.Length ? key[(modeKey.Length + 1)..] : "";
        var parts = rest.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p != "v2")
            .Select(p => p switch
            {
                "borboleta" => "Borboletas",
                "h" => "Câmbio H",
                "embreagem" => "com embreagem",
                "2a" => "subindo para a 2ª",
                _ => p,
            })
            .ToList();
        return parts.Count == 0 ? "Padrão" : string.Join(" · ", parts);
    }
}
