using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>The forge's view of a player on the server. Its members run in the player's area frame.</summary>
internal sealed class PlayerForgeWorld(Player player, uint benchHash, Action<string> log) : IForgeWorld
{
    const byte Main = PlayerInventories.MainInventory;

    public bool BenchActive => player is { Closed: false, LeavingArea: false, PlayerLife: > 0 } && BenchWatch.Active(player, benchHash);

    public Item? Find(uint itemId)
    {
        var items = Game.ItemsOf(player);
        return items.IsOffered(itemId) ? null : items.Items(Main).FirstOrDefault(i => i.Id == itemId)?.Item;
    }

    public int Count(ForgeCurrency currency)
    {
        uint hash = Hash(currency);
        return Game.ItemsOf(player).Count(Main, hash) + PayableIn(Game.PersonalStashOf(player), hash);
    }

    /// <summary>The orbs <see cref="AccountStash.Pay"/> would take: not those in a removed tab, or in one inside it.
    /// <see cref="AccountStash.CountOf"/> has them too, and with only such orbs the game's PayCurrency takes nothing and
    /// still goes on; <see cref="PayAndReplace"/> refuses that by itself.</summary>
    static int PayableIn(AccountStash stash, uint hash)
    {
        int count = stash.CountOf(hash);
        if (count == 0) return 0;
        var tabs = stash.Records(null);
        for (int tab = 0; tab < tabs.Count; tab++)
            if (NeverPays(tab)) count -= stash.Inventory(tab).Items.Where(i => i.Item.TypeHash == hash).Sum(i => i.Item.StackSize);
        return count;

        // The test of AccountStash.Pay, its limit of four parents included.
        bool NeverPays(int tab)
        {
            if (tabs[tab].Hidden || tabs[tab].Type == StashRules.Folder) return true;
            int parent = tabs[tab].Parent;
            for (int hops = 0; hops < 4 && parent < tabs.Count; hops++)
            {
                if (tabs[parent].Hidden) return true;
                parent = tabs[parent].Parent;
            }
            return false;
        }
    }

    public string? ItemRefusal(Item item) => item.Stolen ? "Stolen items cannot be forged."
        : item.MercenaryLocked ? "This item belongs to a mercenary."
        : item.Reservation is not null || GameEvents.HoldsItems(player, Main) ? "This item is reserved." : null;

    public string? OrbRefusal(Item item, ForgeCurrency currency) => GameEvents.FirstCurrencyRefusal(player, item, Hash(currency));

    public async Task<PayOutcome> Commit(uint itemId, Item expected, Item result, ForgeCurrency currency) =>
        // Also checked in the transaction; undoing one makes the server load the player's items anew.
        !ReferenceEquals(Find(itemId), expected) ? PayOutcome.ItemChanged
        : Count(currency) == 0 ? PayOutcome.NotEnough
        : await PayAndReplace(itemId, expected, result, currency);

    /// <summary>The transaction of <see cref="Commit"/>, safe without the checks before it.</summary>
    internal async Task<PayOutcome> PayAndReplace(uint itemId, Item expected, Item result, ForgeCurrency currency)
    {
        var items = Game.ItemsOf(player);
        var stash = Game.PersonalStashOf(player);
        uint orb = Hash(currency);
        int before = Held();
        bool refused = false, replaced = false, undone = false;
        InventoryItem? changed = null;
        try
        {
            if (!await Program.WorldOf(player).PayCurrency(orb, 1, 0, Change, "forge")) return PayOutcome.NotEnough;
        }
        // The craft was saved; only a message about the payment failed.
        catch (Exception e) when (replaced && !undone) { LogUnsent(e); }
        // PayCurrency's answer to a refused change, after it has undone the payment.
        catch (InvalidOperationException) when (refused) { return PayOutcome.ItemChanged; }

        // Saved: from here on a failure is one of telling, not of the craft.
        try
        {
            uint inventory = PlayerInventories.InventoryId(Main);
            // Two messages, as the server's own bench sends them: the client sees the item replaced.
            await Program.Send(player, InstanceItems.InventoryChange(inventory, items.NextRevision(Main), [itemId], []), $"forge: remove item {itemId}");
            await Program.Send(player, InstanceItems.InventoryChange(inventory, items.NextRevision(Main), [], [changed!]), $"forge: crafted item {itemId}");
            // The stock bench lists the stash's currency; it is open under the forge's window.
            if (player.BenchOpen) await Game.RefreshBenchBalance(player);
            await Game.CheckCraftingAchievements(player, ForgeRules.MetadataId(currency), expected, result);
        }
        catch (Exception e)
        {
            LogUnsent(e);
        }
        return PayOutcome.Done;

        bool Change()
        {
            Saves.Db.OnRollback(() => undone = true);
            // The payment can go through without an orb taken. Thrown, it undoes everything and is logged as a failure.
            if (before - Held() is var paid and not 1)
                throw new InvalidOperationException($"the payment took {paid} orbs of {currency} instead of one; the craft is undone");
            bool isExpected = false;
            // Compared and replaced under the inventory's own lock. A refused change is undone with the payment.
            changed = items.Change(Main, itemId, current => (isExpected = ReferenceEquals(current, expected)) ? result : current);
            refused = changed is null || !isExpected;
            if (refused) return false;
            // The server keeps a player's saves in memory for a while. Written here, in the payment's transaction, no
            // server stop can give the orb back after the player saw the result; as the stock Recombinator does.
            Saves.FlushSession(Program.CharacterName(player), player.Character.Account, player.Character.League);
            return replaced = true;
        }

        // Every orb, also those that cannot pay: whatever the payment's rules are, one must be gone after it.
        int Held() => items.Count(Main, orb) + stash.CountOf(orb);
    }

    void LogUnsent(Exception e) => log($"a craft was saved, but not all of its messages were sent: {e.GetType().Name}: {e.Message}");

    uint Hash(ForgeCurrency currency) => Game.ItemsFor(player).ById(ForgeRules.MetadataId(currency))!.Hash;
}
