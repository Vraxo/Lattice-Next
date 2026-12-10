namespace Lattice.Runtime;

/// <summary>
/// Serializes session calls behind one lock and applies the session lifecycle: cancellation is
/// honoured on every call, a closed session rejects through the caller's typed result, and a
/// query that stays valid after close omits the rejection.
/// </summary>
internal sealed class SessionCallGate
{
    private readonly object gate = new();
    private bool isDisposed;

    internal T Execute<T>(
        CancellationToken cancellationToken,
        Func<T> body,
        Func<T>? onDisposed = null)
    {
        lock (gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (onDisposed is not null && isDisposed)
            {
                return onDisposed();
            }

            return body();
        }
    }

    internal void MarkDisposed()
    {
        lock (gate)
        {
            isDisposed = true;
        }
    }
}
