using System.Text.Json;

namespace RuneRewardScanner;

internal sealed class PriceResolver
{
    private static readonly string[] ExchangeTypes =
    {
        "Currency", "Runes", "Fragments", "Essences", "Expedition", "Verisium", "Breach", "Ritual",
        "Delirium", "UncutGems", "Abyss", "SoulCores", "LineageSupportGems", "Idols"
    };

    private static readonly string[] StashTypes =
    {
        "UniqueWeapons", "UniqueArmours", "UniqueAccessories", "UniqueFlasks", "UniqueJewels",
        "UniqueTablets", "PrecursorTablets"
    };

    private const string NinjaExchange = "https://poe.ninja/poe2/api/economy/exchange/current/overview";
    private const string NinjaStash = "https://poe.ninja/poe2/api/economy/stash/current/item/overview";
    private const string ScoutLeagues = "https://poe2scout.com/api/poe2/Leagues";

    private readonly HttpClient _http;
    private readonly string _cachePath;
    private readonly Dictionary<string, PriceEntry> _byName = new(StringComparer.OrdinalIgnoreCase);

    public string League { get; private set; } = string.Empty;
    public double ExPerDivine { get; private set; }
    public DateTime UpdatedUtc { get; private set; }
    public int Count => _byName.Count;

    public readonly record struct PriceResult(string Name, double ExaltedEach, double Volume, string Category)
    {
        public double Total(int count) => ExaltedEach * Math.Max(1, count);
    }

    private sealed record PriceEntry(string Name, double Exalted, double Volume, string Category);
    private sealed record CacheFile(string League, double ExPerDivine, DateTime UpdatedUtc, Dictionary<string, PriceEntry> Items);

    public PriceResolver(string cachePath)
    {
        _cachePath = cachePath;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("POE2-Rune-Reward-Scanner/0.1");
        TryLoadCache();
    }

