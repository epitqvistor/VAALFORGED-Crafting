using System.Text;
using GameServer.Core.Protocol.Instance;
using Xunit.Abstractions;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

[Collection(GameDataCollection.Name)]
public class ForgePoolTests(GameFixture game, ITestOutputHelper output)
{
    const int P = ItemRolls.Prefix, S = ItemRolls.Suffix;
    const string Life = "IncreasedLife3", Fire = "FireResist3", Cold = "ColdResist3";

    Item Ring(ItemRarity rarity, params string[] mods) =>
        mods.Aggregate(game.Base("Diamond Ring", 86) with { Rarity = rarity }, (i, mod) => game.Rolls.AddExplicit(i, game.Mod(mod), new Random(1)));

    int Field(Item item, int side, bool filled) =>
        ForgeItem.Fields(item, game.Items, game.Rolls).First(f => f.Side == side && f.Mod is not null == filled).Index;

    IReadOnlyList<PoolFamily> Pool(Item item, int field) => ForgePool.For(item, field, game.Rules(), game.Text);

    [GameDataTheory]
    [InlineData(P, false)]
    [InlineData(S, false)]
    [InlineData(P, true)]
    [InlineData(S, true)]
    public void Chances_SumToOne(int side, bool filled)
    {
        Item item = Ring(ItemRarity.Rare, Life, Fire);
        var families = Pool(item, Field(item, side, filled));

        Assert.NotEmpty(families);
        Assert.Equal(1, families.Sum(f => f.Chance), 1e-9);
        Assert.All(families, f => Assert.Equal(f.Chance, f.Tiers.Sum(t => t.Chance), 1e-9));
        Assert.Equal(families.Select(f => f.Chance).OrderDescending(), families.Select(f => f.Chance));
        Assert.All(families, f => Assert.Equal(f.Tiers.Select(t => t.Level).OrderDescending(), f.Tiers.Select(t => t.Level)));
    }

    [GameDataFact]
    public void Family_IsNamedByItsBestTier()
    {
        Item item = Ring(ItemRarity.Rare);
        var life = Pool(item, Field(item, P, filled: false)).Single(f => f.Tiers.Any(t => t.Name == game.Mod(Life).Name));
        var tiers = ForgeItem.Tiers(game.Mod(Life), item, game.Items, game.Rolls);

        Assert.Equal(tiers.Select(m => (m.Name, m.Level)), life.Tiers.Select(t => (t.Name, t.Level)));
        Assert.Equal(tiers.Select(game.Text.Range), life.Tiers.Select(t => string.Join('\n', t.Lines)));
        Assert.Equal(game.Text.Range(tiers[0]), life.Text);
        Assert.Matches(@"^\+\(\d+-\d+\) to maximum Life$", life.Text);
    }

    [GameDataFact]
    public void Family_TextJoinsTheLines()
    {
        Item item = game.Base("Vaal Regalia", 86) with { Rarity = ItemRarity.Rare };
        var hybrids = Pool(item, Field(item, P, filled: false)).Where(f => f.Tiers[0].Lines.Count > 1).ToList();

        Assert.NotEmpty(hybrids);
        Assert.All(hybrids, f => Assert.Equal(string.Join(", ", f.Tiers[0].Lines), f.Text));
    }

    [GameDataFact]
    public void TierChance_IsItsShareOfTheWeights()
    {
        Item item = Ring(ItemRarity.Rare);
        int field = Field(item, P, filled: false);
        var candidates = game.Rules().Candidates(item, field);
        double total = candidates.Sum(c => (long)c.Weight);
        // Added fire damage on rings: its low tiers are likelier than its high ones.
        Assert.Contains(candidates.GroupBy(c => ForgeItem.FamilyKey(c.Mod)), f => f.DistinctBy(c => c.Weight).Count() > 1);

        Assert.Equal(candidates.Select(c => (Tier(c.Mod), c.Weight / total)).OrderBy(c => c),
            Pool(item, field).SelectMany(f => f.Tiers).Select(t => ((t.Name, t.Level, string.Join('\n', t.Lines)), t.Chance)).OrderBy(c => c));

        (string, int, string) Tier(ModCatalog.Mod mod) => (mod.Name, mod.Level, game.Text.Range(mod));
    }

