namespace Vaalytics.Mods.Forge.Client;

/// <summary>What the window draws of an item in the inventory. The size of a stack is not drawn.</summary>
/// <param name="Art">The metadata id of its base, by which its art is found.</param>
/// <param name="Unique">The name of a unique item, whose art is another one than its base's.</param>
internal sealed record BagItem(uint Id, int X, int Y, int Width, int Height, string Art, string Name, int Rarity, bool Corrupted, int Level,
    string? Unique = null)
{
    public ItemPicture Picture => new(Art, Unique);

    /// <summary>The item over a cell of the inventory.</summary>
    public static BagItem? At(IEnumerable<BagItem> items, int column, int row) => items.FirstOrDefault(i =>
        column >= i.X && column < i.X + i.Width && row >= i.Y && row < i.Y + i.Height);

    /// <summary>The item can stay on the control it has.</summary>
    public bool KeepsControl(BagItem before) =>
        (Id, X, Y, Width, Height, Picture) == (before.Id, before.X, before.Y, before.Width, before.Height, before.Picture);
}

/// <summary>What an item's art is found by.</summary>
/// <param name="Id">The metadata id of the base.</param>
/// <param name="Unique">The name of a unique item, or null.</param>
internal readonly record struct ItemPicture(string Id, string? Unique = null);

/// <summary>What to redraw in the inventory. LECE keeps every window made for an item's art until the mod is unloaded, so as few
/// controls as possible are made again.</summary>
/// <param name="Gone">To remove, before anything of the others is done.</param>
/// <param name="Changed">Stay where they are and look different.</param>
/// <param name="New">To make.</param>
internal sealed record BagChanges(IReadOnlyList<BagItem> Gone, IReadOnlyList<BagItem> Changed, IReadOnlyList<BagItem> New)
{
    public static BagChanges Between(IReadOnlyList<BagItem> before, IReadOnlyList<BagItem> now)
    {
        BagItem[] different = [.. now.Except(before)];
        BagItem[] changed = [.. different.Where(item => before.Any(item.KeepsControl))];
        return new([.. before.Except(now).Where(old => !changed.Any(old.KeepsControl))], changed, [.. different.Except(changed)]);
    }
}
