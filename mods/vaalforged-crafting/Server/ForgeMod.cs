using System.Runtime.CompilerServices;
using GameServer.Core.Protocol.Instance;
using GameServer.Modding;

namespace Vaalytics.Mods.Forge;

/// <summary>
/// The server half: opens a forge session when a player's client reports its bench panel open and the server sees the
/// player at the forge's bench, passes the session's requests to the player's <see cref="ForgeService"/>, and ends the
/// session when the player leaves the bench.
/// </summary>
public sealed class ForgeMod : IMod, IDisposable
{
    /// <summary>A player's forge and what it sees of the player.</summary>
    sealed record Station(ForgeService Service, PlayerForgeWorld World);

    readonly List<IDisposable> _handles = [];
    readonly ConditionalWeakTable<Player, Station> _stations = new();
    readonly ConditionalWeakTable<Player, LogLimit> _limits = new();
    ForgeSettings _settings = ForgeSettings.Default;
    ForgeBridge? _bridge;
    ModText? _text;
    Action<string> _log = _ => { };

    public void Load(IModContext mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string owner = mod.Manifest.Id;
        _log = mod.Log;
        _settings = ForgeSettings.Load(mod);
        _text = new ModText(StatDescriptions.Load());
        ForgeBridge bridge = _bridge = new ForgeBridge(OnMessageAsync, NoteOf);

        _handles.Add(GameEvents.Packet(InstanceRulesets.ActionId).Add(owner, bridge.HandleAsync));
        _handles.Add(GameEvents.PlayerLeaving.Add(owner, (player, _) => EndAsync(player, "the player left the area")));
        _handles.Add(GameEvents.PlayerDeath.Add(owner, died => EndAsync(died.Player, "the player died")));
        _handles.Add(GameEvents.AreaTick.Add(owner, GameEvents.Always(CheckBenchAsync)));
        _log($"loaded (bench hash {_settings.BenchHash}).");
    }

    public void Dispose()
    {
        // First, so that no message starts a session after the sessions have ended.
        for (int i = _handles.Count - 1; i >= 0; i--) _handles[i].Dispose();
        _handles.Clear();
        // Not awaited: Dispose cannot, and a failed send is logged by the bridge.
        foreach ((Player player, _) in _stations) _ = EndAsync(player, "the mod is unloading");
    }

    /// <summary>An exception would close the player's connection, so none leaves here.</summary>
    async Task OnMessageAsync(Player player, string type, string json)
    {
        try
        {
            await RouteAsync(player, type, json);
        }
        catch (Exception ex)
        {
            string line = $"{LogLimit.Clean(type)} failed: {ex}";
            if (type == nameof(ForgeRequest)) Always(player, line);
            else NoteOf(player, line);
        }
    }

    Task RouteAsync(Player player, string type, string json)
    {
        if (type == nameof(BenchOpened))
            return ForgeJson.TryRead(json, out BenchOpened? opened) ? OnBenchOpenedAsync(player, opened) : Unread();
        // Only a player who has opened a bench has a station.
        if (!_stations.TryGetValue(player, out Station? station)) return Drop("no bench was opened.");
        return type switch
        {
            nameof(CloseForge) when ForgeJson.TryRead(json, out CloseForge? close) => OnCloseForge(player, station, close),
            nameof(SelectItem) when ForgeJson.TryRead(json, out SelectItem? select) => AnswerAsync(player, station.Service.Select(station.World, select)),
            nameof(PoolRequest) when ForgeJson.TryRead(json, out PoolRequest? pool) => AnswerAsync(player, station.Service.Pool(station.World, pool)),
            nameof(ForgeRequest) when ForgeJson.TryRead(json, out ForgeRequest? forge) => OnForgeAsync(player, station, forge),
            nameof(CloseForge) or nameof(SelectItem) or nameof(PoolRequest) or nameof(ForgeRequest) => Unread(),
            _ => Drop($"this version does not know it: {LogLimit.Clean(json)}"),
        };

        Task Unread() => Drop($"it cannot be read: {LogLimit.Clean(json)}");

        Task Drop(string why)
        {
            NoteOf(player, $"{LogLimit.Clean(type)} got no answer: {why}");
            return Task.CompletedTask;
        }
    }

    /// <summary>A line that this player's client can cause as often as it likes.</summary>
    void Limited(Player player, string line) => _limits.GetValue(player, _ => new LogLimit(l => _log(l))).Write(line);

    /// <summary>A line about a craft or its payment, which no limit may hide.</summary>
    void Always(Player player, string line) => _log($"{Program.CharacterName(player)}: {line}");

    void NoteOf(Player player, string line) => Limited(player, $"{Program.CharacterName(player)}: {line}");

    Task AnswerAsync<T>(Player player, T? answer) where T : class =>
        answer is null ? Task.CompletedTask : _bridge!.SendAsync(player, answer);

    async Task OnForgeAsync(Player player, Station station, ForgeRequest request)
    {
        ForgeResult? result;
        try
        {
            result = await station.Service.Forge(station.World, request);
        }
        catch (Exception ex)
        {
            Always(player, $"craft {request.Currency} on item {request.ItemId} failed: {ex}");
            result = station.Service.Failed(station.World, request);
        }
        await AnswerAsync(player, result);
    }

    Station NewStation(Player player)
    {
        Action<string> log = line => Always(player, line);
        return new(new ForgeService(new ForgeRules(Game.ItemsFor(player), Game.RollsFor(player), Game.UniquesFor(player), Game.DropsFor(player).UniqueWeight,
            _settings.ConflictUpgradeChance), _text!, _settings, new Random(), log, line => NoteOf(player, line)),
            new PlayerForgeWorld(player, _settings.BenchHash, log));
    }

    async Task OnBenchOpenedAsync(Player player, BenchOpened opened)
    {
        if (opened.Contract != ForgeProtocol.Contract)
        {
            Limited(player, $"bench opened by a client of contract {opened.Contract}, this is {ForgeProtocol.Contract}: the stock bench stays.");
            return;
        }
        Station station = _stations.GetValue(player, NewStation);
        if (station.Service.Open(station.World) is not { } open)
        {
            Limited(player, $"bench opened, but it is not the forge's (open bench hash: {BenchWatch.OpenBenchHash(player)?.ToString() ?? "none"}): the stock bench stays.");
            return;
        }
        if (await _bridge!.SendAsync(player, open).ConfigureAwait(false))
        {
            Limited(player, $"bench opened: OpenForge sent for session {open.Session}.");
            return;
        }
        station.Service.Close(open.Session);
        Limited(player, "bench opened, but OpenForge could not be sent: the stock bench stays.");
    }

    Task OnCloseForge(Player player, Station station, CloseForge close)
    {
        if (station.Service.Close(close.Session)) Limited(player, $"session {close.Session} closed by the client.");
        return Task.CompletedTask;
    }

    Task CheckBenchAsync(Player player, double seconds) =>
        _stations.TryGetValue(player, out Station? station) && station.Service.Tick(station.World, seconds) is { } closed
            ? TellClosedAsync(player, closed, "the bench is no longer open")
            : Task.CompletedTask;

    Task EndAsync(Player player, string why) =>
        _stations.TryGetValue(player, out Station? station) && station.Service.Close() is { } closed
            ? TellClosedAsync(player, closed, why)
            : Task.CompletedTask;

    async Task TellClosedAsync(Player player, CloseForge closed, string why)
    {
        bool sent = await _bridge!.SendAsync(player, closed).ConfigureAwait(false);
        _log($"session {closed.Session} closed: {why} ({(sent ? "CloseForge sent" : "the client was not told")}).");
    }
}