    public PriceResult? TryByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return _byName.TryGetValue(Normalize(name), out var p)
            ? new PriceResult(p.Name, p.Exalted, p.Volume, p.Category)
            : null;
    }

    public string Format(double exalted)
    {
        if (ExPerDivine > 1 && exalted >= ExPerDivine)
            return $"{exalted / ExPerDivine:0.##} div";
        return $"{exalted:0.##} ex";
    }

    public async Task RefreshAsync(string? leagueOverride = null)
    {
        var league = string.IsNullOrWhiteSpace(leagueOverride)
            ? await ResolveCurrentSoftcoreLeagueAsync().ConfigureAwait(false)
            : leagueOverride.Trim();
        if (string.IsNullOrWhiteSpace(league))
            throw new InvalidOperationException("Could not resolve a PoE2 league.");

        var items = new Dictionary<string, PriceEntry>(StringComparer.OrdinalIgnoreCase);
        double exPerDivine = 0;
        var escaped = Uri.EscapeDataString(league);

        foreach (var type in ExchangeTypes)
        {
            try
            {
                using var doc = await GetJsonAsync($"{NinjaExchange}?league={escaped}&type={Uri.EscapeDataString(type)}").ConfigureAwait(false);
                UpdateRate(doc.RootElement, ref exPerDivine);
                if (exPerDivine <= 0) continue;
                ParseExchange(doc.RootElement, type, exPerDivine, items);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"PRICE_WARN category={type} source=exchange error={ex.Message}");
            }
        }

        foreach (var type in StashTypes)
        {
            try
            {
                using var doc = await GetJsonAsync($"{NinjaStash}?league={escaped}&type={Uri.EscapeDataString(type)}").ConfigureAwait(false);
                UpdateRate(doc.RootElement, ref exPerDivine);
                if (exPerDivine <= 0) continue;
                ParseStash(doc.RootElement, type, exPerDivine, items);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"PRICE_WARN category={type} source=stash error={ex.Message}");
            }
        }

        if (items.Count == 0)
            throw new InvalidOperationException("Price refresh returned no usable rows.");

        _byName.Clear();
        foreach (var pair in items) _byName[pair.Key] = pair.Value;
        League = league;
        ExPerDivine = exPerDivine;
        UpdatedUtc = DateTime.UtcNow;
        SaveCache();
    }

    private async Task<string> ResolveCurrentSoftcoreLeagueAsync()
    {
        using var doc = await GetJsonAsync(ScoutLeagues).ConfigureAwait(false);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return string.Empty;

        string fallback = string.Empty;
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            var value = String(row, "Value");
            if (string.IsNullOrWhiteSpace(value)) continue;
            if (fallback.Length == 0) fallback = value;
            var current = Bool(row, "IsCurrent");
            if (current && !value.StartsWith("HC ", StringComparison.OrdinalIgnoreCase)) return value;
        }
        return fallback;
    }

    private async Task<JsonDocument> GetJsonAsync(string url)
    {
        using var response = await _http.GetAsync(url).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream).ConfigureAwait(false);
    }

    private static void UpdateRate(JsonElement root, ref double exPerDivine)
    {
        if (exPerDivine > 0) return;
        if (!TryProperty(root, "core", out var core) || !TryProperty(core, "rates", out var rates)) return;
        if (TryProperty(rates, "exalted", out var ex) && ex.TryGetDouble(out var value) && value > 0)
            exPerDivine = value;
    }

    private static void ParseExchange(JsonElement root, string category, double exPerDivine, Dictionary<string, PriceEntry> output)
    {
        if (!TryProperty(root, "items", out var items) || items.ValueKind != JsonValueKind.Array) return;
        if (!TryProperty(root, "lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return;

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items.EnumerateArray())
        {
            var id = String(item, "id");
            var name = String(item, "name");
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name)) names[id] = name;
        }

        foreach (var line in lines.EnumerateArray())
        {
            var id = String(line, "id");
            if (string.IsNullOrWhiteSpace(id) || !names.TryGetValue(id, out var name)) continue;
            var primary = Double(line, "primaryValue");
            if (primary <= 0) continue;
            var volume = Double(line, "volumePrimaryValue");
            Upsert(output, new PriceEntry(name, primary * exPerDivine, volume, category));
        }
    }

    private static void ParseStash(JsonElement root, string category, double exPerDivine, Dictionary<string, PriceEntry> output)
    {
        if (!TryProperty(root, "lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return;
        foreach (var line in lines.EnumerateArray())
        {
            var name = String(line, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            var primary = Double(line, "primaryValue");
            if (primary <= 0) continue;
            var volume = Double(line, "listingCount");
            Upsert(output, new PriceEntry(name, primary * exPerDivine, volume, category));
        }
    }

    private static void Upsert(Dictionary<string, PriceEntry> output, PriceEntry item)
    {
        var key = Normalize(item.Name);
        if (!output.TryGetValue(key, out var old) || item.Volume > old.Volume)
            output[key] = item;
    }

    private void TryLoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var cache = JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(_cachePath));
            if (cache?.Items is null || cache.Items.Count == 0) return;
            League = cache.League;
            ExPerDivine = cache.ExPerDivine;
            UpdatedUtc = cache.UpdatedUtc;
            foreach (var pair in cache.Items) _byName[pair.Key] = pair.Value;
        }
        catch { }
    }

    private void SaveCache()
    {
        var dir = Path.GetDirectoryName(_cachePath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        var cache = new CacheFile(League, ExPerDivine, UpdatedUtc,
            new Dictionary<string, PriceEntry>(_byName, StringComparer.OrdinalIgnoreCase));
        File.WriteAllText(_cachePath, JsonSerializer.Serialize(cache));
    }

    private static string Normalize(string value)
        => string.Join(' ', value.Trim().ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool TryProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string String(JsonElement element, string name)
        => TryProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty : string.Empty;

    private static bool Bool(JsonElement element, string name)
        => TryProperty(element, name, out var value) &&
           (value.ValueKind == JsonValueKind.True || (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var b) && b));

    private static double Double(JsonElement element, string name)
    {
        if (!TryProperty(element, name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n)) return n;
        if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), out n)) return n;
        return 0;
    }
}
