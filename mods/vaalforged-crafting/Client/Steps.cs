using LocalExile.Client.Sdk;

namespace Vaalytics.Mods.Forge.Client;

internal static class Steps
{
    /// <summary>Runs one step of a clean-up; a failure is logged and the steps after it still run.</summary>
    public static void Attempt(this IClientContext context, string what, Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            context.Logger.Error($"Failed at {what}: {ex}");
        }
    }

    /// <summary>Disposes everything a panel made, the last one first.</summary>
    public static void Remove(this IClientContext context, List<IDisposable> made)
    {
        for (int i = made.Count - 1; i >= 0; i--) context.Attempt("removing a part of the window", made[i].Dispose);
        made.Clear();
    }

    /// <summary>Notes what has to be disposed, and gives it back.</summary>
    public static T Keep<T>(this List<IDisposable> made, T part) where T : IDisposable
    {
        made.Add(part);
        return part;
    }
}