    /// <summary>Every accepted base (one per set of tags, which decide what rolls), without influence, with each influence
    /// and with each pair.</summary>
    [GameDataFact]
    public void FamilyTexts_AreDistinctInEveryList()
    {
        ItemInfluence[] single = [.. Enumerable.Range(0, 6).Select(i => (ItemInfluence)(1 << i))];
        ItemInfluence[] influences = [default, .. single, .. single.SelectMany((a, i) => single.Skip(i + 1).Select(b => a | b))];
        var bases = game.Items.All.Where(t => t.Supported).DistinctBy(t => (t.Class, string.Join(' ', t.Tags)))
            .Select(t => ItemCatalog.Create(t, random: new Random(1)) with { ItemLevel = 100, Identified = true, Rarity = ItemRarity.Rare })
            .Where(i => ForgeItem.Refusal(i, game.Items, game.Rolls) is null).ToList();
        int lists = 0;
        var same = new SortedSet<string>();
        foreach (Item item in bases)
            foreach (var influence in influences)
                foreach (int side in new[] { P, S })
                {
                    Item influenced = item with { Influences = influence };
                    lists++;
                    foreach (var twins in Pool(influenced, Field(influenced, side, filled: false)).GroupBy(f => f.Text).Where(g => g.Count() > 1))
                        same.Add($"{twins.Key}: {string.Join(" | ", twins.Select(f => f.Tiers[0].Name))} ({game.Items.ByHash(item.TypeHash)!.Name}, {influence})");
                }

        output.WriteLine($"{bases.Count} bases, {lists} lists");
        Assert.Empty(same);
    }

    /// <summary>The one pair of families the game words alike: the Shaper's and the Crusader's maximum Mana on body armour.</summary>
    [GameDataFact]
    public void FamilyText_SharedByTwo_NamesTheBestTier()
    {
        Item item = game.Base("Vaal Regalia", 86) with { Rarity = ItemRarity.Rare, Influences = ItemInfluence.Shaper | ItemInfluence.Crusader };
        string[] mana = [.. Pool(item, Field(item, P, filled: false)).Select(f => f.Text).Where(t => t.Contains("increased maximum Mana")).Order()];
        Assert.Equal(["(12-15)% increased maximum Mana (Crusader's)", "(12-15)% increased maximum Mana (The Shaper's)"], mana);
    }

    [GameDataFact]
    public void Chances_MatchRolls()
    {
        const int Rerolls = 100_000;
        Item item = Ring(ItemRarity.Rare, Life, Fire);
        int field = Field(item, P, filled: true);
        var families = Pool(item, field);
        var familyOf = families.SelectMany(f => f.Tiers.Select(t => (Tier: (t.Name, t.Level, string.Join('\n', t.Lines)), Family: f)))
            .ToDictionary(p => p.Tier, p => p.Family);
        var rolled = families.ToDictionary(f => f, _ => 0);
        var rules = game.Rules();
        var random = new Random(7);

        for (int i = 0; i < Rerolls; i++)
        {
            var made = rules.Apply(item, field, Chaos, random)!.Item;
            var mod = ForgeItem.Fields(made, game.Items, game.Rolls)[field].Mod!;
            rolled[familyOf[(mod.Name, mod.Level, game.Text.Range(mod))]]++;
        }

        var common = families.Where(f => f.Chance > 0.01).ToList();
        Assert.NotEmpty(common);
        Assert.All(common, f => Assert.Equal(f.Chance, rolled[f] / (double)Rerolls, 0.007));
    }

    [GameDataTheory]
    [InlineData(P)]
    [InlineData(S)]
    public void NormalItem_UsesTransmutationPool(int side) => AssertPool(Ring(ItemRarity.Normal), side, filled: false, Transmutation);

    [GameDataFact]
    public void MagicItem_FreeSide_UsesAugmentationPool() => AssertPool(Ring(ItemRarity.Magic, Life), S, filled: false, Augmentation);

    [GameDataFact]
    public void FullMagicItem_UsesRegalPool()
    {
        Item item = Ring(ItemRarity.Magic, Life, Fire);
        AssertPool(item, P, filled: false, Regal);
        AssertPool(item, S, filled: false, Regal);
    }

    [GameDataFact]
    public void RareItem_EmptyField_UsesExaltedPool() => AssertPool(Ring(ItemRarity.Rare, Life), S, filled: false, Exalted);

    [GameDataFact]
    public void FilledField_UsesAlterationOrChaosPool()
    {
        AssertPool(Ring(ItemRarity.Magic, Life), P, filled: true, Alteration);
        AssertPool(Ring(ItemRarity.Rare, Life, Fire), S, filled: true, Chaos);
    }

    /// <summary>The list is that of the currency: every craft with it adds a listed modifier, and the common ones all come.</summary>
    void AssertPool(Item item, int side, bool filled, ForgeCurrency currency)
    {
        var rules = game.Rules();
        int field = Field(item, side, filled);
        var candidates = rules.Candidates(item, field);
        Assert.NotEmpty(candidates);
        Assert.All(candidates, c => Assert.Equal(side, c.Mod.GenerationType));
        var listed = candidates.Select(c => c.Mod).ToHashSet();
        var random = new Random(3);
        var seen = new HashSet<ModCatalog.Mod>();
        for (int i = 0; i < 2_000; i++)
        {
            var made = rules.Apply(item, field, currency, random)!.Item;
            var mod = made.Mods.Except(item.Mods, ReferenceEqualityComparer.Instance).Cast<ItemMod>().Single();
            seen.Add(game.Items.Mods.ByHash(mod.Hash)!);
        }
        Assert.Subset(listed, seen);
        long total = candidates.Sum(c => (long)c.Weight);
        Assert.All(candidates.Where(c => c.Weight > total / 100), c => Assert.Contains(c.Mod, seen));
    }

