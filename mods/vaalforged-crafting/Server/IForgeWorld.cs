using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

internal enum PayOutcome { Done, NotEnough, ItemChanged }

/// <summary>What the forge sees and changes of one player.</summary>
internal interface IForgeWorld
{
    /// <summary>The player stands alive at the forge's open bench.</summary>
    bool BenchActive { get; }

    /// <summary>An item of the main inventory; null when it is not there or is offered in a trade.</summary>
    Item? Find(uint itemId);

    /// <summary>The orbs in the inventory and the stash that a craft can be paid with.</summary>
    int Count(ForgeCurrency currency);

    /// <summary>Why the game lets no currency change this item, beyond what <see cref="ForgeItem.Refusal"/> reads from the
    /// item's type and modifiers; else null.</summary>
    string? ItemRefusal(Item item);

    /// <summary>Why the server or another mod refuses this orb on this item, or null.</summary>
    string? OrbRefusal(Item item, ForgeCurrency currency);

    /// <summary>Takes one orb and puts <paramref name="result"/> in the item's place, both or neither, and only while the
    /// item is still <paramref name="expected"/>, the same object. An exception means neither happened, also when the game
    /// did not charge for it.</summary>
    Task<PayOutcome> Commit(uint itemId, Item expected, Item result, ForgeCurrency currency);
}
