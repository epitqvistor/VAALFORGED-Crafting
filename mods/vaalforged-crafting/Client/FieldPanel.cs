using System.Diagnostics;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>The prefix and suffix fields on both sides of the bench, in the layout for three or for four per side.</summary>
internal sealed class FieldPanel : IDisposable
{
    static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(0.55);

    readonly IClientContext _context;
    readonly List<IDisposable> _made = [];
    readonly IUiControl[] _wideFrames, _narrowFrames;
    readonly Plate[] _wide, _narrow;
    readonly ILabel _prefixes, _suffixes;
    ItemState? _item;
    Plate? _flashing;
    long _flashedAt;

    /// <param name="clicked">Gets the index of a clicked field.</param>
    public FieldPanel(IUiWindow window, IClientContext context, Action<int> clicked)
    {
        _context = context;
        _wideFrames = [window.Get(ForgeIds.WideLeft), window.Get(ForgeIds.WideRight)];
        _narrowFrames = [window.Get(ForgeIds.NarrowLeft), window.Get(ForgeIds.NarrowRight)];
        _prefixes = window.Get(ForgeIds.PrefixesUsed);
        _suffixes = window.Get(ForgeIds.SuffixesUsed);
        try
        {
            _wide = Plates(ForgeIds.Wide, ForgeLayout.Wide);
            _narrow = Plates(ForgeIds.Narrow, ForgeLayout.Narrow);
        }
        catch
        {
            Dispose();
            throw;
        }

        Plate[] Plates(ForgeIds.PlateIds[] ids, PlateSize size) => [.. ids.Select(id => new Plate(window, context, id, size, clicked, _made))];
    }

    public void Render(ForgeFlow flow)
    {
        ItemState? item = flow.Item;
        IReadOnlyList<FieldView> fields = item?.Fields ?? [];
        var shown = FieldPlates.Arrange(fields);
        bool narrow = shown.Count == _narrow.Length;
        Plate[] plates = narrow ? _narrow : _wide;
        foreach (IUiControl frame in _wideFrames) frame.Visible = !narrow;
        foreach (IUiControl frame in _narrowFrames) frame.Visible = narrow;

        bool off = item is null or { Corrupted: true } or { Refusal: not null };
        for (int i = 0; i < plates.Length; i++)
        {
            string empty = item is null ? "No item" : fields.Count == 0 ? "" : i < plates.Length / 2 ? "Empty prefix" : "Empty suffix";
            // An item with fewer fields has no plate for the rest; one without any keeps the plates, dark.
            plates[i].Render(shown[i], empty, visible: shown[i] is not null || fields.Count == 0, off, shown[i] is { } f && f.Index == flow.Field);
        }
        _prefixes.Show(Used(fields, suffix: false));
        _suffixes.Show(Used(fields, suffix: true));

        if (_item?.ItemId != item?.ItemId) EndFlash();
        if (FieldPlates.Changed(_item, item) is { } changed) Flash(plates.First(p => p.Field?.Index == fields[changed].Index));
        _item = item;
    }

    /// <summary>Ends the flash of a changed field when its time is over.</summary>
    public void Tick()
    {
        if (_flashing is not null && Stopwatch.GetElapsedTime(_flashedAt) >= FlashTime) EndFlash();
    }

    public void Dispose() => _context.Remove(_made);

    void EndFlash()
    {
        _flashing?.Flash(false);
        _flashing = null;
    }

    void Flash(Plate plate)
    {
        EndFlash();
        plate.Flash(true);
        _flashing = plate;
        _flashedAt = Stopwatch.GetTimestamp();
    }

    static string Used(IReadOnlyList<FieldView> fields, bool suffix)
    {
        FieldView[] side = [.. fields.Where(f => f.Suffix == suffix)];
        return side.Length == 0 ? "" : $"{side.Count(f => f.Filled)} of {side.Length} used";
    }

    sealed class Plate
    {
        readonly PlateSize _size;
        readonly IButton _button;
        readonly IUiControl _dim, _selected, _flash, _glow, _socketEmpty, _socketFilled, _socketLit, _lock;
        readonly ILabel _name, _tier, _range, _empty;
        readonly ILabel[] _lines;
        bool _hovered, _off, _isSelected;

