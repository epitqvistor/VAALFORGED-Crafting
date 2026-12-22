using System.Diagnostics;
using System.Globalization;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>One line of the list; a text too long for it goes on in the next one, which has no chance.</summary>
/// <param name="Family">The family it belongs to, by its place in the list; -1 for a line about the list itself.</param>
internal readonly record struct PoolRow(int Family, bool Tier, string Text, string Chance);

/// <summary>The list of modifiers that can roll on the selected field: asks for its pages, unfolds and scrolls. Times are
/// <see cref="Stopwatch"/> timestamps.</summary>
internal sealed class PoolList
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    /// <summary>How often one page is asked for before the player has to click the field.</summary>
    const int MostRequests = 3;

    readonly List<PoolFamily> _families = [];
    /// <summary>The open families, by their text.</summary>
    readonly HashSet<string> _unfolded = [];
    readonly List<PoolRow> _rows = [];
    (long Session, long Revision, int Field)? _shown;
    uint _item;
    /// <summary>The first row on the screen before a craft on the same field, for when the new list is complete.</summary>
    int _topBefore;
    /// <summary>The page asked for; the last one has none after it.</summary>
    int _page;
    bool _complete;
    /// <summary>When that page was asked for, null when it is not waited for, and how often.</summary>
    long? _asked;
    int _requests;

    public IReadOnlyList<PoolRow> Rows => _rows;

    /// <summary>The first row on the screen.</summary>
    public int Top { get; private set; }

    /// <summary>What to show instead of an empty list.</summary>
    public string Note { get; private set; } = "";

    /// <summary>Turns to the field that is selected now. When that is another field, or the item changed, the list is cleared
    /// and this gives the request for its first page. After a craft on the same field the open families and the place in the list
    /// come back with the new one.</summary>
    public PoolRequest? Follow(ForgeFlow flow, long now)
    {
        (long Session, long Revision, int Field)? selected = flow is { Session: { } session, Item: { } item, Field: { } field } ? (session, item.Revision, field) : null;
        if (selected != _shown)
        {
            bool sameField = selected is { } next && _shown is { } shown && (next.Session, next.Field) == (shown.Session, shown.Field)
                && flow.Item!.ItemId == _item;
            if (!sameField) _unfolded.Clear();
            _topBefore = sameField ? Math.Max(Top, _topBefore) : 0;
            _shown = selected;
            _item = flow.Item?.ItemId ?? 0;
            _families.Clear();
            _rows.Clear();
            _page = Top = 0;
            _complete = false;
            _asked = null;
            if (selected is not null) return NewRequest(now);
        }
        if (selected is null)
            Note = flow.Item is { Corrupted: true } ? "Corrupted items cannot be forged."
                : flow.Item?.Refusal ?? "Select a field to see what can roll there and how often.";
        return null;
    }

    /// <summary>Takes the page that was asked for, and no other; gives the request for the next one.</summary>
    public PoolRequest? Add(PoolPage page, long now)
    {
        if (_complete || _shown != (page.Session, page.Revision, page.Field) || page.Page != _page) return null;
        _families.AddRange(page.Families);
        _page++;
        _complete = _page >= page.Pages;
        if (!_complete) return NewRequest(now);
        _asked = null;
        Note = _families.Count == 0 ? "Nothing can roll on this field." : "";
        Top = Math.Max(Top, _topBefore);
        _topBefore = 0;
        Fill();
        return null;
    }

    /// <summary>Whether the page that was asked for is overdue.</summary>
    public bool Late(long now) => _asked is { } asked && Stopwatch.GetElapsedTime(asked, now) >= Patience;

    /// <summary>The request to send once more for a late page; null when it was asked for often enough.</summary>
    public PoolRequest? AskAgain(long now)
    {
        if (_requests < MostRequests) return Request(now);
        _asked = null;
        Note = "The list did not come. Click the field to ask again.";
        Fill();
        return null;
    }

    /// <summary>The request to send when the player clicks the field that is shown; null when nothing is missing
    /// or the answer is still waited for.</summary>
    public PoolRequest? AskAfterClick(long now) => _shown is null || _complete || _asked is not null ? null : NewRequest(now);

    /// <summary>Folds or unfolds the family with this row, an index into <see cref="Rows"/>.</summary>
    public void Click(int row)
    {
        if (row < 0 || row >= _rows.Count || _rows[row] is not { Tier: false } clicked) return;
        string family = _families[clicked.Family].Text;
        if (!_unfolded.Remove(family)) _unfolded.Add(family);
        Fill();
    }

    /// <summary>Scrolls by this many rows; false when the list stays where it is.</summary>
    public bool Scroll(int rows)
    {
        int before = Top;
        Top = Math.Clamp(Top + rows, 0, Math.Max(0, _rows.Count - ForgeLayout.PoolRows));
        return Top != before;
    }

    PoolRequest NewRequest(long now)
    {
        _requests = 0;
        return Request(now);
    }

    PoolRequest Request(long now)
    {
        _asked = now;
        _requests++;
        Note = "Loading...";
        Fill();
        return new(_shown!.Value.Session, _shown.Value.Revision, _shown.Value.Field, _page);
    }

    void Fill()
    {
        _rows.Clear();
        for (int i = 0; i < _families.Count; i++)
        {
            Add(i, false, _families[i].Text, Percent(_families[i].Chance, "0.0"));
            if (!_unfolded.Contains(_families[i].Text)) continue;
            for (int tier = 0; tier < _families[i].Tiers.Count; tier++)
                Add(i, true, $"T{tier + 1} · {string.Join(" / ", _families[i].Tiers[tier].Lines)}", Percent(_families[i].Tiers[tier].Chance, "0.00"));
        }
        // A list that is not complete says so at its end; an empty one shows the note instead of rows.
        if (_families.Count > 0 && !_complete) Add(-1, true, Note, "");
        Scroll(0);
    }

    void Add(int family, bool tier, string text, string chance)
    {
        foreach (string line in Fontin.Wrap(text, ForgeLayout.PoolFont, ForgeLayout.PoolTextWidth))
        {
            _rows.Add(new(family, tier, line, chance));
            chance = "";
        }
    }

    static string Percent(double chance, string format) => (chance * 100).ToString(format, CultureInfo.InvariantCulture) + "%";
}
