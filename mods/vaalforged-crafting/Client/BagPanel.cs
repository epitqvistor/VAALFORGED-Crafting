using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>The player's inventory, and the bench with the altar an item from it is put on.</summary>
internal sealed class BagPanel : IDisposable
{
    const uint MainInventory = 1;
    /// <summary>Room for the border around an item's art.</summary>
    const float Border = 2;
    /// <summary>Before LECE's mouse regions (60). Nothing is marked as handled: the game sees every press and release.</summary>
    const int BeforeTheRegions = 55;

    readonly IClientContext _context;
    readonly Action<uint> _clicked;
    readonly List<IDisposable> _made = [];
    readonly Place[] _places;
    readonly BagSlots _slots = new(ForgeIds.BagItems.Length);
    readonly Dictionary<uint, Place> _byItem = [];
    /// <summary>The names of unique items, by their id and base: a jewel becomes another item under the same id.</summary>
    readonly Dictionary<(uint, string), string> _uniques = [];
    readonly IUiControl _bag, _shade, _altar, _altarOver;
    readonly ArtSlot _altarArt;
    readonly ILabel[] _altarText;
    readonly IUiControl[] _bench;
    readonly BagDrag _drag = new();
    IReadOnlyList<BagItem> _items = [];
    ItemState? _item;
    /// <summary>The item whose art was put on the altar, that art, and whether there is one.</summary>
    (uint Id, ItemPicture Picture)? _onAltar;
    bool _altarDrawn;
    IDisposable? _tooltip;
    bool _shown, _warned, _logged;

