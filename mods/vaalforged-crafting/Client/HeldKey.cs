namespace Vaalytics.Mods.Forge.Client;

/// <summary>A key that acts once for each press, however long it is held.</summary>
internal sealed class HeldKey
{
    bool _ours;

    /// <summary>Whether to act on this event, and whether to keep it from the game: all of a press belongs to whoever got its
    /// beginning.</summary>
    /// <param name="wanted">The key has something to do now.</param>
    public (bool Act, bool Handled) Press(bool isDown, bool isRepeat, bool wanted)
    {
        if (isDown && !isRepeat)
        {
            _ours = wanted;
            return (wanted, wanted);
        }
        bool ours = _ours;
        if (!isDown) _ours = false;
        return (false, ours);
    }
}
