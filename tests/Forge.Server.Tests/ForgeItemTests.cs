using GameServer.Core.Protocol.Instance;

namespace Forge.Server.Tests;

[Collection(GameDataCollection.Name)]
public class ForgeItemTests(GameFixture game)
{
    const int P = ItemRolls.Prefix, S = ItemRolls.Suffix;

    IReadOnlyList<ForgeField> Fields(Item item) => ForgeItem.Fields(item, game.Items, game.Rolls);
    string? Refusal(Item item) => ForgeItem.Refusal(item, game.Items, game.Rolls);
    Item RareRing(int seed = 1) => game.Rolled("Diamond Ring", 86, ItemRarity.Rare, seed);

    /// <summary>The indexes, sides and modifiers agree with the item, and every explicit modifier has one field.</summary>
    void AssertFields(Item item, int[] sides)
    {
        var fields = Fields(item);
        Assert.Equal(Enumerable.Range(0, sides.Length), fields.Select(f => f.Index));
        Assert.Equal(sides, fields.Select(f => f.Side));
        foreach (var field in fields)
        {
            Assert.Equal(field.ModIndex is null, field.Mod is null);
            if (field.ModIndex is not { } index) continue;
            Assert.Equal(item.Mods[index].Hash, field.Mod!.Hash);
            Assert.Equal(field.Side, field.Mod.GenerationType);
        }
        Assert.Equal(Enumerable.Range(0, item.Mods.Count).Where(i => item.Mods[i].Section == ModSection.Explicit),
            fields.Select(f => f.ModIndex).OfType<int>().Order());
    }

    [GameDataFact]
    public void Fields_RareRing_ThreeAndThree()
    {
        for (int seed = 0; seed < 50; seed++) AssertFields(RareRing(seed), [P, P, P, S, S, S]);
    }

    [GameDataFact]
    public void Fields_NormalAndMagic_ShowRareLimit()
    {
        Item normal = game.Base("Diamond Ring", 86);
        AssertFields(normal, [P, P, P, S, S, S]);
        Assert.All(Fields(normal), f => Assert.Null(f.Mod));
        AssertFields(game.Rolled("Diamond Ring", 86, ItemRarity.Magic, 1), [P, P, P, S, S, S]);
    }

    [GameDataFact]
    public void Fields_Jewel_TwoAndTwo() => AssertFields(game.Rolled("Cobalt Jewel", 86, ItemRarity.Rare, 1), [P, P, S, S]);