    /// <param name="clicked">Gets the id of an item that was clicked or dragged to the altar.</param>
    /// <param name="altarClicked">The altar was clicked.</param>
    public BagPanel(IUiWindow window, IClientContext context, ItemArt art, Action<uint> clicked, Action altarClicked)
    {
        _context = context;
        _clicked = clicked;
        _bag = window.Get(ForgeIds.Bag);
        _shade = window.Get(ForgeIds.BagShade);
        _altarOver = window.Get(ForgeIds.AltarOver);
        _altarOver.Visible = false; // panels that failed may have left it on
        _altarText = [.. ForgeIds.AltarText.Select(line => window.Get(line))];
        _bench = [.. ForgeIds.Bench.Select(stage => window.Get(stage))];
        IButton altar = window.Get(ForgeIds.Altar);
        _altar = altar;
        try
        {
            _altarArt = _made.Keep(new ArtSlot(context, art, window.Get(ForgeIds.AltarArt), log: true));
            _made.Add(altar.OnClick(altarClicked));
            _places = [.. ForgeIds.BagItems.Select((ids, i) => MakePlace(window, ids, i, art))];
            _made.Add(context.Game.Input.OnMouse(OnMouse, BeforeTheRegions, allowWhenTextInputFocused: true));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Render(ForgeFlow flow)
    {
        _shown = true;
        _item = flow.Item;
        int filled = _item?.Fields.Count(f => f.Filled) ?? 0;
        int stage = _item is null ? 0 : filled < 4 && !_item.Corrupted ? 1 : 2;
        for (int i = 0; i < _bench.Length; i++) _bench[i].Visible = i == stage;
        RenderAltar();
        RenderShade();
    }

    /// <summary>Draws what changed in the inventory. Not to be called from a click on an item: the control that was clicked may
    /// be one that goes.</summary>
    public void Refresh()
    {
        BagItem[] items = [.. _context.Game.Inventory.GetInventoryItems(MainInventory).Select(Read)];
        if (items.SequenceEqual(_items)) return;
        var changes = BagChanges.Between(_items, items);
        foreach (BagItem item in changes.Gone) Remove(item);
        foreach (BagItem item in changes.Changed)
            if (_byItem.TryGetValue(item.Id, out Place? place)) Draw(place, item);
        foreach (BagItem item in changes.New) Put(item);
        _items = items;
        LogOnce();
        RenderAltar();
        RenderShade();
    }

    /// <summary>The window is hidden: ends a drag and clears the altar's picture, which the next <see cref="Render"/> draws
    /// again.</summary>
    public void Hide()
    {
        _shown = false;
        _drag.End();
        ClearAltar();
        _altarOver.Visible = false;
    }

    public void Dispose()
    {
        RemoveTooltip();
        foreach (Place place in _byItem.Values) RemoveTooltip(place);
        _byItem.Clear();
        _context.Remove(_made);
    }

    Place MakePlace(IUiWindow window, ForgeIds.BagItemIds ids, int index, ItemArt art)
    {
        IButton button = window.Get(ids.Button);
        button.Visible = false; // panels that failed may have left it on
        IUiControl host = window.Get(ids.Art);
        var place = new Place(index, button, host, _made.Keep(new ArtSlot(_context, art, host)));
        _made.Add(button.OnClick(() =>
        {
            if (place.Item is { } item) _clicked(item.Id);
        }));
        return place;
    }

    BagItem Read(HoveredItemInfo item) => new(item.ItemId, item.GridX, item.GridY, item.Width, item.Height, item.MetadataPath, item.BaseName,
        (int)item.Rarity, item.IsCorrupted, item.ItemLevel, item.Rarity == ItemRarity.Unique && item.IsIdentified ? UniqueName(item) : null);

    string? UniqueName(HoveredItemInfo item)
    {
        var key = (item.ItemId, item.MetadataPath);
        if (_uniques.TryGetValue(key, out string? known)) return known;
        string? name = _context.Game.Inventory.GetItemDetails(item.EntityHandle)?.ItemName;
        return string.IsNullOrWhiteSpace(name) ? null : _uniques[key] = name;
    }

    void Put(BagItem item)
    {
        if (_slots.Take($"{item.Picture} {item.Width}x{item.Height}") is not { } index)
        {
            WarnOnce($"There is no place left for {item.Name} in the inventory; it is not shown.");
            return;
        }
        Place place = _byItem[item.Id] = _places[index];
        float width = item.Width * ForgeLayout.BagCell, height = item.Height * ForgeLayout.BagCell;
        place.Button.Visible = true; // it can only be measured while it is shown
        place.Button.SetSize(width, height);
        UiRect bag = _bag.Rect;
        if (!place.Button.MoveTo(bag.X + item.X * ForgeLayout.BagCell, bag.Y + item.Y * ForgeLayout.BagCell))
            WarnOnce($"{item.Name} is not where it should be in the inventory: {place.Button.Rect} in {bag}.");
        place.Host.Place(new(width, height), new(Border, Border, width - 2 * Border, height - 2 * Border));
        place.Host.UpdateLayout();
        Draw(place, item);
        place.Drawn = place.Art.Show(item.Picture);
        place.Tooltip = _context.Game.Tooltips.AttachTooltip(place.Button, () => place.Item is { } shown ? Tooltip(shown) : null);
    }

    /// <summary>What can change on an item that stays: the border of its rarity, and the tooltip, which asks for the item.</summary>
    static void Draw(Place place, BagItem item)
    {
        place.Item = item;
        place.Button.SetBorderColorRgba((ItemRarity)item.Rarity switch
        {
            ItemRarity.Magic => 0x6A6AE0FF,
            ItemRarity.Rare => 0xC9B93AFF,
            ItemRarity.Unique => 0xAF6025FF,
            _ => 0x777777FF,
        });
    }

    void Remove(BagItem item)
    {
        if (!_byItem.Remove(item.Id, out Place? place)) return;
        RemoveTooltip(place);
        place.Item = null;
        place.Art.Show(null);
        place.Button.Visible = false;
        _slots.Give(place.Index);
    }

    void RemoveTooltip(Place place)
    {
        if (place.Tooltip is { } tooltip) _context.Attempt("removing the tooltip of an item", tooltip.Dispose);
        place.Tooltip = null;
    }

    /// <summary>For a run in the game: whether the inventory is drawn, and where.</summary>
    void LogOnce()
    {
        if (_logged || _byItem.Count == 0) return;
        _logged = true;
        Place first = _byItem.Values.First();
        _context.Logger.Info($"Inventory drawn: {_byItem.Count} of {_items.Count} items, {_byItem.Values.Count(p => p.Drawn)} with art; "
            + $"{first.Item?.Name} at {first.Button.Rect} in {_bag.Rect}.");
    }

    /// <summary>What is wrong with one place is wrong with all of them.</summary>
    void WarnOnce(string message)
    {
        if (_warned) return;
        _warned = true;
        _context.Logger.Warn(message);
    }

    /// <summary>Only looks for a drag: a click on an item is the game's own.</summary>
    void OnMouse(MouseEventArgs mouse)
    {
        if (mouse.Kind == InputEventKind.Down && mouse.Button == MouseButton.Left)
        {
            _altarOver.Visible = false;
            if (_shown && TryUi(mouse.X, mouse.Y, out float x, out float y)) _drag.Press(ItemAt(x, y)?.Id, x, y);
            else _drag.End();
        }
        else if (!_drag.Pressed) return;
        else if (mouse.Kind == InputEventKind.Move)
        {
            if (TryUi(mouse.X, mouse.Y, out float x, out float y) && _drag.Move(x, y)) _altarOver.Visible = true;
        }
        else if (mouse.Kind == InputEventKind.Up && mouse.Button == MouseButton.Left)
        {
            _altarOver.Visible = false;
            if (_drag.Release() is { } item && TryUi(mouse.X, mouse.Y, out float x, out float y) && Holds(_altar.Rect, x, y)) _clicked(item);
        }
    }

    BagItem? ItemAt(float x, float y)
    {
        UiRect bag = _bag.Rect;
        return Holds(bag, x, y)
            ? BagItem.At(_items, (int)((x - bag.X) / ForgeLayout.BagCell), (int)((y - bag.Y) / ForgeLayout.BagCell)) : null;
    }

    bool TryUi(int x, int y, out float uiX, out float uiY) => _context.Game.Camera.TryClientPixelsToVirtualUi(x, y, out uiX, out uiY);

    static bool Holds(UiRect area, float x, float y) =>
        x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height;

    void RenderShade()
    {
        BagItem? inBag = InBag();
        _shade.Visible = inBag is not null;
        if (inBag is null) return;
        UiRect bag = _bag.Rect;
        _shade.SetSize(inBag.Width * ForgeLayout.BagCell, inBag.Height * ForgeLayout.BagCell);
        _shade.MoveTo(bag.X + inBag.X * ForgeLayout.BagCell, bag.Y + inBag.Y * ForgeLayout.BagCell);
    }

    void RenderAltar()
    {
        BagItem? inBag = InBag();
        // A Vaal Orb can make another item of a jewel, under the same id.
        if (_item is null || _item.ItemId != _onAltar?.Id || (inBag is not null && inBag.Picture != _onAltar?.Picture)) ClearAltar();
        if (_onAltar is null && inBag is not null)
        {
            _onAltar = (inBag.Id, inBag.Picture);
            _altarDrawn = _altarArt.Show(inBag.Picture);
            // The art lets the mouse through, so the altar is the control that is hovered.
            if (_altarDrawn) _tooltip = _context.Game.Tooltips.AttachTooltip(_altar, () => _item is { } item ? Tooltip(item) : null);
        }
        bool text = !_altarDrawn;
        _altarText[0].Visible = _altarText[1].Visible = text;
        if (!text) return;
        _altarText[0].Show(_item is null ? "Place an item" : Fontin.Cut(_item.Title, ForgeLayout.AltarFont, ForgeLayout.AltarTextWidth));
        _altarText[1].Show(_item is null ? "here" : _item.BaseName == _item.Title ? "" : Fontin.Cut(_item.BaseName, ForgeLayout.AltarFont, ForgeLayout.AltarTextWidth));
    }

    void ClearAltar()
    {
        RemoveTooltip();
        _altarArt.Show(null);
        _altarDrawn = false;
        _onAltar = null;
    }

    void RemoveTooltip()
    {
        if (_tooltip is { } tooltip) _context.Attempt("removing the tooltip", tooltip.Dispose);
        _tooltip = null;
    }

    BagItem? InBag() => _item is { } item ? _items.FirstOrDefault(i => i.Id == item.ItemId) : null;

    static TooltipContent Tooltip(BagItem item)
    {
        List<TooltipLine> lines = [new($"Item level {item.Level}")];
        if (item.Corrupted) lines.Add(new("Corrupted", "rgb( 210, 0, 0 )"));
        return TooltipContent.FromLines(item.Unique ?? item.Name, lines, (ItemRarity)item.Rarity);
    }

    static TooltipContent Tooltip(ItemState item)
    {
        List<TooltipLine> lines = item.BaseName == item.Title ? [] : [new(item.BaseName, Centered: true)];
        lines.AddRange(item.Fields.SelectMany(f => f.Lines).Select(l => new TooltipLine(l, "rgb( 136, 136, 255 )", Centered: true)));
        if (item.Corrupted) lines.Add(new("Corrupted", "rgb( 210, 0, 0 )", Centered: true));
        return TooltipContent.FromLines(item.Title, lines, (ItemRarity)item.Rarity);
    }

    /// <summary>A place for an item in the file, and what is in it.</summary>
    sealed class Place(int index, IButton button, IUiControl host, ArtSlot art)
    {
        public int Index => index;
        public IButton Button => button;
        public IUiControl Host => host;
        public ArtSlot Art => art;
        public BagItem? Item { get; set; }
        public bool Drawn { get; set; }
        public IDisposable? Tooltip { get; set; }
    }
}
