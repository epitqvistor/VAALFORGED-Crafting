namespace Vaalytics.Mods.Forge.Tests;

public sealed class ScreenFitTests
{
    [Theory]
    [InlineData(1920, 1080, 2844.44f)]
    [InlineData(2000, 1069, 2993.45f)] // the window of the first test in game
    [InlineData(2560, 1080, 3792.59f)]
    [InlineData(1024, 768, 2133.33f)]
    public void The_screen_is_1600_high_and_as_wide_as_the_viewport_makes_it(float width, float height, float expected)
    {
        Box screen = Assert.NotNull(ScreenFit.Screen(width, height));
        Assert.Equal(expected, screen.Width, 0.01f);
        Assert.Equal((0f, 0f, 1600f), (screen.X, screen.Y, screen.Height));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)] // before the first frame
    [InlineData(1920, 0)]
    [InlineData(-1920, -1080)]
    [InlineData(float.NaN, 1080)]
    [InlineData(1920, float.PositiveInfinity)]
    public void An_invalid_viewport_gives_no_screen(float width, float height) => Assert.Null(ScreenFit.Screen(width, height));

    [Theory]
    [InlineData(1024, 768, false)]
    [InlineData(1280, 1024, false)]
    [InlineData(1599, 1000, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1440, 900, true)]
    [InlineData(1680, 1050, true)]
    [InlineData(1920, 1200, true)]
    [InlineData(1920, 1080, true)]
    [InlineData(2560, 1080, true)]
    public void The_window_needs_a_screen_of_16_to_10_or_wider(float width, float height, bool fits) =>
        Assert.Equal(fits, ScreenFit.HasRoom(ScreenFit.Screen(width, height)!.Value));

    [Theory]
    [InlineData(1920, 1080, 0.22f)]
    [InlineData(2000, 1069, 74.73f)]
    [InlineData(2560, 1080, 474.30f)]
    [InlineData(1024, 768, -355.33f)] // the sides of the content are cut off evenly
    public void The_content_is_centred(float width, float height, float x)
    {
        Box content = ScreenFit.Centre(ScreenFit.Screen(width, height)!.Value, 2844, 1600);
        Assert.Equal(x, content.X, 0.01f);
        Assert.Equal((0f, 2844f, 1600f), (content.Y, content.Width, content.Height));
    }

    [Fact]
    public void Centring_counts_from_the_corner_of_the_area() =>
        Assert.Equal(new Box(140, 220, 20, 60), ScreenFit.Centre(new Box(100, 200, 100, 100), 20, 60));

    [Theory]
    [InlineData(2, 4, 290.5f, 581f)] // a bow: the height decides
    [InlineData(2, 2, 326f, 326f)] // a claw: the width decides
    [InlineData(1, 1, 326f, 326f)]
    [InlineData(1, 4, 145.25f, 581f)]
    [InlineData(0, 0, 326f, 326f)] // no size in the table: one cell
    public void Item_art_is_as_large_as_fits_in_its_proportions(int cellsWide, int cellsHigh, float width, float height)
    {
        Box art = ScreenFit.Item(new Box(1000, 100, 326, 581), cellsWide, cellsHigh);
        Assert.Equal((width, height), (art.Width, art.Height));
        Assert.Equal((1000 + (326 - width) / 2, 100 + (581 - height) / 2), (art.X, art.Y));
    }
}
