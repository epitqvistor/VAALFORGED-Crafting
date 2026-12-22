using System.Text.RegularExpressions;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>A modifier's text as one field's plate shows it.</summary>
internal sealed record PlateText(float Size, IReadOnlyList<string> Lines)
{
    public static float LineHeight(float size) => MathF.Ceiling(size * 1.2f);

    /// <summary>The text in the largest font in which it fits between the name and the range; cut when none is small enough.</summary>
    public static PlateText Fit(IReadOnlyList<string> text, PlateSize plate)
    {
        ReadOnlySpan<float> sizes = [37, 33, 30, 27, 24, 21, 18, 15];
        string all = string.Join('\n', text);
        float height = plate.Height - ForgeLayout.NameHeight - ForgeLayout.RangeHeight;
        foreach (float size in sizes)
        {
            var lines = Fontin.Wrap(all, size, plate.Width);
            int most = Math.Min(ForgeLayout.PlateLines, (int)(height / LineHeight(size)));
            if (lines.Count <= most) return new(size, lines);
            if (size == sizes[^1]) return new(size, Fontin.Limit(lines, most, size, plate.Width));
        }
        throw new InvalidOperationException("There are no font sizes.");
    }

    /// <summary>The numbers a modifier rolls between, out of its text with ranges; empty for no text.</summary>
    public static string Range(string text)
    {
        if (text.Length == 0) return "";
        string ranges = string.Join(", ", Regex.Matches(text, @"-?\(-?[\d.]+--?[\d.]+\)").Select(m => m.Value));
        return $"Range {(ranges.Length > 0 ? ranges : "fixed")}";
    }
}
