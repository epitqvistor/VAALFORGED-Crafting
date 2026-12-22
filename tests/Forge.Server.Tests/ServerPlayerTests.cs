using GameServer.Core.Protocol.Instance;

namespace Forge.Server.Tests;

/// <summary>A real player of the server at the forge's bench, with an empty inventory and stash saved in a database of this
/// run. Only the client is missing: what is sent goes nowhere.</summary>
public abstract class ServerPlayerTests : IDisposable
{
    protected const byte Main = PlayerInventories.MainInventory;
    const uint Bench = 40;

    protected ServerPlayerTests(GameFixture game)
    {
        Game = game;
        if (GameFixture.ClientDb is null) return;
        game.UseServer();
        string name = "Forge" + Guid.NewGuid().ToString("N")[..12];
        Player = new Player(new(1, "Hideout", 100, 100, 10, 10, null, []), 1, 1)
        {
            BenchOpen = true, CraftingBenchObject = Bench, PlayerLife = 100,
            LeagueModule = new LeagueRuntime(new GameServer.Core.Accounts.League("Standard", "Standard", false, false), new HashSet<string>([Owner])),
            Character = { Name = name, Account = name, League = "Standard" },
        };
        Player.HideoutDoodads[Bench] = new HideoutCatalog.Doodad("Bench", ForgeSettings.Default.BenchHash, HideoutCatalog.CraftingBenchType, null, 10, 10, 0, 0);
        World = new PlayerForgeWorld(Player, ForgeSettings.Default.BenchHash, Log.Add);
    }

    /// <summary>The events of this module reach the player's league.</summary>
    protected const string Owner = "Game";
    protected GameFixture Game { get; }
    protected Player Player { get; } = null!;
    private protected PlayerForgeWorld World { get; } = null!;
    protected List<string> Log { get; } = [];
    protected PlayerInventories Bag => global::Game.ItemsOf(Player);
    protected AccountStash Stash => global::Game.PersonalStashOf(Player);

    protected Item Orb(ForgeCurrency currency, int count) =>
        ItemCatalog.Create(Game.Items.ById(ForgeRules.MetadataId(currency))!) with { StackSize = (ushort)count };

    protected string StashKey => AccountStash.Key(Player.Character.Account!, Player.Character.League);

    protected void PutInStash(ForgeCurrency currency, int count, int tab = 0) =>
        Assert.True(Stash.AddStacked(tab, Orb(currency, count), global::Game.ShapeOf, out string why) is { Any: true }, why);

    protected static string Mods(Item item) => string.Join(' ', item.Mods.Select(m => $"{m.Hash}:{string.Join(',', m.Values)}"));

    /// <summary>What the save database holds: a failed save makes the server load the items anew, and the loaded stash is
    /// forgotten.</summary>
    protected (string Mods, int InBag, int InStash) Saved(uint id, ForgeCurrency currency)
    {
        var used = Bag;
        Saves.FailWrite = _ => true;
        Assert.ThrowsAny<Exception>(() => used.Change(Main, id, i => i with { Quality = 7 }));
        Saves.FailWrite = null;
        Assert.NotSame(used, Bag);
        AccountStash.Forget(StashKey);
        uint hash = Orb(currency, 1).TypeHash;
        return (Mods(World.Find(id)!), Bag.Count(Main, hash), Stash.CountOf(hash));
    }

    public virtual void Dispose()
    {
        Saves.FailWrite = null;
        GC.SuppressFinalize(this);
    }
}
