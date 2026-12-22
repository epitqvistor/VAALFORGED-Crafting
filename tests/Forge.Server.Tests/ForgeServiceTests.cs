using GameServer.Core.Protocol.Instance;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

[Collection(GameDataCollection.Name)]
public class ForgeServiceTests(GameFixture game)
{
    const uint Ring = 12, Other = 13;
    const string Off = "This currency is switched off on this server.";

    readonly FakeForgeWorld _world = new();
    readonly List<string> _log = [];

    ForgeService NewService(ForgeSettings? settings = null) =>
        new(game.Rules(), game.Text, settings ?? ForgeSettings.Default, new Random(1), _log.Add);

    Item RareRing(params string[] mods) => mods.Aggregate(game.Base("Diamond Ring", 86) with { Rarity = ItemRarity.Rare },
        (i, mod) => game.Rolls.AddExplicit(i, game.Mod(mod), new Random(1)));

    /// <summary>An open session with a rare ring on the altar: a prefix in field 0 and a suffix in field 3 of six.</summary>
    (ForgeService Service, long Session, ItemState State) OnAltar(Item? item = null, ForgeSettings? settings = null)
    {
        var service = NewService(settings);
        _world.Bag[Ring] = item ?? RareRing("IncreasedLife3", "FireResist3");
        long session = service.Open(_world)!.Session;
        return (service, session, service.Select(_world, new SelectItem(session, Ring))!.State!);
    }

    static ForgeRequest Request(long session, ItemState state, ForgeCurrency currency = Chaos, int field = 0) =>
        new(session, 7, state.ItemId, state.Revision, field, currency);

    int Paid => _world.Orbs.Values.Sum(n => 10 - n);

    void AssertNothingChanged(Item before)
    {
        Assert.Same(before, _world.Bag[Ring]);
        Assert.Equal(0, Paid);
    }

    // ---- sessions ----

    [GameDataFact]
    public void Open_NeedsTheBench()
    {
        var service = NewService();
        _world.BenchActive = false;
        Assert.Null(service.Open(_world));
        Assert.False(service.IsOpen);
        _world.BenchActive = true;
        Assert.NotNull(service.Open(_world));
        Assert.True(service.IsOpen);
    }

    [GameDataFact]
    public void Open_Again_ReplacesTheSession()
    {
        var service = NewService();
        long first = service.Open(_world)!.Session, second = service.Open(_world)!.Session;
        Assert.NotEqual(first, second);
        Assert.False(service.Close(first));
        Assert.True(service.Close(second));
        Assert.False(service.Close(second));
        Assert.False(service.IsOpen);
    }

