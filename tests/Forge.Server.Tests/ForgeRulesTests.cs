using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

[Collection(GameDataCollection.Name)]
public class ForgeRulesTests(GameFixture game)
{
    const int P = ItemRolls.Prefix, S = ItemRolls.Suffix;
    const string Corrupted = "This item is corrupted and can no longer be forged.", Locked = "This modifier cannot be changed.",
        NeedsEmpty = "Select an empty field.", NeedsFilled = "Select a field with a modifier.",
        NormalOnly = "Works on a normal item only.", MagicOnly = "Works on a magic item only.", RareOnly = "Works on a rare item only.",
        MagicOrRare = "Works on a magic or rare item only.", SideUsed = "A magic item holds one modifier per side.",
        BestTier = "This modifier is already at its best tier for this item level.", NoCandidate = "No modifier can roll here.",
        VaalRefused = "This item cannot be corrupted here.";

    // Life is a prefix with tiers above and below on a ring; the resistances are suffixes.
    const string Life = "IncreasedLife3", Fire = "FireResist3", Cold = "ColdResist3";
    const string CannotRollAttack = "IntMasterItemGenerationCannotRollAttackAffixes";

    static readonly ForgeCurrency[] FieldCurrencies = [.. Enum.GetValues<ForgeCurrency>().Except([Vaal])];

    ForgeRules Rules(double conflictUpgradeChance = 0.5) => game.Rules(conflictUpgradeChance);

    IReadOnlyList<ForgeField> Fields(Item item) => ForgeItem.Fields(item, game.Items, game.Rolls);

    /// <summary>The first field of the side that is filled or empty.</summary>
    int Field(Item item, int side, bool filled) => Fields(item).First(f => f.Side == side && f.Mod is not null == filled).Index;

    int FieldOf(Item item, string mod) => Fields(item).Single(f => f.Mod == game.Mod(mod)).Index;

    Item Ring(ItemRarity rarity, params string[] mods) => With(game.Base("Diamond Ring", 86), rarity, mods);

    Item With(Item item, ItemRarity rarity, params string[] mods) =>
        mods.Aggregate(item with { Rarity = rarity }, (i, mod) => game.Rolls.AddExplicit(i, game.Mod(mod), new Random(1)));

    /// <summary>Applies the craft, which must be allowed.</summary>
    ForgeOutcome Craft(Item item, int field, ForgeCurrency currency, int seed = 1, double conflictUpgradeChance = 0.5)
    {
        var rules = Rules(conflictUpgradeChance);
        Assert.Null(rules.Refusal(item, field, currency));
        var outcome = rules.Apply(item, field, currency, new Random(seed));
        Assert.NotNull(outcome);
        Assert.NotEqual("", outcome.Message);
        return outcome;
    }

    void AssertRefused(string? text, Item item, int field, ForgeCurrency currency)
    {
        Assert.Equal(text, Rules().Refusal(item, field, currency));
        Assert.Null(Rules().Apply(item, field, currency, new Random(1)));
    }

    void AssertOthersKept(Item before, Item after, int except)
    {
        Assert.Equal(before.Mods.Count, after.Mods.Count);
        for (int i = 0; i < before.Mods.Count; i++)
            if (i != except) Assert.Same(before.Mods[i], after.Mods[i]);
    }

    [GameDataTheory] // Normal empty and filled, magic empty and filled, rare empty and filled.
    [InlineData(Transmutation, null, NeedsEmpty, NormalOnly, NeedsEmpty, NormalOnly, NeedsEmpty)]
    [InlineData(Augmentation, MagicOnly, NeedsEmpty, null, NeedsEmpty, MagicOnly, NeedsEmpty)]
    [InlineData(Regal, MagicOnly, NeedsEmpty, null, NeedsEmpty, MagicOnly, NeedsEmpty)]
    [InlineData(Exalted, RareOnly, NeedsEmpty, RareOnly, NeedsEmpty, null, NeedsEmpty)]
    [InlineData(Alteration, NeedsFilled, MagicOnly, NeedsFilled, null, NeedsFilled, MagicOnly)]
    [InlineData(Chaos, NeedsFilled, RareOnly, NeedsFilled, RareOnly, NeedsFilled, null)]
    [InlineData(Conflict, NeedsFilled, MagicOrRare, NeedsFilled, null, NeedsFilled, null)]
    [InlineData(Divine, NeedsFilled, MagicOrRare, NeedsFilled, null, NeedsFilled, null)]
    [InlineData(Annulment, NeedsFilled, MagicOrRare, NeedsFilled, null, NeedsFilled, null)]
    [InlineData(Vaal, null, null, null, null, null, null)]
    public void Refusals_Table(ForgeCurrency currency, params string?[] expected)
    {
        int at = 0;
        foreach (var rarity in new[] { ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare })
        {
            Item item = Ring(rarity, Life);
            foreach (int field in new[] { Field(item, S, filled: false), Field(item, P, filled: true) })
                if (expected[at++] is { } text) AssertRefused(text, item, field, currency);
                else Craft(item, field, currency);
        }
    }

