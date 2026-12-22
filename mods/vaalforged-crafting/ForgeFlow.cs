using System.Collections.ObjectModel;

namespace Vaalytics.Mods.Forge;

public enum HintKind { Message, Title, Text, Refusal }

/// <summary>One line for the player: what came of the last craft, a title, a text under it, or why something cannot be done.</summary>
public readonly record struct HintLine(HintKind Kind, string Text);

/// <summary>
/// The state of the forge window: what the server last sent, what the player has selected and what to send next. It holds
/// no crafting rules: whether an orb can be used is what the server said in <see cref="ItemState"/>. Not thread safe.
/// </summary>
/// <param name="time">The clock for the confirmation of a Vaal Orb; the system's when null.</param>
public sealed class ForgeFlow(TimeProvider? time = null)
{
    /// <summary>A double-click must not confirm what its first click asked for.</summary>
    static readonly TimeSpan ConfirmAfter = TimeSpan.FromSeconds(0.5);

    const string NoneLeft = "You have none left.";

    readonly TimeProvider _time = time ?? TimeProvider.System;
    /// <summary>When <see cref="CorruptArmed"/> became true.</summary>
    long _armedAt;
    /// <summary>The crafts sent and not answered yet, by request number.</summary>
    readonly Dictionary<long, ForgeRequest> _unanswered = [];
    /// <summary>The orbs used in this session, by item id.</summary>
    readonly Dictionary<uint, Dictionary<ForgeCurrency, int>> _spent = [];
    long _request;
    /// <summary>The newest revision of this session; it outlives an emptied altar.</summary>
    long _revision;
    /// <summary>The server's line about the last craft, and why the last click did nothing.</summary>
    string? _message;
    string? _refusal;
    /// <summary>Why the server's last item took the selected orb away.</summary>
    string? _dropped;
    /// <summary>The item clicked and not answered yet, 0 for taking it off.</summary>
    uint? _clicked;

    public long? Session { get; private set; }
    public ItemState? Item { get; private set; }
    /// <summary>The selected field, an index into <see cref="ItemState.Fields"/>.</summary>
    public int? Field { get; private set; }
    public ForgeCurrency? Currency { get; private set; }
    /// <summary>A craft was sent and neither its answer nor a newer state has come.</summary>
    public bool Waiting { get; private set; }
    /// <summary>The Vaal Orb was asked for once; <see cref="Forge"/> uses it from half a second later on.</summary>
    public bool CorruptArmed { get; private set; }

    /// <summary>The orbs used on the altar's item in this session.</summary>
    public IReadOnlyDictionary<ForgeCurrency, int> Spent => Item is { } item && _spent.TryGetValue(item.ItemId, out var spent)
        ? spent : ReadOnlyDictionary<ForgeCurrency, int>.Empty;

    /// <summary>What to tell the player now; lines are split by '\n'.</summary>
    public string Hint => string.Join('\n', Notes().Select(n => n.Text));

    /// <summary>What the forge button does now.</summary>
    public string Action => Currency != ForgeCurrency.Vaal ? "Forge" : CorruptArmed ? "Corrupt?" : "Corrupt";

    /// <summary>A craft or a clicked item has not been answered yet.</summary>
    public bool Unanswered => Waiting || _clicked is not null;

    public bool CanForge => Session is not null && !Waiting && _clicked is null
        && Currency is { } currency && Refusal(currency) is null;

    public void Opened(OpenForge m)
    {
        ArgumentNullException.ThrowIfNull(m);
        Closed();
        Session = m.Session;
    }

    public void Closed()
    {
        Session = null;
        Clear();
        _unanswered.Clear();
        _spent.Clear();
        _revision = 0;
        _message = _refusal = _dropped = null;
        _clicked = null;
        Waiting = CorruptArmed = false;
    }

