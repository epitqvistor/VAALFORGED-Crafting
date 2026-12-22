using System.Globalization;
using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>
/// One player's forge: the session, the item on the altar and the crafts. A client's numbers are never trusted: a request
/// counts only for the open session, and a craft only for the very item and revision the client was last sent.
/// Every member locks, except while a craft is being paid; meanwhile no other craft starts.
/// </summary>
/// <param name="log">For what happened to items and orbs, also when it failed.</param>
/// <param name="note">For what a client can cause for nothing and as often as it likes, such as a request that gets no answer;
/// like <paramref name="log"/> when it is not given.</param>
internal sealed class ForgeService(ForgeRules rules, ModText text, ForgeSettings settings, Random random, Action<string> log,
    Action<string>? note = null)
{
    /// <summary>The seconds between two bench checks of an open session.</summary>
    const double CheckSeconds = 0.25;
    const string Changed = "The item has changed. Look at it and try again.";
    const string Gone = "The item is no longer in your inventory.";
    const string NoneLeft = "You have none left.";

    /// <summary>The last session number of all players: no number is used twice while the mod is loaded.</summary>
    static long _lastSession;

    readonly Lock _lock = new();
    readonly ForgeView _view = new(rules, text, settings);
    readonly Action<string> _note = note ?? log;
    long? _session;
    double _sinceCheck;
    /// <summary>The altar's item id, 0 for none, and the item as it was last sent.</summary>
    uint _itemId;
    Item? _shown;
    /// <summary>Of the state last sent; it rises with every state.</summary>
    long _revision;
    bool _busy;

    public bool IsOpen { get { lock (_lock) return _session is not null; } }

    /// <summary>Starts a session with an empty altar, in place of an open one; null when the bench is not active.</summary>
    public OpenForge? Open(IForgeWorld world)
    {
        lock (_lock)
        {
            if (!world.BenchActive) return null;
            _sinceCheck = 0;
            EmptyAltar();
            _session = Interlocked.Increment(ref _lastSession);
            return new(_session.Value);
        }
    }

    /// <summary>Ends the session, whichever it is; null when there was none.</summary>
    public CloseForge? Close()
    {
        lock (_lock)
        {
            if (_session is not { } session) return null;
            _session = null;
            return new(session);
        }
    }

    /// <summary>Ends the session if it is this one.</summary>
    public bool Close(long session)
    {
        lock (_lock)
        {
            if (_session == session) return Close() is not null;
            Drop(nameof(CloseForge), OtherSession(session));
            return false;
        }
    }

    /// <summary>Counts the time and now and then looks at the bench: the session it ended because the bench is no longer
    /// active, else null.</summary>
    public CloseForge? Tick(IForgeWorld world, double seconds)
    {
        lock (_lock)
        {
            if (_session is null || (_sinceCheck += seconds) < CheckSeconds) return null;
            _sinceCheck = 0;
            return world.BenchActive ? null : Close();
        }
    }

    /// <summary>Puts an item on the altar; null when the request is not of a session at an active bench. An item that cannot be
    /// shown is not put there: the altar is then empty.</summary>
    public StateMessage? Select(IForgeWorld world, SelectItem request)
    {
        lock (_lock)
        {
            if (!Current(world, request.Session, nameof(SelectItem))) return null;
            _itemId = request.ItemId;
            try
            {
                return new(request.Session, State(world));
            }
            catch (Exception ex)
            {
                _note($"item {request.ItemId} cannot be shown on the altar: {ex}");
                EmptyAltar();
                return new(request.Session, null);
            }
        }
    }

    /// <summary>A page of what a field can roll; null when there is no such page or the altar has changed since.</summary>
    public PoolPage? Pool(IForgeWorld world, PoolRequest request)
    {
        lock (_lock)
        {
            if (!Current(world, request.Session, nameof(PoolRequest))) return null;
            if (Altar(world) is not { } item) return No("the altar is empty.");
            if (!Fresh(item, request.Revision)) return No($"revision {request.Revision} is not that of the item as it is now ({_revision} was sent last).");
            int fields = _view.Fields(world, item);
            if (request.Field < 0 || request.Field >= fields) return No($"there is no field {request.Field} of {fields}.");
            var pages = _view.Pool(world, item, request.Field);
            if (request.Page < 0 || request.Page >= pages.Count) return No($"there is no page {request.Page} of {pages.Count}.");
            return new(request.Session, request.Revision, request.Field, request.Page, pages.Count, pages[request.Page]);
        }

        PoolPage? No(string why)
        {
            Drop(nameof(PoolRequest), why);
            return null;
        }
    }

    /// <summary>One craft; null when the request is not of a session at an active bench, or the session ended while the
    /// craft was paid. The outcome is rolled once, and told only after it was paid. Once it is paid the answer always says
    /// so. When it throws, nothing was paid or changed, and <see cref="Failed"/> has the answer.</summary>
    public async Task<ForgeResult?> Forge(IForgeWorld world, ForgeRequest request)
    {
        Item item;
        ForgeOutcome outcome;
        lock (_lock)
        {
            if (!Current(world, request.Session, nameof(ForgeRequest))) return null;
            if (_busy) return Answer(world, request, false, "The last craft is not finished yet.");
            if (Altar(world) is not { } live) return Answer(world, request, false, Gone);
            if (request.ItemId != _itemId || !Fresh(live, request.Revision)) return Answer(world, request, false, Changed);
            if (_view.Refusal(world, live, request.Field, request.Currency) is { } refusal) return Answer(world, request, false, refusal);
            if (world.Count(request.Currency) == 0) return Answer(world, request, false, NoneLeft);
            item = live;
            outcome = rules.Apply(item, request.Field, request.Currency, random)!;
            _busy = true;
        }
        PayOutcome paid;
        try { paid = await world.Commit(request.ItemId, item, outcome.Item, request.Currency); }
        finally { lock (_lock) _busy = false; }
        if (paid != PayOutcome.Done)
            lock (_lock) return Over(request, "nothing was paid") ? null : Answer(world, request, false, paid == PayOutcome.NotEnough ? NoneLeft : Changed);
        try
        {
            log($"crafted {request.Currency} on item {request.ItemId}: [{Describe(item)}] -> [{Describe(outcome.Item)}]");
            lock (_lock) return Over(request, "it was paid and done") ? null : Answer(world, request, true, outcome.Message);
        }
        catch (Exception ex)
        {
            log($"{request.Currency} on item {request.ItemId} was paid, but the item cannot be shown: {ex}");
            lock (_lock)
            {
                if (Over(request, "it was paid and done")) return null;
                EmptyAltar();
                return new(request.Session, request.Request, true, outcome.Message, null);
            }
        }
    }

    /// <summary>The modifiers with their internal ids and values, for the server's log only.</summary>
    string Describe(Item item) => string.Join("; ", item.Mods.Select(rules.Items.Mods.Describe));

    /// <summary>The answer to a craft that threw; null when its session is over.</summary>
    public ForgeResult? Failed(IForgeWorld world, ForgeRequest request)
    {
        lock (_lock) return Over(request, "nothing was paid") ? null : Answer(world, request, false, "Something went wrong. This is your item as it is now.");
    }

    /// <summary>Whether this is the open session and the player is at the bench; if not, the log says why.</summary>
    bool Current(IForgeWorld world, long session, string type)
    {
        string? why = _session != session ? OtherSession(session) : world.BenchActive ? null : "the forge's bench is not open.";
        if (why is not null) Drop(type, why);
        return why is null;
    }

    /// <summary>Whether the session ended before its craft could be answered, which the log then says.</summary>
    bool Over(ForgeRequest request, string outcome)
    {
        if (_session == request.Session) return false;
        log($"{nameof(ForgeRequest)} got no answer: session {request.Session} ended meanwhile; {outcome}.");
        return true;
    }

    string OtherSession(long session) => $"session {session} is not the open one ({_session?.ToString(CultureInfo.InvariantCulture) ?? "none"}).";

    void Drop(string type, string why) => _note($"{type} got no answer: {why}");

    void EmptyAltar()
    {
        _itemId = 0;
        _shown = null;
    }

    Item? Altar(IForgeWorld world) => _itemId == 0 ? null : world.Find(_itemId);

    /// <summary>The client has seen this very item: an item that changed in any way is another object.</summary>
    bool Fresh(Item item, long revision) => revision == _revision && ReferenceEquals(item, _shown);

    ForgeResult Answer(IForgeWorld world, ForgeRequest request, bool done, string message) =>
        new(request.Session, request.Request, done, message, State(world));

    /// <summary>The altar as it is now, under a new revision. An item that is gone leaves the altar for good.</summary>
    ItemState? State(IForgeWorld world)
    {
        _revision++;
        _shown = Altar(world);
        if (_shown is not null) return _view.State(world, _itemId, _revision, _shown);
        _itemId = 0;
        return null;
    }
}
