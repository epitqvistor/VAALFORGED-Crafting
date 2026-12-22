using System.Diagnostics;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>
/// The client half: reports an opened crafting bench to the server half and shows the forge window over the stock panel
/// when the server answers that this bench is the forge. Every callback here runs on the game thread.
/// </summary>
public sealed class ForgeClientMod : IClientMod
{
    const int EscapeKey = 0x1B, SpaceKey = 0x20;

    readonly List<IDisposable> _subscriptions = [];
    readonly ForgeFlow _flow = new();
    readonly HeldKey _space = new();
    readonly AnswerClock _clock = new();
    readonly BenchCover _cover = new();
    IClientContext? _context;
    ForgeWindow? _window;
    IDisposable? _openUi, _patience;
    long _panelOpenedAt, _coveredAt;
    bool _escapeClosedWindow;

    public void Load(IClientContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _window = new ForgeWindow(context);
        _window.CloseClicked += CloseByPlayer;
        _window.StockBenchClicked += ShowStockBench;
        _window.ItemClicked += id => Select(_flow.ClickItem(id));
        _window.AltarClicked += () => Select(_flow.ClickAltar());
        _window.FieldClicked += OnFieldClicked;
        _window.CurrencyClicked += OnCurrencyClicked;
        _window.ForgeClicked += Forge;
        _window.PoolWanted += request => context.Net.Send(request);
        _window.Ticked += OnTick;
        _window.TooNarrow += OnTooNarrow;
        _window.Failed += OnWindowFailed;
        context.Game.Screens.ScreenChanged += OnScreenChanged;
        context.Game.Lifecycle.AreaEntered += OnAreaEntered;
        context.Game.Lifecycle.AreaLeft += OnAreaLeft;
        context.Game.Lifecycle.Disconnected += OnDisconnected;
        _subscriptions.Add(context.Game.Input.OnKey(OnKey));
        _subscriptions.Add(context.Net.OnGameThread<OpenForge>(OnOpenForge));
        _subscriptions.Add(context.Net.OnGameThread<CloseForge>(OnCloseForge));
        _subscriptions.Add(context.Net.OnGameThread<StateMessage>(OnState));
        _subscriptions.Add(context.Net.OnGameThread<ForgeResult>(OnResult));
        _subscriptions.Add(context.Net.OnGameThread<PoolPage>(OnPoolPage));
        WatchOpenUi(context.Game.Lifecycle.CurrentAreaId);
        if (context.Game.Screens.IsPanelOpen(GamePanel.CraftingBench)) _cover.AlreadyOpen(context.Game.Lifecycle.CurrentAreaId);
        context.Logger.Info($"Loaded (SDK {context.SdkVersion}).");
    }

    public void Unload()
    {
        if (_context is not { } context) return;
        context.Game.Screens.ScreenChanged -= OnScreenChanged;
        context.Game.Lifecycle.AreaEntered -= OnAreaEntered;
        context.Game.Lifecycle.AreaLeft -= OnAreaLeft;
        context.Game.Lifecycle.Disconnected -= OnDisconnected;
        foreach (IDisposable subscription in _subscriptions) context.Attempt("unsubscribing", subscription.Dispose);
        _subscriptions.Clear();
        WatchOpenUi(null);
        StopWaiting();
        if (_window is { } window) context.Attempt("removing the window", window.Dispose);
        _window = null;
        _context = null;
    }

    void OnScreenChanged(ScreenChangedEventArgs change)
    {
        if (change.Panel != GamePanel.CraftingBench || _context is not { } context) return;
        if (change.IsOpen)
        {
            _panelOpenedAt = Stopwatch.GetTimestamp();
            context.Logger.Info("Crafting bench panel opened: sending BenchOpened.");
            context.Net.Send(new BenchOpened(ForgeProtocol.Contract));
            if (_cover.PanelSeen(context.Game.Lifecycle.CurrentAreaId, context.Net.IsHandshakeComplete)) Cover("its panel was seen");
            return;
        }
        EndCover();
        // The server sees the bench close by itself and ends the session.
        _flow.Closed();
        Hide("the crafting bench panel closed");
    }

    void OnAreaEntered(AreaEventArgs area)
    {
        WatchOpenUi(area.AreaId);
        _window?.RetryArt();
    }

