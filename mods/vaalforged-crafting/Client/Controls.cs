using LocalExile.Client.Sdk.Engine;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>Finds and changes the controls of <c>Forge.ui</c>.</summary>
internal static class Controls
{
    public const uint Magic = 0x9A9AFFFF, Muted = 0x8D7B5CFF;

    /// <exception cref="InvalidOperationException">The window has no such control, or the game did not create it.</exception>
    public static IUiControl Get(this IUiControl window, FrameId id) => window.Find<IUiControl>(id.Name).Made(id.Name);
    public static ILabel Get(this IUiControl window, LabelId id) => window.Find<ILabel>(id.Name).Made(id.Name);
    public static IButton Get(this IUiControl window, ButtonId id) => window.Find<IButton>(id.Name).Made(id.Name);

    /// <summary>The control, when the game made it: LECE gives one without a native control instead of an error.</summary>
    public static T Made<T>(this T? control, string id) where T : class, IUiControl =>
        control is not null && control.NativeHandle != nint.Zero ? control
            : throw new InvalidOperationException($"The forge window has no {typeof(T).Name} {id}.");

    /// <summary>Calls a handler on every click until the result is disposed.</summary>
    public static IDisposable OnClick(this IButton button, Action clicked)
    {
        button.Clicked += clicked;
        return new Undo(() => button.Clicked -= clicked);
    }

    sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Puts a control at a place in its parent, from the parent's top left corner. The game itself measures from
    /// where the control sits centred in the parent.</summary>
    public static void Place(this IUiControl control, PlateSize parent, Box place)
    {
        control.SetSize(place.Width, place.Height);
        control.SetPosition(place.X - (parent.Width - place.Width) / 2, place.Y - (parent.Height - place.Height) / 2);
    }

    /// <summary>Braces are markup to a label.</summary>
    public static void Show(this ILabel label, string text) => label.Text = UiRichText.Escape(text);

    public static void Show(this ILabel label, string text, uint rgba)
    {
        label.Show(text);
        label.SetForegroundColorRgba(rgba);
    }
}
