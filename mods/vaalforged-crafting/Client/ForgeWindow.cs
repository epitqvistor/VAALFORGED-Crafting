using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>
/// The full-screen forge window (<c>Forge.ui</c>, made by <c>tools/gen_ui.py</c>), a child of the game's in-game UI. It is
/// loaded once and then hidden and shown: LECE's tooltip is a later child of the same parent, so a window made again would
/// lie over it. The game frees it with the in-game UI (LECE raises Closed); the next Show loads a new one.
/// </summary>
internal sealed class ForgeWindow(IClientContext context) : IDisposable
{
    const string Layout = "Metadata/UI/Mods/vaalforged-crafting/Forge.ui";
    const string WindowId = "vaalforged_crafting_window";
    const float ViewportCheckSeconds = 0.5f, BagCheckSeconds = 0.25f;

    readonly ItemArt _art = new(context);
    IUiWindow? _window;
    Panels? _panels;
    (float Width, float Height) _viewport;
    float _sinceViewportCheck, _sinceBagCheck;
    /// <summary>Something in the panels failed, so the next Show makes them again.</summary>
    bool _panelsFailed;
    /// <summary>The frames at the edges are not where the file has them.</summary>
    bool _outerMoved;

    sealed record Panels(FieldPanel Fields, BagPanel Bag, CurrencyPanel Currency, PoolPanel Pool);

    public event Action? CloseClicked;
    public event Action? StockBenchClicked;
    public event Action<int>? FieldClicked;
    public event Action<uint>? ItemClicked;
    public event Action? AltarClicked;
    public event Action<ForgeCurrency>? CurrencyClicked;
    public event Action? ForgeClicked;
    public event Action<PoolRequest>? PoolWanted;
    /// <summary>A few times a second while the window is shown.</summary>
    public event Action? Ticked;
    /// <summary>The game window became too narrow for this one.</summary>
    public event Action? TooNarrow;
    /// <summary>Something in the window went wrong and it cannot be relied on.</summary>
    public event Action<Exception>? Failed;

    public bool Visible => _window is { IsOpen: true, Visible: true };

    /// <summary>Shows the window over the whole screen. False, with a line in the log, when the screen is too narrow for it; throws
    /// when it cannot be loaded.</summary>
    public bool Show()
    {
        CameraState camera = context.Game.Camera.GetState();
        if (IsTooNarrow(camera)) return false;
        IUiControl hud = context.Game.Screens.GetPanelControl(GamePanel.Hud)
            ?? throw new InvalidOperationException("There is no in-game UI.");
        IUiWindow window = _window is { IsOpen: true } loaded ? loaded : Load(hud);
        if (_panelsFailed) ClearPanels();
        window.Visible = true;
        Cover(window, hud);
        context.Game.Frame -= OnFrame; // also when it is shown again without a Hide
        context.Game.Frame += OnFrame;
        try
        {
            _panels ??= Fill(window);
        }
        catch
        {
            Unload(); // what is half filled is not shown again
            throw;
        }
        _sinceBagCheck = BagCheckSeconds;
        return true;
    }

    /// <summary>Draws the state. Called only when it changed.</summary>
    public void Render(ForgeFlow flow) => Run(() =>
    {
        if (!Visible || _panels is not { } panels) return;
        panels.Fields.Render(flow);
        panels.Bag.Render(flow);
        panels.Currency.Render(flow);
        panels.Pool.Render(flow);
        _sinceBagCheck = BagCheckSeconds; // the next frame looks at the inventory
    });

    public void Add(PoolPage page) => Run(() =>
    {
        if (Visible) _panels?.Pool.Add(page);
    });

    /// <summary>The selected field was clicked again.</summary>
    public void RetryPool() => Run(() =>
    {
        if (Visible) _panels?.Pool.Retry();
    });

