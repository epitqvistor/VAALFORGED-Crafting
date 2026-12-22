namespace Vaalytics.Mods.Forge.Client;

/// <summary>The drag of an item out of the inventory. A click is the game's own: it raises one when press and release are on the
/// same item, however far the mouse moved between them.</summary>
internal sealed class BagDrag
{
    /// <summary>A press that moves less than this, in UI units, is no drag.</summary>
    const float Threshold = 5;

    uint? _pressed;
    float _x, _y;
    bool _active;

    /// <summary>Whether the button went down on an item and is not up yet.</summary>
    public bool Pressed => _pressed is not null;

    /// <summary>The left button went down on this item, or beside all of them.</summary>
    public void Press(uint? item, float x, float y)
    {
        (_pressed, _x, _y) = (item, x, y);
        _active = false;
    }

    /// <summary>The mouse is here now. True while an item is dragged.</summary>
    public bool Move(float x, float y)
    {
        if (_pressed is null) return false;
        float right = x - _x, down = y - _y;
        return _active |= right * right + down * down >= Threshold * Threshold;
    }

    /// <summary>The left button went up: the item that was dragged, or null.</summary>
    public uint? Release()
    {
        uint? dragged = _active ? _pressed : null;
        End();
        return dragged;
    }

    /// <summary>Forgets the drag.</summary>
    public void End()
    {
        _pressed = null;
        _active = false;
    }
}
