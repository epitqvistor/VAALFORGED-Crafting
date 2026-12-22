using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using GameServer.Core;
using GameServer.Core.Protocol.Instance;

namespace Forge.Server.Tests;

/// <summary>The real item data, loaded once per run. LocalExile keeps it in two databases: client.db (the game's tables,
/// a copy of the workspace's one) and world.db (the server's settings, such as the affix limits; built from the
/// release's own sql/ folder, as a server does at its first start).</summary>
public sealed class GameFixture : IDisposable
{
    const string FolderPrefix = "forge-server-tests-";
    static readonly string Folder = Path.Combine(Path.GetTempPath(), $"{FolderPrefix}{Guid.NewGuid():N}");
    static readonly string ClientCopy = Path.Combine(Folder, "client.db");

    /// <summary>The workspace's client.db; null when the workspace names none or the file is absent.</summary>
    internal static string? ClientDb { get; } = FindClientDb();

    public ItemCatalog Items { get; } = null!;
    public ItemRolls Rolls { get; } = null!;
    public UniqueCatalog Uniques { get; } = null!;
    public ItemDrops Drops { get; } = null!;
    internal StatDescriptions Descriptions { get; } = null!;
    internal ModText Text { get; } = null!;

    /// <summary>LocalExile reads the path of client.db once per process, so it is set before any test runs.</summary>
    [ModuleInitializer]
    internal static void UseCopies()
    {
        Environment.SetEnvironmentVariable("Game_CLIENT_DB", ClientCopy);
        Environment.SetEnvironmentVariable("Game_SQL_DIR", Path.Combine(typeof(GameFixture).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "LocalExileDir").Value!, "sql"));
    }

    public GameFixture()
    {
        if (ClientDb is null) return; // Every test that needs the data is skipped.
        DeleteStale(Path.GetTempPath());
        Directory.CreateDirectory(Folder);
        try
        {
            // The log first: LocalExile may look for the database at any moment, so it appears when it is complete.
            if (File.Exists(ClientDb + "-wal")) Copy(ClientDb + "-wal", ClientCopy + "-wal");
            Copy(ClientDb, ClientCopy + ".part");
            File.Move(ClientCopy + ".part", ClientCopy);
            ClientTables.LoadAll(); // Into memory; it closes the copy.

            // The order of LocalExile's WorldLoader, as far as items need it.
            Program.Stats = new();
            if (Program.Stats.Checksum != Stat.Checksum)
                throw new InvalidOperationException($"{ClientDb} is of another game version than the LocalExile release.");
            GameData.Open(Path.Combine(Folder, "world.db"));
            ClusterJewels.LoadGameData();
            RadiusJewelCatalogue.LoadGameData();
            TimelessJewelCatalog.LoadGameData();
            Program.Items = Items = new ItemCatalog("data"); // The socket limits of a Vaal Orb's rare look here.
            Rolls = new ItemRolls(Items);
            Uniques = new UniqueCatalog(Items);
            Drops = new ItemDrops(Items, Rolls, uniques: Uniques);
            Descriptions = StatDescriptions.Load();
            Text = new ModText(Descriptions);
        }
        catch
        {
            // A database left open by the failed load may block the cleanup; the load's error is the one to see.
            try { Dispose(); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>What a player's items need besides the data: the game's rules, as its module sets them up, and an empty
    /// save database of this run.</summary>
    public void UseServer()
    {
        if (Saves.IsOpen) return;
        Environment.SetEnvironmentVariable("Game_START_ITEMS", "0");
        Program.Skills = new();
        Program.Rolls = Rolls;
        Program.Bench = new(Items, Rolls);
        global::Game.Uniques = Uniques;
        global::Game.Drops = Drops;
        Program.SetGameLogic(new GameServer.Modules.Game.GameLogic());
        ReopenSaves();
    }

    /// <summary>Opens the save database as a server start does, without writing what the server still had in memory.</summary>
    public void ReopenSaves() => Saves.Open(Path.Combine(Folder, "characters.db"));

    public void Dispose()
    {
        if (Saves.IsOpen) Saves.Db.Dispose();
        GameData.Close();
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
    }

    /// <summary>Deletes the copies that runs killed more than a day ago left behind; one still in use stays.</summary>
    internal static void DeleteStale(string root)
    {
        foreach (string folder in Directory.EnumerateDirectories(root, FolderPrefix + "*"))
            if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddDays(-1))
                try { Directory.Delete(folder, recursive: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The rules for a player on this data, as the server gives it to a player outside hard mode.</summary>
    internal ForgeRules Rules(double conflictUpgradeChance = 0.5) => new(Items, Rolls, Uniques, Drops.UniqueWeight, conflictUpgradeChance);

    /// <summary>A new normal item of the base with this name.</summary>
    public Item Base(string name, int itemLevel) => Base(t => t.Name == name, itemLevel);

    /// <summary>A new normal item of the first base that fits.</summary>
    public Item Base(Func<ItemCatalog.BaseType, bool> fits, int itemLevel) =>
        ItemCatalog.Create(Items.All.First(t => t.Supported && fits(t)), random: new Random(1)) with { ItemLevel = (byte)itemLevel };

    public Item Rolled(string name, int itemLevel, ItemRarity rarity, int seed) =>
        Rolls.Roll(Base(name, itemLevel), rarity, new Random(seed));

    internal ModCatalog.Mod Mod(string id) => Items.Mods.ById(id) ?? throw new ArgumentException($"No modifier {id}.", nameof(id));

    /// <summary>Copies a file another process may have open.</summary>
    static void Copy(string from, string to)
    {
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var target = new FileStream(to, FileMode.CreateNew);
        source.CopyTo(target);
    }

    static string? FindClientDb()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string config = Path.Combine(folder.FullName, "vaalytics.config.json");
            if (!File.Exists(config)) continue;
            using var json = JsonDocument.Parse(File.ReadAllText(config));
            return json.RootElement.TryGetProperty("clientDb", out var path) && File.Exists(path.GetString()) ? path.GetString() : null;
        }
        return null;
    }
}

[CollectionDefinition(Name)]
public class GameDataCollection : ICollectionFixture<GameFixture>
{
    public const string Name = "Game data";
}

/// <summary>A test on <see cref="GameFixture"/>'s data; skipped where there is none.</summary>
sealed class GameDataFactAttribute : FactAttribute
{
    public GameDataFactAttribute()
    {
        if (GameFixture.ClientDb is null) Skip = "needs the clientDb file named in vaalytics.config.json";
    }
}

/// <summary>As <see cref="GameDataFactAttribute"/>, for a theory.</summary>
sealed class GameDataTheoryAttribute : TheoryAttribute
{
    public GameDataTheoryAttribute() => Skip = new GameDataFactAttribute().Skip;
}
