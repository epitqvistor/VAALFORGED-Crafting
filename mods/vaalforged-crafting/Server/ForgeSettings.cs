using GameServer.Modding;

namespace Vaalytics.Mods.Forge;

/// <summary>The mod's settings (<c>settings.json</c>), as the rules use them.</summary>
internal sealed record ForgeSettings(uint BenchHash, double ConflictUpgradeChance, IReadOnlySet<ForgeCurrency> Enabled)
{
    /// <summary>Bound by name from <c>settings.json</c>; LocalExile has checked each value against its declaration.</summary>
    internal sealed record Values(uint BenchHash, double ConflictUpgradeChance, ForgeCurrency[] EnabledCurrencies);

    public static ForgeSettings Default { get; } = new(2794751436, 0.5, Enum.GetValues<ForgeCurrency>().ToHashSet());

    public static ForgeSettings Load(IModContext mod)
    {
        try
        {
            Values values = mod.Settings<Values>();
            return new ForgeSettings(values.BenchHash, values.ConflictUpgradeChance, values.EnabledCurrencies.ToHashSet());
        }
        catch (Exception ex)
        {
            // Damaged, locked, not ours to read: whatever it is, the mod loads.
            mod.Log($"settings.json could not be read ({ex.GetType().Name}: {ex.Message}); using the defaults.");
            return Default;
        }
    }
}
