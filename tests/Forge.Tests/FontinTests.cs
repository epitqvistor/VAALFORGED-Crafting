using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

public class FontinTests
{
    /// <summary>Widths read off screenshots of the game by All The Commands: never less than what the text took, nor far more.</summary>
    [Theory]
    [InlineData("Badge of the Brotherhood", 33, 324)]
    [InlineData("Adds 1 to 80 Chaos Damage to Attacks", 33, 486)]
    [InlineData("25% increased Movement Speed", 33, 399)]
    [InlineData("than 1 Skeleton Warrior", 33, 299)]
    [InlineData("Turn Free on to type and change modifiers", 29, 479)]
    public void Width_IsWhatTheGameDraws(string text, float size, float measured) =>
        Assert.InRange(Fontin.Width(text, size), measured, measured * 1.06f);

    [Fact]
    public void Width_OfAnUnknownCharacter_IsThatOfTheWidest() =>
        Assert.Equal(Fontin.Width("W", 30), Fontin.Width("Ж", 30));

    [Fact]
    public void Wrap_BreaksAtSpacesAndFits()
    {
        const string text = "Adds (12-24) to (30-45) Lightning Damage to Attacks with this Weapon";
        var lines = Fontin.Wrap(text, 30, 400);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(Fontin.Width(l, 30) <= 400, l));
        Assert.Equal(text, string.Join(' ', lines));
    }

    [Fact]
    public void Wrap_CutsAWordLongerThanALine()
    {
        var lines = Fontin.Wrap("a " + new string('m', 40), 30, 200);
        Assert.All(lines, l => Assert.True(Fontin.Width(l, 30) <= 200, l));
        Assert.Equal(41, lines.Sum(l => l.Length));
    }

    [Fact]
    public void Wrap_KeepsLinesOfTheText() => Assert.Equal(["a", "b c"], Fontin.Wrap("a\nb c", 30, 400));

    [Fact]
    public void Cut_EndsWithDotsOnlyWhenTooLong()
    {
        Assert.Equal("short", Fontin.Cut("short", 30, 400));
        string cut = Fontin.Cut(new string('n', 100), 30, 400);
        Assert.EndsWith("...", cut);
        Assert.InRange(Fontin.Width(cut, 30), 370, 400);
    }
}