    public void Hide()
    {
        context.Game.Frame -= OnFrame;
        if (_window is { IsOpen: true } window) window.Visible = false;
        if (_panels is { } panels) context.Attempt("clearing the altar", panels.Bag.Hide);
    }

    /// <summary>In a new area, the next Show tries the item art again that failed. The panels are then made again, because they ask
    /// for the art of an item only when it is new to them.</summary>
    public void RetryArt()
    {
        if (_art.ForgetRefused()) _panelsFailed = true;
    }

    public void Dispose()
    {
        Unload();
        _art.Dispose();
        CloseClicked = StockBenchClicked = AltarClicked = ForgeClicked = Ticked = TooNarrow = null;
        FieldClicked = null;
        ItemClicked = null;
        CurrencyClicked = null;
        PoolWanted = null;
        Failed = null;
    }

    void Unload()
    {
        context.Game.Frame -= OnFrame;
        ClearPanels();
        if (_window is { } window)
        {
            window.Closed -= OnClosed;
            window.Dispose();
            _window = null;
        }
    }

    /// <summary>Makes what the panels need besides the file. The window must be shown and in its place: what is made is placed
    /// by where it is on the screen.</summary>
    Panels Fill(IUiWindow window)
    {
        List<IDisposable> made = [];
        try
        {
            var fields = Made(new FieldPanel(window, context, field => Run(() => FieldClicked?.Invoke(field))));
            var bag = Made(new BagPanel(window, context, _art, item => Run(() => ItemClicked?.Invoke(item)), () => Run(AltarClicked)));
            var currency = Made(new CurrencyPanel(window, context, _art, c => Run(() => CurrencyClicked?.Invoke(c)), () => Run(ForgeClicked)));
            var pool = Made(new PoolPanel(window, context, request => PoolWanted?.Invoke(request)));
            return new(fields, bag, currency, pool);
        }
        catch
        {
            foreach (IDisposable panel in made) context.Attempt("removing a panel", panel.Dispose);
            throw;
        }

        T Made<T>(T panel) where T : IDisposable
        {
            made.Add(panel);
            return panel;
        }
    }

