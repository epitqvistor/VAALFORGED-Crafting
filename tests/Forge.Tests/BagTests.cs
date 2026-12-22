using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

public class BagTests
{
    [Fact]
    public void Drag_BeginsAfterFiveUnits_AndEndsWithTheRelease()
    {
        var drag = new BagDrag();
        drag.Press(5, 100, 100);
        Assert.False(drag.Move(103, 103));
        Assert.True(drag.Move(103, 104));
        Assert.True(drag.Move(100, 100)); // once begun it goes on
        Assert.Equal(5u, drag.Release());
        Assert.False(drag.Move(300, 300));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void APressWithoutADrag_IsLeftToTheGamesClick()
    {
        var drag = new BagDrag();
        drag.Press(5, 100, 100);
        drag.Move(102, 100);
        Assert.Null(drag.Release());
    }

    [Fact]
    public void Drag_FromBeforeTheWindowWasHidden_OrBesideTheItems_DoesNothing()
    {
        var drag = new BagDrag();
        drag.Press(5, 0, 0);
        drag.End();
        Assert.False(drag.Move(50, 50));
        drag.Press(5, 0, 0);
        drag.Press(null, 0, 0);
        Assert.False(drag.Move(50, 50));
        Assert.Null(drag.Release());
    }

    [Fact]
    public void Slots_AreGivenOnce_AndRunOut()
    {
        var slots = new BagSlots(2);
        int? first = slots.Take("a"), second = slots.Take("a");
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.Null(slots.Take("a"));
        slots.Give(second!.Value);
        Assert.Equal(second, slots.Take("b"));
    }

    /// <summary>LECE keeps every window made for an item's art, so an art that was made is used again.</summary>
    [Fact]
    public void Slots_PreferTheOneThatHasTheArt_ThenAnUnusedOne()
    {
        var slots = new BagSlots(3);
        int a = slots.Take("a")!.Value, b = slots.Take("b")!.Value;
        slots.Give(a);
        slots.Give(b);
        Assert.Equal(b, slots.Take("b"));
        Assert.DoesNotContain(slots.Take("c")!.Value, new[] { a, b });
        Assert.Equal(a, slots.Take("d"));
        slots.Give(a);
        Assert.Equal(a, slots.Take("a"));
    }

    [Theory]
    [InlineData(0, 0, 1u)]
    [InlineData(1, 3, 1u)]
    [InlineData(2, 0, null)]
    [InlineData(3, 0, 2u)]
    [InlineData(3, 1, null)]
    [InlineData(-1, 0, null)]
    public void At_IsTheItemOverTheCell(int column, int row, uint? expected) =>
        Assert.Equal(expected, BagItem.At([Axe, Ring], column, row)?.Id);

    /// <summary>A Vaal Orb can make a unique of a jewel: same id, place and base, another picture.</summary>
    [Fact]
    public void Changes_MakeAnItemThatBecameUniqueAgain()
    {
        BagItem unique = Ring with { Rarity = 3, Unique = "Le Heup of All" };
        var changes = BagChanges.Between([Ring], [unique]);
        Assert.Equal([Ring], changes.Gone);
        Assert.Equal([unique], changes.New);
        Assert.NotEqual(Ring.Picture, unique.Picture);
    }

    static readonly BagItem Axe = new(1, 0, 0, 2, 4, "Axe", "Axe", 2, false, 80), Ring = new(2, 3, 0, 1, 1, "Ring", "Ring", 1, false, 70);

    [Fact]
    public void Changes_OfNothing_AreNone()
    {
        var changes = BagChanges.Between([Axe, Ring], [Ring, Axe with { }]);
        Assert.Empty(changes.Gone);
        Assert.Empty(changes.Changed);
        Assert.Empty(changes.New);
    }

    [Fact]
    public void Changes_KeepTheControlOfAnItemWithTheSamePlaceAndArt()
    {
        BagItem rare = Ring with { Rarity = 2, Corrupted = true, Name = "Two" };
        var changes = BagChanges.Between([Axe, Ring], [Axe, rare]);
        Assert.Empty(changes.Gone);
        Assert.Equal([rare], changes.Changed);
        Assert.Empty(changes.New);
    }

    [Fact]
    public void Changes_MakeAMovedItemAgain()
    {
        BagItem moved = Ring with { X = 4 }, other = Ring with { Id = 3 };
        var changes = BagChanges.Between([Axe, Ring], [moved, other]);
        Assert.Equal([Axe, Ring], changes.Gone);
        Assert.Empty(changes.Changed);
        Assert.Equal([moved, other], changes.New);
        Assert.Equal([Ring], BagChanges.Between([Ring], [Ring with { Art = "Other" }]).Gone);
    }
}
