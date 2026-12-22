using System.Globalization;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>The orbs with what to know about them, the bench's socket with the selected one, and the forge button.</summary>
internal sealed class CurrencyPanel : IDisposable
{
    readonly IClientContext _context;
    readonly List<IDisposable> _made = [];
    readonly Orb[] _orbs;
    readonly ILabel[] _hint;
    readonly ILabel _spent, _forge;
    readonly ArtSlot _socket;
    ForgeCurrency? _inSocket;
    /// <summary>The orb under the mouse, which the hint is about.</summary>
    ForgeCurrency? _pointed;
    ForgeFlow? _flow;

    /// <param name="clicked">Gets a clicked orb.</param>
    /// <param name="forge">The forge button was clicked.</param>
    public CurrencyPanel(IUiWindow window, IClientContext context, ItemArt art, Action<ForgeCurrency> clicked, Action forge)
    {
        _context = context;
        _hint = [.. ForgeIds.Hint.Select(line => window.Get(line))];
        _spent = window.Get(ForgeIds.Spent);
        _forge = window.Get(ForgeIds.ForgeText);
        try
        {
            _socket = _made.Keep(new ArtSlot(context, art, window.Get(ForgeIds.Socket)));
            _made.Add(window.Get(ForgeIds.Forge).OnClick(forge));
            _orbs = [.. Enum.GetValues<ForgeCurrency>().Select(c => new Orb(window, context, art, c, clicked, Point, _made))];
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Render(ForgeFlow flow)
    {
        _flow = flow;
        foreach (Orb orb in _orbs) orb.Render(flow);
        _forge.Show(flow.Action, flow.CanForge ? 0xFFBE62FF : 0x6D5D45FF);
        string spent = string.Join(", ", flow.Spent.OrderBy(s => s.Key).Select(s => $"{s.Value}x {s.Key}"));
        _spent.Show(spent.Length == 0 ? ""
            : Fontin.Cut($"Spent on this item: {spent}", ForgeLayout.SpentFont, ForgeLayout.SpentWidth));
        RenderHint(flow);
        if (_inSocket == flow.Currency) return;
        _inSocket = flow.Currency;
        _socket.Show(_inSocket is { } currency ? new ItemPicture(OrbItems.MetadataId(currency)) : null);
    }

    public void Dispose() => _context.Remove(_made);

    void Point(ForgeCurrency currency, bool on)
    {
        if (on) _pointed = currency;
        else if (_pointed == currency) _pointed = null;
        if (_flow is { } flow) RenderHint(flow);
    }

    void RenderHint(ForgeFlow flow)
    {
        int row = 0;
        foreach (HintLine note in flow.Notes(_pointed))
        {
            uint colour = note.Kind switch
            {
                HintKind.Message => 0xFFBE62FF,
                HintKind.Title => 0xF0C678FF,
                HintKind.Refusal => 0xE0664AFF,
                _ => 0xC8B48CFF,
            };
            foreach (string line in Fontin.Limit(Fontin.Wrap(note.Text, ForgeLayout.HintFont, ForgeLayout.HintWidth),
                _hint.Length - row, ForgeLayout.HintFont, ForgeLayout.HintWidth)) _hint[row++].Show(line, colour);
            if (row == _hint.Length) break;
        }
        while (row < _hint.Length) _hint[row++].Show("");
    }

    sealed class Orb
    {
        readonly ForgeCurrency _currency;
        readonly IUiControl _dim, _selected;
        readonly ILabel _count;

        /// <param name="made">Gets what has to be disposed.</param>
        public Orb(IUiWindow window, IClientContext context, ItemArt art, ForgeCurrency currency, Action<ForgeCurrency> clicked,
            Action<ForgeCurrency, bool> pointed, List<IDisposable> made)
        {
            _currency = currency;
            var ids = ForgeIds.Orbs[(int)currency];
            IButton button = window.Get(ids.Button);
            _dim = window.Get(ids.Dim);
            _selected = window.Get(ids.Selected);
            _count = window.Get(ids.Count);
            if (art.TryShow(window.Get(ids.Art), new(OrbItems.MetadataId(currency))) is { } picture) made.Add(picture);
            made.Add(button.OnClick(() => clicked(currency)));
            var mouse = made.Keep(context.Game.Ui.AttachInteractions(button, consumePointerEvents: false));
            mouse.MouseEnter += _ => context.Attempt("describing an orb", () => pointed(currency, true));
            mouse.MouseLeave += _ => context.Attempt("describing an orb", () => pointed(currency, false));
        }

        public void Render(ForgeFlow flow)
        {
            _dim.Visible = flow.Refusal(_currency) is not null;
            _selected.Visible = flow.Currency == _currency;
            _count.Show(flow.Item?.Currencies.FirstOrDefault(c => c.Currency == _currency)?.Count.ToString(CultureInfo.InvariantCulture) ?? "");
        }
    }
}
