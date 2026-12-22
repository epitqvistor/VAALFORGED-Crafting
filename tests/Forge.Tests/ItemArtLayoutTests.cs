using Vaalytics.Mods.Forge.Client;

namespace Vaalytics.Mods.Forge.Tests;

public sealed class ItemArtLayoutTests
{
    const string Claw = "Art/2DItems/Weapons/OneHandWeapons/Claws/Claw9.dds";

    /// <summary>The picture itself must carry the size: the game scales it only then.</summary>
    [Fact]
    public void The_layout_is_one_picture_of_the_texture_at_the_asked_size()
    {
        string ui = ItemArtLayout.Text(Claw, 326, 581);
        Assert.Equal(1, ui.Split("begin Picture").Length - 1);
        Assert.Contains($"source_texture = \"{Claw}\";", ui);
        Assert.Equal(2, ui.Split("size = 326, 581;").Length - 1);
        Assert.Equal(2, ui.Split("mouse_enabled = false;").Length - 1);
    }

    /// <summary>The game's parser throws while it loads a file that begins with this line, and no art is drawn at all (1.0.1).</summary>
    [Fact]
    public void The_file_does_not_begin_with_the_definitions_line()
    {
        string ui = ItemArtLayout.Text(Claw, 326, 581).ReplaceLineEndings("\n");
        Assert.StartsWith("// ", ui);
        Assert.Contains("\n<DEFINITIONS>\n", ui);
    }

    /// <summary>The form that is known to load on this client: All The Commands' own item art.</summary>
    [Fact]
    public void The_file_has_the_form_that_is_known_to_load()
    {
        string ui = ItemArtLayout.Text("Art/2DItems/Belts/Belt5.dds", 94, 47).ReplaceLineEndings("\n");
        string id = ItemArtLayout.Id("Art/2DItems/Belts/Belt5.dds", 94, 47);
        Assert.Equal($"""
            // VAALFORGED - an item's art

            <DEFINITIONS>

            begin Frame
            \tid = {id};
            \tlocation = 0, 0;
            \tsize = 94, 47;
            \tclip = true;
            \tmouse_enabled = false;

            \tbegin Picture
            \t\tid = {id}_0;
            \t\tsource_texture = "Art/2DItems/Belts/Belt5.dds";
            \t\tlocation = 0, 0;
            \t\tsize = 94, 47;
            \t\tmouse_enabled = false;
            \tend
            end

            """.ReplaceLineEndings("\n").Replace("\\t", "\t"), ui);
    }

    /// <summary>LECE refuses a file whose root id the host already has, and the altar keeps the art of every item it showed.</summary>
    [Fact]
    public void Every_art_and_size_has_its_own_id()
    {
        string id = ItemArtLayout.Id(Claw, 326, 326);
        Assert.Matches("^[A-Za-z][A-Za-z0-9_]*$", id);
        Assert.Equal(id, ItemArtLayout.Id(Claw, 326, 326));
        Assert.NotEqual(id, ItemArtLayout.Id(Claw, 100, 100));
        Assert.NotEqual(id, ItemArtLayout.Id("Art/2DItems/Belts/Belt5.dds", 326, 326));
    }

    [Fact]
    public void Every_art_and_size_has_its_own_file_in_the_mods_folder()
    {
        string path = ItemArtLayout.Path(Claw, 326, 326);
        Assert.StartsWith("Metadata/UI/Mods/vaalforged-crafting/Items/", path);
        Assert.EndsWith("_326x326.ui", path);
        Assert.NotEqual(path, ItemArtLayout.Path(Claw, 100, 100));
        Assert.NotEqual(ItemArtLayout.Path("Art/2DItems/Belts/A's.dds", 1, 1), ItemArtLayout.Path("Art/2DItems/Belts/A s.dds", 1, 1));
    }

    [Theory]
    [InlineData(Claw, true)]
    [InlineData("Art/2DItems/Belts/Coward's Chains.dds", true)]
    [InlineData("Art/2DItems/a\"; end.dds", false)]
    [InlineData("Art/2DItems/../x.dds", false)]
    [InlineData("Metadata/x.dds", false)]
    [InlineData("Art/2DItems/Flasks/AtzirisPromise.dds", false)] // three pictures side by side
    [InlineData("Art/2DItems/Gems/Fireball.dds", false)]
    [InlineData("", false)]
    public void Only_whole_item_pictures_can_be_shown(string art, bool expected) =>
        Assert.Equal(expected, ItemArtLayout.CanShow(art));
}
