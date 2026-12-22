using Vaalytics.Mods.Forge;
using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

public class PlateTextTests
{
    static FieldView Field(int index, bool suffix, params string[] lines) =>
        new(index, suffix, lines.Length > 0, false, "Name", 1, 9, lines, string.Join('\n', lines));

    static ItemState Item(uint id, long revision, params FieldView[] fields) =>
        new(id, revision, 2, false, "Title", "Base", fields, [], null);

    static FieldView[] Fields(int prefixes, int suffixes) =>
        [.. Enumerable.Range(0, prefixes + suffixes).Select(i => Field(i, i >= prefixes))];

    [Fact]
    public void AShortText_IsLarge_AndALongOneSmaller()
    {
        var small = PlateText.Fit(["+84 to maximum Life"], ForgeLayout.Wide);
        Assert.Equal(["+84 to maximum Life"], small.Lines);
        var large = PlateText.Fit(["100% increased Damage with Two Handed Weapons while you have no other thing",
            "+300 to Accuracy Rating while you have no other thing at all to look at"], ForgeLayout.Wide);
        Assert.True(large.Size < small.Size);
        Assert.InRange(large.Lines.Count, 2, ForgeLayout.PlateLines);
        Assert.All(large.Lines, l => Assert.True(Fontin.Width(l, large.Size) <= ForgeLayout.Wide.Width));
    }

    [Fact]
    public void ATextNoSizeFits_IsCut()
    {
        var text = PlateText.Fit([string.Join(' ', Enumerable.Repeat("endless", 100))], ForgeLayout.Narrow);
        Assert.True(text.Lines.Count <= ForgeLayout.PlateLines);
        Assert.EndsWith("...", text.Lines[^1]);
    }

    [Theory]
    [InlineData("+(70-84) to maximum Life", "Range (70-84)")]
    [InlineData("Adds (1-3) to (62-64) Lightning Damage", "Range (1-3), (62-64)")]
    [InlineData("-(12.5-10)% to Damage taken", "Range -(12.5-10)")]
    [InlineData("a (1-2)\nb (3-4)", "Range (1-2), (3-4)")]
    [InlineData("Hits can't be Evaded (at all)", "Range fixed")]
    [InlineData("", "")]
    public void Range_IsTheNumbersOnly(string text, string shown) => Assert.Equal(shown, PlateText.Range(text));

    [Theory]
    [InlineData(3, 3, 3)]
    [InlineData(2, 2, 3)]
    [InlineData(4, 3, 4)]
    [InlineData(3, 4, 4)]
    public void Plates_AreAsManyPerSideAsTheFullerSideNeeds(int prefixes, int suffixes, int perSide)
    {
        var fields = Fields(prefixes, suffixes);
        Assert.Equal(perSide, FieldPlates.PerSide(fields));
        var plates = FieldPlates.Arrange(fields);
        Assert.Equal(fields.Length, plates.Count(p => p is not null));
        Assert.Equal(2 * perSide, plates.Count);
        for (int i = 0; i < plates.Count; i++)
            if (plates[i] is { } field) Assert.Equal(i >= perSide, field.Suffix);
        Assert.Same(fields[prefixes], plates[perSide]);
    }

    [Fact]
    public void Changed_IsTheFirstFieldThatDiffers()
    {
        var life = Field(0, false, "+84 to maximum Life");
        var before = Item(1, 1, life, Field(1, false), Field(2, true));
        Assert.Equal(1, FieldPlates.Changed(before, Item(1, 2, life with { Lines = [.. life.Lines] }, Field(1, false, "new"), Field(2, true))));
        Assert.Equal(0, FieldPlates.Changed(before, Item(1, 2, Field(0, false), Field(1, false), Field(2, true))));
        Assert.Null(FieldPlates.Changed(before, before with { Revision = 2 }));
        Assert.Null(FieldPlates.Changed(before, Item(2, 2, Field(0, false, "other"))));
        Assert.Null(FieldPlates.Changed(null, before));
        Assert.Null(FieldPlates.Changed(before, null));
    }
}