    [GameDataFact]
    public void Refusals_Corrupted_ComesFirst()
    {
        Item item = Ring(ItemRarity.Rare, Life) with { Corrupted = true, FracturedCount = 1 };
        foreach (var currency in Enum.GetValues<ForgeCurrency>())
            foreach (int field in new[] { -1, 0, 1 }) AssertRefused(Corrupted, item, field, currency);
    }

    [GameDataFact]
    public void Refusals_FieldOutOfRange()
    {
        foreach (var rarity in new[] { ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare })
            foreach (int field in new[] { int.MinValue, -1, 6, int.MaxValue })
                foreach (var currency in FieldCurrencies)
                    AssertRefused(currency is Transmutation or Augmentation or Regal or Exalted ? NeedsEmpty : NeedsFilled, Ring(rarity, Life), field, currency);
        Craft(Ring(ItemRarity.Rare, Life), -1, Vaal);
    }

    [GameDataFact]
    public void Augmentation_UsedSide_Refused()
    {
        Item item = Ring(ItemRarity.Magic, Life);
        AssertRefused(SideUsed, item, Field(item, P, filled: false), Augmentation);
    }

    [GameDataFact]
    public void Transmutation_AddsOnSelectedSide() => AssertAdds(Ring(ItemRarity.Normal), Transmutation, ItemRarity.Magic);

    [GameDataFact]
    public void Augmentation_AddsOnSelectedSide()
    {
        AssertAdds(Ring(ItemRarity.Magic, Life), Augmentation, ItemRarity.Magic, S);
        AssertAdds(Ring(ItemRarity.Magic, Fire), Augmentation, ItemRarity.Magic, P);
    }

    [GameDataFact]
    public void Regal_AddsOnSelectedSide()
    {
        Item item = Ring(ItemRarity.Magic, Life, Fire);
        AssertAdds(item, Regal, ItemRarity.Rare);
        Assert.Empty(item.NameWords);
        Assert.Equal(2, Craft(item, Field(item, S, filled: false), Regal).Item.NameWords.Count);
    }

    [GameDataFact]
    public void Exalted_AddsOnSelectedSide()
    {
        AssertAdds(Ring(ItemRarity.Rare, Life, Fire, Cold), Exalted, ItemRarity.Rare);
        AssertAdds(Ring(ItemRarity.Rare), Exalted, ItemRarity.Rare);
        // A fractured modifier stays the first explicit one, whichever side it is on.
        AssertAdds(Ring(ItemRarity.Rare, Fire) with { FracturedCount = 1 }, Exalted, ItemRarity.Rare);
    }

    void AssertAdds(Item item, ForgeCurrency currency, ItemRarity rarity, params int[] sides)
    {
        foreach (int side in sides is [] ? [P, S] : sides)
            for (int seed = 0; seed < 50; seed++)
            {
                Item after = Craft(item, Field(item, side, filled: false), currency, seed).Item;
                Assert.Equal(rarity, after.Rarity);
                var added = Assert.Single(after.Mods, m => !item.Mods.Any(old => ReferenceEquals(old, m)));
                Assert.Equal(side, game.Items.Mods.ByHash(added.Hash)!.GenerationType);
                Assert.Equal(item.Mods, after.Mods.Where(m => !ReferenceEquals(m, added)), ReferenceEqualityComparer.Instance);
                Assert.Equal(item.FracturedIndexes().Select(i => item.Mods[i]), after.FracturedIndexes().Select(i => after.Mods[i]));
            }
    }

    [GameDataFact]
    public void Alteration_RerollsOnlySelected() => AssertRerolls(Ring(ItemRarity.Magic, Life, Fire), Alteration);

