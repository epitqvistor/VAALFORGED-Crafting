using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>One prefix or suffix place of an item.</summary>
/// <param name="Side"><see cref="ItemRolls.Prefix"/> or <see cref="ItemRolls.Suffix"/>.</param>
/// <param name="ModIndex">The modifier's place in <see cref="Item.Mods"/>; null when the field is empty.</param>
/// <param name="Locked">Fractured, or protected by "Prefixes/Suffixes Cannot Be Changed".</param>
internal sealed record ForgeField(int Index, int Side, int? ModIndex, ModCatalog.Mod? Mod, bool Locked);

/// <summary>Reads an item as the fields the forge shows.</summary>
internal static class ForgeItem
{
    /// <summary>The most fields the window has room for on one side.</summary>
    const int MaxPerSide = 4;

    /// <summary>Why the item cannot be put on the altar, or null. A corrupted item can: it is shown, not forged.</summary>
    public static string? Refusal(Item item, ItemCatalog items, ItemRolls rolls)
    {
        if (items.ByHash(item.TypeHash) is not { Cluster: null } type || !ItemDrops.EquipmentClasses.Contains(type.Class))
            return "This item type cannot be forged.";
        if (!item.Identified) return "Identify this item first.";
        if (item.Rarity == ItemRarity.Unique) return "Unique items cannot be forged.";
        if (item.Mirrored) return "Mirrored items cannot be forged.";
        if (!rolls.Modifiable(item with { Corrupted = false })) return "This item cannot be modified.";
        var fields = Fields(item, items, rolls);
        // An explicit modifier that is neither a prefix nor a suffix could not be shown.
        if (fields.Count(f => f.ModIndex is not null) != item.Mods.Count(m => m.Section == ModSection.Explicit)) return "This item cannot be modified.";
        return fields.CountBy(f => f.Side).Any(side => side.Value > MaxPerSide)
            ? "This item has too many modifier slots." : null;
    }

    /// <summary>Prefixes, then suffixes, each in item order and followed by empty fields up to the item's limit when rare.
    /// A side that holds more than its limit shows all of them.</summary>
    public static IReadOnlyList<ForgeField> Fields(Item item, ItemCatalog items, ItemRolls rolls)
    {
        var rules = new MetacraftRules(item, items.Mods);
        var limit = rolls.RareMaxAffixes(item);
        var fields = new List<ForgeField>();
        AddSide(ItemRolls.Prefix, limit.Prefix);
        AddSide(ItemRolls.Suffix, limit.Suffix);
        return fields;

        void AddSide(int side, int count)
        {
            int end = fields.Count + count;
            for (int i = 0; i < item.Mods.Count; i++)
                if (item.Mods[i].Section == ModSection.Explicit && items.Mods.ByHash(item.Mods[i].Hash) is { } mod && mod.GenerationType == side)
                    fields.Add(new(fields.Count, side, i, mod, rules.Protected(i)));
            while (fields.Count < end) fields.Add(new(fields.Count, side, null, null, false));
        }
    }

    /// <summary>The tiers of a modifier that can roll on the item, best first. A modifier that does not roll
    /// (bench-crafted, essence) is not among them.</summary>
    public static IReadOnlyList<ModCatalog.Mod> Tiers(ModCatalog.Mod mod, Item item, ItemCatalog items, ItemRolls rolls)
    {
        if (items.ByHash(item.TypeHash) is not { } type || mod.Families.Count == 0) return [];
        var family = FamilyKey(mod);
        return [.. BestFirst(rolls.Pool(type, item).Select(entry => entry.Mod).Where(m => FamilyKey(m) == family), m => m)];
    }

    /// <summary>Equal for modifiers that are tiers of each other, by the family test of
    /// <see cref="ItemRolls.ChangeAffixTiers"/>. A modifier without a family is a tier of itself alone.</summary>
    public static (int Side, string Type, string Families) FamilyKey(ModCatalog.Mod mod) =>
        (mod.GenerationType, mod.ModType, mod.Families.Count == 0 ? $"mod {mod.Row}" : string.Join(' ', mod.Families));

    /// <summary>Tiers in the order the forge numbers them, the best first.</summary>
    public static IEnumerable<T> BestFirst<T>(IEnumerable<T> tiers, Func<T, ModCatalog.Mod> mod) =>
        tiers.OrderByDescending(t => mod(t).Level).ThenByDescending(t => mod(t).Row);
}