    /// <summary>What became of a payment is not among the lines that a client can use up.</summary>
    [GameDataFact]
    public async Task APaymentWhoseSessionEnded_IsLoggedWithTheCrafts()
    {
        List<string> notes = [];
        var service = new ForgeService(game.Rules(), game.Text, ForgeSettings.Default, new Random(1), _log.Add, notes.Add);
        _world.Bag[Ring] = RareRing("IncreasedLife3", "FireResist3");
        long session = service.Open(_world)!.Session;
        ItemState state = service.Select(_world, new SelectItem(session, Ring))!.State!;
        _world.Gate = new();
        var forging = service.Forge(_world, Request(session, state));
        service.Close();
        _world.Gate.SetResult();
        Assert.Null(await forging);
        Assert.Empty(notes);
        Assert.Contains("ended meanwhile; it was paid and done", _log[^1]);
        Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, 0, 0)));
        Assert.Single(notes);
    }

    /// <summary>A request that gets no answer is never dropped without a word.</summary>
    [GameDataFact]
    public async Task ARequestWithoutAnAnswer_IsLoggedWithTheReason()
    {
        var (service, session, state) = OnAltar();
        _log.Clear();
        PoolRequest pool = new(session, state.Revision, 0, 0);
        Assert.Null(service.Pool(_world, pool with { Revision = 77 }));
        Assert.Null(service.Pool(_world, pool with { Field = 6 }));
        Assert.Null(service.Pool(_world, pool with { Page = 999 }));
        Assert.Null(service.Pool(_world, pool with { Session = -1 }));
        Assert.Null(service.Select(_world, new SelectItem(-1, Ring)));
        Assert.Null(await service.Forge(_world, Request(-1, state)));
        Assert.False(service.Close(-1));
        _world.BenchActive = false;
        Assert.Null(service.Pool(_world, pool));
        Assert.Null(service.Select(_world, new SelectItem(session, Ring)));
        Assert.Null(await service.Forge(_world, Request(session, state)));
        _world.BenchActive = true;
        service.Select(_world, new SelectItem(session, 0));
        Assert.Null(service.Pool(_world, pool));
        string other = $"session -1 is not the open one ({session}).", closed = "the forge's bench is not open.";
        Assert.Collection(_log,
            l => Assert.Equal($"PoolRequest got no answer: revision 77 is not that of the item as it is now ({state.Revision} was sent last).", l),
            l => Assert.Equal("PoolRequest got no answer: there is no field 6 of 6.", l),
            l => Assert.StartsWith("PoolRequest got no answer: there is no page 999 of ", l),
            l => Assert.Equal($"PoolRequest got no answer: {other}", l),
            l => Assert.Equal($"SelectItem got no answer: {other}", l),
            l => Assert.Equal($"ForgeRequest got no answer: {other}", l),
            l => Assert.Equal($"CloseForge got no answer: {other}", l),
            l => Assert.Equal($"PoolRequest got no answer: {closed}", l),
            l => Assert.Equal($"SelectItem got no answer: {closed}", l),
            l => Assert.Equal($"ForgeRequest got no answer: {closed}", l),
            l => Assert.Equal("PoolRequest got no answer: the altar is empty.", l));
    }

    [GameDataFact]
    public void Sessions_OfTwoPlayers_AreNeverTheSame() =>
        Assert.NotEqual(NewService().Open(_world), NewService().Open(_world));

    [GameDataFact]
    public void Close_ReturnsTheSessionOnce()
    {
        var service = NewService();
        Assert.Null(service.Close());
        long session = service.Open(_world)!.Session;
        Assert.Equal(new CloseForge(session), service.Close());
        Assert.Null(service.Close());
    }

    [GameDataFact]
    public void Tick_ChecksTheBenchFourTimesASecond()
    {
        var service = NewService();
        _world.BenchActive = false;
        Assert.Null(service.Tick(_world, 10)); // No session.
        _world.BenchActive = true;
        long session = service.Open(_world)!.Session;
        Assert.Null(service.Tick(_world, 10));
        _world.BenchActive = false;
        Assert.Equal([null, null, null, new CloseForge(session), null, null, null, null],
            Enumerable.Range(0, 8).Select(_ => service.Tick(_world, 0.0625)));
    }

    [GameDataFact]
    public async Task UnknownSession_IsIgnored()
    {
        var (service, session, state) = OnAltar();
        foreach (long wrong in new[] { 0, -1, session + 1, long.MinValue, long.MaxValue })
        {
            Assert.Null(service.Select(_world, new SelectItem(wrong, Ring)));
            Assert.Null(service.Pool(_world, new PoolRequest(wrong, state.Revision, 0, 0)));
            Assert.Null(await service.Forge(_world, Request(wrong, state)));
            Assert.False(service.Close(wrong));
        }
        service.Close();
        Assert.Null(await service.Forge(_world, Request(session, state)));
        Assert.Null(await service.Forge(_world, Request(0, state)));
        Assert.Equal(0, _world.Commits);
    }

    // ---- the altar ----

    [GameDataFact]
    public void Select_ZeroOrMissing_ClearsTheAltar()
    {
        var (service, session, _) = OnAltar();
        Assert.Equal(new StateMessage(session, null), service.Select(_world, new SelectItem(session, 0)));
        Assert.NotNull(service.Select(_world, new SelectItem(session, Ring))!.State);
        Assert.Equal(new StateMessage(session, null), service.Select(_world, new SelectItem(session, uint.MaxValue)));
    }

    [GameDataFact]
    public void State_FieldsShowTheItem()
    {
        var item = RareRing("IncreasedLife3", "FireResist3");
        var (service, session, state) = OnAltar(item);
        Assert.Equal((Ring, 2, false, "Diamond Ring", null), (state.ItemId, state.Rarity, state.Corrupted, state.BaseName, state.Refusal));
        Assert.Equal([false, false, false, true, true, true], state.Fields.Select(f => f.Suffix));
        Assert.Equal([0, 3], state.Fields.Where(f => f.Filled).Select(f => f.Index));

        var life = game.Mod("IncreasedLife3");
        var tiers = ForgeItem.Tiers(life, item, game.Items, game.Rolls);
        var field = state.Fields[0];
        Assert.Equal((life.Name, tiers.TakeWhile(m => m != life).Count() + 1, tiers.Count), (field.Name, field.Tier, field.Tiers));
        Assert.Equal([$"+{item.Mods.Single(m => m.Hash == life.Hash).Values[0]} to maximum Life"], field.Lines);
        Assert.Equal(game.Text.Range(life), field.Range);
        Assert.Equal(("", 0, 0, ""), (state.Fields[1].Name, state.Fields[1].Tier, state.Fields[1].Tiers, state.Fields[1].Range));

        Assert.True(service.Select(_world, new SelectItem(session, Ring))!.State!.Revision > state.Revision);
    }

    [GameDataFact]
    public void State_BenchModifier_HasNoTier()
    {
        var (_, _, state) = OnAltar(RareRing("IncreasedLife3", "DexMasterItemGenerationCannotChangeSuffixes"));
        Assert.Equal(0, state.Fields.Single(f => f.Filled && f.Name != game.Mod("IncreasedLife3").Name).Tier);
    }

    [GameDataFact]
    public void State_Titles()
    {
        Assert.Equal("Diamond Ring", OnAltar(game.Base("Diamond Ring", 86)).State.Title);
        var magic = OnAltar(RareRing("IncreasedLife3", "FireResist3") with { Rarity = ItemRarity.Magic }).State;
        Assert.Equal($"{game.Mod("IncreasedLife3").Name} Diamond Ring {game.Mod("FireResist3").Name}", magic.Title);
        Assert.Matches("^[A-Z][a-z]+ [A-Z][a-z]+$", OnAltar(game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1)).State.Title);
    }

    [GameDataFact]
    public void State_CountsAndRefusals()
    {
        _world.Orbs[Chaos] = 3;
        _world.Orbs[Exalted] = 0;
        var state = OnAltar().State;
        Assert.Equal(Enum.GetValues<ForgeCurrency>(), state.Currencies.Select(c => c.Currency));
        Assert.All(state.Currencies, c => Assert.Equal(c.Currency == Vaal ? 1 : 6, c.Refusals.Count));
        Assert.Equal((3, 0), (View(state, Chaos).Count, View(state, Exalted).Count));
        Assert.Equal([null, "Select a field with a modifier.", "Select a field with a modifier.", null,
            "Select a field with a modifier.", "Select a field with a modifier."], View(state, Chaos).Refusals);
        // Having none is not a refusal: the count says it.
        Assert.Equal(["Select an empty field.", null, null, "Select an empty field.", null, null], View(state, Exalted).Refusals);
        Assert.All(View(state, Transmutation).Refusals, Assert.NotNull);
        Assert.Null(Assert.Single(View(state, Vaal).Refusals));
    }

    static CurrencyView View(ItemState state, ForgeCurrency currency) => state.Currencies.Single(c => c.Currency == currency);

    [GameDataFact]
    public void State_Corrupted_ShowsFieldsButNothingIsUsable()
    {
        var state = OnAltar(RareRing("IncreasedLife3") with { Corrupted = true }).State;
        Assert.True(state.Corrupted);
        Assert.Equal(6, state.Fields.Count);
        Assert.NotNull(state.Refusal);
        Assert.All(state.Currencies, c => Assert.All(c.Refusals, r => Assert.Equal(state.Refusal, r)));
    }

    [GameDataFact]
    public async Task State_NotForgeable_ShowsTheReasonAndNoFields()
    {
        Item gem = ItemCatalog.Create(game.Items.All.First(t => t.Supported && t.Class == "Active Skill Gem"));
        Item orb = ItemCatalog.Create(game.Items.ById(CurrencyEffects.ChaosOrb)!);
        foreach (Item item in new[] { gem, orb, RareRing("IncreasedLife3") with { Identified = false }, RareRing() with { Mirrored = true } })
        {
            var (service, session, state) = OnAltar(item);
            AssertUnusable(state, ForgeItem.Refusal(item, game.Items, game.Rolls)!);
            Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, 0, 0)));
            foreach (var currency in Enum.GetValues<ForgeCurrency>())
            {
                var result = (await service.Forge(_world, Request(session, state, currency)))!;
                Assert.Equal((false, state.Refusal), (result.Done, result.Message));
                state = result.State!;
            }
            Assert.Equal(0, _world.Commits);
        }

        // What only the server knows of the item.
        _world.ItemAnswer = "Stolen items cannot be forged.";
        AssertUnusable(OnAltar().State, _world.ItemAnswer);
    }

    static void AssertUnusable(ItemState state, string refusal)
    {
        Assert.Equal(refusal, state.Refusal);
        Assert.Empty(state.Fields);
        Assert.All(state.Currencies, c => Assert.All(c.Refusals, r => Assert.Equal(refusal, r)));
        Assert.Equal([refusal], View(state, Vaal).Refusals);
    }

    // ---- the pool ----

    [GameDataFact]
    public void Pool_PagesOfTheField()
    {
        var (service, session, state) = OnAltar();
        var page = service.Pool(_world, new PoolRequest(session, state.Revision, 1, 0))!;
        Assert.Equal((session, state.Revision, 1, 0, 1), (page.Session, page.Revision, page.Field, page.Page, page.Pages));
        Assert.Equal(1, page.Families.Sum(f => f.Chance), 1e-9);
    }

    [GameDataFact]
    public void Pool_OutOfRangeOrStale_IsNull()
    {
        var (service, session, state) = OnAltar();
        foreach (int bad in new[] { int.MinValue, -1, 6, int.MaxValue })
            Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, bad, 0)));
        foreach (int bad in new[] { int.MinValue, -1, 1, int.MaxValue })
            Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, 0, bad)));
        foreach (long bad in new[] { long.MinValue, state.Revision - 1, state.Revision + 1, long.MaxValue })
            Assert.Null(service.Pool(_world, new PoolRequest(session, bad, 0, 0)));
        _world.Bag[Ring] = RareRing();
        Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, 0, 0)));
        _world.BenchActive = false;
        Assert.Null(service.Pool(_world, new PoolRequest(session, state.Revision, 0, 0)));
    }

    // ---- forging ----

    [GameDataFact]
    public async Task Forge_PaysOneAndChangesItem()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        var result = (await service.Forge(_world, Request(session, state)))!;

        Assert.Equal((session, 7, true), (result.Session, result.Request, result.Done));
        Assert.StartsWith("Rerolled ", result.Message);
        Assert.NotSame(before, _world.Bag[Ring]);
        Assert.Equal((9, 1, 1), (_world.Orbs[Chaos], Paid, _world.Commits));
        Assert.True(result.State!.Revision > state.Revision);
        Assert.Equal(9, View(result.State, Chaos).Count);
        // The field that was not selected is as it was.
        Assert.Equal(state.Fields[3].Lines, result.State.Fields[3].Lines);

        // The new state is the one to go on from.
        Assert.True((await service.Forge(_world, Request(session, result.State)))!.Done);
        Assert.Equal(8, _world.Orbs[Chaos]);
    }

    [GameDataFact]
    public async Task Forge_EveryCurrency_PaysItsOwnOrb()
    {
        Item magic = RareRing("IncreasedLife3") with { Rarity = ItemRarity.Magic }, rare = RareRing("IncreasedLife3");
        foreach (var (currency, item, field) in new[] { (Transmutation, game.Base("Diamond Ring", 86), 0), (Augmentation, magic, 3),
            (Regal, magic, 1), (Exalted, rare, 1), (Alteration, magic, 0), (Chaos, rare, 0), (Conflict, rare, 0), (Divine, rare, 0),
            (Annulment, rare, 0), (Vaal, rare, int.MinValue) })
        {
            var (service, session, state) = OnAltar(item);
            Assert.True((await service.Forge(_world, Request(session, state, currency, field)))!.Done, currency.ToString());
            Assert.Equal(9, _world.Orbs[currency]);
        }
        Assert.Equal(10, Paid);
    }

    [GameDataFact]
    public async Task Forge_NotEnough_ChangesNothing()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        _world.Orbs[Chaos] = 0;
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.Equal((false, "You have none left."), (result.Done, result.Message));
        Assert.Equal(0, _world.Commits);

        // The last orb went between the check and the payment.
        _world.Orbs[Chaos] = 1;
        _world.OnCommit = () => _world.Orbs[Chaos] = 0;
        result = (await service.Forge(_world, Request(session, result.State!)))!;
        Assert.Equal((false, "You have none left."), (result.Done, result.Message));
        Assert.Same(before, _world.Bag[Ring]);
        Assert.Equal(0, View(result.State!, Chaos).Count);
    }

    [GameDataFact]
    public async Task Forge_RefusedByRules_PaysNothing()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        foreach (int field in new[] { 1, -1, 6, int.MinValue, int.MaxValue })
        {
            var result = (await service.Forge(_world, Request(session, state, Chaos, field)))!;
            Assert.Equal((false, "Select a field with a modifier."), (result.Done, result.Message));
            state = result.State!;
        }
        Assert.False((await service.Forge(_world, Request(session, state, (ForgeCurrency)99)))!.Done);
        Assert.Equal(0, _world.Commits);
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_RefusedByTheGame_PaysNothing()
    {
        _world.OrbAnswer = c => c == Chaos ? "not this one" : null;
        var (service, session, state) = OnAltar();
        Assert.All(View(state, Chaos).Refusals, r => Assert.Equal("not this one", r));
        Assert.Null(View(state, Annulment).Refusals[0]);
        Item before = _world.Bag[Ring];
        Assert.Equal("not this one", (await service.Forge(_world, Request(session, state)))!.Message);
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_StaleRevision_RefusesWithFreshState()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        foreach (long stale in new[] { long.MinValue, state.Revision - 1, state.Revision + 100, long.MaxValue })
        {
            var result = (await service.Forge(_world, Request(session, state) with { Revision = stale }))!;
            Assert.False(result.Done);
            Assert.True(result.State!.Revision > state.Revision);
        }
        // The state of the first refusal has replaced this one.
        Assert.False((await service.Forge(_world, Request(session, state)))!.Done);
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_ItemChangedOutsideTheWindow_RefusesWithTheNewItem()
    {
        var (service, session, state) = OnAltar();
        Item changed = _world.Bag[Ring] = RareRing("IncreasedLife3");
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.False(result.Done);
        Assert.Equal([0], result.State!.Fields.Where(f => f.Filled).Select(f => f.Index));
        AssertNothingChanged(changed);
    }

    [GameDataFact]
    public async Task Forge_AnotherItemThanOnTheAltar_IsRefused()
    {
        var (service, session, state) = OnAltar();
        Item other = _world.Bag[Other] = RareRing("IncreasedLife3");
        var result = (await service.Forge(_world, Request(session, state) with { ItemId = Other }))!;
        Assert.Equal((false, Ring), (result.Done, result.State!.ItemId));
        Assert.Same(other, _world.Bag[Other]);
        Assert.Equal(0, Paid);
    }

    [GameDataFact]
    public async Task Forge_ItemGone_RefusesAndClearsAltar()
    {
        var (service, session, state) = OnAltar();
        Item item = _world.Bag[Ring];
        _world.Bag.Remove(Ring);
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.False(result.Done);
        Assert.Null(result.State);
        // It stays cleared when the item comes back.
        _world.Bag[Ring] = item;
        Assert.Null((await service.Forge(_world, Request(session, state)))!.State);
        AssertNothingChanged(item);
    }

    [GameDataFact]
    public async Task Forge_ItemChangedDuringCommit_Refuses()
    {
        var (service, session, state) = OnAltar();
        Item changed = RareRing("FireResist3");
        _world.OnCommit = () => _world.Bag[Ring] = changed;
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.False(result.Done);
        Assert.Equal([3], result.State!.Fields.Where(f => f.Filled).Select(f => f.Index));
        AssertNothingChanged(changed);
    }

    [GameDataFact]
    public async Task Forge_WhileBusy_IsRefused()
    {
        var (service, session, state) = OnAltar();
        _world.Gate = new();
        var first = service.Forge(_world, Request(session, state));
        var second = (await service.Forge(_world, Request(session, state) with { Request = 8 }))!;
        var third = (await service.Forge(_world, Request(session, second.State!) with { Request = 9 }))!;
        // Nor does a new session start another craft while this one runs.
        long reopened = service.Open(_world)!.Session;
        var again = service.Select(_world, new SelectItem(reopened, Ring))!.State!;
        var fourth = (await service.Forge(_world, Request(reopened, again)))!;

        Assert.All([second, third, fourth], r => Assert.False(r.Done));
        Assert.Equal((8, 9), (second.Request, third.Request));
        Assert.Equal((1, 0), (_world.Commits, Paid));
        _world.Gate.SetResult();
        Assert.Null(await first); // Its session is over.
        Assert.Equal(1, Paid);

        _world.Gate = null;
        var fresh = service.Select(_world, new SelectItem(reopened, Ring))!.State!;
        Assert.True((await service.Forge(_world, Request(reopened, fresh)))!.Done);
    }

    [GameDataFact]
    public async Task Forge_CommitFails_TellsNoResultAndCanGoOn()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        _world.OnCommit = () => throw new IOException("disk full");
        await Assert.ThrowsAsync<IOException>(() => service.Forge(_world, Request(session, state)));
        var failed = service.Failed(_world, Request(session, state))!;
        Assert.Equal((7, false), (failed.Request, failed.Done));
        Assert.Equal(state.Fields.Select(f => f.Lines), failed.State!.Fields.Select(f => f.Lines));
        AssertNothingChanged(before);

        _world.OnCommit = null;
        Assert.True((await service.Forge(_world, Request(session, failed.State)))!.Done);
        service.Close();
        Assert.Null(service.Failed(_world, Request(session, state)));
    }

    /// <summary>The orb is used and the item changed: whatever fails after that, the answer says so.</summary>
    [GameDataFact]
    public async Task Forge_ShowingThePaidItemFails_IsAnsweredAsPaid()
    {
        var (service, session, state) = OnAltar();
        _world.OrbAnswer = _ => _world.Commits > 0 ? throw new InvalidOperationException("no view") : null;
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.Equal((session, 7, true, null), (result.Session, result.Request, result.Done, result.State));
        Assert.StartsWith("Rerolled ", result.Message);
        Assert.Equal(1, Paid);
        Assert.Contains(_log, l => l.Contains("no view"));

        // The altar is empty; the item can be put on it again.
        _world.OrbAnswer = _ => null;
        Assert.False((await service.Forge(_world, Request(session, state)))!.Done);
        Assert.NotNull(service.Select(_world, new SelectItem(session, Ring))!.State);
        Assert.Equal(1, Paid);
    }

    /// <summary>Without an answer the client would ask for the item for ever.</summary>
    [GameDataFact]
    public void Select_ShowingTheItemFails_EmptiesTheAltar()
    {
        var (service, session, _) = OnAltar();
        _world.OrbAnswer = _ => throw new InvalidOperationException("no view");
        Assert.Equal(new StateMessage(session, null), service.Select(_world, new SelectItem(session, Ring)));
        Assert.Contains("no view", Assert.Single(_log));
        _world.OrbAnswer = _ => null;
        // The item is not left on the altar, but can be put on it again.
        Assert.Null(service.Failed(_world, new(session, 1, Ring, 1, 0, Chaos))!.State);
        Assert.NotNull(service.Select(_world, new SelectItem(session, Ring))!.State);
    }

    [GameDataFact]
    public async Task Forge_LogsEachCraftOnce_AndTellsTheClientNothingOfIt()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        var result = (await service.Forge(_world, Request(session, state)))!;
        string Describe(Item item) => string.Join("; ", item.Mods.Select(game.Items.Mods.Describe));
        Assert.Equal($"crafted {Chaos} on item {Ring}: [{Describe(before)}] -> [{Describe(_world.Bag[Ring])}]", Assert.Single(_log));
        Assert.DoesNotContain(game.Mod("IncreasedLife3").Id, ForgeJson.Write(result));

        await service.Forge(_world, Request(session, result.State!, Exalted)); // Refused.
        _world.OnCommit = () => _world.Orbs[Chaos] = 0;
        await service.Forge(_world, Request(session, service.Select(_world, new SelectItem(session, Ring))!.State!)); // Not paid.
        Assert.Single(_log);
    }

    [GameDataFact]
    public async Task Forge_SessionEndsDuringCommit_ReturnsNull()
    {
        var (service, session, state) = OnAltar();
        _world.Gate = new();
        var forging = service.Forge(_world, Request(session, state));
        service.Close();
        _world.Gate.SetResult();
        Assert.Null(await forging);
        Assert.Equal(1, Paid); // Paid and changed all the same.
        Assert.Equal($"ForgeRequest got no answer: session {session} ended meanwhile; it was paid and done.", _log[^1]);
    }

    [GameDataFact]
    public async Task Forge_WrongSession_ReturnsNull()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        Assert.Null(await service.Forge(_world, Request(session + 1, state)));
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_BenchGone_ReturnsNull()
    {
        var (service, session, state) = OnAltar();
        Item before = _world.Bag[Ring];
        _world.BenchActive = false;
        Assert.Null(await service.Forge(_world, Request(session, state)));
        Assert.Null(service.Select(_world, new SelectItem(session, Ring)));
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_DisabledCurrency_Refuses()
    {
        var settings = ForgeSettings.Default with { Enabled = new HashSet<ForgeCurrency> { Annulment } };
        var (service, session, state) = OnAltar(settings: settings);
        Item before = _world.Bag[Ring];
        Assert.All(state.Currencies.Where(c => c.Currency != Annulment), c => Assert.All(c.Refusals, r => Assert.Equal(Off, r)));
        Assert.Null(View(state, Annulment).Refusals[0]);
        var result = (await service.Forge(_world, Request(session, state)))!;
        Assert.Equal((false, Off), (result.Done, result.Message));
        Assert.Equal(Off, (await service.Forge(_world, Request(session, result.State!, Vaal)))!.Message);
        AssertNothingChanged(before);
    }

    [GameDataFact]
    public async Task Forge_VaalMakesAUniqueJewel_ItStaysOnTheAltar()
    {
        Item jewel = game.Base("Cobalt Jewel", 86);
        for (int tries = 0; tries < 200; tries++)
        {
            _world.Orbs[Vaal] = 10;
            var service = new ForgeService(game.Rules(), game.Text, ForgeSettings.Default, new Random(tries), _log.Add);
            _world.Bag[Ring] = jewel;
            long session = service.Open(_world)!.Session;
            var state = service.Select(_world, new SelectItem(session, Ring))!.State!;
            var result = (await service.Forge(_world, Request(session, state, Vaal)))!;
            Assert.True(result.Done);
            Assert.True(result.State!.Corrupted);
            if (_world.Bag[Ring].Rarity != ItemRarity.Unique) continue;

            Assert.Equal((Ring, 3), (result.State.ItemId, result.State.Rarity));
            Assert.Equal(game.Uniques.NameOf(_world.Bag[Ring]), result.State.Title);
            AssertUnusable(result.State, "Unique items cannot be forged.");
            return;
        }
        Assert.Fail("No unique jewel in 200 tries.");
    }
}