    [GameDataFact]
    public void Chaos_RerollsOnlySelected() => AssertRerolls(Ring(ItemRarity.Rare, "AddedColdDamage3", Life, Cold, Fire), Chaos);

    void AssertRerolls(Item item, ForgeCurrency currency)
    {
        foreach (var field in Fields(item).Where(f => f.Mod is not null))
        {
            var results = new HashSet<ushort>();
            for (int seed = 0; seed < 50; seed++)
            {
                Item after = Craft(item, field.Index, currency, seed).Item;
                AssertOthersKept(item, after, field.ModIndex!.Value);
                Assert.Equal((item.Rarity, item.NameWords), (after.Rarity, after.NameWords));
                var added = after.Mods[field.ModIndex.Value];
                Assert.NotSame(item.Mods[field.ModIndex.Value], added);
                Assert.Equal(field.Side, game.Items.Mods.ByHash(added.Hash)!.GenerationType);
                results.Add(added.Hash);
            }
            Assert.True(results.Count > 5);
        }
    }

    [GameDataFact]
    public void Divine_KeepsTier()
    {
        Item item = Ring(ItemRarity.Rare, Life, Fire, Cold);
        int field = FieldOf(item, Fire), at = Fields(item)[field].ModIndex!.Value;
        var values = new HashSet<int>();
        for (int seed = 0; seed < 50; seed++)
        {
            Item after = Craft(item, field, Divine, seed).Item;
            AssertOthersKept(item, after, at);
            Assert.Equal(item.Mods[at].Hash, after.Mods[at].Hash);
            values.Add(after.Mods[at].Values.Single());
        }
        var (min, max) = game.Mod(Fire).RangeAt(0);
        Assert.Equal(Enumerable.Range(min, max - min + 1), values.Order());
    }

    [GameDataFact]
    public void Annulment_RemovesAndKeepsRarity()
    {
        foreach (var rarity in new[] { ItemRarity.Magic, ItemRarity.Rare })
        {
            Item item = Ring(rarity, Life, Fire);
            Item after = Craft(item, FieldOf(item, Life), Annulment).Item;
            Assert.Equal(rarity, after.Rarity);
            Assert.Equal(item.Mods.Where(m => m.Hash != game.Mod(Life).Hash), after.Mods, ReferenceEqualityComparer.Instance);
            after = Craft(after, FieldOf(after, Fire), Annulment).Item;
            Assert.Equal(rarity, after.Rarity);
            Assert.DoesNotContain(after.Mods, m => m.Section == ModSection.Explicit);
        }
    }

    [GameDataFact]
    public void Conflict_MovesOneTier()
    {
        foreach (var rarity in new[] { ItemRarity.Magic, ItemRarity.Rare })
        {
            Item item = Ring(rarity, Life, Fire);
            int field = FieldOf(item, Life), at = Fields(item)[field].ModIndex!.Value;
            var tiers = ForgeItem.Tiers(game.Mod(Life), item, game.Items, game.Rolls);
            int tier = tiers.ToList().IndexOf(game.Mod(Life));
            foreach (var (chance, next) in new[] { (1.0, tier - 1), (0.0, tier + 1) })
            {
                Item after = Craft(item, field, Conflict, conflictUpgradeChance: chance).Item;
                Assert.Equal(tiers[next].Hash, after.Mods[at].Hash);
                AssertOthersKept(item, after, at);
            }
        }
    }

    [GameDataFact]
    public void Conflict_LossAtTheLowestTier_ChangesNothing()
    {
        Item item = Ring(ItemRarity.Rare, "IncreasedLife0");
        Assert.Equal(game.Mod("IncreasedLife0"), ForgeItem.Tiers(game.Mod("IncreasedLife0"), item, game.Items, game.Rolls)[^1]);
        var outcome = Craft(item, 0, Conflict, conflictUpgradeChance: 0);
        Assert.Same(item, outcome.Item);
        Assert.Contains("lowest tier", outcome.Message);
    }

    [GameDataFact]
    public void Conflict_BestTierForTheItemLevel_Refused()
    {
        Item item = Ring(ItemRarity.Rare, Life);
        var best = ForgeItem.Tiers(game.Mod(Life), item, game.Items, game.Rolls)[0];
        AssertRefused(BestTier, Ring(ItemRarity.Rare, best.Id), 0, Conflict);
        AssertRefused(BestTier, item with { ItemLevel = (byte)game.Mod(Life).Level }, 0, Conflict);
    }

