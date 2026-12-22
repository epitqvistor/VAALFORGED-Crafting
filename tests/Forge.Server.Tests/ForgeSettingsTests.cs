using System.Text.Json;
using GameServer.Modding;

namespace Forge.Server.Tests;

public class ForgeSettingsTests
{
    /// <summary>A mod context that reads the shipped settings.json as LocalExile's mod host does.</summary>
    sealed class Context(string? values, Exception? error = null) : IModContext
    {
        public List<string> Lines { get; } = [];
        public ModManifest Manifest => throw new NotSupportedException();
        public IModuleLifetime Lifetime => throw new NotSupportedException();
        public string Folder => throw new NotSupportedException();
        public void Log(string message) => Lines.Add(message);
        public T Settings<T>() => error is not null
            ? throw error
            : ModSettings.Bound<T>(ModSettings.Merge(ModSettings.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "settings.json"))), values, Log));
        public void SaveSettings<T>(T settings) => throw new NotSupportedException();
        public void ProvideLeagueRules(Func<LeagueRules> rules) => throw new NotSupportedException();
    }

    static void AssertDefault(ForgeSettings settings)
    {
        Assert.Equal((2794751436u, 0.5), (settings.BenchHash, settings.ConflictUpgradeChance));
        Assert.Equal(Enum.GetValues<ForgeCurrency>(), settings.Enabled.Order());
    }

    [Fact]
    public void Load_ShippedSettings_AreTheDefaults()
    {
        var mod = new Context(null);
        AssertDefault(ForgeSettings.Load(mod));
        Assert.Empty(mod.Lines);
    }

    [Fact]
    public void Load_UserValues()
    {
        var settings = ForgeSettings.Load(new Context("""{"benchHash":4294967295,"conflictUpgradeChance":1,"enabledCurrencies":["Vaal","Chaos"]}"""));
        Assert.Equal((uint.MaxValue, 1.0), (settings.BenchHash, settings.ConflictUpgradeChance));
        Assert.Equal([ForgeCurrency.Chaos, ForgeCurrency.Vaal], settings.Enabled.Order());
    }

    [Fact]
    public void Load_ValuesOutOfRange_KeepTheirDefaults()
    {
        var mod = new Context("""{"benchHash":-1,"conflictUpgradeChance":2,"enabledCurrencies":["Mirror"]}""");
        AssertDefault(ForgeSettings.Load(mod));
        Assert.Equal(3, mod.Lines.Count);
    }

    public static TheoryData<Exception> Errors =>
        [new FormatException("damaged"), new IOException("damaged"), new UnauthorizedAccessException("damaged"), new JsonException("damaged")];

    [Theory]
    [MemberData(nameof(Errors))]
    public void Load_Unreadable_UsesTheDefaultsAndLogs(Exception error)
    {
        var mod = new Context(null, error);
        AssertDefault(ForgeSettings.Load(mod));
        Assert.Contains("damaged", Assert.Single(mod.Lines));
    }
}
