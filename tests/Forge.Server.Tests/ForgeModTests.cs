using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Modding;
using static Vaalytics.Mods.Forge.ForgeCurrency;

namespace Forge.Server.Tests;

/// <summary>The whole server half: a client's messages in, the messages to it out, a real player between them.</summary>
[Collection(GameDataCollection.Name)]
public sealed class ForgeModTests : ServerPlayerTests
{
    sealed class Context(Action<string> log) : IModContext
    {
        public ModManifest Manifest { get; } = new(Owner, "1.0.0", ModKind.Feature, [], "vaalforged-crafting.dll");
        public IModuleLifetime Lifetime => throw new NotSupportedException();
        public string Folder => throw new NotSupportedException();
        public void Log(string message) => log(message);
        public T Settings<T>() => ModSettings.Bound<T>(ModSettings.Merge(ModSettings.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "settings.json"))), null, Log));
        public void SaveSettings<T>(T settings) => throw new NotSupportedException();
        public void ProvideLeagueRules(Func<LeagueRules> rules) => throw new NotSupportedException();
    }

    readonly ForgeMod _mod = new();
    readonly List<(string Type, string Json)> _sent = [];

    public ForgeModTests(GameFixture game) : base(game)
    {
        if (GameFixture.ClientDb is null) return;
        Player.Connection.Outbox = (bytes, _) => { _sent.Add(Read(bytes)); return Task.CompletedTask; };
        _mod.Load(new Context(Log.Add));
    }

    public override void Dispose()
    {
        _mod.Dispose();
        base.Dispose();
    }

    /// <summary>The envelope follows the message id, the ruleset's row and a length of one to four bytes.</summary>
    static (string, string) Read(byte[] bytes)
    {
        for (int at = 4; at < 8; at++)
            if (NmodEnvelope.TryDecode(bytes[at..], out string channel, out string type, out string json) && channel == ForgeProtocol.Channel) return (type, json);
        throw new InvalidDataException("Not a message of the forge.");
    }

    Task<bool> Receive<T>(T message) => Receive(typeof(T).Name, ForgeJson.Write(message));

    Task<bool> Receive(string type, string json)
    {
        byte[] frame = NmodEnvelope.Encode(ForgeProtocol.Channel, type, json, 1);
        var action = new LoginWriter().U16(InstanceRulesets.ActionId).U8(NmodEnvelope.HostRulesetId);
        InstanceProtocol.CompactUInt(action, (uint)frame.Length);
        return GameEvents.AnyPacket(Player, InstanceRulesets.ActionId, action.Bytes(frame).ToArray());
    }

    /// <summary>The one message sent since the last call.</summary>
    T Answer<T>() where T : class
    {
        var (type, json) = Assert.Single(_sent);
        _sent.Clear();
        Assert.Equal(typeof(T).Name, type);
        Assert.True(ForgeJson.TryRead(json, out T? message), json);
        return message;
    }

    async Task<long> OpenBench()
    {
        Assert.True(await Receive(new BenchOpened(ForgeProtocol.Contract)));
        return Answer<OpenForge>().Session;
    }

    async Task Tick(double seconds)
    {
        foreach (var (_, run) in GameEvents.AreaTick.Subscribers(Player))
            if (run(Player) is { } work) await work(Player, seconds);
    }

    [GameDataFact]
    public async Task Craft_FromTheClientsMessages()
    {
        Item ring = Game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1);
        uint id = Bag.Add(Main, 0, 0, ring).Id;
        PutInStash(Chaos, 2);
        long session = await OpenBench();
        await Receive(new SelectItem(session, id));
        ItemState state = Answer<StateMessage>().State!;
        int field = state.Fields.First(f => f.Filled).Index;
        await Receive(new PoolRequest(session, state.Revision, field, 0));
        Assert.NotEmpty(Answer<PoolPage>().Families);

        await Receive(new ForgeRequest(session, 5, id, state.Revision, field, Chaos));
        var result = Answer<ForgeResult>();
        Assert.True(result.Done, result.Message);
        Assert.Equal((5, 1), (result.Request, result.State!.Currencies.Single(c => c.Currency == Chaos).Count));
        Assert.NotEqual(Mods(ring), Mods(World.Find(id)!));
        Assert.StartsWith($"{Player.Character.Name}: crafted Chaos on item {id}: ", Log[^1]);
        Assert.Equal((Mods(World.Find(id)!), 0, 1), Saved(id, Chaos));
    }

    /// <summary>Junk of the client fills its share of the log, but does not hide a craft that failed.</summary>
    [GameDataFact]
    public async Task Craft_ThatFails_IsLoggedAlsoAfterAFlood()
    {
        uint id = Bag.Add(Main, 0, 0, Game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1)).Id;
        PutInStash(Chaos, 2);
        long session = await OpenBench();
        await Receive(new SelectItem(session, id));
        ItemState state = Answer<StateMessage>().State!;
        for (int i = 0; i < 100; i++) await Receive("Junk", "{}");
        Assert.Contains("left out", Log[^1]);

        Saves.FailWrite = _ => true;
        await Receive(new ForgeRequest(session, 5, id, state.Revision, state.Fields.First(f => f.Filled).Index, Chaos));
        Saves.FailWrite = null;
        Assert.False(Answer<ForgeResult>().Done);
        Assert.Contains(Log, l => l.StartsWith($"{Player.Character.Name}: craft Chaos on item {id} failed: ") && l.Contains("IOException"));
    }

    /// <summary>What LECE sends in the game: the currency as a number. 1.0.1 dropped it without a word.</summary>
    [GameDataFact]
    public async Task Craft_WithTheCurrencyAsANumber()
    {
        Item ring = Game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1);
        uint id = Bag.Add(Main, 0, 0, ring).Id;
        PutInStash(Chaos, 2);
        long session = await OpenBench();
        await Receive(new SelectItem(session, id));
        ItemState state = Answer<StateMessage>().State!;
        int field = state.Fields.First(f => f.Filled).Index;

        await Receive("ForgeRequest", $$"""{"session":{{session}},"request":5,"itemId":{{id}},"revision":{{state.Revision}},"field":{{field}},"currency":5}""");
        var result = Answer<ForgeResult>();
        Assert.True(result.Done, result.Message);
        Assert.Equal(1, result.State!.Currencies.Single(c => c.Currency == Chaos).Count);
        Assert.NotEqual(Mods(ring), Mods(World.Find(id)!));
        Assert.Equal((Mods(World.Find(id)!), 0, 1), Saved(id, Chaos));
    }

    [GameDataFact]
    public async Task Craft_SaveFails_AnswersWithTheItemAsItWas()
    {
        uint id = Bag.Add(Main, 0, 0, Game.Rolled("Diamond Ring", 86, ItemRarity.Rare, 1)).Id;
        PutInStash(Chaos, 2);
        string before = Mods(World.Find(id)!);
        long session = await OpenBench();
        await Receive(new SelectItem(session, id));
        ItemState state = Answer<StateMessage>().State!;
        var request = new ForgeRequest(session, 5, id, state.Revision, state.Fields.First(f => f.Filled).Index, Chaos);

        Saves.FailWrite = _ => true;
        await Receive(request);
        Saves.FailWrite = null;
        var result = Answer<ForgeResult>();
        Assert.False(result.Done);
        Assert.Contains("went wrong", result.Message);
        Assert.Equal((before, 2), (Mods(World.Find(id)!), World.Count(Chaos)));
        Assert.Contains(Log, l => l.StartsWith($"{Player.Character.Name}: craft Chaos on item {id} failed: ") && l.Contains("IOException"));

        await Receive(request with { Revision = result.State!.Revision });
        Assert.True(Answer<ForgeResult>().Done);
        Assert.Equal(1, World.Count(Chaos));
    }

    [GameDataFact]
    public async Task Messages_WithoutASessionOrDamaged_AreIgnored()
    {
        await Receive(new SelectItem(1, 1));
        await Receive(new CloseForge(1));
        Assert.Equal([$"{Player.Character.Name}: SelectItem got no answer: no bench was opened.",
            $"{Player.Character.Name}: CloseForge got no answer: no bench was opened."], Log.Skip(1));
        await OpenBench();
        foreach (string type in new[] { "BenchOpened", "CloseForge", "SelectItem", "PoolRequest", "ForgeRequest", "Other", "" })
            foreach (string json in new[] { "", "{}", "null", "{" })
                await Receive(type, json);
        Assert.Empty(_sent);
        Assert.DoesNotContain(Log, l => l.Contains("failed"));
        // 28 messages, but a client cannot fill the log.
        Assert.InRange(Log.Count, 10, 25);
        Assert.Contains("left out", Log[^1]);
    }

    [GameDataFact]
    public async Task Messages_ThatCannotBeRead_AreLoggedWithTheirText()
    {
        await OpenBench();
        int lines = Log.Count;
        await Receive("ForgeRequest", """{"currency":99,"x":"a""" + "\n\u001b[2J\u2028" + new string('b', 500));
        await Receive("Oth\ner", "{}");
        Assert.Empty(_sent);
        string? name = Player.Character.Name;
        Assert.StartsWith($$"""{{name}}: ForgeRequest got no answer: it cannot be read: {"currency":99,"x":"a[2Jbbb""", Log[lines]);
        Assert.InRange(Log[lines].Length, 200, 320);
        Assert.Equal($"{name}: Other got no answer: this version does not know it: {{}}", Log[lines + 1]);
    }

    [GameDataFact]
    public async Task Messages_OfAPlayerWhoIsLeaving_AreLogged()
    {
        long session = await OpenBench();
        Player.LeavingArea = true;
        await Receive(new SelectItem(session, 0));
        Assert.Empty(_sent);
        Assert.Contains(Log, l => l.EndsWith("SelectItem got no answer: the forge's bench is not open."));
    }

    [GameDataFact]
    public async Task Bench_OfAnotherKindOrContract_StaysTheStockOne()
    {
        await Receive(new BenchOpened(ForgeProtocol.Contract + 1));
        Player.BenchOpen = false;
        await Receive(new BenchOpened(ForgeProtocol.Contract));
        Assert.Empty(_sent);
        Assert.Equal([$"bench opened by a client of contract {ForgeProtocol.Contract + 1}, this is {ForgeProtocol.Contract}: the stock bench stays.",
            "bench opened, but it is not the forge's (open bench hash: none): the stock bench stays."], Log.Skip(1));
    }

    /// <summary>Halves up to 1.0.0 have contract 1 and those of 1.0.1 contract 2, and their check is this one: the server of the
    /// pair keeps the stock bench, and the client opens its window only on OpenForge.</summary>
    [GameDataTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Bench_OfAnOlderClient_StaysTheStockOne(int contract)
    {
        await Receive("BenchOpened", $$"""{"contract":{{contract}}}""");
        Assert.Empty(_sent);
        Assert.Equal([$"bench opened by a client of contract {contract}, this is 3: the stock bench stays."], Log.Skip(1));
    }

    [GameDataFact]
    public async Task Session_EndsWithTheBench()
    {
        long session = await OpenBench();
        await Tick(0.3);
        Assert.Empty(_sent);
        Player.BenchOpen = false;
        await Tick(0.3);
        Assert.Equal(session, Answer<CloseForge>().Session);
        await Tick(0.3);
        Assert.Empty(_sent);
        Assert.Equal($"session {session} closed: the bench is no longer open (CloseForge sent).", Log[^1]);
    }

    [GameDataFact]
    public async Task Session_ClosedByTheClient()
    {
        long session = await OpenBench();
        await Receive(new CloseForge(session + 1));
        await Receive(new CloseForge(session));
        await Receive(new CloseForge(session));
        Assert.Empty(_sent);
        string? name = Player.Character.Name;
        Assert.Equal([$"{name}: CloseForge got no answer: session {session + 1} is not the open one ({session}).",
            $"session {session} closed by the client.",
            $"{name}: CloseForge got no answer: session {session} is not the open one (none)."], Log.Skip(2));
    }

    [GameDataFact]
    public async Task Unload_ClosesTheSession_AndHearsNothingMore()
    {
        long session = await OpenBench();
        _mod.Dispose();
        Assert.Equal(session, Answer<CloseForge>().Session);
        Assert.Equal($"session {session} closed: the mod is unloading (CloseForge sent).", Log[^1]);
        Assert.False(await Receive(new BenchOpened(ForgeProtocol.Contract)));
        Assert.Empty(_sent);
    }
}
