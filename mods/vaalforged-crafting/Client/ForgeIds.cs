namespace Vaalytics.Mods.Forge.Client;

/// <summary>The id of a control in <c>Forge.ui</c> and what the client uses it as.</summary>
internal abstract record ControlId(string Name);
internal sealed record FrameId(string Name) : ControlId(Name);
internal sealed record LabelId(string Name) : ControlId(Name);
internal sealed record ButtonId(string Name) : ControlId(Name);

/// <summary>Every control of <c>Forge.ui</c> that the client needs. An id is made only here and is then in <see cref="All"/>, which
/// LayoutTests compares with the file.</summary>
internal static class ForgeIds
{
    static readonly List<ControlId> Made = []; // first: the fields below add to it

    public static readonly FrameId Content = Frame("content");
    public static readonly ButtonId Close = Button("close"), StockBench = Button("stock_bench");

    public static readonly FrameId PrefixHead = Frame("prefix_head"), SuffixHead = Frame("suffix_head");
    public static readonly LabelId PrefixesUsed = Label("prefixes_used"), SuffixesUsed = Label("suffixes_used");
    public static readonly FrameId WideLeft = Frame("fields_wide_left"), WideRight = Frame("fields_wide_right"),
        NarrowLeft = Frame("fields_narrow_left"), NarrowRight = Frame("fields_narrow_right");
    public static readonly PlateIds[] Wide = Many(2 * FieldPlates.Usual, i => new PlateIds($"wide_{i}")),
        Narrow = Many(2 * FieldPlates.Most, i => new PlateIds($"field_{i}"));

    public static readonly ButtonId Altar = Button("altar"), Forge = Button("forge");
    public static readonly FrameId AltarArt = Frame("altar_art"), AltarOver = Frame("altar_over"), Socket = Frame("socket");
    public static readonly LabelId[] AltarText = Many(2, i => Label($"altar_text_{i}"));
    public static readonly LabelId ForgeText = Label("forge_text");
    public static readonly FrameId[] Bench = Many(3, i => Frame($"bench_{i + 1}"));

    public static readonly FrameId BagPanel = Frame("bag_panel"), Bag = Frame("bag"), BagShade = Frame("bag_shade");
    public static readonly BagItemIds[] BagItems = Many(ForgeLayout.BagColumns * ForgeLayout.BagRows, i => new BagItemIds($"bag_item_{i}"));

    public static readonly OrbIds[] Orbs = Many(Enum.GetValues<ForgeCurrency>().Length, i => new OrbIds($"currency_{i}"));
    public static readonly LabelId[] Hint = Many(ForgeLayout.HintRows, i => Label($"hint_{i}"));
    public static readonly LabelId Spent = Label("spent");

    public static readonly FrameId PoolPanel = Frame("pool_panel"), Pool = Frame("pool"), PoolTrack = Frame("pool_track"),
        PoolThumb = Frame("pool_thumb");
    public static readonly LabelId[] PoolText = Many(ForgeLayout.PoolRows, i => Label($"pool_{i}_text")),
        PoolChance = Many(ForgeLayout.PoolRows, i => Label($"pool_{i}_chance"));

    public static IReadOnlyList<ControlId> All => Made;

    /// <summary>The controls of one field.</summary>
    public sealed class PlateIds(string id)
    {
        public ButtonId Button { get; } = ForgeIds.Button(id);
        public FrameId Dim { get; } = Frame($"{id}_dim");
        public FrameId Selected { get; } = Frame($"{id}_selected");
        public FrameId Flash { get; } = Frame($"{id}_flash");
        public FrameId Glow { get; } = Frame($"{id}_socket_glow");
        public FrameId SocketEmpty { get; } = Frame($"{id}_socket_empty");
        public FrameId SocketFilled { get; } = Frame($"{id}_socket_filled");
        public FrameId SocketLit { get; } = Frame($"{id}_socket_lit");
        public FrameId Lock { get; } = Frame($"{id}_lock");
        public LabelId Name { get; } = Label($"{id}_name");
        public LabelId Tier { get; } = Label($"{id}_tier");
        public LabelId Range { get; } = Label($"{id}_range");
        public LabelId Empty { get; } = Label($"{id}_empty");
        public LabelId[] Lines { get; } = Many(ForgeLayout.PlateLines, i => Label($"{id}_line_{i}"));
    }

    /// <summary>A place for an item of the inventory.</summary>
    public sealed class BagItemIds(string id)
    {
        public ButtonId Button { get; } = ForgeIds.Button(id);
        public FrameId Art { get; } = Frame($"{id}_art");
    }

    /// <summary>The controls of one orb.</summary>
    public sealed class OrbIds(string id)
    {
        public ButtonId Button { get; } = ForgeIds.Button(id);
        public FrameId Art { get; } = Frame($"{id}_art");
        public FrameId Dim { get; } = Frame($"{id}_dim");
        public FrameId Selected { get; } = Frame($"{id}_selected");
        public LabelId Count { get; } = Label($"{id}_count");
    }

    static FrameId Frame(string name) => Add(new FrameId(name));
    static LabelId Label(string name) => Add(new LabelId(name));
    static ButtonId Button(string name) => Add(new ButtonId(name));

    static T[] Many<T>(int count, Func<int, T> make) => [.. Enumerable.Range(0, count).Select(make)];

    static T Add<T>(T id) where T : ControlId
    {
        Made.Add(id);
        return id;
    }
}