        /// <param name="made">Gets what has to be disposed.</param>
        public Plate(IUiWindow window, IClientContext context, ForgeIds.PlateIds ids, PlateSize size, Action<int> clicked,
            List<IDisposable> made)
        {
            _size = size;
            _button = window.Get(ids.Button);
            _dim = window.Get(ids.Dim);
            _selected = window.Get(ids.Selected);
            _flash = window.Get(ids.Flash);
            _glow = window.Get(ids.Glow);
            _socketEmpty = window.Get(ids.SocketEmpty);
            _socketFilled = window.Get(ids.SocketFilled);
            _socketLit = window.Get(ids.SocketLit);
            _lock = window.Get(ids.Lock);
            _name = window.Get(ids.Name);
            _tier = window.Get(ids.Tier);
            _range = window.Get(ids.Range);
            _empty = window.Get(ids.Empty);
            _lines = [.. ids.Lines.Select(line => window.Get(line))];
            _flash.Visible = false; // panels that failed may have left it on
            made.Add(_button.OnClick(() =>
            {
                if (Field is { } field) clicked(field.Index);
            }));
            var mouse = made.Keep(context.Game.Ui.AttachInteractions(_button, consumePointerEvents: false));
            mouse.MouseEnter += _ => context.Attempt("lighting a field", () => Hover(true));
            mouse.MouseLeave += _ => context.Attempt("lighting a field", () => Hover(false));
        }

        public FieldView? Field { get; private set; }

        public void Render(FieldView? field, string empty, bool visible, bool off, bool selected)
        {
            Field = field;
            (_off, _isSelected) = (off, selected);
            _button.Visible = visible;
            if (!visible) return;
            bool filled = field is { Filled: true };
            _dim.Visible = off;
            _selected.Visible = selected;
            _glow.Visible = selected;
            _lock.Visible = field is { Locked: true };
            _socketEmpty.Visible = !filled;
            ShowSocket();
            _empty.Visible = !filled;
            _empty.Show(empty);
            _name.Visible = _tier.Visible = _range.Visible = filled;
            if (filled) RenderText(field!);
            else foreach (ILabel line in _lines) line.Visible = false;
        }

        public void Flash(bool on)
        {
            _flash.Visible = on;
            _glow.Visible = on || _isSelected;
        }

        void Hover(bool on)
        {
            _hovered = on;
            ShowSocket();
        }

        void ShowSocket()
        {
            bool filled = Field is { Filled: true }, lit = filled && _hovered && !_off;
            _socketLit.Visible = lit;
            _socketFilled.Visible = filled && !lit;
        }

        /// <summary>Name and tier, the modifier's lines and its range, together in the middle of the plate.</summary>
        void RenderText(FieldView field)
        {
            var text = PlateText.Fit(field.Lines, _size);
            float line = PlateText.LineHeight(text.Size);
            float top = (_size.Height - ForgeLayout.NameHeight - text.Lines.Count * line - ForgeLayout.RangeHeight) / 2;
            _name.Place(_size, new(0, top, _size.Width - ForgeLayout.TierWidth, ForgeLayout.NameHeight));
            _tier.Place(_size, new(_size.Width - ForgeLayout.TierWidth, top, ForgeLayout.TierWidth, ForgeLayout.NameHeight));
            _name.Show(field.Name);
            // A bench-crafted modifier and an essence's have no tiers.
            _tier.Show(field.Tier > 0 ? $"Tier {field.Tier} of {field.Tiers}" : "");
            top += ForgeLayout.NameHeight;
            for (int i = 0; i < _lines.Length; i++)
            {
                bool used = _lines[i].Visible = i < text.Lines.Count;
                if (!used) continue;
                _lines[i].SetFontSize(text.Size);
                _lines[i].Place(_size, new(0, top, _size.Width, line));
                _lines[i].Show(text.Lines[i]);
                top += line;
            }
            _range.Place(_size, new(0, top, _size.Width, ForgeLayout.RangeHeight));
            _range.Show(PlateText.Range(field.Range));
        }
    }
}