    [GameDataFact]
    public void BenchCrafted_OnlyConflictIsRefused()
    {
        const string id = "StrIntMasterItemGenerationCanHaveMultipleCraftedMods";
        Item item = Ring(ItemRarity.Rare, Life, id);
        int field = FieldOf(item, id);
        AssertRefused(NoCandidate, item, field, Conflict);
        foreach (var currency in new[] { Chaos, Divine, Annulment }) Craft(item, field, currency);
    }

    [GameDataFact]
    public void Locked_FieldRefusedByAll()
    {
        Item[] items = [Ring(ItemRarity.Rare, Life, Fire) with { FracturedCount = 1 },
            Ring(ItemRarity.Rare, Life, "StrMasterItemGenerationCannotChangePrefixes"),
            Ring(ItemRarity.Magic, Life, "StrMasterItemGenerationCannotChangePrefixes")];
        foreach (Item item in items)
            foreach (var currency in FieldCurrencies)
                AssertRefused(Locked, item, FieldOf(item, Life), currency);
    }

    [GameDataFact]
    public void Locked_OtherFieldsStillWork()
    {
        const string protect = "StrMasterItemGenerationCannotChangePrefixes";
        Item item = Ring(ItemRarity.Rare, Life, Fire, protect);
        // The protecting modifier itself is a suffix like any other.
        foreach (string suffix in new[] { Fire, protect })
            foreach (var currency in new[] { Chaos, Divine, Annulment })
                Assert.Same(item.Mods.Single(m => m.Hash == game.Mod(Life).Hash),
                    Craft(item, FieldOf(item, suffix), currency).Item.Mods.Single(m => m.Hash == game.Mod(Life).Hash));
        Craft(item, FieldOf(item, Fire), Conflict);
        Craft(item, Field(item, P, filled: false), Exalted);
        Craft(item, Field(item, S, filled: false), Exalted);
    }

    [GameDataFact]
    public void Locked_CannotRollAttack_StaysInForceWhileRerollingItself()
    {
        Item sword = game.Base("Lion Sword", 86);
        Item item = With(sword, ItemRarity.Rare, CannotRollAttack);
        bool Attack(ItemMod mod) => game.Items.Mods.ByHash(mod.Hash)!.Tags.Contains("attack");
        Assert.Contains(game.Rolls.AffixesToAdd(sword, (0, 3)), p => p.Mod.Tags.Contains("attack"));
        for (int seed = 0; seed < 500; seed++)
        {
            Assert.DoesNotContain(Craft(item, FieldOf(item, CannotRollAttack), Chaos, seed).Item.Mods.Where(m => m.Section == ModSection.Explicit), Attack);
            Assert.DoesNotContain(Craft(item, Field(item, S, filled: false), Exalted, seed).Item.Mods.Where(m => m.Section == ModSection.Explicit), Attack);
        }
    }

    [GameDataFact]
    public void Add_EmptyPool_Refuses()
    {
        (Item, int, ForgeCurrency)[] crafts = [(Ring(ItemRarity.Normal), 0, Transmutation), (Ring(ItemRarity.Magic, Fire), 0, Augmentation),
            (Ring(ItemRarity.Magic, Fire), 0, Regal), (Ring(ItemRarity.Rare, Fire), 0, Exalted),
            (Ring(ItemRarity.Magic, Life), 0, Alteration), (Ring(ItemRarity.Rare, Life), 0, Chaos)];
        foreach (var (item, field, currency) in crafts)
        {
            Craft(item, field, currency);
            ItemRolls.WithAffixFilter(_ => [], () => { AssertRefused(NoCandidate, item, field, currency); return 0; });
        }
    }

    [GameDataFact]
    public void Draw_FollowsTheWeights()
    {
        var rules = Rules();
        var random = new Random(1);
        int fire = 0;
        for (int i = 0; i < 4_000; i++)
            if (ItemRolls.WithAffixFilter(_ => [(game.Mod(Fire), 300), (game.Mod(Cold), 100)],
                () => rules.Apply(Ring(ItemRarity.Rare), 3, Exalted, random))!.Item.Mods[^1].Hash == game.Mod(Fire).Hash) fire++;
        Assert.InRange(fire, 2_880, 3_120);
    }

