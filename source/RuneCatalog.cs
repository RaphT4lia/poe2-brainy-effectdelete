using System.Text.Json;

namespace RuneRewardScanner;

internal sealed class RuneCatalog
{
    private readonly List<Recipe> _recipes;
    private readonly Dictionary<int, string> _runeNames;
    private readonly Dictionary<long, int> _partialMinLevel;

    private RuneCatalog(List<Recipe> recipes, Dictionary<int, string> runeNames, Dictionary<long, int> partialMinLevel)
    {
        _recipes = recipes;
        _runeNames = runeNames;
        _partialMinLevel = partialMinLevel;
    }

    public int RecipeCount => _recipes.Count;
    public int RuneCount => _runeNames.Count;

    public string RuneName(int index) => _runeNames.TryGetValue(index, out var name) ? name : $"#{index}";

    public readonly record struct Offer(string Name, int Count, int Size, string Runes, string Description);

    public static RuneCatalog Load(string path)
    {
        var json = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<CatalogFile>(json, JsonOptions)
            ?? throw new InvalidDataException("Recipe catalog JSON could not be parsed.");

        var recipes = file.recipes ?? new List<Recipe>();
        var runeNames = new Dictionary<int, string>();
        if (file.runes is not null)
        {
            foreach (var pair in file.runes)
            {
                if (int.TryParse(pair.Key, out var index) && !string.IsNullOrWhiteSpace(pair.Value))
                    runeNames[index] = pair.Value.Trim();
            }
        }

        var partial = new Dictionary<long, int>();
        if (file.runeWeights is not null)
        {
            foreach (var weight in file.runeWeights)
            {
                var key = PartialKey(weight.rune, weight.pos, weight.size);
                if (!partial.TryGetValue(key, out var current) || weight.minLevel < current)
                    partial[key] = weight.minLevel;
            }
        }

        return new RuneCatalog(recipes, runeNames, partial);
    }

    public List<Offer> Offers(int anchorIdx, int anchorPos, int holeCount, bool isUnique, int areaLevel)
    {
        var result = new List<Offer>();
        if (holeCount <= 0) return result;

        foreach (var recipe in _recipes)
        {
            if (recipe.size <= 0 || recipe.size > holeCount) continue;
            if (areaLevel > 0 && recipe.maxLevel > 0 &&
                (areaLevel < recipe.minLevel || areaLevel > recipe.maxLevel))
                continue;

            if (isUnique || anchorIdx < 0)
            {
                result.Add(ToOffer(recipe));
                continue;
            }

            if (anchorPos < 0 || recipe.runeIdx is null || recipe.runeIdx.Count <= anchorPos) continue;
            if (recipe.runeIdx[anchorPos] != anchorIdx) continue;
            if (recipe.size != holeCount && !IsPartialAllowed(anchorIdx, anchorPos, recipe.size, areaLevel)) continue;

            result.Add(ToOffer(recipe));
        }

        return result;
    }

    private bool IsPartialAllowed(int runeIndex, int anchorPosZeroBased, int recipeSize, int areaLevel)
    {
        if (!_partialMinLevel.TryGetValue(PartialKey(runeIndex, anchorPosZeroBased + 1, recipeSize), out var minLevel))
            return false;
        return areaLevel <= 0 || areaLevel >= minLevel;
    }

    private static Offer ToOffer(Recipe recipe) => new(
        recipe.reward?.name?.Trim() ?? string.Empty,
        Math.Max(1, recipe.rewardCount),
        recipe.size,
        recipe.runes is null ? string.Empty : string.Join(" · ", recipe.runes),
        recipe.description?.Trim() ?? string.Empty);

    private static long PartialKey(int rune, int posOneBased, int size)
        => ((long)rune << 16) | ((long)posOneBased << 8) | (uint)size;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class CatalogFile
    {
        public Dictionary<string, string>? runes { get; set; }
        public List<Recipe>? recipes { get; set; }
        public List<RuneWeight>? runeWeights { get; set; }
    }

    private sealed class RuneWeight
    {
        public int rune { get; set; }
        public int pos { get; set; }
        public int size { get; set; }
        public int minLevel { get; set; }
    }

    private sealed class Recipe
    {
        public int size { get; set; }
        public List<int>? runeIdx { get; set; }
        public List<string>? runes { get; set; }
        public Reward? reward { get; set; }
        public int rewardCount { get; set; }
        public string? description { get; set; }
        public int minLevel { get; set; }
        public int maxLevel { get; set; }
    }

    private sealed class Reward
    {
        public string name { get; set; } = string.Empty;
    }
}
