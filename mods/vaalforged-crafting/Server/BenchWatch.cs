namespace Vaalytics.Mods.Forge;

/// <summary>Whether a player stands at an open crafting bench that is the forge's doodad.</summary>
internal static class BenchWatch
{
    public static bool Active(Player player, uint benchHash) => OpenBenchHash(player) == benchHash;

    /// <summary>The doodad hash of the hideout bench whose panel the player has open, or null.</summary>
    public static uint? OpenBenchHash(Player player)
    {
        if (!player.BenchOpen || player.CraftingBenchObject == 0) return null;
        lock (player.HideoutDoodads)
            return player.HideoutDoodads.TryGetValue(player.CraftingBenchObject, out HideoutCatalog.Doodad? bench) ? bench.Hash : null;
    }
}
