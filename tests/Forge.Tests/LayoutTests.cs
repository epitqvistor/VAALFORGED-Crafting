using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Vaalytics.Mods.Forge;
using Vaalytics.Mods.Forge.Client;

namespace Forge.Tests;

/// <summary>The generated Forge.ui: the format the game reads, and what the client half expects to find in it.</summary>
public partial class LayoutTests
{
    /// <param name="Area">In the window, from its top left corner.</param>
    sealed record Control(string Kind, string Id, Control? Parent, Box Area, string Body);

    static readonly byte[] File = System.IO.File.ReadAllBytes(PathOfUi());
    static readonly string Text = Encoding.Unicode.GetString(File, 2, File.Length - 2);
    static readonly IReadOnlyList<Control> Controls = Read();
    static readonly string[] Shared = ["altar", "bag_panel", "currency_panel", "pool_panel"];

    [Fact]
    public void Encoding_IsUtf16LittleEndianWithBomAndCrlf()
    {
        Assert.Equal([0xFF, 0xFE], File[..2]);
        Assert.Contains("<DEFINITIONS>\r\n", Text);
        Assert.DoesNotContain('\n', Text.Replace("\r\n", ""));
    }

    [Fact]
    public void Ids_AreUnique()
    {
        string[] ids = [.. Controls.Select(c => c.Id)];
        Assert.Equal(ids.Distinct(), ids);
    }

    [Fact]
    public void Ids_TheClientFinds_AreThere()
    {
        Assert.True(ForgeIds.All.Count > 250, $"only {ForgeIds.All.Count} ids");
        Assert.All(ForgeIds.All, id =>
        {
            string kind = One(id.Name).Kind;
            Assert.True(id switch { ButtonId => kind == "BasicButton", LabelId => kind == "Label", _ => true }, $"{id} is a {kind}");
        });
    }

    /// <summary>The areas where the client puts the outer frames on a screen of this size, and all that is in them.</summary>
    static Dictionary<string, Box> On(float width, float height)
    {
        Box screen = ScreenFit.Screen(width, height)!.Value;
        Box content = ScreenFit.Centre(screen, ForgeLayout.Content.Width, ForgeLayout.Content.Height);
        return Controls.Where(c => c.Parent is not null).ToDictionary(c => c.Id, c =>
        {
            Control top = c;
            while (top.Parent is { Id: not "content" } parent) top = parent;
            float moved = ForgeLayout.Outer.FirstOrDefault(o => o.Id.Name == top.Id) is { } outer ? outer.At(screen).X - top.Area.X : content.X;
            return c.Area with { X = c.Area.X + moved };
        });
    }

