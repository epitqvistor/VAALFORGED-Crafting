namespace Vaalytics.Mods.Forge.Client;

/// <summary>
/// How wide the game draws text in its Fontin Regular. A native label breaks a text that is too wide by itself and draws the
/// rest over what lies below, so texts are broken here first and every label gets one line.
/// </summary>
internal static class Fontin
{
    /// <summary>The width of the characters from space to '~' in thousandths of the font size, from the game's own font.</summary>
    static ReadOnlySpan<short> Widths =>
    [
        310, 264, 392, 704, 458, 798, 759, 232, 330, 330, 402, 471, 207, 302, 207, 291, 569, 322, 448, 440, 500, 443, 540, 416, 512,
        548, 258, 258, 369, 480, 369, 415, 902, 590, 556, 609, 677, 500, 475, 646, 755, 319, 314, 581, 471, 900, 756, 680, 553, 683,
        595, 480, 541, 706, 625, 928, 527, 520, 566, 248, 356, 249, 624, 450, 338, 498, 553, 472, 556, 492, 328, 524, 584, 280, 276,
        538, 280, 890, 587, 553, 564, 551, 405, 416, 377, 588, 502, 832, 474, 498, 466, 333, 80, 333, 527,
    ];

    const int Widest = 928;

    /// <summary>The game draws text at 0.81 to 0.88 of these widths, measured on seven texts; the largest errs on the safe side.</summary>
    const float Drawn = 0.88f / 1000;

    public static float Width(ReadOnlySpan<char> text, float size)
    {
        int sum = 0;
        foreach (char c in text) sum += c is >= ' ' and <= '~' ? Widths[c - ' '] : Widest;
        return sum * size * Drawn;
    }

    /// <summary>The text in lines that fit the width, broken at '\n' and at spaces, or inside a word that is wider.</summary>
    public static List<string> Wrap(string text, float size, float width)
    {
        List<string> lines = [];
        foreach (string paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : $"{line} {word}";
                if (Width(longer, size) <= width)
                {
                    line = longer;
                    continue;
                }
                if (line.Length > 0) lines.Add(line);
                line = word;
                while (Width(line, size) > width)
                {
                    int fits = Fitting(line, size, width);
                    lines.Add(line[..fits]);
                    line = line[fits..];
                }
            }
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>The text, or as much of it as fits with "..." after it.</summary>
    public static string Cut(string text, float size, float width) => Width(text, size) <= width
        ? text : $"{text.AsSpan(0, Fitting(text, size, width - Width("...", size)))}...";

    /// <summary>At most this many of the lines; the last one tells when some are missing.</summary>
    public static List<string> Limit(List<string> lines, int most, float size, float width)
    {
        if (lines.Count <= most) return lines;
        List<string> kept = lines[..most];
        string last = $"{kept[^1]}...";
        kept[^1] = Width(last, size) <= width ? last : Cut(last, size, width);
        return kept;
    }

    /// <summary>How many characters fit, at least one.</summary>
    static int Fitting(string text, float size, float width)
    {
        int count = 1;
        while (count < text.Length && Width(text.AsSpan(0, count + 1), size) <= width) count++;
        return count;
    }
}