    [GameDataFact]
    public void Fields_KeepItemOrder_EmptyLast()
    {
        Item item = RareRing();
        // A suffix before the prefixes, as a fractured one is.
        item = item with { Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit), .. item.Mods.Where(m => m.Section == ModSection.Explicit).Reverse()] };
        AssertFields(item, [P, P, P, S, S, S]);
        foreach (int side in new[] { P, S })
        {
            var indexes = Fields(item).Where(f => f.Side == side).Select(f => f.ModIndex ?? int.MaxValue).ToList();
            Assert.Equal(indexes.Order(), indexes);
        }
    }

    [GameDataFact]
    public void Fields_Fractured_Locked()
    {
        Item item = RareRing() with { FracturedCount = 1 };
        var locked = Assert.Single(Fields(item), f => f.Locked);
        Assert.Equal(item.FracturedIndexes().Single(), locked.ModIndex);
    }

    [GameDataFact]
    public void Fields_PrefixesCannotBeChanged_LocksPrefixes()
    {
        var protect = game.Items.Mods.All.First(m => m.GenerationType == S && m.Stats.Any(s => s.Id == Stat.ItemGenerationCannotChangePrefixes));
        Item item = Enumerable.Range(0, 100).Select(RareRing).First(i => Fields(i).Count(f => f.Side == S && f.Mod is null) > 0
            && Fields(i).Any(f => f.Side == P && f.Mod is null));
        var fields = Fields(game.Rolls.AddExplicit(item, protect, new Random(1)));
        Assert.Contains(fields, f => f.Side == S && f.Mod == protect);
        Assert.Contains(fields, f => f.Side == P && f.Locked);
        Assert.All(fields, f => Assert.Equal(f.Side == P && f.Mod is not null, f.Locked));
    }

    [GameDataFact]
    public void Fields_SuffixesCannotBeChanged_LocksSuffixes()
    {
        var protect = game.Items.Mods.All.First(m => m.GenerationType == P && m.Stats.Any(s => s.Id == Stat.ItemGenerationCannotChangeSuffixes));
        Item item = Enumerable.Range(0, 100).Select(RareRing).First(i => Fields(i).Any(f => f.Side == P && f.Mod is null));
        var fields = Fields(game.Rolls.AddExplicit(item, protect, new Random(1)));
        Assert.Contains(fields, f => f.Side == P && f.Mod == protect);
        Assert.Contains(fields, f => f.Side == S && f.Locked);
        Assert.All(fields, f => Assert.Equal(f.Side == S && f.Mod is not null, f.Locked));
    }

    [GameDataFact]
    public void Fields_FracturedSuffix_LocksOnlyIt()
    {
        Item item = RareRing();
        var suffix = item.Mods[Fields(item).First(f => f.Side == S && f.Mod is not null).ModIndex!.Value];
        // Fractured modifiers are the first explicit ones.
        item = item with
        {
            Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit), suffix, .. item.Mods.Where(m => m.Section == ModSection.Explicit && m != suffix)],
            FracturedCount = 1,
        };
        var locked = Assert.Single(Fields(item), f => f.Locked);
        Assert.Equal(S, locked.Side);
        Assert.Same(suffix, item.Mods[locked.ModIndex!.Value]);
    }

    [GameDataFact]
    public void Fields_MoreThanTheLimit_ShowsThemAll()
    {
        Item item = Enumerable.Range(0, 100).Select(RareRing).First(i => Fields(i).Count(f => f.Side == P && f.Mod is not null) == 3);
        item = game.Rolls.AddAffix(item, (4, 0), new Random(1))!;
        AssertFields(item, [P, P, P, P, S, S, S]);
        Assert.Equal(4, Fields(item).Count(f => f.Side == P && f.Mod is not null));
        Assert.Null(Refusal(item));
    }

    [GameDataFact]
    public void Refusal_ExplicitModifierWithoutAField()
    {
        Item item = RareRing();
        ushort unknown = (ushort)Enumerable.Range(1, ushort.MaxValue).First(hash => game.Items.Mods.ByHash((ushort)hash) is null);
        ushort neither = game.Items.Mods.All.First(m => m.GenerationType is not (P or S)).Hash;
        foreach (ushort hash in new[] { unknown, neither })
        {
            Assert.Equal("This item cannot be modified.", Refusal(item with { Mods = [.. item.Mods, new(ModSection.Explicit, hash, [])] }));
            Assert.Null(Refusal(item with { Mods = [.. item.Mods, new(ModSection.Implicit, hash, [])] }));
        }
    }

    [GameDataFact]
    public void Refusal_Unidentified() => Assert.Equal("Identify this item first.", Refusal(RareRing() with { Identified = false }));

    [GameDataFact]
    public void Refusal_Unique() => Assert.Equal("Unique items cannot be forged.", Refusal(RareRing() with { Rarity = ItemRarity.Unique }));

    [GameDataFact]
    public void Refusal_Mirrored() => Assert.Equal("Mirrored items cannot be forged.", Refusal(RareRing() with { Mirrored = true }));

    [GameDataFact]
    public void Refusal_Vestigial() => Assert.Equal("This item cannot be modified.", Refusal(RareRing() with { Vestigial = true }));

    [GameDataFact]
    public void Refusal_ItemType()
    {
        Item[] items = [game.Base("Divine Life Flask", 86), game.Base(t => t.Class == "Map", 86), game.Base("Large Cluster Jewel", 86),
            game.Base("Medium Cluster Jewel", 86), game.Base("Small Cluster Jewel", 86), game.Base("Murderous Eye Jewel", 86)];
        Assert.All(items, item => Assert.Equal("This item type cannot be forged.", Refusal(item)));
        Assert.Equal("This item type cannot be forged.", Refusal(items[0] with { TypeHash = 0 }));
    }

    [GameDataFact]
    public void Refusal_TooManySlots()
    {
        Assert.Equal((6, 0), game.Rolls.RareMaxAffixes(game.Base("Composite Ring", 86)));
        Assert.Equal("This item has too many modifier slots.", Refusal(game.Base("Composite Ring", 86)));
        Assert.Null(Refusal(game.Base("Geodesic Ring", 86)));
        AssertFields(game.Base("Geodesic Ring", 86), [P, P, P, P, S, S]);
    }

    [GameDataFact]
    public void Refusal_AcceptedItems_None()
    {
        Assert.Null(Refusal(RareRing() with { Corrupted = true }));
        foreach (string name in new[] { "Diamond Ring", "Vaal Regalia", "Titanium Spirit Shield", "Spike-Point Arrow Quiver", "Leather Belt", "Onyx Amulet", "Cobalt Jewel" })
            foreach (var rarity in new[] { ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare })
                Assert.Null(Refusal(game.Rolled(name, 86, rarity, 1)));
    }

    [GameDataFact]
    public void Tiers_Life_BestFirst()
    {
        var life = game.Mod("IncreasedLife3");
        var tiers = ForgeItem.Tiers(life, game.Base("Vaal Regalia", 60), game.Items, game.Rolls);
        // Level 54 is the best at item level 60; the essence tiers of the same family do not roll.
        Assert.Equal([54, 44, 36, 30, 24, 18, 11, 5, 1], tiers.Select(m => m.Level));
        Assert.Contains(life, tiers);
    }

    [GameDataFact]
    public void Tiers_EveryRolledModifier_IsAmongItsOwn()
    {
        foreach (string name in new[] { "Diamond Ring", "Vaal Regalia", "Cobalt Jewel" })
            for (int seed = 0; seed < 20; seed++)
            {
                Item item = game.Rolled(name, 75, ItemRarity.Rare, seed);
                foreach (var mod in Fields(item).Select(f => f.Mod).OfType<ModCatalog.Mod>())
                {
                    var tiers = ForgeItem.Tiers(mod, item, game.Items, game.Rolls);
                    Assert.Contains(mod, tiers);
                    Assert.Equal(tiers.Select(m => m.Level).OrderDescending(), tiers.Select(m => m.Level));
                    Assert.All(tiers, m => Assert.True(m.Level <= 75 && m.GenerationType == mod.GenerationType));
                }
            }
    }
}