    [GameDataFact]
    public void Locked_IsEmpty()
    {
        Item fractured = Ring(ItemRarity.Rare, Life, Fire) with { FracturedCount = 1 };
        AssertEmpty(fractured, Field(fractured, P, filled: true));
        Item protectedByMetamod = Ring(ItemRarity.Rare, Life, "DexMasterItemGenerationCannotChangeSuffixes", Fire);
        foreach (var field in ForgeItem.Fields(protectedByMetamod, game.Items, game.Rolls).Where(f => f.Locked))
            AssertEmpty(protectedByMetamod, field.Index);
        Assert.Contains(ForgeItem.Fields(protectedByMetamod, game.Items, game.Rolls), f => f.Locked);
    }

    [GameDataFact]
    public void Refused_IsEmpty()
    {
        AssertEmpty(Ring(ItemRarity.Rare, Life) with { Corrupted = true }, 0);
        AssertEmpty(Ring(ItemRarity.Rare, Life) with { Corrupted = true }, 1);
        foreach (int field in new[] { int.MinValue, -1, 6, int.MaxValue }) AssertEmpty(Ring(ItemRarity.Rare, Life), field);
        AssertEmpty(Ring(ItemRarity.Unique), 0);
    }

    void AssertEmpty(Item item, int field)
    {
        Assert.Empty(game.Rules().Candidates(item, field));
        Assert.Empty(Pool(item, field));
    }

    [GameDataFact]
    public void Pages_FitAndKeepOrder()
    {
        Item item = game.Base("Vaal Regalia", 86) with { Rarity = ItemRarity.Rare };
        var pool = Pool(item, Field(item, P, filled: false));
        IReadOnlyList<PoolFamily> many = [.. Enumerable.Repeat(pool, 30).SelectMany(f => f)];

        AssertPages(pool, ForgeProtocol.PoolPageBytes);
        Assert.True(AssertPages(pool, 4_000) > 2);
        Assert.True(AssertPages(many, ForgeProtocol.PoolPageBytes) > 2);
    }

    /// <summary>The header values with the longest text, so that a page is as large as it can be.</summary>
    static int Bytes(IReadOnlyList<PoolFamily> families) => Encoding.UTF8.GetByteCount(ForgeJson.Write(
        new PoolPage(long.MinValue, long.MinValue, int.MinValue, int.MinValue, int.MinValue, families)));

    static int AssertPages(IReadOnlyList<PoolFamily> all, int maxBytes)
    {
        var pages = ForgePool.Pages(all, maxBytes);
        Assert.Equal(all, pages.SelectMany(p => p), ReferenceEqualityComparer.Instance);
        Assert.All(pages, p => Assert.True(Bytes(p) <= maxBytes, $"{Bytes(p)} > {maxBytes}"));
        // No page was closed while the next family still fitted.
        for (int i = 1; i < pages.Count; i++) Assert.True(Bytes([.. pages[i - 1], pages[i][0]]) > maxBytes);
        return pages.Count;
    }

    [GameDataFact]
    public void Pages_EmptyList_IsOneEmptyPage() => Assert.Empty(Assert.Single(ForgePool.Pages([], ForgeProtocol.PoolPageBytes)));

    [GameDataFact]
    public void Pages_FamilyTooLargeForAPage_GoesAlone()
    {
        Item item = Ring(ItemRarity.Rare);
        var pool = Pool(item, Field(item, P, filled: false));

        var pages = ForgePool.Pages(pool, 1);

        Assert.Equal(pool, pages.Select(Assert.Single), ReferenceEqualityComparer.Instance);
    }

    /// <summary>Every family of every prefix and suffix there is, with all its tiers, so whatever any base can roll is
    /// no larger than one of these.</summary>
    [GameDataFact]
    public void Pages_NoFamilyCanBeLargerThanAPage()
    {
        const double LongChance = 1.0 / 300_000;
        var largest = game.Items.Mods.All.Where(m => m.GenerationType is P or S).GroupBy(ForgeItem.FamilyKey)
            .Select(g => new PoolFamily(g.Select(game.Text.Range).MaxBy(r => r.Length)!, LongChance,
                [.. g.Select(m => new PoolTier(m.Name, m.Level, game.Text.Range(m).Split('\n'), LongChance))]))
            .Max(f => Bytes([f]));

        output.WriteLine($"Largest possible family: {largest} bytes of {ForgeProtocol.PoolPageBytes}");
        Assert.True(largest <= ForgeProtocol.PoolPageBytes);
    }
}
