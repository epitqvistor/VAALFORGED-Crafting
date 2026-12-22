using System.Diagnostics;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>The list of what can roll on the selected field. It has a fixed set of rows that show a part of
/// <see cref="PoolList"/>, and one mouse target for all of them.</summary>
internal sealed class PoolPanel : IDisposable
{
    const int WheelRows = 3;
    const uint ChanceColour = 0xF0B14EFF, TierColour = 0xB39A6CFF;
    const float LeastThumb = 24;

    readonly PoolList _list = new();
    readonly IClientContext _context;
    readonly Action<PoolRequest> _ask;
    readonly (ILabel Text, ILabel Chance)[] _rows;
    readonly IUiControl _track, _thumb;
    readonly IUiControlInteractions _mouse;

    /// <param name="ask">Sends a request for a page.</param>
    public PoolPanel(IUiWindow window, IClientContext context, Action<PoolRequest> ask)
    {
        _context = context;
        _ask = ask;
        _rows = [.. ForgeIds.PoolText.Zip(ForgeIds.PoolChance, (text, chance) => (window.Get(text), window.Get(chance)))];
        _track = window.Get(ForgeIds.PoolTrack);
        _thumb = window.Get(ForgeIds.PoolThumb);
        _mouse = context.Game.Ui.AttachInteractions(window.Get(ForgeIds.Pool));
        // LECE drops what a mouse handler throws.
        _mouse.Clicked += e => context.Attempt("unfolding a modifier", () =>
        {
            if (e.LocalY >= 0) _list.Click(_list.Top + (int)(e.LocalY / ForgeLayout.PoolRowHeight));
            Draw();
        });
        _mouse.Wheel += e => context.Attempt("scrolling the modifiers", () =>
        {
            e.Handled = true;
            if (_list.Scroll(Math.Sign(e.WheelDelta) * -WheelRows)) Draw();
        });
    }

    public void Render(ForgeFlow flow)
    {
        if (_list.Follow(flow, Stopwatch.GetTimestamp()) is { } request) _ask(request);
        Draw();
    }

    /// <summary>The field that is shown was clicked: asks again for what is missing of its list.</summary>
    public void Retry()
    {
        if (_list.AskAfterClick(Stopwatch.GetTimestamp()) is { } request) _ask(request);
        Draw();
    }

    /// <summary>Asks again for a page that did not come.</summary>
    public void Tick()
    {
        long now = Stopwatch.GetTimestamp();
        if (!_list.Late(now)) return;
        _context.Logger.Warn("A page of the possible modifiers did not come in time.");
        if (_list.AskAgain(now) is { } request) _ask(request);
        Draw();
    }

    public void Add(PoolPage page)
    {
        if (_list.Add(page, Stopwatch.GetTimestamp()) is { } next) _ask(next);
        Draw();
    }

    public void Dispose() => _mouse.Dispose();

    void Draw()
    {
        var rows = _list.Rows;
        if (rows.Count == 0)
        {
            var note = Fontin.Wrap(_list.Note, ForgeLayout.PoolFont, ForgeLayout.PoolTextWidth);
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i].Text.Show(i < note.Count ? note[i] : "", Controls.Muted);
                _rows[i].Chance.Show("");
            }
            _track.Visible = false;
            return;
        }
        for (int i = 0; i < _rows.Length; i++)
        {
            PoolRow row = _list.Top + i < rows.Count ? rows[_list.Top + i] : new(0, false, "", "");
            _rows[i].Text.Show(row.Text, row.Tier ? TierColour : Controls.Magic);
            _rows[i].Chance.Show(row.Chance, row.Tier ? TierColour : ChanceColour);
        }
        _track.Visible = rows.Count > _rows.Length;
        if (!_track.Visible) return;
        const float track = ForgeLayout.PoolTrack;
        float height = Math.Max(LeastThumb, track * _rows.Length / rows.Count);
        float top = (track - height) * _list.Top / (rows.Count - _rows.Length);
        _thumb.Place(new(ForgeLayout.PoolTrackWidth, track), new(0, top, ForgeLayout.PoolTrackWidth, height));
    }
}
