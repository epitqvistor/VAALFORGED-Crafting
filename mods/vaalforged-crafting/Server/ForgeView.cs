using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>What the window shows of an item, and why an orb cannot be used on it.</summary>
internal sealed class ForgeView(ForgeRules rules, ModText text, ForgeSettings settings)
{
    /// <summary>The item with its fields and currencies. An item that cannot be forged is shown without fields and with the
    /// reason; a corrupted one keeps its fields.</summary>
    public ItemState State(IForgeWorld world, uint itemId, long revision, Item item)
    {
        string? hidden = Hidden(world, item);
        var fields = hidden is null ? ForgeItem.Fields(item, rules.Items, rules.Rolls) : [];
        return new(itemId, revision, (int)item.Rarity, item.Corrupted, Title(item), BaseName(item), [.. fields.Select(f => Field(item, f))],
            [.. Enum.GetValues<ForgeCurrency>().Select(Currency)], hidden ?? CorruptedReason(item));

        CurrencyView Currency(ForgeCurrency currency)
        {
            string? all = OfOrb(world, item, currency);
            // A Vaal Orb ignores the field, so any will do.
            IEnumerable<int> places = currency == ForgeCurrency.Vaal ? [0] : fields.Select(f => f.Index);
            return new(currency, world.Count(currency), [.. places.Select(field => all ?? rules.Refusal(item, field, currency))]);
        }
    }

    /// <summary>Why this orb cannot be used on this field, or null. Whether the player has one is not asked.</summary>
    public string? Refusal(IForgeWorld world, Item item, int field, ForgeCurrency currency) =>
        OfOrb(world, item, currency) ?? rules.Refusal(item, field, currency);

    /// <summary>The families the field can roll, in pages; empty when the item cannot be forged.</summary>
    public IReadOnlyList<IReadOnlyList<PoolFamily>> Pool(IForgeWorld world, Item item, int field) =>
        Hidden(world, item) is null ? ForgePool.Pages(ForgePool.For(item, field, rules, text), ForgeProtocol.PoolPageBytes) : [];

    /// <summary>The number of fields shown; 0 when the item cannot be forged.</summary>
    public int Fields(IForgeWorld world, Item item) =>
        Hidden(world, item) is null ? ForgeItem.Fields(item, rules.Items, rules.Rolls).Count : 0;

    /// <summary>The reasons that hold for every field: the item's, then the currency's.</summary>
    string? OfOrb(IForgeWorld world, Item item, ForgeCurrency currency) => Hidden(world, item) ?? CorruptedReason(item)
        ?? (settings.Enabled.Contains(currency) ? world.OrbRefusal(item, currency) : "This currency is switched off on this server.");

    string? Hidden(IForgeWorld world, Item item) => ForgeItem.Refusal(item, rules.Items, rules.Rolls) ?? world.ItemRefusal(item);

    static string? CorruptedReason(Item item) => item.Corrupted ? ForgeRules.Corrupted : null;

    FieldView Field(Item item, ForgeField field)
    {
        bool suffix = field.Side == ItemRolls.Suffix;
        if (field.Mod is not { } mod) return new(field.Index, suffix, false, field.Locked, "", 0, 0, [], "");
        var tiers = ForgeItem.Tiers(mod, item, rules.Items, rules.Rolls);
        int better = tiers.TakeWhile(t => t.Hash != mod.Hash).Count();
        // A modifier that does not roll (bench-crafted, essence) has no tier.
        return new(field.Index, suffix, true, field.Locked, mod.Name, better < tiers.Count ? better + 1 : 0, tiers.Count,
            text.Lines(mod, item.Mods[field.ModIndex!.Value].Values), text.Range(mod));
    }

    string BaseName(Item item) => rules.Items.ByHash(item.TypeHash)?.Name ?? "Unknown item";

    string Title(Item item) => item switch
    {
        { Identified: false } => BaseName(item),
        { Rarity: ItemRarity.Unique } => rules.Uniques.NameOf(item) ?? BaseName(item),
        { Rarity: ItemRarity.Rare, NameWords.Count: > 0 } => rules.Rolls.NameOf(item.NameWords),
        { Rarity: ItemRarity.Magic } => string.Join(' ', new[] { NameOf(item, ItemRolls.Prefix), BaseName(item), NameOf(item, ItemRolls.Suffix) }
            .Where(part => !string.IsNullOrEmpty(part))),
        _ => BaseName(item),
    };

    string? NameOf(Item item, int side) => item.Mods.Where(m => m.Section == ModSection.Explicit)
        .Select(m => rules.Items.Mods.ByHash(m.Hash)).FirstOrDefault(m => m?.GenerationType == side)?.Name;
}
