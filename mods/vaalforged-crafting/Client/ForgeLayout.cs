namespace Vaalytics.Mods.Forge.Client;

/// <summary>The size of a text area in UI units.</summary>
internal readonly record struct PlateSize(float Width, float Height);

/// <summary>A frame at the left or right edge of the content.</summary>
/// <param name="Place">In the content.</param>
internal sealed record OuterFrame(FrameId Id, Box Place)
{
    /// <summary>The least distance from the edge of the screen.</summary>
    const float Margin = 8;

    /// <summary>Whether the screen shows all of the frames where the content has them.</summary>
    public static bool AllInside(Box screen) => ForgeLayout.Outer.All(o => o.At(screen).X == o.InContent(screen).X);

    Box InContent(Box screen)
    {
        Box content = ScreenFit.Centre(screen, ForgeLayout.Content.Width, ForgeLayout.Content.Height);
        return Place with { X = content.X + Place.X, Y = content.Y + Place.Y };
    }

    /// <summary>Its place on the screen: that in the centred content, or further in where the screen cuts the content off.</summary>
    public Box At(Box screen)
    {
        Box place = InContent(screen);
        bool onTheLeft = Place.X + Place.Width / 2 < ForgeLayout.Content.Width / 2;
        return place with
        {
            X = onTheLeft ? Math.Max(place.X, screen.X + Margin) : Math.Min(place.X, screen.X + screen.Width - Margin - place.Width),
        };
    }
}

/// <summary>The sizes in <c>Forge.ui</c> that decide how text is broken into lines and what is drawn where. LayoutTests
/// compares them with the file that <c>tools/gen_ui.py</c> makes.</summary>
internal static class ForgeLayout
{
    /// <summary>Everything in the window: as wide as a 16:9 screen.</summary>
    public static readonly PlateSize Content = new(2844, 1600);

    /// <summary>What a screen narrower than 16:9 would cut off.</summary>
    public static readonly IReadOnlyList<OuterFrame> Outer =
    [
        new(ForgeIds.PrefixHead, new(44, 199, 422, 52)), new(ForgeIds.SuffixHead, new(2378, 199, 422, 52)),
        new(ForgeIds.WideLeft, new(44, 281, 948, 801)), new(ForgeIds.WideRight, new(1852, 281, 948, 801)),
        new(ForgeIds.NarrowLeft, new(44, 281, 916, 801)), new(ForgeIds.NarrowRight, new(1884, 281, 916, 801)),
        new(ForgeIds.BagPanel, new(59, 1108, 711, 468)), new(ForgeIds.PoolPanel, new(2074, 1108, 711, 468)),
    ];

    /// <summary>The text on a field's plate with three fields per side, and with four.</summary>
    public static readonly PlateSize Wide = new(635, 166), Narrow = new(635, 132);
    /// <summary>The labels for modifier lines on one plate, and the rows for the name above and the range below them.</summary>
    public const int PlateLines = 5;
    public const float NameHeight = 32, RangeHeight = 28, TierWidth = 200;

    public const float AltarTextWidth = 326, AltarFont = 35;

    public const float BagCell = 47;
    public const int BagColumns = 12, BagRows = 5;
    public static readonly PlateSize Bag = new(BagColumns * BagCell, BagRows * BagCell);

    public const int HintRows = 5;
    public const float HintWidth = 1002, HintFont = 30, SpentWidth = 1002, SpentFont = 26;

    public const int PoolRows = 10;
    public const float PoolRowHeight = 32, PoolTextWidth = 455, PoolFont = 26, PoolTrack = PoolRows * PoolRowHeight,
        PoolTrackWidth = 10;
}