    public void Received(StateMessage m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.Session != Session || m.State?.Revision < _revision) return;
        _message = _refusal = _dropped = null;
        Waiting = CorruptArmed = false;
        // A state of another item answers an earlier click.
        if (m.State is null || m.State.ItemId == _clicked) _clicked = null;
        // An Annulment whose answer was lost may have been done all the same.
        if (m.State is { } state) Show(state, _unanswered.Values.Any(r => r.Currency == ForgeCurrency.Annulment && r.ItemId == state.ItemId));
        else Clear();
    }

    /// <summary>An answer without a state means the altar is empty, if it answers the latest craft.</summary>
    public void Received(ForgeResult m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.Session != Session || !_unanswered.Remove(m.Request, out var sent)) return;
        if (m.Done) Count(sent);
        // The answer to an earlier craft neither ends the wait for a later one nor empties the altar.
        bool latest = m.Request == _request;
        if (latest) Waiting = false;
        CorruptArmed = false;
        _refusal = _dropped = null;
        _message = m.Message;
        if (m.State is not { } state)
        {
            if (latest) Clear();
        }
        else if (state.Revision >= _revision) Show(state, m.Done && sent.Currency == ForgeCurrency.Annulment);
    }

    /// <summary>True when the page is of the selected field of the item as it is now.</summary>
    public bool Received(PoolPage m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Session == Session && m.Revision == Item?.Revision && m.Field == Field;
    }

    /// <summary>The request that puts an item on the altar; the altar changes when the server answers.</summary>
    public SelectItem? ClickItem(uint itemId)
    {
        Click();
        if (Session is not { } session) return null;
        _clicked = itemId;
        return new(session, itemId);
    }

    /// <summary>The request to send when an answer was lost: the item once more, whose state ends the wait. A craft is never
    /// sent again.</summary>
    public SelectItem? SelectAgain() => Unanswered ? ClickItem(_clicked ?? Item?.ItemId ?? 0) : null;

    /// <summary>The request that takes the item off the altar.</summary>
    public SelectItem? ClickAltar()
    {
        Click();
        if (Session is not { } session || Item is null) return null;
        _clicked = 0;
        return new(session, 0);
    }

    /// <summary>Selects a field and gives the request for what it can roll; null when the field cannot be selected.</summary>
    public PoolRequest? ClickField(int index)
    {
        Click();
        if (Session is not { } session || Item is not { Corrupted: false, Refusal: null } item
            || index < 0 || index >= item.Fields.Count) return null;
        Field = index;
        // A field is selected to work on it, so a Vaal Orb, which takes the whole item, gives way.
        if (Currency is not { } currency || currency == ForgeCurrency.Vaal || Refusal(currency) is not null) SelectUsual();
        return new(session, item.Revision, index, 0);
    }

    /// <summary>Selects a usable currency; after another one none is selected and <see cref="Hint"/> says why.</summary>
    public void ClickCurrency(ForgeCurrency c)
    {
        Click();
        _refusal = Refusal(c);
        Currency = _refusal is null ? c : null;
    }

    /// <summary>The craft to send; null when there is none, and for a Vaal Orb on the first call, which only arms
    /// it, and on those right after it.</summary>
    public ForgeRequest? Forge()
    {
        if (!CanForge) return null;
        _message = _refusal = _dropped = null;
        var currency = Currency!.Value;
        if (currency == ForgeCurrency.Vaal && !CorruptArmed)
        {
            CorruptArmed = true;
            _armedAt = _time.GetTimestamp();
            return null;
        }
        if (CorruptArmed && _time.GetElapsedTime(_armedAt) < ConfirmAfter) return null;
        CorruptArmed = false;
        Waiting = true;
        ForgeRequest request = new(Session!.Value, ++_request, Item!.ItemId, Item.Revision, Field ?? 0, currency);
        _unanswered.Add(request.Request, request);
        return request;
    }

    void Click()
    {
        CorruptArmed = false;
        _message = _refusal = _dropped = null;
    }

    void Clear()
    {
        Item = null;
        Field = null;
        Currency = null;
    }

    /// <summary>Takes the server's item and keeps of the selection what still fits it.</summary>
    /// <param name="removed">A modifier was removed and those after it moved up, so the selected field may hold one the player
    /// did not choose. Only an Annulment does that: the other orbs change a modifier in its place or add one after the
    /// last of its side.</param>
    void Show(ItemState state, bool removed)
    {
        bool sameItem = Item?.ItemId == state.ItemId;
        Item = state;
        _revision = state.Revision;
        if (!sameItem || state.Corrupted || state.Refusal is not null)
        {
            Field = null;
            Currency = null;
            return;
        }
        if (removed) Field = null;
        else if (Field >= state.Fields.Count) Field = null;
        // Never another orb in its place: the player did not choose it.
        if (Currency is { } currency && (_dropped = removed ? OutOfStock(currency) : Refusal(currency)) is not null) Currency = null;
    }

    void Count(ForgeRequest request)
    {
        if (!_spent.TryGetValue(request.ItemId, out var spent)) _spent[request.ItemId] = spent = [];
        spent[request.Currency] = spent.GetValueOrDefault(request.Currency) + 1;
    }

    /// <summary>Why the orb cannot be used with the current selection, or null.</summary>
    public string? Refusal(ForgeCurrency currency)
    {
        if (Item is not { } item) return "Put an item on the altar first.";
        if (item.Refusal is { } refusal) return refusal;
        bool whole = currency == ForgeCurrency.Vaal;
        if (!whole && Field is null) return "Select a prefix or suffix field.";
        return View(currency).Refusals[whole ? 0 : Field!.Value] ?? OutOfStock(currency);
    }

    CurrencyView View(ForgeCurrency currency) => Item!.Currencies.First(c => c.Currency == currency);

    string? OutOfStock(ForgeCurrency currency) => View(currency).Count < 1 ? NoneLeft : null;

    /// <summary>Selects the orb a player usually wants on the selected field: the first one the rules allow there. When there
    /// is none of it left none is selected, for the next one does something else.</summary>
    void SelectUsual()
    {
        int field = Field!.Value;
        ForgeCurrency[] orbs = Item!.Fields[field].Filled
            ? [ForgeCurrency.Alteration, ForgeCurrency.Chaos]
            : [ForgeCurrency.Transmutation, ForgeCurrency.Augmentation, ForgeCurrency.Regal, ForgeCurrency.Exalted];
        Currency = orbs.Where(orb => View(orb).Refusals[field] is null).Select(orb => (ForgeCurrency?)orb).FirstOrDefault();
        if (Currency is { } usual && (_refusal = OutOfStock(usual)) is not null) Currency = null;
    }

    /// <summary>What came of the last craft, then what to do now or, when the mouse is on another orb, what that one does.</summary>
    public IReadOnlyList<HintLine> Notes(ForgeCurrency? pointed = null)
    {
        List<HintLine> notes = _message is null ? [] : [new(HintKind.Message, _message)];
        if (pointed is { } orb && orb != Currency)
        {
            Describe(orb);
            if (Refusal(orb) is { } reason) notes.Add(new(HintKind.Refusal, reason));
            return notes;
        }
        if (_refusal is not null) return [new(HintKind.Refusal, _refusal)];
        if (_dropped is not null) notes.Add(new(HintKind.Refusal, _dropped));
        else if (Item is null) Add("Step 1", "Pick one of your items to put it on the altar.");
        else if (Item.Corrupted) Add("Corrupted", "This item is finished.");
        else if (Item.Refusal is { } refusal) notes.Add(new(HintKind.Refusal, refusal));
        else if (Field is null && Currency != ForgeCurrency.Vaal) Add("Step 2", "Select one prefix or suffix field.");
        else if (Currency is { } currency) Describe(currency);
        else Add("Step 3", "Choose a currency for this field.");
        return notes;

        void Describe(ForgeCurrency currency)
        {
            var (name, text) = Description(currency);
            Add(name, text);
        }

        void Add(string title, string text) => notes.AddRange([new(HintKind.Title, title), new(HintKind.Text, text)]);
    }

    static (string Name, string Text) Description(ForgeCurrency currency) => currency switch
    {
        ForgeCurrency.Transmutation => ("Orb of Transmutation", "Normal item: makes it magic and adds a prefix or a suffix, as selected."),
        ForgeCurrency.Augmentation => ("Orb of Augmentation", "Magic item: adds a prefix or a suffix, as selected (one of each at most)."),
        ForgeCurrency.Regal => ("Regal Orb", "Magic item: makes it rare and adds a prefix or a suffix, as selected."),
        ForgeCurrency.Exalted => ("Exalted Orb", "Rare item: adds a prefix or a suffix, as selected."),
        ForgeCurrency.Alteration => ("Orb of Alteration", "Magic item: rerolls only the selected field."),
        ForgeCurrency.Chaos => ("Chaos Orb", "Rare item: rerolls only the selected field. The other fields stay untouched."),
        ForgeCurrency.Conflict => ("Orb of Conflict", "Moves the selected modifier one tier up or one tier down, by chance."),
        ForgeCurrency.Divine => ("Divine Orb", "Rerolls the numbers of the selected modifier within its tier."),
        ForgeCurrency.Annulment => ("Orb of Annulment", "Removes the selected modifier. The ones after it move up."),
        ForgeCurrency.Vaal => ("Vaal Orb", "Whole item: corrupts it with an unpredictable result. No more forging afterwards."),
        _ => throw new ArgumentOutOfRangeException(nameof(currency)),
    };
}
