using System.Globalization;
using System.Text;

namespace Vaalytics.Mods.Forge;

/// <summary>What one player's client can make the server log: at most <see cref="Lines"/> lines in each <see cref="Window"/>.
/// The line after them says that more are left out, and the next one later how many. Any thread may write.</summary>
/// <param name="clock">The time since any fixed moment.</param>
internal sealed class LogLimit(Action<string> log, Func<TimeSpan> clock)
{
    public const int Lines = 20;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);
    const int MostText = 200;

    readonly Lock _lock = new();
    TimeSpan _began;
    int _written, _leftOut;

    public LogLimit(Action<string> log) : this(log, () => TimeSpan.FromMilliseconds(Environment.TickCount64)) { }

    public void Write(string line)
    {
        lock (_lock)
        {
            TimeSpan now = clock();
            if (now - _began >= Window)
            {
                if (_leftOut > 0) log(string.Create(CultureInfo.InvariantCulture, $"{_leftOut} lines were left out."));
                (_began, _written, _leftOut) = (now, 0, 0);
            }
            if (_written < Lines) log(line);
            else if (_leftOut++ == 0) log($"too many lines for one player: more of them are left out for up to {Window.TotalSeconds:0} seconds.");
            if (_written < Lines) _written++;
        }
    }

    /// <summary>Text from a client for one line of the log: shortened, and without control characters, line breaks and marks
    /// that change the direction of the text.</summary>
    public static string Clean(string text)
    {
        var clean = new StringBuilder();
        foreach (char c in text)
        {
            if (clean.Length == MostText) break;
            if (char.GetUnicodeCategory(c) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)) clean.Append(c);
        }
        if (text.Length > MostText) clean.Append(CultureInfo.InvariantCulture, $"... ({text.Length} characters)");
        return clean.ToString();
    }
}
