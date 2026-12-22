using GameServer.Core.Protocol.Instance;
using Xunit.Abstractions;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

/// <summary>Thousands of random crafts on real bases; after each one the item must still be a legal one.</summary>
[Collection(GameDataCollection.Name)]
public class ForgeRulesSweepTests(GameFixture game, ITestOutputHelper output)
{
    const int Crafts = 5_000;

    static readonly string[] BenchMods = ["StrMasterItemGenerationCannotChangePrefixes", "DexMasterItemGenerationCannotChangeSuffixes",
        "IntMasterItemGenerationCannotRollAttackAffixes", "StrDexMasterItemGenerationCannotRollCasterAffixes"];

    [GameDataTheory]
    [InlineData("Diamond Ring", 1)]
    [InlineData("Vaal Regalia", 2)]
    [InlineData("Lion Sword", 3)]
    [InlineData("Spike-Point Arrow Quiver", 4)]
    [InlineData("Leather Belt", 5)]
    [InlineData("Cobalt Jewel", 6)]
    public void Sweep(string name, int seed)
    {
        var random = new Random(seed);
        var rules = game.Rules();
        var currencies = Enum.GetValues<ForgeCurrency>();
        int[] applied = new int[currencies.Length], refused = new int[currencies.Length];
        var reasons = new Dictionary<string, int>();
        Item item = NewItem(name, random);
        while (applied.Sum() < Crafts)
        {
            var currency = currencies[random.Next(currencies.Length)];
            if (currency == Vaal && random.Next(10) > 0) continue; // It ends an item's crafting.
            var fields = ForgeItem.Fields(item, game.Items, game.Rolls);
            int field = random.Next(-1, fields.Count + 1);
            var mods = item.Mods.ToArray();

            string? refusal = rules.Refusal(item, field, currency);
            var listed = rules.Candidates(item, field);
            var outcome = rules.Apply(item, field, currency, random);

            Assert.Equal(mods, item.Mods, ReferenceEqualityComparer.Instance);
            Assert.Equal(refusal is null, outcome is not null);
            if (outcome is null)
            {
                refused[(int)currency]++;
                reasons[refusal!] = reasons.GetValueOrDefault(refusal!) + 1;
            }
            else
            {
                applied[(int)currency]++;
                if (currency is Transmutation or Augmentation or Regal or Exalted or Alteration or Chaos)
                    AssertListed(listed, item, outcome.Item);
                // A corrupted jewel may be a unique one, with modifiers of its own.
                if (outcome.Item.Rarity != ItemRarity.Unique) AssertLegal(outcome.Item);
                if (currency != Vaal) AssertOnlyTheFieldChanged(item, outcome.Item, fields[field], currency);
                item = outcome.Item;
            }
            // Also now and then, so that every kind of start is seen often.
            if (item.Corrupted && random.Next(3) == 0 || random.Next(60) == 0) item = NewItem(name, random);
        }
        output.WriteLine($"{name}: {applied.Sum()} applied, {refused.Sum()} refused");
        foreach (var currency in currencies) output.WriteLine($"  {currency}: {applied[(int)currency]} applied, {refused[(int)currency]} refused");
        foreach (var (reason, count) in reasons.OrderByDescending(r => r.Value)) output.WriteLine($"  {count} x {reason}");
        // Every modifier of a basic jewel has only one tier.
        ForgeCurrency[] never = name == "Cobalt Jewel" ? [Conflict] : [];
        Assert.Equal(never, currencies.Where(c => applied[(int)c] == 0));
    }

    /// <summary>The modifier the craft brought is one of those listed for the field beforehand.</summary>
    void AssertListed(IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> listed, Item before, Item after)
    {
        var added = after.Mods.Except(before.Mods, ReferenceEqualityComparer.Instance).Cast<ItemMod>().Single();
        Assert.Contains(game.Items.Mods.ByHash(added.Hash), listed.Select(c => c.Mod));
    }

    /// <summary>Any item level, normal to rare, some influenced, fractured or with a bench-crafted metamod.</summary>
    Item NewItem(string name, Random random)
    {
        Item item = game.Base(name, random.Next(1, 101));
        if (random.Next(4) == 0) item = item with { Influences = (ItemInfluence)(1 << random.Next(6)) };
        item = game.Rolls.Roll(item, (ItemRarity)random.Next((int)ItemRarity.Normal, (int)ItemRarity.Rare + 1), random);
        if (item.Rarity == ItemRarity.Rare && random.Next(4) == 0) item = item with { FracturedCount = 1 };
        if (item.Rarity == ItemRarity.Rare && random.Next(3) == 0)
        {
            var bench = game.Mod(BenchMods[random.Next(BenchMods.Length)]);
            if (ForgeItem.Fields(item, game.Items, game.Rolls).Any(f => f.Side == bench.GenerationType && f.Mod is null))
                item = game.Rolls.AddExplicit(item, bench, random);
        }
        return item;
    }

    void AssertLegal(Item item)
    {
        var mods = item.Mods.Where(m => m.Section == ModSection.Explicit).Select(m => game.Items.Mods.ByHash(m.Hash)!).ToList();
        (int prefixes, int suffixes) = item.Rarity == ItemRarity.Magic ? (1, 1) : game.Rolls.RareMaxAffixes(item);
        Assert.True(mods.Count(m => m.GenerationType == ItemRolls.Prefix) <= prefixes);
        Assert.True(mods.Count(m => m.GenerationType == ItemRolls.Suffix) <= suffixes);
        var families = mods.SelectMany(m => m.Families).ToList();
        Assert.Equal(families.Count, families.Distinct().Count());
        Assert.All(mods, m => Assert.True(m.Level <= item.ItemLevel));
    }

    static void AssertOnlyTheFieldChanged(Item before, Item after, ForgeField field, ForgeCurrency currency)
    {
        Assert.False(field.Locked);
        if (field.ModIndex is not { } at)
        {
            var added = after.Mods.Except(before.Mods, ReferenceEqualityComparer.Instance).ToList();
            Assert.Single(added);
            Assert.Equal(before.Mods, after.Mods.Where(m => !ReferenceEquals(m, added[0])), ReferenceEqualityComparer.Instance);
        }
        else if (currency == Annulment)
            Assert.Equal(before.Mods.Where((_, i) => i != at), after.Mods, ReferenceEqualityComparer.Instance);
        else
        {
            Assert.Equal(before.Mods.Count, after.Mods.Count);
            Assert.Equal(before.Mods.Where((_, i) => i != at), after.Mods.Where((_, i) => i != at), ReferenceEqualityComparer.Instance);
        }
        Assert.Equal(before.FracturedIndexes().Select(i => before.Mods[i]), after.FracturedIndexes().Select(i => after.Mods[i]), ReferenceEqualityComparer.Instance);
        Assert.Equal(currency switch { Transmutation => ItemRarity.Magic, Regal => ItemRarity.Rare, _ => before.Rarity }, after.Rarity);
        // Nothing else about the item changes, except the name a Regal Orb gives.
        Assert.Equal(before, after with { Mods = before.Mods, Rarity = before.Rarity, NameWords = currency == Regal ? before.NameWords : after.NameWords });
    }
}