    [GameDataFact]
    public void Add_SideOverItsLimit_Refused()
    {
        Item item = Ring(ItemRarity.Rare, Life, "AddedColdDamage3", "AddedFireDamage3");
        item = game.Rolls.AddAffix(item, (4, 0), new Random(1))!;
        Assert.DoesNotContain(Fields(item), f => f.Side == P && f.Mod is null);
        AssertRefused(NeedsEmpty, item, 3, Exalted);
        AssertRefused(NoCandidate, item, 3, Chaos); // Even without the modifier the side is full.
        Craft(item, 3, Annulment);
    }

    static ItemMod[] Section(Item item, ModSection section) => [.. item.Mods.Where(m => m.Section == section)];

    static bool Same(IEnumerable<ItemMod> a, IEnumerable<ItemMod> b) => a.SequenceEqual(b, ReferenceEqualityComparer.Instance);

    /// <summary>What a Vaal Orb made of the item, told from the item alone; its message must say the same.</summary>
    string Corrupt(Item item, int seed)
    {
        var (after, message) = Craft(item, 0, Vaal, seed);
        Assert.True(after.Corrupted);
        // The very result of the game's orb.
        Assert.Equal(JsonSerializer.Serialize(VaalCorruption.Apply(game.Items, game.Rolls, game.Uniques, null, game.Drops.UniqueWeight, item, new Random(seed))),
            JsonSerializer.Serialize(after));
        if (after.Rarity == ItemRarity.Unique)
        {
            Assert.Equal($"The item turned into {game.Uniques.DefinitionOf(after)!.Name} and is now corrupted.", message);
            return "unique";
        }
        if (!Same(Section(item, ModSection.Explicit), Section(after, ModSection.Explicit)))
        {
            Assert.Equal("The item was rerolled into a corrupted rare.", message);
            Assert.Equal(ItemRarity.Rare, after.Rarity);
            return "rare";
        }
        Assert.Equal(item.Rarity, after.Rarity);
        if (!Same(Section(item, ModSection.Implicit), Section(after, ModSection.Implicit)))
        {
            Assert.Equal("The item is now corrupted and has a new implicit modifier.", message);
            return "implicit";
        }
        if (!item.Sockets.SequenceEqual(after.Sockets))
        {
            Assert.Equal("The item is now corrupted and a white socket got a colour.", message);
            Assert.Equal(item.Sockets.Count(s => s.Colour == SocketColour.White) - 1, after.Sockets.Count(s => s.Colour == SocketColour.White));
            return "socket";
        }
        Assert.Equal("The item is now corrupted; nothing else changed.", message);
        return "nothing";
    }

    [GameDataFact]
    public void Vaal_Ring_HasTheGamesOutcomes()
    {
        foreach (var rarity in new[] { ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare })
        {
            // Without sockets the socket outcome changes nothing, so "nothing" is twice as likely.
            var outcomes = Enumerable.Range(0, 400).CountBy(seed => Corrupt(game.Rolled("Diamond Ring", 86, rarity, 1), seed)).ToDictionary();
            Assert.Equal(["implicit", "nothing", "rare"], outcomes.Keys.Order());
            Assert.InRange(outcomes["nothing"], 160, 240);
            Assert.InRange(outcomes["implicit"], 70, 130);
        }
    }

    [GameDataFact]
    public void Vaal_WhiteSocket_GetsAColour()
    {
        Item armour = game.Rolled("Vaal Regalia", 86, ItemRarity.Rare, 1) with
        {
            Sockets = [new(SocketColour.White), new(SocketColour.Blue), new(SocketColour.White)],
            Links = [3],
        };
        Assert.Equal(["implicit", "nothing", "rare", "socket"], Enumerable.Range(0, 100).Select(seed => Corrupt(armour, seed)).Distinct().Order());
    }

