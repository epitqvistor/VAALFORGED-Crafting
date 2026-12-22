using System.Globalization;
using System.Text.RegularExpressions;

namespace Vaalytics.Mods.Forge;

/// <summary>The game's own texts for modifiers. Stats without a text (internal ones, a veiled modifier's) give no line.</summary>
internal sealed partial class ModText(StatDescriptions descriptions)
{
    /// <summary>What the handlers of the texts on item modifiers do to a value; others only mark a text and change nothing.</summary>
    internal static readonly IReadOnlyDictionary<string, Func<double, double>> Handlers = new Dictionary<string, Func<double, double>>(StringComparer.Ordinal)
    {
        ["negate"] = v => -v,
        ["double"] = v => v * 2,
        ["negate_and_double"] = v => v * -2,
        ["times_one_point_five"] = v => v * 1.5,
        ["30%_of_value"] = v => v * 0.3,
        ["divide_by_two_0dp"] = v => Math.Truncate(v / 2),
        ["divide_by_five"] = v => v / 5,
        ["divide_by_twelve"] = v => v / 12,
        ["divide_by_one_hundred"] = v => v / 100,
        ["old_leech_percent"] = v => v / 5,
        ["old_leech_permyriad"] = v => v / 500,
        ["per_minute_to_per_second"] = v => Math.Round(v / 60, 1, MidpointRounding.AwayFromZero),
        ["per_minute_to_per_second_2dp_if_required"] = v => v / 60,
        ["milliseconds_to_seconds"] = v => v / 1000,
        ["milliseconds_to_seconds_2dp_if_required"] = v => v / 1000,
        ["locations_to_metres"] = v => v / 10,
    };

    /// <summary>The modifier with these values, one per stat.</summary>
    public IReadOnlyList<string> Lines(ModCatalog.Mod mod, IReadOnlyList<int> values) =>
        Render(mod, i => i < values.Count ? (values[i], values[i]) : (0, 0));

    /// <summary>The modifier with the range each value rolls in, "+(70-84) to maximum Life"; lines are joined by '\n'.</summary>
    public string Range(ModCatalog.Mod mod) => string.Join('\n', Render(mod, mod.RangeAt));

    List<string> Render(ModCatalog.Mod mod, Func<int, (int Min, int Max)> valueOf)
    {
        var lines = new List<string>();
        var done = new HashSet<StatDescriptions.Description>(ReferenceEqualityComparer.Instance);
        foreach (var stat in mod.Stats)
        {
            if (descriptions.For(stat.Name) is not { } description || !done.Add(description)) continue;
            var values = description.Stats.Select(name =>
            {
                var ranges = mod.Stats.Select((s, i) => (s.Name, Value: valueOf(i))).Where(s => s.Name == name).Select(s => s.Value).ToList();
                return (Min: ranges.Sum(r => r.Min), Max: ranges.Sum(r => r.Max));
            }).ToList();
            // The value furthest from zero decides the wording of a range, so 1-2 is a plural.
            var typical = values.Select(v => Math.Abs((long)v.Min) > Math.Abs((long)v.Max) ? v.Min : v.Max).ToList();
            if (typical.All(v => v == 0) || description.Variants.FirstOrDefault(v => v.Conditions.Zip(typical).All(p => Fits(p.First, p.Second))) is not { } variant) continue;
            lines.AddRange(Fill(variant, values).Split("\\n"));
        }
        return lines;
    }

    /// <summary>A condition is a value or a range ("1", "1|#", "#|-1"), "#" being any; "!" turns it around.</summary>
    static bool Fits(string condition, int value)
    {
        string[] ends = condition.TrimStart('!').Split('|');
        bool inside = (ends[0] == "#" || value >= int.Parse(ends[0], CultureInfo.InvariantCulture))
            && (ends[^1] == "#" || value <= int.Parse(ends[^1], CultureInfo.InvariantCulture));
        return inside != condition.StartsWith('!');
    }

    static string Fill(StatDescriptions.Variant variant, IReadOnlyList<(int Min, int Max)> values)
    {
        int next = 0;
        return Placeholder().Replace(variant.Text, match =>
        {
            int index = match.Groups["index"].Length > 0 ? int.Parse(match.Groups["index"].Value, CultureInfo.InvariantCulture) : next++;
            if (index >= values.Count) return "";
            double low = Convert(variant, index, values[index].Min), high = Convert(variant, index, values[index].Max);
            if (low > high) (low, high) = (high, low);
            string text = low == high ? Number(low)
                : high < 0 ? $"-({Number(-high)}-{Number(-low)})" // As the game writes it.
                : $"({Number(low)}-{Number(high)})";
            return match.Groups["format"].Value.Contains('+') && low >= 0 ? "+" + text : text;
        });
    }

    static double Convert(StatDescriptions.Variant variant, int index, double value)
    {
        foreach (var (name, stat) in variant.Handlers)
            if (stat == index + 1 && Handlers.TryGetValue(name, out var handler)) value = handler(value);
        return value;
    }

    static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>"{0}", "{0:+d}", or "{}" for the next value.</summary>
    [GeneratedRegex(@"\{(?<index>\d*)(?::(?<format>[^}]*))?\}")]
    private static partial Regex Placeholder();
}
