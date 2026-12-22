using System.Text;
using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>What the window lists for a field: the modifiers it can roll by family, with their chances.</summary>
internal static class ForgePool
{
    /// <summary>The families of <see cref="ForgeRules.Candidates"/>, the likeliest first, each with its tiers, best first.
    /// The chances are shares of the whole list, so a craft with that orb has exactly these odds.</summary>
    public static IReadOnlyList<PoolFamily> For(Item item, int field, ForgeRules rules, ModText text)
    {
        var candidates = rules.Candidates(item, field);
        double total = candidates.Sum(c => (long)c.Weight);
        var families = candidates.GroupBy(c => ForgeItem.FamilyKey(c.Mod)).Select(Family).ToList();
        // The game words a few families alike; the name of the best tier then tells them apart.
        var shared = families.CountBy(f => f.Text).Where(t => t.Value > 1).Select(t => t.Key).ToHashSet();
        return [.. families.Select(f => shared.Contains(f.Text) ? f with { Text = $"{f.Text} ({f.Tiers[0].Name})" } : f)
            .OrderByDescending(f => f.Chance)];

        PoolFamily Family(IEnumerable<(ModCatalog.Mod Mod, int Weight)> members)
        {
            var best = ForgeItem.BestFirst(members, c => c.Mod).ToList();
            var tiers = best.Select(c => new PoolTier(c.Mod.Name, c.Mod.Level, Lines(c.Mod), c.Weight / total)).ToList();
            string name = string.Join(", ", tiers[0].Lines);
            return new(name.Length > 0 ? name : tiers[0].Name, best.Sum(c => (long)c.Weight) / total, tiers);
        }

        string[] Lines(ModCatalog.Mod mod) => text.Range(mod).Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>The list cut into pages whose <see cref="PoolPage"/> is at most <paramref name="maxBytes"/> of JSON, in
    /// order; an empty list is one empty page. A family is never cut: one too large for a page is a page of its own.</summary>
    public static IReadOnlyList<IReadOnlyList<PoolFamily>> Pages(IReadOnlyList<PoolFamily> all, int maxBytes)
    {
        // The message around the families, with the longest numbers it can carry.
        int empty = Bytes(new PoolPage(long.MinValue, long.MinValue, int.MinValue, int.MinValue, int.MinValue, []));
        var pages = new List<IReadOnlyList<PoolFamily>>();
        var page = new List<PoolFamily>();
        int size = empty;
        foreach (var family in all)
        {
            int bytes = Bytes(family);
            if (page.Count > 0 && size + 1 + bytes > maxBytes) // 1: the comma before it.
            {
                pages.Add(page);
                page = [];
                size = empty;
            }
            size += page.Count > 0 ? 1 + bytes : bytes;
            page.Add(family);
        }
        pages.Add(page);
        return pages;

        static int Bytes<T>(T value) => Encoding.UTF8.GetByteCount(ForgeJson.Write(value));
    }
}
