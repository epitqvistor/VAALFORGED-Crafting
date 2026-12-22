namespace Vaalytics.Mods.Forge;

/// <summary>A rectangle in the game's UI units, from the top left corner of the screen.</summary>
public readonly record struct Box(float X, float Y, float Width, float Height);

/// <summary>Sizes and positions of the full-screen window and what is centred in it.</summary>
public static class ScreenFit
{
    /// <summary>The game's UI is this high at every resolution; its width follows from the shape of the screen.</summary>
    public const float UiHeight = 1600;

    /// <summary>The narrowest screen the window is made for, 16:10.</summary>
    const float LeastScreen = UiHeight * 16 / 10;

    // LECE's own HUD code takes anything smaller for a viewport from before the first frame.
    const float LeastWidth = 320, LeastHeight = 200;

    /// <summary>The whole screen for a viewport in pixels, or null when that is no usable viewport.</summary>
    public static Box? Screen(float viewportWidth, float viewportHeight) =>
        float.IsFinite(viewportWidth) && float.IsFinite(viewportHeight) && viewportWidth >= LeastWidth && viewportHeight >= LeastHeight
            ? new Box(0, 0, UiHeight * viewportWidth / viewportHeight, UiHeight)
            : null;

    /// <summary>Whether all of the window can be seen on this screen.</summary>
    public static bool HasRoom(Box screen) => screen.Width >= LeastScreen;

    /// <summary>A box of this size in the middle of the area; one that is larger sticks out evenly.</summary>
    public static Box Centre(Box area, float width, float height) =>
        new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);

    /// <summary>The largest box with the shape of an item of this many inventory cells, in the middle of the area.</summary>
    public static Box Item(Box area, int cellsWide, int cellsHigh)
    {
        int wide = Math.Max(1, cellsWide), high = Math.Max(1, cellsHigh);
        float cell = Math.Min(area.Width / wide, area.Height / high);
        return Centre(area, wide * cell, high * cell);
    }
}
