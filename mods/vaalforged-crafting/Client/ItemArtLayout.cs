using System.Globalization;
using System.Text;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>The small <c>.ui</c> file with which <see cref="ItemArt"/> draws an item's texture at a chosen size.</summary>
public static class ItemArtLayout
{
    const string Items = "Art/2DItems/";

    /// <summary>Whether this is a texture path that is safe inside a <c>.ui</c>'s quotes and holds one whole picture. Flask
    /// and gem textures can be several pictures side by side.</summary>
    public static bool CanShow(string art) => In(Items, art) && !In(Items + "Flasks/", art) && !In(Items + "Gems/", art)
        && art.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) && !art.Contains("..", StringComparison.Ordinal)
        && art.All(c => char.IsAsciiLetterOrDigit(c) || "/_-.' ()".Contains(c));

    public static string Path(string art, int width, int height)
    {
        var name = new StringBuilder();
        foreach (char c in art[Items.Length..^".dds".Length].ToLowerInvariant())
            name.Append(char.IsAsciiLetterOrDigit(c) ? c.ToString() : $"_{(int)c:x}");
        return string.Create(CultureInfo.InvariantCulture,
            $"Metadata/UI/Mods/vaalforged-crafting/Items/{name}_{width}x{height}.ui");
    }

    /// <summary>The id of the file's root. LECE does not load a file whose root id the host already has, and a host keeps
    /// the art of every item it showed; so each art and size has its own.</summary>
    public static string Id(string art, int width, int height)
    {
        uint hash = 2166136261; // FNV-1a: the same in every run, which string.GetHashCode is not
        foreach (char c in Path(art, width, height)) hash = (hash ^ c) * 16777619;
        return string.Create(CultureInfo.InvariantCulture, $"item_art_{hash:x8}");
    }

    /// <summary>The same text as All The Commands' item art, which loads on this client. The game's parser throws when a file
    /// begins with the line &lt;DEFINITIONS&gt;: something must stand before it.</summary>
    public static string Text(string art, int width, int height)
    {
        string id = Id(art, width, height);
        return string.Create(CultureInfo.InvariantCulture, $"""
            // VAALFORGED - an item's art

            <DEFINITIONS>

            begin Frame
            	id = {id};
            	location = 0, 0;
            	size = {width}, {height};
            	clip = true;
            	mouse_enabled = false;

            	begin Picture
            		id = {id}_0;
            		source_texture = "{art}";
            		location = 0, 0;
            		size = {width}, {height};
            		mouse_enabled = false;
            	end
            end

            """);
    }

    static bool In(string folder, string art) => art.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
}