    void Run(Action? step)
    {
        try
        {
            step?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>The panels are not removed here: this may be a click on one of their controls.</summary>
    void Fail(Exception ex)
    {
        _panelsFailed = true;
        Failed?.Invoke(ex);
    }

    IUiWindow Load(IUiControl hud)
    {
        _art.ForgetRefused();
        IUiWindow window = context.Game.Ui.CreateWindowInto(hud, Layout, WindowId);
        try
        {
            // When the game does not make the control, LECE still returns a window: one that is never on the screen.
            if (window.NativeHandle == nint.Zero) throw new InvalidOperationException($"The game did not create {Layout}.");
            window.Get(ForgeIds.Close).Clicked += () => CloseClicked?.Invoke();
            window.Get(ForgeIds.StockBench).Clicked += () => StockBenchClicked?.Invoke();
        }
        catch
        {
            window.Dispose();
            throw;
        }
        window.Closed += OnClosed;
        _outerMoved = false;
        return _window = window;
    }

    void OnClosed()
    {
        context.Game.Frame -= OnFrame;
        ClearPanels();
        _window = null;
    }

    /// <summary>Looks for a new viewport and at the inventory only a few times a second, because every answer is a new object.
    /// Keep lambdas out of here: what they capture is allocated on every frame.</summary>
    void OnFrame(float seconds)
    {
        try
        {
            _panels?.Fields.Tick();
            _sinceViewportCheck += seconds;
            if (_sinceViewportCheck >= ViewportCheckSeconds)
            {
                _sinceViewportCheck = 0;
                CoverAfterResize();
                if (!Visible) return;
            }
            _sinceBagCheck += seconds;
            if (_sinceBagCheck < BagCheckSeconds) return;
            _sinceBagCheck = 0;
            _panels?.Bag.Refresh();
            _panels?.Pool.Tick();
            Ticked?.Invoke();
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    /// <summary>Whether there is no room for all of the window, which is then written to the log.</summary>
    bool IsTooNarrow(CameraState camera)
    {
        if (ScreenFit.Screen(camera.ViewportWidth, camera.ViewportHeight) is not { } screen || ScreenFit.HasRoom(screen)) return false;
        context.Logger.Info($"The screen, {camera.ViewportWidth}x{camera.ViewportHeight}, is narrower than 16:10: the stock bench stays.");
        return true;
    }

    /// <summary>Covers the screen again when the game window changed its size, or tells that it became too narrow.</summary>
    void CoverAfterResize()
    {
        CameraState camera = context.Game.Camera.GetState();
        if ((camera.ViewportWidth, camera.ViewportHeight) == _viewport) return;
        if (ScreenFit.Screen(camera.ViewportWidth, camera.ViewportHeight) is null) return;
        if (IsTooNarrow(camera))
        {
            TooNarrow?.Invoke();
            return;
        }
        if (_window is not { IsOpen: true } window || context.Game.Screens.GetPanelControl(GamePanel.Hud) is not { } hud) return;
        context.Attempt("covering the resized screen", () => Cover(window, hud));
    }

    /// <summary>Stretches the window over the screen and centres the 16:9 content in it. The in-game UI's own rectangle is
    /// no measure of the screen: it reads 2560x1600 on a 2000x1069 one.</summary>
    void Cover(IUiWindow window, IUiControl hud)
    {
        CameraState camera = context.Game.Camera.GetState();
        _viewport = (camera.ViewportWidth, camera.ViewportHeight);
        _sinceViewportCheck = 0;
        if (ScreenFit.Screen(camera.ViewportWidth, camera.ViewportHeight) is not { } screen)
        {
            UiRect ui = hud.Rect;
            context.Logger.Warn($"The viewport {_viewport} is not usable; the window covers only the in-game UI, {ui}.");
            if (ui is not { Width: > 0, Height: > 0 }) return;
            screen = new Box(ui.X, ui.Y, ui.Width, ui.Height);
        }
        window.SetSize(screen.Width, screen.Height);
        bool placed = window.MoveTo(screen.X, screen.Y);
        UiRect? at = null;
        if (window.Find<IUiControl>(ForgeIds.Content.Name) is { } content)
        {
            Box middle = ScreenFit.Centre(screen, content.Rect.Width, content.Rect.Height);
            placed &= content.MoveTo(middle.X, middle.Y);
            at = content.Rect;
            placed &= PlaceOuter(window, screen);
        }
        string rects = $"window {window.Rect}, content {at}, viewport {_viewport}";
        if (placed) context.Logger.Info($"Window placed: {rects}.");
        else context.Logger.Warn($"The window is not where it should be: {rects}.");
    }

    /// <summary>Moves the frames at the edges in where the screen cuts the content off, and back.</summary>
    bool PlaceOuter(IUiWindow window, Box screen)
    {
        bool inside = OuterFrame.AllInside(screen);
        if (inside && !_outerMoved) return true;
        bool placed = true;
        foreach (OuterFrame outer in ForgeLayout.Outer)
        {
            IUiControl frame = window.Get(outer.Id);
            // MoveTo measures where the control is, which works only while it is shown; nothing is drawn meanwhile.
            bool visible = frame.Visible;
            frame.Visible = true;
            Box place = outer.At(screen);
            placed &= frame.MoveTo(place.X, place.Y);
            frame.Visible = visible;
        }
        _outerMoved = !inside;
        return placed;
    }

    void ClearPanels()
    {
        _panelsFailed = false;
        if (_panels is not { } panels) return;
        _panels = null;
        foreach (IDisposable panel in new IDisposable[] { panels.Bag, panels.Fields, panels.Currency, panels.Pool })
            context.Attempt("removing a panel", panel.Dispose);
    }
}
