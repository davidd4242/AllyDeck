namespace HaloDeck.App.Native;

internal sealed class PowerControlQueue
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    internal async Task<T> RunAsync<T>(Func<Task<T>> transition)
    {
        await _gate.WaitAsync();
        try { return await transition(); }
        finally { _gate.Release(); }
    }
}
