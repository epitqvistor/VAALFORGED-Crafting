using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>A place that shows the art of one item at a time. Each art is made once and then hidden and shown, because LECE
/// keeps every window that was made until the mod is unloaded.</summary>
/// <param name="log">Also log what was drawn and where, when it is made.</param>
internal sealed class ArtSlot(IClientContext context, ItemArt art, IUiControl host, bool log = false) : IDisposable
{
    readonly Dictionary<ItemPicture, IUiWindow> _made = [];
    IUiWindow? _shown;

    /// <summary>Shows this item's art, or nothing; false when nothing is shown.</summary>
    public bool Show(ItemPicture? picture)
    {
        if (_shown is { } before) before.Visible = false;
        _shown = null;
        if (picture is not { } wanted) return false;
        if (!_made.TryGetValue(wanted, out IUiWindow? window))
        {
            if (art.TryShow(host, wanted, log) is not { } made) return false;
            _made[wanted] = window = made;
        }
        window.Visible = true;
        _shown = window;
        return true;
    }

    public void Dispose()
    {
        _shown = null;
        foreach (IUiWindow window in _made.Values) context.Attempt("removing item art", window.Dispose);
        _made.Clear();
    }
}
