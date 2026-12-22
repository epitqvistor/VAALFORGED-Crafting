namespace Vaalytics.Mods.Forge.Client;

/// <summary>
/// Whether the window lies over a crafting bench before the server has said that the bench is the forge. Without that the
/// stock panel is seen until the answer comes. The server says nothing about another bench, so the cover is taken away after
/// <see cref="Patience"/>, and the bench of that area is then not covered again unless the forge answers there.
/// </summary>
internal sealed class BenchCover
{
    /// <summary>How long to wait for the server. An answer has taken 17 to 61 ms; the first opening also loads the window.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(0.75);

    /// <summary>Server → client 0x7b, "open a window": u8 kind and four u32, big-endian. Kind 0x33 is the crafting bench and the
    /// first u32 its type, 0 for the ordinary one (LocalExile's InstanceWaypoints.OpenUi).</summary>
    public const ushort OpenUiOpcode = 0x7b;
    const byte CraftingBench = 0x33;
    const int OpenUiLength = 17;

    /// <summary>The areas whose bench is not the forge, as far as is known.</summary>
    readonly HashSet<string> _others = [];
    string? _area;
    /// <summary>An opening began; its panel was seen; the player or a failure put the window away.</summary>
    bool _begun, _panel, _away;

    /// <summary>The window covers the bench and the server has not answered.</summary>
    public bool Waiting { get; private set; }

    /// <summary>Whether this message, without its opcode, opens the ordinary crafting bench.</summary>
    public static bool Opens(ushort opcode, ReadOnlySpan<byte> payload) =>
        opcode == OpenUiOpcode && payload.Length == OpenUiLength && payload[0] == CraftingBench && payload[1..5].IndexOfAnyExcept((byte)0) < 0;

    /// <summary>The forge is a hideout decoration.</summary>
    public static bool IsHideout(string? area) => area?.Contains("Hideout", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The server's message opens a bench. True when it has to be covered now.</summary>
    /// <param name="linked">The server speaks LECE's protocol, so it can answer.</param>
    /// <param name="panelOpen">Whether LECE has the bench's panel as open.</param>
    public bool Begin(string? area, bool linked, bool panelOpen = true)
    {
        // The server can send the message more than once for one opening: when the player clicks again, also after its answer. While
        // the panel is open it changes nothing, and before that the wait that runs goes on. But a panel that is gone without
        // its closing having been seen, or one of another area, does not stand in the way of a new opening.
        bool same = _begun && (area is null || area == _area) && (_panel ? panelOpen : Waiting);
        return !same && Start(area, linked);
    }

    /// <summary>The panel was open before the mod was loaded. The window comes there only after it was closed.</summary>
    public void AlreadyOpen(string? area) => (_area, _begun, _panel) = (area, true, true);

    bool Start(string? area, bool linked)
    {
        (_area, _begun, _panel, _away) = (area, true, false, false);
        return Waiting = linked && IsHideout(area) && !_others.Contains(area!);
    }

    /// <summary>The bench's panel is open: that of the opening that has begun, or else a new one. True when it has to be covered
    /// now.</summary>
    public bool PanelSeen(string? area, bool linked)
    {
        bool cover = (!_begun || _panel) && Start(area, linked);
        _panel = true;
        return cover;
    }

    /// <summary>The server says that this bench is the forge. False when the window was put away meanwhile and must stay so.</summary>
    public bool Answered()
    {
        Waiting = false;
        if (_area is not null) _others.Remove(_area);
        return !_away;
    }

    /// <summary>The time is over. True when the cover has to go.</summary>
    public bool GiveUp()
    {
        if (!Waiting) return false;
        Waiting = false;
        if (_panel) _others.Add(_area!);
        else _begun = false;
        return true;
    }

    /// <summary>The player closed the window or asked for the stock bench, or the window failed.</summary>
    public void PutAway()
    {
        Waiting = false;
        _away = true;
    }

    /// <summary>The panel closed, or the player is gone from it.</summary>
    public void End() => Waiting = _begun = _panel = _away = false;
}
