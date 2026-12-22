namespace Vaalytics.Mods.Forge.Client;

/// <summary>Which of the places for an item in <c>Forge.ui</c> are free. A place keeps the art that was made in it, and LECE keeps
/// every window made for art until the mod is unloaded, so an art goes where it already is.</summary>
internal sealed class BagSlots(int count)
{
    readonly List<int> _free = [.. Enumerable.Range(0, count)];
    readonly HashSet<string>[] _arts = [.. Enumerable.Range(0, count).Select(_ => new HashSet<string>())];

    /// <summary>A free place: one that has had this art, else one without any, else the one free the longest. Null when all are
    /// taken.</summary>
    public int? Take(string art)
    {
        if (_free.Count == 0) return null;
        int at = _free.FindIndex(i => _arts[i].Contains(art));
        if (at < 0) at = _free.FindIndex(i => _arts[i].Count == 0);
        if (at < 0) at = 0;
        int place = _free[at];
        _free.RemoveAt(at);
        _arts[place].Add(art);
        return place;
    }

    public void Give(int place) => _free.Add(place);
}
