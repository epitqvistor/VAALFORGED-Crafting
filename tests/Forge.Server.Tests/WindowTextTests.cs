using Vaalytics.Mods.Forge.Client;
using Xunit.Abstractions;

namespace Forge.Server.Tests;

/// <summary>The window's places for text against every modifier of the game that equipment and jewels can hold.</summary>
[Collection(GameDataCollection.Name)]
public class WindowTextTests(GameFixture game, ITestOutputHelper output)
{
    // Mods.dat domains: items, crafted, jewels, delve, veiled and unveiled.
    static readonly int[] Domains = [1, 9, 10, 16, 26, 28, 42];

    IReadOnlyList<ModCatalog.Mod> Mods => [.. game.Items.Mods.All
        .Where(m => m.GenerationType is ItemRolls.Prefix or ItemRolls.Suffix && Domains.Contains(m.Domain))];

    [GameDataTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryModifier_FitsItsPlate(bool wide)
    {
        var plate = wide ? ForgeLayout.Wide : ForgeLayout.Narrow;
        var texts = Mods.Select(m => (m.Id, Lines: game.Text.Lines(m, [.. Enumerable.Range(0, m.Stats.Count).Select(i => m.RangeAt(i).Max)])))
            .Where(t => t.Lines.Count > 0).Select(t => (t.Id, t.Lines, Shown: PlateText.Fit(t.Lines, plate))).ToList();
        foreach (var size in texts.GroupBy(t => t.Shown.Size).OrderBy(g => g.Key))
            output.WriteLine($"{size.Key}: {size.Count()}, such as {size.First().Id}: {string.Join(" / ", size.First().Lines)}");
        Assert.NotEmpty(texts);
        Assert.All(texts, t => Assert.Equal(string.Join(' ', t.Lines), string.Join(' ', t.Shown.Lines)));
    }

    [GameDataFact]
    public void EveryRange_FitsItsLine()
    {
        var ranges = Mods.Select(m => PlateText.Range(game.Text.Range(m))).Distinct().OrderByDescending(r => Fontin.Width(r, 25)).ToList();
        output.WriteLine(string.Join('\n', ranges.Take(5)));
        Assert.All(ranges, r => Assert.True(Fontin.Width(r, 25) <= ForgeLayout.Wide.Width, r));
    }

    [GameDataFact]
    public void EveryName_FitsBesideTheTier()
    {
        var names = Mods.Select(m => m.Name).Distinct().OrderByDescending(n => Fontin.Width(n, 28)).ToList();
        output.WriteLine(string.Join('\n', names.Take(8)));
        // Small capitals are up to a quarter wider than the letters measured here.
        Assert.All(names, n => Assert.True(Fontin.Width(n, 28) * 1.25f <= ForgeLayout.Wide.Width - 200, n));
    }

    [Fact]
    public void Orbs_AreTheOnesTheServerPaysWith() => Assert.All(Enum.GetValues<ForgeCurrency>(),
        c => Assert.Equal(ForgeRules.MetadataId(c), OrbItems.MetadataId(c)));
}
