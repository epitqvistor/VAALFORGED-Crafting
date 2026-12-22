using System.Diagnostics;

namespace Vaalytics.Mods.Forge.Client;

/// <summary>Tells when an answer of the server is overdue. Times are <see cref="Stopwatch"/> timestamps.</summary>
internal sealed class AnswerClock
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    long? _sent;

    public void Sent(long now) => _sent = now;

    /// <summary>True once when the answer to the last message is overdue.</summary>
    /// <param name="waiting">The answer has not come.</param>
    public bool Due(bool waiting, long now)
    {
        if (!waiting) _sent = null;
        if (_sent is not { } sent || Stopwatch.GetElapsedTime(sent, now) < Patience) return false;
        _sent = null;
        return true;
    }
}