    /// <summary>LECE tells of an open panel one frame after it was drawn, so the message that opens it is watched too. LECE hands
    /// on every message of the server for that, so only in a hideout, where the forge can be.</summary>
    void WatchOpenUi(string? areaId)
    {
        if (_context is not { } context) return;
        if (_openUi is { } before) context.Attempt("leaving the server's messages", before.Dispose);
        _openUi = null;
        if (BenchCover.IsHideout(areaId))
            context.Attempt("watching for the message that opens the bench",
                () => _openUi = context.Game.PacketObserver.ObserveServerPackets(BenchCover.OpenUiOpcode, OnOpenUi));
    }

    void OnOpenUi(ObservedPacketEventArgs message)
    {
        if (_context is not { } context || !BenchCover.Opens(message.Opcode, message.Payload.Span)) return;
        // At once when this is the game's thread, as it is by LECE's source; else with its next frame.
        context.Scheduler.RunOnGameThread(() =>
        {
            if (_context is null) return;
            bool open = context.Game.Screens.IsPanelOpen(GamePanel.CraftingBench);
            if (_cover.Begin(context.Game.Lifecycle.CurrentAreaId, context.Net.IsHandshakeComplete, open)) Cover("the server's message opened it");
        });
    }

    /// <summary>Shows the window, still empty, over a bench that may be the forge, so that the stock panel is not seen before the
    /// server's answer.</summary>
    void Cover(string why)
    {
        if (_context is not { } context || _window is not { } window) return;
        StopWaiting();
        try
        {
            if (!window.Show())
            {
                _cover.PutAway();
                return;
            }
            window.Render(_flow);
            _coveredAt = Stopwatch.GetTimestamp();
            _patience = context.Scheduler.RunAfter(BenchCover.Patience, OnNoAnswer);
            context.Logger.Info($"Bench covered at once: {why}. Waiting for the server.");
        }
        catch (Exception ex)
        {
            context.Logger.Error($"The bench could not be covered; the stock bench stays: {ex}");
            _cover.PutAway();
            context.Attempt("hiding the window", window.Hide);
        }
    }

    void OnNoAnswer()
    {
        _patience = null;
        if (_cover.GiveUp()) Hide($"the server did not call this bench the forge within {BenchCover.Patience.TotalSeconds:0.##} s");
    }

    void StopWaiting()
    {
        _patience?.Dispose();
        _patience = null;
    }

    void EndCover()
    {
        StopWaiting();
        _cover.End();
    }

    /// <summary>The server ends the session by itself, but sends nothing to a player who is leaving.</summary>
    void OnAreaLeft(string areaId)
    {
        WatchOpenUi(null);
        EndCover();
        _flow.Closed();
        Hide("the player left the area");
    }

    void OnDisconnected(string? reason)
    {
        WatchOpenUi(null);
        EndCover();
        _flow.Closed();
        Hide("the connection was lost");
    }

    void OnOpenForge(OpenForge open)
    {
        if (_context is not { } context || _window is not { } window) return;
        if (!context.Game.Screens.IsPanelOpen(GamePanel.CraftingBench))
        {
            context.Logger.Info($"OpenForge for session {open.Session} came after the bench panel closed.");
            context.Net.Send(new CloseForge(open.Session));
            return;
        }
        StopWaiting();
        bool covered = window.Visible;
        if (!_cover.Answered())
        {
            context.Logger.Info($"OpenForge for session {open.Session} came after the window was put away; the stock bench stays.");
            context.Net.Send(new CloseForge(open.Session));
            return;
        }
        try
        {
            if (!covered && !window.Show())
            {
                context.Net.Send(new CloseForge(open.Session));
                return;
            }
        }
        catch (Exception ex)
        {
            context.Logger.Error($"The forge window could not be shown; the stock bench stays: {ex}");
            context.Attempt("hiding the window", window.Hide);
            context.Net.Send(new CloseForge(open.Session));
            return;
        }
        _flow.Opened(open);
        context.Logger.Info($"Forge window shown for session {open.Session}, "
            + $"{Stopwatch.GetElapsedTime(_panelOpenedAt).TotalMilliseconds:0} ms after the bench panel opened"
            + (covered ? $"; the bench was covered {Stopwatch.GetElapsedTime(_coveredAt).TotalMilliseconds:0} ms before the answer."
                : "; the bench was NOT covered until then."));
        window.Render(_flow);
    }

    void OnCloseForge(CloseForge close)
    {
        if (close.Session != _flow.Session) return;
        _flow.Closed();
        Hide("the server ended the session");
    }

