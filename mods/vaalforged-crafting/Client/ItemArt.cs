using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>
/// Draws stock item art at a chosen size. LECE's item preview sets the texture on a picture that is already there, and the
/// game then draws it at the texture's own size whatever the size of the control. A picture whose <c>.ui</c> names both the
/// texture and a size is scaled, so every art at every size gets a small <c>.ui</c>, served to the game from memory.
/// </summary>
internal sealed class ItemArt(IClientContext context) : IDisposable
{
    readonly Dictionary<string, IDisposable> _layouts = [];
    /// <summary>What the game did not load. It is asked again only after <see cref="ForgetRefused"/>: each try makes it throw.</summary>
    readonly HashSet<string> _refused = [];
    bool _drew;

    /// <summary>Shows an item's art as large as fits in the middle of <paramref name="host"/>, which must be on the screen;
    /// dispose the result to remove it. The art lets the mouse through to the host. Null, and the reason in the log, when it
    /// cannot be drawn: the window works without it.</summary>
    /// <param name="log">Also log what was drawn and where.</param>
    public IUiWindow? TryShow(IUiControl host, ItemPicture picture, bool log = false)
    {
        try
        {
            if (context.Game.Ui.TryResolveItemArt(picture.Id, out UiItemArt? art) && art is not null)
                return Show(host, UniqueArt(picture) is { } unique ? art with { IconPath = unique } : art, log);
            context.Logger.Warn($"LECE knows no art for {picture.Id}.");
        }
        catch (Exception ex)
        {
            context.Logger.Error($"{picture} could not be drawn; the window stays without it: {ex}");
        }
        return null;
    }

    /// <summary>Lets art that the game did not load be tried once more; false when there was none.</summary>
    public bool ForgetRefused()
    {
        if (_refused.Count == 0) return false;
        context.Logger.Info($"{_refused.Count} item art file(s) that the game did not load will be tried again.");
        _refused.Clear();
        return true;
    }

    /// <summary>The path of a unique item's own art. The size in cells is that of its base: LECE's table of uniques has none.</summary>
    string? UniqueArt(ItemPicture picture)
    {
        if (picture.Unique is not { Length: > 0 } name) return null;
        if (context.Game.Ui.TryResolveItemArt(name, out UiItemArt? art) && art is { IsUnique: true } && ItemArtLayout.CanShow(art.IconPath))
            return art.IconPath;
        context.Logger.Warn($"LECE knows no art for the unique item '{name}'; its base is drawn.");
        return null;
    }

    IUiWindow? Show(IUiControl host, UiItemArt art, bool log)
    {
        if (!ItemArtLayout.CanShow(art.IconPath))
        {
            context.Logger.Debug($"'{art.IconPath}' cannot be shown as item art.");
            return null;
        }
        UiRect area = host.Rect;
        if (area is not { Width: >= 1, Height: >= 1 })
        {
            context.Logger.Warn($"'{art.IconPath}' was not drawn: the place for it has no size ({area}).");
            return null;
        }
        Box box = ScreenFit.Item(new Box(area.X, area.Y, area.Width, area.Height), art.Width, art.Height);
        int width = Math.Max(1, (int)box.Width), height = Math.Max(1, (int)box.Height);
        string path = ItemArtLayout.Path(art.IconPath, width, height);
        if (_refused.Contains(path)) return null;
        if (!_layouts.ContainsKey(path))
            _layouts[path] = context.Game.Files.RegisterVirtualTextFile(path, ItemArtLayout.Text(art.IconPath, width, height));

        IUiWindow window = context.Game.Ui.CreateWindowInto(host, path);
        try
        {
            if (window.NativeHandle == nint.Zero)
            {
                _refused.Add(path);
                context.Logger.Error($"Item art FAILED: the game did not create {path}; the window stays without it.");
                window.Dispose();
                return null;
            }
            window.SetSize(width, height);
            bool placed = window.MoveTo(box.X, box.Y);
            string rects = $"{art.IconPath}, {art.Width}x{art.Height} cells, at {window.Rect} in {area}";
            if (!_drew) context.Logger.Info("Item art works: the game loaded the first one.");
            _drew = true;
            if (placed && log) context.Logger.Info($"Drew {rects}.");
            if (!placed) context.Logger.Warn($"The item art is not where it should be: {rects}.");
            return window;
        }
        catch
        {
            window.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (IDisposable layout in _layouts.Values) context.Attempt("removing an item art layout", layout.Dispose);
        _layouts.Clear();
    }
}
