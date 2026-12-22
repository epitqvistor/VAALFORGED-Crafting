namespace Forge.Server.Tests;

public class LogLimitTests
{
    readonly List<string> _log = [];
    TimeSpan _now;

    LogLimit Limit() => new(_log.Add, () => _now);

    [Fact]
    public void AFlood_IsCut_AndSaysSo_AndGoesOnLater()
    {
        LogLimit limit = Limit();
        for (int i = 0; i < 1000; i++) limit.Write($"line {i}");
        Assert.Equal(LogLimit.Lines + 1, _log.Count);
        Assert.Equal($"line {LogLimit.Lines - 1}", _log[^2]);
        Assert.Contains("left out", _log[^1]);

        _now += LogLimit.Window;
        limit.Write("later");
        Assert.Equal([$"{1000 - LogLimit.Lines} lines were left out.", "later"], _log[^2..]);
        limit.Write("and more");
        Assert.Equal("and more", _log[^1]);
    }

    [Theory]
    [InlineData("a\r\nb\tc\u001b[0m\u2028d\u202ee", "abc[0mde")]
    [InlineData("", "")]
    [InlineData("zażółć → 1", "zażółć → 1")]
    public void Text_OfAClient_StaysOnOneLine(string text, string expected) => Assert.Equal(expected, LogLimit.Clean(text));

    [Fact]
    public void Text_OfAClient_IsShortened()
    {
        string text = LogLimit.Clean(new string('x', 5000));
        Assert.EndsWith("... (5000 characters)", text);
        Assert.InRange(text.Length, 200, 240);
    }
}
