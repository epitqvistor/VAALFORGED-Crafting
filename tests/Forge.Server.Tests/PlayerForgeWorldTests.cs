using GameServer.Core.Protocol.Instance;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

/// <summary>Crafts on a real player's inventory, stash and save database.</summary>
[Collection(GameDataCollection.Name)]
public sealed class PlayerForgeWorldTests(GameFixture game) : ServerPlayerTests(game)
{
    /// <summary>A rare ring in the bag and what a craft would make of it.</summary>
    (uint Id, Item Before, Item After) Ring()
    {
        Item ring = Game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1);
        uint id = Bag.Add(Main, 0, 0, ring).Id;
        Item before = World.Find(id)!;
        return (id, before, before with { Mods = [.. before.Mods.SkipLast(1)] });
    }

    [GameDataFact]
    public async Task Commit_PaysFromTheBagFirst_AndSaves()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Chaos, 3));
        PutInStash(Chaos, 4);
        Assert.Equal(7, World.Count(Chaos));

        Assert.Equal(PayOutcome.Done, await World.Commit(id, before, after, Chaos));
        Assert.Same(after, World.Find(id));
        Assert.Equal(6, World.Count(Chaos));
        Assert.Equal((Mods(after), 2, 4), Saved(id, Chaos));
        Assert.Empty(Log);
    }

    [GameDataFact]
    public async Task Commit_PaysFromTheStash_WhenTheBagHasNone()
    {
        var (id, before, after) = Ring();
        PutInStash(Chaos, 1);
        Assert.Equal(PayOutcome.Done, await World.Commit(id, before, after, Chaos));
        Assert.Equal((Mods(after), 0, 0), Saved(id, Chaos));
    }

    /// <summary>Three orbs in the bag, or in the stash; what is left of them is told by <see cref="Left"/>.</summary>
    void PutOrbs(bool inStash)
    {
        if (inStash) PutInStash(Chaos, 3);
        else Bag.Add(Main, 5, 0, Orb(Chaos, 3));
    }

    static (string, int, int) Left(Item item, int orbs, bool inStash) => (Mods(item), inStash ? 0 : orbs, inStash ? orbs : 0);

    /// <summary>In an area the server keeps a player's saves in memory for a while. If it stopped just after a craft, the
    /// player would know the result and have the orb back; so a craft is on disk before it is told.</summary>
    [GameDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Commit_IsOnDisk_WhenTheServerStopsRightAfter(bool inStash)
    {
        var (id, before, after) = Ring();
        PutOrbs(inStash);
        string name = Player.Character.Name!, account = Player.Character.Account!;
        Saves.PinSession(name, account, Player.Character.League);
        try
        {
            Assert.Equal(PayOutcome.Done, await World.Commit(id, before, after, Chaos));
            Game.ReopenSaves(); // Forgets what was only in memory.
            Assert.Equal(Left(after, 2, inStash), Saved(id, Chaos));
        }
        finally { Saves.UnpinAndFlushSession(name, account, Player.Character.League); }
    }

    /// <summary>As when the disk is full: the write of an active player's craft fails at its very end.</summary>
    [GameDataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Commit_WritingAnActivePlayerFails_UndoesBoth(bool inStash)
    {
        var (id, before, after) = Ring();
        PutOrbs(inStash);
        string name = Player.Character.Name!, account = Player.Character.Account!;
        Saves.PinSession(name, account, Player.Character.League);
        var beforeCommit = Saves.Db.BeforeCommit;
        try
        {
            Saves.Db.BeforeCommit = (_, _) => throw new IOException("disk full");
            await Assert.ThrowsAsync<IOException>(() => World.Commit(id, before, after, Chaos));
            Saves.Db.BeforeCommit = beforeCommit;
            Assert.Equal((Mods(before), 3), (Mods(World.Find(id)!), World.Count(Chaos)));
            Game.ReopenSaves();
            Assert.Equal(Left(before, 3, inStash), Saved(id, Chaos));

            // The player is active again, and this craft is on disk at once.
            Saves.PinSession(name, account, Player.Character.League);
            Assert.Equal(PayOutcome.Done, await World.Commit(id, World.Find(id)!, after, Chaos));
            Game.ReopenSaves();
            Assert.Equal(Left(after, 2, inStash), Saved(id, Chaos));
        }
        finally
        {
            Saves.Db.BeforeCommit = beforeCommit;
            Saves.UnpinAndFlushSession(name, account, Player.Character.League);
        }
    }

    [GameDataFact]
    public async Task Commit_NoOrb_ChangesNothing()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Exalted, 1));
        Assert.Equal(PayOutcome.NotEnough, await World.Commit(id, before, after, Chaos));
        Assert.Same(before, World.Find(id));
        Assert.Equal(1, World.Count(Exalted));
    }

    [GameDataFact]
    public async Task Commit_ItemChangedOrGone_PaysNothing()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Chaos, 1));
        Assert.Equal(PayOutcome.ItemChanged, await World.Commit(id + 1000, before, after, Chaos));

        Bag.Change(Main, id, i => i with { Quality = 7 });
        Item now = World.Find(id)!;
        Assert.Equal(PayOutcome.ItemChanged, await World.Commit(id, before, after, Chaos));
        Assert.Same(now, World.Find(id));
        Assert.Equal(1, World.Count(Chaos));
    }

    /// <summary>The item changes after the orb was taken and before it is replaced: the payment is undone.</summary>
    [GameDataFact]
    public async Task Commit_ItemChangedInsideThePayment_UndoesThePayment()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Chaos, 3));
        var bag = Bag;
        bool once = false;
        // Asked at each save; the first is the payment's.
        Saves.FailWrite = _ =>
        {
            if (!once) { once = true; bag.ChangeUnsaved(Main, id, i => i with { Quality = 7 }); }
            return false;
        };
        Assert.Equal(PayOutcome.ItemChanged, await World.Commit(id, before, after, Chaos));
        Saves.FailWrite = null;
        Assert.True(once);
        Assert.Equal((Mods(before), 3), (Mods(World.Find(id)!), World.Count(Chaos)));
    }

    /// <summary>The first write is the payment's, the last one the item's.</summary>
    [GameDataTheory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Commit_SaveFails_UndoesBoth(bool inStash, bool firstWrite)
    {
        var (id, before, after) = Ring();
        PutOrbs(inStash);
        // The item's write is the first one that finds the item changed.
        var bag = Bag;
        bool failed = false;
        Saves.FailWrite = _ => failed |= firstWrite || ReferenceEquals(bag.Items(Main).First(i => i.Id == id).Item, after);
        await Assert.ThrowsAsync<IOException>(() => World.Commit(id, before, after, Chaos));
        Saves.FailWrite = null;
        Assert.True(failed);
        Assert.Equal((Mods(before), 3), (Mods(World.Find(id)!), World.Count(Chaos)));
        Assert.Equal(Left(before, 3, inStash), Saved(id, Chaos));

        // The player goes on with the items as they were saved.
        Assert.Equal(PayOutcome.Done, await World.Commit(id, World.Find(id)!, after, Chaos));
        Assert.Equal(Left(after, 2, inStash), Saved(id, Chaos));
    }

    /// <summary>Stash tab 1 removed and tab 2 inside it, both with their items. No player can make such a stash; a save may
    /// hold one.</summary>
    void HideTabs()
    {
        var save = Saves.LoadStash(StashKey)!;
        Saves.PutStash(StashKey, save with { Tabs = [.. save.Tabs.Select((t, i) => i switch { 1 => t with { Hidden = true }, 2 => t with { Parent = 1 }, _ => t })] });
        AccountStash.Forget(StashKey);
    }

    /// <summary>With orbs only in a removed tab the game's payment takes nothing and goes on. The craft is then undone, even
    /// if the count before it was wrong.</summary>
    [GameDataTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Payment_ThatTakesNothing_ChangesNothing(int tab)
    {
        var (id, before, after) = Ring();
        PutInStash(Chaos, 3, tab);
        HideTabs();
        uint chaos = Orb(Chaos, 1).TypeHash;
        Assert.Equal(PayOutcome.NotEnough, await World.Commit(id, before, after, Chaos));

        var thrown = await Record.ExceptionAsync(() => World.PayAndReplace(id, before, after, Chaos));
        Assert.Equal((Mods(before), 3), (Mods(World.Find(id)!), Stash.CountOf(chaos)));
        Assert.Equal((Mods(before), 0, 3), Saved(id, Chaos));
        Assert.Contains("0 orbs", Assert.IsType<InvalidOperationException>(thrown).Message);
    }

    /// <summary>The game does not take orbs from a removed tab or from one inside it, though its own count has them.</summary>
    [GameDataFact]
    public async Task Count_IsWhatCanBePaid()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Chaos, 1));
        PutInStash(Chaos, 2);
        PutInStash(Chaos, 4, tab: 1);
        PutInStash(Chaos, 8, tab: 2);
        Assert.Equal(15, World.Count(Chaos));

        HideTabs();
        Assert.Equal(14, Stash.CountOf(Orb(Chaos, 1).TypeHash));

        for (int left = 3; left > 0; left--)
        {
            Assert.Equal(left, World.Count(Chaos));
            Assert.Equal(PayOutcome.Done, await World.Commit(id, World.Find(id)!, after with { Quality = (byte)left }, Chaos));
        }
        Assert.Equal(0, World.Count(Chaos));
        Item now = World.Find(id)!;
        Assert.Equal(PayOutcome.NotEnough, await World.Commit(id, now, after, Chaos));
        Assert.Same(now, World.Find(id));
        Assert.Empty(Log);
    }

    /// <summary>The craft is saved when its messages go out: the payment, the item's removal, the changed item. Whichever
    /// cannot be sent, the craft is done and the log says why the client may show something else.</summary>
    [GameDataTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Commit_SendFails_IsStillDone(int failing)
    {
        var (id, before, after) = Ring();
        PutOrbs(inStash: false);
        Player.BenchOpen = false; // No stock bench list after them.
        Program.DriveByServer(Player, Player.Character.Name!);
        List<byte[]> sent = [];
        Program.Outgoing = (player, bytes) =>
        {
            if (!ReferenceEquals(player, Player)) return;
            sent.Add([.. bytes]);
            if (sent.Count == failing) throw new IOException("the client is gone");
        };
        try { Assert.Equal(PayOutcome.Done, await World.Commit(id, before, after, Chaos)); }
        finally { Program.Outgoing = null; }

        Assert.Equal(Left(after, 2, inStash: false), Saved(id, Chaos));
        if (failing > 0)
        {
            Assert.Contains("the client is gone", Assert.Single(Log));
            return;
        }
        Assert.Empty(Log);
        uint inventory = PlayerInventories.InventoryId(Main);
        Assert.Equal(3, sent.Count);
        Assert.All(sent, bytes => Assert.Equal(InstanceItems.InventoryChangeId, bytes[0] << 8 | bytes[1]));
        uint revision = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(sent[0].AsSpan(7));
        Assert.Equal(InstanceItems.InventoryChange(inventory, revision + 1, [id], []), sent[1]);
        Assert.Equal(InstanceItems.InventoryChange(inventory, revision + 2, [], [new(id, 0, 0, after)]), sent[2]);
    }

    [GameDataFact]
    public async Task OfferedItem_IsNotFound()
    {
        var (id, before, after) = Ring();
        Bag.Add(Main, 5, 0, Orb(Chaos, 1));
        Assert.NotNull(Bag.Offer(Main, id, 0, 0, global::Game.ShapeOf));
        Assert.Null(World.Find(id));
        Assert.Equal(PayOutcome.ItemChanged, await World.Commit(id, before, after, Chaos));
        Assert.Equal(1, World.Count(Chaos));
    }

    [GameDataFact]
    public void ItemRefusal_WhatTheGameKeepsFromCurrency()
    {
        Item ring = Game.Base("Diamond Ring", 86);
        Assert.Null(World.ItemRefusal(ring));
        Assert.Equal("Stolen items cannot be forged.", World.ItemRefusal(ring.WithStolen(true)));
        Assert.Equal("This item belongs to a mercenary.", World.ItemRefusal(ring with { MercenaryLocked = true }));
        Assert.Equal("This item is reserved.", World.ItemRefusal(ring with { ContentData = new Dictionary<string, string> { ["ItemReservation"] = "x" } }));
        using (GameEvents.RowHoldsItems.Add(Owner, (_, row) => row == Main))
            Assert.Equal("This item is reserved.", World.ItemRefusal(ring));
    }

    [GameDataFact]
    public void OrbRefusal_AsksTheOtherMods()
    {
        Item ring = Game.Base("Diamond Ring", 86);
        uint chaos = Orb(Chaos, 1).TypeHash;
        using var refusal = GameEvents.CurrencyRefusal.Add(Owner, (_, item, orb) => orb == chaos && ReferenceEquals(item, ring) ? "no" : null);
        Assert.Equal("no", World.OrbRefusal(ring, Chaos));
        Assert.Null(World.OrbRefusal(ring, Vaal));
    }

    [GameDataFact]
    public void BenchActive_OnlyAliveAndStaying()
    {
        Assert.True(World.BenchActive);
        Player.PlayerLife = 0;
        Assert.False(World.BenchActive);
        Player.PlayerLife = 100;
        Player.LeavingArea = true;
        Assert.False(World.BenchActive);
        Player.LeavingArea = false;
        Player.BenchOpen = false;
        Assert.False(World.BenchActive);
    }

    /// <summary>The whole way: every kind of orb, from the request to the save.</summary>
    [GameDataFact]
    public async Task Service_CraftsOnThePlayer()
    {
        var service = new ForgeService(Game.Rules(), Game.Text, ForgeSettings.Default, new Random(1), Log.Add);
        uint id = Bag.Add(Main, 0, 0, Game.Base("Vaal Regalia", 86)).Id;
        var steps = new[] { (Transmutation, 0), (Alteration, 0), (Augmentation, 3), (Regal, 1), (Exalted, 2), (Chaos, 0), (Divine, 0), (Conflict, 0),
            (Annulment, 0), (Vaal, 0) };
        foreach (var (currency, _) in steps) PutInStash(currency, 2);
        long session = service.Open(World)!.Session;
        ItemState state = service.Select(World, new SelectItem(session, id))!.State!;
        foreach (var (currency, field) in steps)
        {
            // A roll can be at its best tier, where a Conflict is refused; then it is not the payment being tested.
            if (state.Currencies.Single(c => c.Currency == currency).Refusals[field] is { } refusal)
            {
                Assert.Equal(Conflict, currency);
                Assert.Contains("best tier", refusal);
                continue;
            }
            var result = (await service.Forge(World, new ForgeRequest(session, 1, id, state.Revision, field, currency)))!;
            Assert.True(result.Done, $"{currency}: {result.Message}");
            state = result.State!;
            Assert.Equal(1, state.Currencies.Single(c => c.Currency == currency).Count);
        }
        Assert.True(state.Corrupted);
        Assert.All(Log, line => Assert.StartsWith("crafted ", line));
        Assert.Equal((Mods(World.Find(id)!), 0, 1), Saved(id, Vaal));
    }
}
