namespace Vaalytics.Mods.Forge.Client;

/// <summary>Which plate of the window shows which field. The plates count down the left side, then down the right one.</summary>
internal static class FieldPlates
{
    /// <summary>The window has a layout for this many fields on a side, and one for <see cref="Most"/>.</summary>
    public const int Usual = 3, Most = 4;

    public static int PerSide(IReadOnlyList<FieldView> fields) =>
        fields.Count(f => f.Suffix) > Usual || fields.Count(f => !f.Suffix) > Usual ? Most : Usual;

    /// <summary>The field on each plate; null for a plate without one.</summary>
    public static IReadOnlyList<FieldView?> Arrange(IReadOnlyList<FieldView> fields)
    {
        int perSide = PerSide(fields);
        var plates = new FieldView?[2 * perSide];
        fields.Where(f => !f.Suffix).Take(perSide).ToArray().CopyTo(plates, 0);
        fields.Where(f => f.Suffix).Take(perSide).ToArray().CopyTo(plates, perSide);
        return plates;
    }

    /// <summary>The first field that is another one after a craft on the same item, or null.</summary>
    public static int? Changed(ItemState? before, ItemState? after)
    {
        if (before is null || after is null || before.ItemId != after.ItemId) return null;
        for (int i = 0; i < after.Fields.Count; i++)
            if (i >= before.Fields.Count || !Same(before.Fields[i], after.Fields[i])) return i;
        return null;
    }

    // A record compares its lists by reference.
    static bool Same(FieldView a, FieldView b) => a with { Lines = b.Lines } == b && a.Lines.SequenceEqual(b.Lines);
}