    [GameDataFact]
    public void Vaal_Jewel_MayBecomeAUnique()
    {
        var names = new HashSet<string>();
        var outcomes = new HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            Item jewel = game.Rolled("Cobalt Jewel", 86, ItemRarity.Rare, 1);
            string outcome = Corrupt(jewel, seed);
            outcomes.Add(outcome);
            if (outcome == "unique") names.Add(game.Uniques.DefinitionOf(Craft(jewel, 0, Vaal, seed).Item)!.Name);
        }
        Assert.Equal(["implicit", "nothing", "rare", "unique"], outcomes.Order());
        Assert.True(names.Count > 1);
    }

    [GameDataFact]
    public void Vaal_PrefixesCannotBeChanged_KeepsThemInTheRare()
    {
        Item item = Ring(ItemRarity.Rare, Life, Fire, "StrMasterItemGenerationCannotChangePrefixes");
        int rares = 0;
        for (int seed = 0; seed < 100; seed++)
        {
            if (Corrupt(item, seed) != "rare") continue;
            rares++;
            Item after = Craft(item, 0, Vaal, seed).Item;
            Assert.Contains(item.Mods.Single(m => m.Hash == game.Mod(Life).Hash), after.Mods, ReferenceEqualityComparer.Instance);
            Assert.DoesNotContain(item.Mods.Single(m => m.Hash == game.Mod(Fire).Hash), after.Mods, ReferenceEqualityComparer.Instance);
        }
        Assert.True(rares > 0);
    }

    [GameDataFact]
    public void Vaal_Refused()
    {
        AssertRefused(VaalRefused, Ring(ItemRarity.Rare, Life) with { Vestigial = true }, 0, Vaal);
        AssertRefused(VaalRefused, game.Base(t => t.Components.Contains("Mods") && !t.CanBeCorrupted, 86), 0, Vaal);
        AssertRefused(VaalRefused, Ring(ItemRarity.Rare, Life) with { TypeHash = 0 }, 0, Vaal);
    }

    /// <summary>The rules ask the orb once and roll later, so no roll may refuse.</summary>
    [GameDataFact]
    public void Vaal_EveryAcceptedBase_WhateverTheRoll()
    {
        var bases = game.Items.All.Where(t => t.Supported).Select(t => ItemCatalog.Create(t, random: new Random(1)) with { ItemLevel = 86 })
            .Where(i => ForgeItem.Refusal(i, game.Items, game.Rolls) is null).ToList();
        Assert.True(bases.Count > 500);
        foreach (Item item in bases)
            for (int seed = 0; seed < 12; seed++) Craft(item, 0, Vaal, seed);
    }

    [GameDataFact]
    public void Apply_EndsHinekorasLock_OnlyWhenTheItemChanged()
    {
        Item item = Ring(ItemRarity.Rare, "IncreasedLife0") with { Foreseeing = true, ForeseeSeed = 7 };
        foreach (var (field, currency) in new[] { (0, Chaos), (0, Divine), (0, Annulment), (1, Exalted), (0, Vaal) })
        {
            Item after = Craft(item, field, currency).Item;
            Assert.Equal((false, 0u), (after.Foreseeing, after.ForeseeSeed));
        }
        Assert.Same(item, Craft(item, 0, Conflict, conflictUpgradeChance: 0).Item);
    }

    /// <summary>The caller refuses these items first; the rules still answer without an exception.</summary>
    [GameDataFact]
    public void ItemsTheForgeRefuses_NeverThrow()
    {
        Item rare = game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1);
        Item[] items = [rare with { Identified = false }, rare with { Rarity = ItemRarity.Unique }, rare with { Mirrored = true },
            rare with { Vestigial = true }, rare with { TypeHash = 0 }, rare with { FracturedCount = 200 },
            rare with { Mods = [.. rare.Mods, new(ModSection.Explicit, 0, [])] },
            game.Base("Divine Life Flask", 86), game.Base(t => t.Class == "Map", 86), game.Base("Large Cluster Jewel", 86),
            game.Base("Composite Ring", 86), game.Base("Murderous Eye Jewel", 86)];
        foreach (Item item in items)
            foreach (var currency in Enum.GetValues<ForgeCurrency>())
                for (int field = -1; field <= Fields(item).Count; field++)
                    Assert.Equal(Rules().Refusal(item, field, currency) is null, Rules().Apply(item, field, currency, new Random(1)) is not null);
    }

    [Fact]
    public void MetadataId_InEnumOrder() => Assert.Equal(
        ["CurrencyUpgradeToMagic", "CurrencyAddModToMagic", "CurrencyUpgradeMagicToRare", "CurrencyAddModToRare", "CurrencyRerollMagic",
            "CurrencyRerollRare", "CurrencyConflictOrb", "CurrencyModValues", "CurrencyRemoveMod", "CurrencyCorrupt"],
        Enum.GetValues<ForgeCurrency>().Select(c => ForgeRules.MetadataId(c)["Metadata/Items/Currency/".Length..]));
}
