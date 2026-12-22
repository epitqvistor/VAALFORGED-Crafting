using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>What a craft made: the item as it is now and a sentence for the window. The orb is used up in every case.</summary>
internal sealed record ForgeOutcome(Item Item, string Message);

/// <summary>What one orb does to one field. Pure: no player, no payment, and the item given is never changed.
/// <see cref="ForgeItem.Refusal"/> comes first; these rules do not repeat it.</summary>
/// <param name="uniqueWeight">How likely a corrupted jewel becomes each unique, <see cref="ItemDrops.UniqueWeight(string)"/>.</param>
/// <param name="conflictUpgradeChance">The chance, 0 to 1, that an Orb of Conflict raises the tier.</param>
internal sealed class ForgeRules(ItemCatalog items, ItemRolls rolls, UniqueCatalog uniques, Func<string, double> uniqueWeight,
    double conflictUpgradeChance)
{
    public const string Corrupted = "This item is corrupted and can no longer be forged.";
    const string NoCandidate = "No modifier can roll here.";

    public ItemCatalog Items => items;
    public ItemRolls Rolls => rolls;
    public UniqueCatalog Uniques => uniques;

    /// <summary>Why the orb cannot be used, or null. A Vaal Orb ignores the field.</summary>
    public string? Refusal(Item item, int field, ForgeCurrency currency) => Decide(item, field, currency, out _, out _);

    /// <summary>The modifiers, with their weights, that the orb usable on this field draws from: on an empty field a
    /// Transmutation, an Augmentation or, with its side used, a Regal, or an Exalted Orb; on a filled one an Alteration or
    /// Chaos Orb. Empty when that orb would be refused.</summary>
    public IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> Candidates(Item item, int field)
    {
        var fields = ForgeItem.Fields(item, items, rolls);
        if (field < 0 || field >= fields.Count) return [];
        var selected = fields[field];
        var currency = (selected.Mod, item.Rarity) switch
        {
            (null, ItemRarity.Normal) => ForgeCurrency.Transmutation,
            (null, ItemRarity.Magic) when fields.Any(f => f.Side == selected.Side && f.Mod is not null) => ForgeCurrency.Regal,
            (null, ItemRarity.Magic) => ForgeCurrency.Augmentation,
            (null, _) => ForgeCurrency.Exalted,
            (_, ItemRarity.Magic) => ForgeCurrency.Alteration,
            _ => ForgeCurrency.Chaos,
        };
        Decide(item, field, currency, out _, out var pool);
        return pool;
    }

    /// <summary>The craft, or null exactly when <see cref="Refusal"/> gives a reason.</summary>
    public ForgeOutcome? Apply(Item item, int field, ForgeCurrency currency, Random random)
    {
        if (Decide(item, field, currency, out var craft, out _) is not null) return null;
        var outcome = craft!(random);
        // As in the game, a change ends Hinekora's Lock.
        return ReferenceEquals(outcome.Item, item) ? outcome : outcome with { Item = ItemRolls.ClearForesee(outcome.Item) };
    }

    public static string MetadataId(ForgeCurrency currency) => currency switch
    {
        ForgeCurrency.Transmutation => CurrencyEffects.OrbOfTransmutation,
        ForgeCurrency.Augmentation => CurrencyEffects.OrbOfAugmentation,
        ForgeCurrency.Regal => CurrencyEffects.RegalOrb,
        ForgeCurrency.Exalted => CurrencyEffects.ExaltedOrb,
        ForgeCurrency.Alteration => CurrencyEffects.OrbOfAlteration,
        ForgeCurrency.Chaos => CurrencyEffects.ChaosOrb,
        ForgeCurrency.Conflict => CurrencyEffects.OrbOfConflict,
        ForgeCurrency.Divine => CurrencyEffects.DivineOrb,
        ForgeCurrency.Annulment => CurrencyEffects.OrbOfAnnulment,
        ForgeCurrency.Vaal => CurrencyEffects.VaalOrb,
        _ => throw new ArgumentOutOfRangeException(nameof(currency)),
    };

    /// <summary>The one place that decides: the reason for a refusal, or null and the craft to run. A craft that draws a
    /// new modifier also gives the <paramref name="pool"/> it draws from.</summary>
    string? Decide(Item item, int index, ForgeCurrency currency, out Func<Random, ForgeOutcome>? craft,
        out IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> pool)
    {
        craft = null;
        pool = [];
        if (item.Corrupted) return Corrupted;
        if (currency == ForgeCurrency.Vaal) return DecideVaal(item, out craft);

        var fields = ForgeItem.Fields(item, items, rolls);
        var field = index >= 0 && index < fields.Count ? fields[index] : null;
        if (field is { Locked: true }) return "This modifier cannot be changed.";
        bool adds = currency is ForgeCurrency.Transmutation or ForgeCurrency.Augmentation or ForgeCurrency.Regal or ForgeCurrency.Exalted;
        if (adds)
        {
            if (field is not { Mod: null }) return "Select an empty field.";
            if (WrongRarity(item.Rarity, currency) is { } wrong) return wrong;
            if (currency == ForgeCurrency.Augmentation && fields.Any(f => f.Side == field.Side && f.Mod is not null))
                return "A magic item holds one modifier per side.";
            return DecideAdd(item, field.Side, currency, out craft, out pool);
        }

        if (field is not { Mod: { } mod, ModIndex: { } at }) return "Select a field with a modifier.";
        if (WrongRarity(item.Rarity, currency) is { } reason) return reason;
        switch (currency)
        {
            case ForgeCurrency.Alteration or ForgeCurrency.Chaos:
                return DecideReroll(item, at, mod, out craft, out pool);
            case ForgeCurrency.Conflict:
                return DecideConflict(item, at, mod, out craft);
            case ForgeCurrency.Divine:
                craft = random => new(Replace(item, at, mod, random), $"Rolled new values for {Name(mod)}.");
                return null;
            case ForgeCurrency.Annulment:
                craft = _ => new(Without(item, at), $"Removed {Name(mod)}.");
                return null;
            default:
                throw new ArgumentOutOfRangeException(nameof(currency));
        }
    }

    static string? WrongRarity(ItemRarity rarity, ForgeCurrency currency) => currency switch
    {
        ForgeCurrency.Transmutation => rarity == ItemRarity.Normal ? null : "Works on a normal item only.",
        ForgeCurrency.Augmentation or ForgeCurrency.Regal or ForgeCurrency.Alteration => rarity == ItemRarity.Magic ? null : "Works on a magic item only.",
        ForgeCurrency.Exalted or ForgeCurrency.Chaos => rarity == ItemRarity.Rare ? null : "Works on a rare item only.",
        _ => rarity is ItemRarity.Magic or ItemRarity.Rare ? null : "Works on a magic or rare item only.",
    };

    string? DecideAdd(Item item, int side, ForgeCurrency currency, out Func<Random, ForgeOutcome>? craft,
        out IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> pool)
    {
        craft = null;
        var target = currency switch
        {
            ForgeCurrency.Transmutation => item with { Rarity = ItemRarity.Magic },
            ForgeCurrency.Regal => item with { Rarity = ItemRarity.Rare },
            _ => item,
        };
        var drawn = pool = Draw(target, side, new MetacraftRules(item, items.Mods));
        if (drawn.Count == 0) return NoCandidate;
        craft = random =>
        {
            var added = Pick(drawn, random);
            var result = rolls.AddExplicit(target, added, random);
            if (currency == ForgeCurrency.Regal) result = result with { NameWords = rolls.RareName(result, random) };
            return new(result, $"Added {Name(added)}.");
        };
        return null;
    }

    string? DecideReroll(Item item, int at, ModCatalog.Mod mod, out Func<Random, ForgeOutcome>? craft,
        out IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> pool)
    {
        craft = null;
        // The rules are read before the modifier leaves: "Cannot roll Attack Modifiers" still applies to its own reroll.
        var drawn = pool = Draw(Without(item, at), mod.GenerationType, new MetacraftRules(item, items.Mods));
        if (drawn.Count == 0) return NoCandidate;
        craft = random =>
        {
            var added = Pick(drawn, random);
            return new(Replace(item, at, added, random), $"Rerolled {Name(mod)} into {Name(added)}.");
        };
        return null;
    }

    string? DecideConflict(Item item, int at, ModCatalog.Mod mod, out Func<Random, ForgeOutcome>? craft)
    {
        craft = null;
        var tiers = ForgeItem.Tiers(mod, item, items, rolls);
        int tier = tiers.TakeWhile(m => m.Hash != mod.Hash).Count();
        if (tier == tiers.Count) return NoCandidate;
        if (tier == 0) return "This modifier is already at its best tier for this item level.";
        craft = random =>
        {
            bool up = random.NextDouble() < conflictUpgradeChance;
            if (!up && tier == tiers.Count - 1) return new(item, $"{Name(mod)} is at its lowest tier and stayed as it was.");
            var next = tiers[up ? tier - 1 : tier + 1];
            return new(Replace(item, at, next, random), $"{Name(mod)} went {(up ? "up" : "down")} a tier to {Name(next)}.");
        };
        return null;
    }

    string? DecideVaal(Item item, out Func<Random, ForgeOutcome>? craft)
    {
        craft = null;
        // For equipment and jewels the orb refuses by the item alone, before its first random call, so one trial tells.
        if (Corrupt(new Random(0)) is null) return "This item cannot be corrupted here.";
        craft = random =>
        {
            var corrupted = Corrupt(random)!;
            return new(corrupted, VaalMessage(item, corrupted));
        };
        return null;

        // No map device: only maps need it.
        Item? Corrupt(Random random) => VaalCorruption.Apply(items, rolls, uniques, null, uniqueWeight, item, random);
    }

    /// <summary>What the orb did, as far as the item shows it. A unique jewel can have the base of the jewel it was.</summary>
    string VaalMessage(Item before, Item after)
    {
        if (after.TypeHash != before.TypeHash || after.Rarity == ItemRarity.Unique && before.Rarity != ItemRarity.Unique)
            return $"The item turned into {uniques.DefinitionOf(after)?.Name ?? "another item"} and is now corrupted.";
        // The game keeps the very modifiers it does not touch, and names every rare it rolls anew.
        if (after.Rarity != before.Rarity || Changed(ModSection.Explicit) || !after.NameWords.SequenceEqual(before.NameWords))
            return "The item was rerolled into a corrupted rare.";
        if (Changed(ModSection.Implicit)) return "The item is now corrupted and has a new implicit modifier.";
        if (!after.Sockets.SequenceEqual(before.Sockets)) return "The item is now corrupted and a white socket got a colour.";
        return "The item is now corrupted; nothing else changed.";

        bool Changed(ModSection section) => !after.Mods.Where(m => m.Section == section)
            .SequenceEqual(before.Mods.Where(m => m.Section == section), ReferenceEqualityComparer.Instance);
    }

    /// <summary>The modifiers that can join the item on one side, with their weights: what the item's rarity, level, base
    /// and other modifiers leave of the server's pool, less what <paramref name="rules"/> forbid.</summary>
    IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> Draw(Item item, int side, MetacraftRules rules)
    {
        var limit = item.Rarity == ItemRarity.Magic ? (Prefix: 1, Suffix: 1) : rolls.RareMaxAffixes(item);
        var pool = rolls.AffixesToAdd(item, side == ItemRolls.Prefix ? (limit.Prefix, 0) : (0, limit.Suffix), respectMetamods: true);
        return ItemRolls.FilterAffixes([.. pool.Where(p => rules.Allows(p.Mod))]);
    }

    static ModCatalog.Mod Pick(IReadOnlyList<(ModCatalog.Mod Mod, int Weight)> pool, Random random)
    {
        long pick = random.NextInt64(pool.Sum(p => (long)p.Weight));
        foreach (var (mod, weight) in pool)
        {
            if (pick < weight) return mod;
            pick -= weight;
        }
        return pool[^1].Mod;
    }

    static Item Without(Item item, int at) => item with { Mods = [.. item.Mods.Where((_, i) => i != at)] };

    /// <summary>The item with this modifier, newly rolled, in the place of another.</summary>
    static Item Replace(Item item, int at, ModCatalog.Mod mod, Random random)
    {
        var mods = item.Mods.ToArray();
        mods[at] = mod.Roll(ModSection.Explicit, random);
        return item with { Mods = mods };
    }

    // A few essence modifiers have no name.
    static string Name(ModCatalog.Mod mod) => mod.Name.Length > 0 ? $"\"{mod.Name}\"" : "a modifier";
}