    [Theory]
    [InlineData(1600, 1000)]
    [InlineData(1680, 1050)]
    [InlineData(1700, 1000)] // between 16:10 and 16:9
    [InlineData(1920, 1080)]
    [InlineData(2560, 1080)]
    public void EveryAreaIsOnTheScreen_AndNoneCoversAnother(float width, float height)
    {
        var areas = On(width, height);
        float right = ScreenFit.Screen(width, height)!.Value.Width;
        Assert.All(areas.Where(a => a.Key is not "content"), a => Assert.True(a.Value.X >= 0 && a.Value.X + a.Value.Width <= right, $"{a} of {right}"));

        // The frames of the lists may overlap with their ornaments, but not with what is in them.
        string[] shared = ["altar", "forge", "socket", "stock_bench", "close", "title", "bag_panel_title", "bag", "currency_panel_title",
            "hint", "spent", .. Enumerable.Range(0, 10).Select(i => $"currency_{i}"), "pool_panel_title", "pool", "prefixes", "suffixes"];
        foreach (var (plates, count) in new[] { ("wide", 6), ("field", 8) })
        {
            string[] ids = [.. Enumerable.Range(0, count).Select(i => $"{plates}_{i}"), .. shared];
            foreach (var (a, b) in ids.SelectMany((a, i) => ids.Skip(i + 1).Select(b => (a, b))))
                Assert.False(Overlap(areas[a], areas[b]), $"{a} {areas[a]} and {b} {areas[b]}");
        }
        string[] drawnLast = ["currency_panel", "pool_panel"];
        Assert.False(Overlap(areas["bag"], areas[drawnLast[0]]));
        Assert.All(Enumerable.Range(0, 10), i => Assert.False(Overlap(areas[$"currency_{i}"], areas[drawnLast[1]])));
        Assert.False(Overlap(areas["hint"], areas[drawnLast[1]]));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1080)]
    [InlineData(2000, 1069)]
    public void WideScreens_KeepTheLookOfTheFile(float width, float height)
    {
        Box screen = ScreenFit.Screen(width, height)!.Value;
        float x = ScreenFit.Centre(screen, ForgeLayout.Content.Width, ForgeLayout.Content.Height).X;
        Assert.All(ForgeLayout.Outer, o => Assert.Equal(x + o.Place.X, o.At(screen).X));
    }

    [Fact]
    public void OuterFrames_AreWhereTheFileHasThem()
    {
        Assert.Equal(8, ForgeLayout.Outer.Count);
        Assert.All(ForgeLayout.Outer, o => Assert.Equal((o.Place, "content"), (One(o.Id.Name).Area, One(o.Id.Name).Parent!.Id)));
    }

    [Fact]
    public void EveryControl_IsInsideTheWindow() => Assert.All(Controls, c => Assert.True(
        c.Area is { X: >= 0, Y: >= 0 } && c.Area.X + c.Area.Width <= 2844 && c.Area.Y + c.Area.Height <= 1600, $"{c.Id} {c.Area}"));

    /// <summary>The two layouts share the window and are never on it together, so each is checked by itself.</summary>
    [Theory]
    [InlineData("wide", 6)]
    [InlineData("field", 8)]
    public void Areas_DoNotOverlap(string plates, int count)
    {
        Control[] areas = [.. Enumerable.Range(0, count).Select(i => $"{plates}_{i}").Concat(Shared).Select(One)];
        foreach (var (a, b) in areas.SelectMany((a, i) => areas.Skip(i + 1).Select(b => (a, b))))
            Assert.False(Overlap(a.Area, b.Area), $"{a.Id} {a.Area} and {b.Id} {b.Area}");
    }

    [Fact]
    public void Currencies_DoNotOverlap()
    {
        Control[] orbs = [.. Enumerable.Range(0, 10).Select(i => One($"currency_{i}"))];
        Assert.All(orbs.Zip(orbs.Skip(1)), p => Assert.True(p.First.Area.X + p.First.Area.Width <= p.Second.Area.X));
    }

    /// <summary>LECE's own grid had the game's red button in every cell. This one is dark cells, with nothing on them but the
    /// items' places, which are hidden until there is an item.</summary>
    [Fact]
    public void Bag_IsDarkCellsWithHiddenPlacesForItems()
    {
        Control[] inBag = [.. Controls.Where(c => c.Parent?.Id == "bag")];
        Control[] cells = [.. inBag.Where(c => c.Id.StartsWith("bag_cell_", StringComparison.Ordinal))];
        Assert.Equal(60, cells.Length);
        Assert.Equal(60, cells.Select(c => (c.Area.X, c.Area.Y)).Distinct().Count());
        Assert.All(cells, c => Assert.Equal("Frame", c.Kind));
        Assert.Equal(ForgeIds.BagItems.Select(i => i.Button.Name), inBag.Skip(60).Select(c => c.Id));
        Assert.Equal(60, ForgeIds.BagItems.Length);
        Assert.All(ForgeIds.BagItems, i =>
        {
            Assert.Contains("visible = false;", One(i.Button.Name).Body);
            Assert.Equal(i.Button.Name, One(i.Art.Name).Parent!.Id);
            Assert.Contains("mouse_enabled = false;", One(i.Art.Name).Body);
        });
        // The shade is drawn over the items.
        Assert.True(Controls.ToList().FindIndex(c => c.Id == "bag_shade") > Controls.ToList().FindIndex(c => c.Id == "bag_item_59"));
    }

    [Fact]
    public void Images_AreStock()
    {
        string[] images = [.. Image().Matches(Text).Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(images);
        Assert.All(images.Where(i => i.Length > 0), i => Assert.StartsWith("Art/2DArt/UIImages/", i));
    }

    /// <summary>The client computes text and positions with these sizes instead of asking the game for them.</summary>
    [Fact]
    public void Sizes_AreThoseTheClientReckonsWith()
    {
        Assert.All(Enumerable.Range(0, 6), i => AssertSize($"wide_{i}_text", ForgeLayout.Wide));
        Assert.All(Enumerable.Range(0, 8), i => AssertSize($"field_{i}_text", ForgeLayout.Narrow));
        AssertSize("bag", new(12 * ForgeLayout.BagCell, 5 * ForgeLayout.BagCell));
        Assert.Equal(ForgeLayout.PoolTextWidth, One("pool_0_text").Area.Width);
        Assert.Equal(ForgeLayout.HintWidth, One("hint_0").Area.Width);
        Assert.Equal(ForgeLayout.SpentWidth, One("spent").Area.Width);
        AssertSize("pool_track", new(ForgeLayout.PoolTrackWidth, ForgeLayout.PoolTrack));
        Assert.Equal(ForgeLayout.AltarTextWidth, One("altar_text_0").Area.Width);
        Assert.All(["wide_0_tier", "field_7_tier"], id => Assert.Equal(ForgeLayout.TierWidth, One(id).Area.Width));
        Assert.Equal(ForgeLayout.PlateLines, Controls.Count(c => c.Id.StartsWith("wide_0_line_", StringComparison.Ordinal)));
    }

    [Fact]
    public void Labels_HaveRoomForTheirFont() => Assert.All(Controls.Where(c => c.Body.Contains("font = ")), c =>
    {
        float size = float.Parse(FontSize().Match(c.Body).Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.True(c.Area.Height >= size, $"{c.Id}: a font of {size} in {c.Area}");
    });

    static void AssertSize(string id, PlateSize size) => Assert.Equal((size.Width, size.Height), (One(id).Area.Width, One(id).Area.Height));

    static Control One(string id) => Assert.Single(Controls, c => c.Id == id);

    static bool Overlap(Box a, Box b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    static List<Control> Read()
    {
        var all = new List<Control>();
        var open = new Stack<(int At, Dictionary<string, string> Values)>();
        foreach (string line in Text.Split("\r\n").Select(l => l.Trim()))
        {
            if (line.StartsWith("begin ", StringComparison.Ordinal))
            {
                open.Push((all.Count, new() { ["kind"] = line["begin ".Length..] }));
                all.Add(null!);
            }
            else if (line == "end")
            {
                // A parent comes before its children, but is complete only after them: its place is read when they begin.
                open.Pop();
            }
            else if (open.Count > 0 && Property().Match(line) is { Success: true } p)
            {
                var (at, values) = open.Peek();
                values[p.Groups[1].Value] = p.Groups[2].Value;
                if (p.Groups[1].Value != "size" && all[at] is { } known) all[at] = known with { Body = $"{known.Body}\n{line}" };
                if (p.Groups[1].Value != "size") continue;
                float[] place = Numbers(values["location"]), size = Numbers(values["size"]);
                Control? parent = open.Count > 1 ? all[open.ElementAt(1).At] : null;
                all[at] = new(values["kind"], values["id"], parent, new((parent?.Area.X ?? 0) + place[0], (parent?.Area.Y ?? 0) + place[1], size[0], size[1]), "");
            }
        }
        return all;

        static float[] Numbers(string pair) => [.. pair.Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture))];
    }

    static string PathOfUi()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!System.IO.File.Exists(Path.Combine(folder.FullName, "VaalforgedCrafting.slnx")))
            folder = folder.Parent ?? throw new DirectoryNotFoundException("The repository root was not found.");
        return Path.Combine(folder.FullName, "mods/vaalforged-crafting/client-assets/Metadata/UI/Mods/vaalforged-crafting/Forge.ui");
    }

    [GeneratedRegex(@"^(\w+) = (.*);$")]
    private static partial Regex Property();

    [GeneratedRegex("(?:background|source|source_texture|\\w+_image) = \"([^\"]*)\"")]
    private static partial Regex Image();

    [GeneratedRegex(@"font = [\w.]+, (\d+)")]
    private static partial Regex FontSize();
}