    void OnState(StateMessage state)
    {
        _flow.Received(state);
        _window?.Render(_flow);
    }

    void OnResult(ForgeResult result)
    {
        if (result.Session == _flow.Session)
            _context?.Logger.Info($"Craft {result.Request} {(result.Done ? "done" : "refused")}: {result.Message}");
        _flow.Received(result);
        _window?.Render(_flow);
    }

    void OnPoolPage(PoolPage page)
    {
        if (_flow.Received(page)) _window?.Add(page);
    }

    void OnFieldClicked(int field)
    {
        bool again = field == _flow.Field;
        _flow.ClickField(field); // the pool panel asks for the field's modifiers when it is drawn
        if (again) _window?.RetryPool();
        _window?.Render(_flow);
    }

    void OnCurrencyClicked(ForgeCurrency currency)
    {
        _flow.ClickCurrency(currency);
        _window?.Render(_flow);
    }

    void Select(SelectItem? request)
    {
        if (request is not null) Ask(request);
        _window?.Render(_flow);
    }

    /// <summary>The forge button and the space bar.</summary>
    void Forge()
    {
        if (_flow.Forge() is { } request)
        {
            _context?.Logger.Info($"Craft {request.Request} asked for: {request.Currency} on field {request.Field} of item {request.ItemId}.");
            Ask(request);
        }
        _window?.Render(_flow);
    }

    /// <summary>Sends what the server has to answer.</summary>
    void Ask<T>(T request)
    {
        _context?.Net.Send(request);
        _clock.Sent(Stopwatch.GetTimestamp());
    }

    void OnTick()
    {
        if (!_clock.Due(_flow.Unanswered, Stopwatch.GetTimestamp())) return;
        _context?.Logger.Warn("The server did not answer in time: asking for the item again.");
        Select(_flow.SelectAgain());
    }

    void OnTooNarrow() => EndSession("the screen became too narrow");

    void OnWindowFailed(Exception ex)
    {
        _context?.Logger.Error($"The forge window failed; the stock bench stays: {ex}");
        EndSession("it failed");
    }

    /// <summary>Hides the window, leaves the stock bench under it open and tells the server.</summary>
    void EndSession(string why)
    {
        if (_context is not { } context) return;
        long? session = _flow.Session;
        StopWaiting();
        _cover.PutAway();
        _flow.Closed();
        context.Attempt("hiding the window", () => Hide(why));
        if (session is { } open) context.Attempt("sending CloseForge", () => context.Net.Send(new CloseForge(open)));
    }

    void OnKey(KeyEventArgs key)
    {
        if (key.VirtualKey == SpaceKey)
        {
            var (act, handled) = _space.Press(key.IsDown, key.IsRepeat, _window is { Visible: true } && !key.IsTextInputFocused);
            if (handled) key.Handled = true;
            if (act) Forge();
            return;
        }
        if (key.VirtualKey != EscapeKey) return;
        if (key.IsDown && _window is { Visible: true })
        {
            key.Handled = true;
            _escapeClosedWindow = true;
            CloseByPlayer();
        }
        else if (_escapeClosedWindow)
        {
            // The rest of the press that closed the window (its repeats and its release) must not open the game menu.
            bool samePress = !key.IsDown || key.IsRepeat;
            if (samePress) key.Handled = true;
            _escapeClosedWindow = key.IsDown && samePress;
        }
    }

    /// <summary>Escape and the Close button: the window and the stock bench under it close together.</summary>
    void CloseByPlayer()
    {
        if (_context is not { } context) return;
        long? session = _flow.Session;
        StopWaiting();
        _cover.PutAway();
        _flow.Closed();
        context.Attempt("hiding the window", () => Hide("the player closed it"));
        context.Attempt("closing the bench panel", () =>
        {
            // The SDK has no call for one panel; this is the game's own InGameUI::CloseAllPanels.
            if (!context.Game.Screens.CloseAllPanels()) context.Logger.Warn("The game did not close the crafting bench panel.");
        });
        if (session is { } open) context.Attempt("sending CloseForge", () => context.Net.Send(new CloseForge(open)));
    }

    void ShowStockBench()
    {
        StopWaiting();
        _cover.PutAway();
        Hide("the player asked for the stock bench");
    }

    void Hide(string why)
    {
        if (_window is not { Visible: true } window) return;
        window.Hide();
        _context?.Logger.Info($"Forge window hidden: {why}.");
    }
}
