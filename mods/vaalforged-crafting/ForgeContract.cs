namespace Vaalytics.Mods.Forge;

// The wire contract shared by the server and client halves. A message's type on the wire is its record's name.

// No attributes of System.Text.Json here: in the game LECE's SDK runs with its own copy of that assembly and does not see them.

/// <summary>The client's messages carry the number, because LECE writes an enum so; the server's carry the name
/// (<see cref="ForgeJson"/>), which LECE reads too. The numbers are part of the contract.</summary>
public enum ForgeCurrency
{
    Transmutation = 0, Augmentation = 1, Regal = 2, Exalted = 3, Alteration = 4, Chaos = 5, Conflict = 6, Divine = 7, Annulment = 8,
    Vaal = 9,
}

/// <summary>One prefix or suffix field of the item on the altar. <see cref="Index"/> is its position in
/// <see cref="ItemState.Fields"/>: prefixes first, then suffixes.</summary>
public sealed record FieldView(int Index, bool Suffix, bool Filled, bool Locked, string Name, int Tier, int Tiers,
    IReadOnlyList<string> Lines, string Range);

/// <summary>A currency in the bag and why it cannot be used: one entry per field (null: it can); Vaal has one entry.</summary>
public sealed record CurrencyView(ForgeCurrency Currency, int Count, IReadOnlyList<string?> Refusals);

/// <summary>The item on the altar. <see cref="Refusal"/> is why the whole item cannot be forged, or null.</summary>
public sealed record ItemState(uint ItemId, long Revision, int Rarity, bool Corrupted, string Title, string BaseName,
    IReadOnlyList<FieldView> Fields, IReadOnlyList<CurrencyView> Currencies, string? Refusal);

public sealed record PoolTier(string Name, int Level, IReadOnlyList<string> Lines, double Chance);

public sealed record PoolFamily(string Text, double Chance, IReadOnlyList<PoolTier> Tiers);

/// <summary>Client → server: a crafting bench panel opened; <see cref="Contract"/> is <see cref="ForgeProtocol.Contract"/>.</summary>
public sealed record BenchOpened(int Contract);

/// <summary>Server → client: this bench is the forge, start a session numbered <paramref name="Session"/>.</summary>
public sealed record OpenForge(long Session);

/// <summary>Both directions: the session is over.</summary>
public sealed record CloseForge(long Session);

/// <summary>Client → server: put an item on the altar; <paramref name="ItemId"/> 0 takes it off.</summary>
public sealed record SelectItem(long Session, uint ItemId);

/// <summary>Client → server: one page of the modifiers a field can roll.</summary>
public sealed record PoolRequest(long Session, long Revision, int Field, int Page);

/// <summary>Server → client: the answer to a <see cref="PoolRequest"/>.</summary>
public sealed record PoolPage(long Session, long Revision, int Field, int Page, int Pages, IReadOnlyList<PoolFamily> Families);

/// <summary>Client → server: use one orb of <paramref name="Currency"/> on a field.</summary>
public sealed record ForgeRequest(long Session, long Request, uint ItemId, long Revision, int Field, ForgeCurrency Currency);

/// <summary>Server → client: the outcome of a <see cref="ForgeRequest"/> and the altar's item as it is now; null
/// <paramref name="State"/> means the altar is empty, as when the item left the inventory.</summary>
public sealed record ForgeResult(long Session, long Request, bool Done, string Message, ItemState? State);

/// <summary>Server → client: the altar's item; null <paramref name="State"/> means the altar is empty.</summary>
public sealed record StateMessage(long Session, ItemState? State);

public static class ForgeProtocol
{
    /// <summary>The LECE HostRuleset (0xA0) channel, see <see cref="NmodEnvelope"/>.</summary>
    public const string Channel = "vaalforged-crafting";
    /// <summary>Raised with every change of the records or of what they mean; halves of different contracts leave the stock
    /// bench alone. 1: versions up to 1.0.0. 2: 1.0.1, whose server read a currency only by its name.</summary>
    public const int Contract = 3;
    /// <summary>The most bytes of JSON one <see cref="PoolPage"/> carries.</summary>
    public const int PoolPageBytes = 48_000;
}
