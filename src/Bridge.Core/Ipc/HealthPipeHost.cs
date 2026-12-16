namespace Bridge.Core.Ipc;

// Explicit, short-lived, health-only host. Never started by assembly loading,
// service registration, app startup, or remote request. Each endpoint is unique.
public sealed class HealthPipeHost : IAsyncDisposable
{
    private readonly object sync = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task worker;
    private Task? stopping;

    public string PipeName { get; }
    public Task Completion => worker;
    public bool IsRunning { get { lock(sync) return stopping is null && !worker.IsCompleted && !lifetime.IsCancellationRequested; } }

    private HealthPipeHost(TimeSpan duration)
    {
        PipeName = "H1R0-Bridge-health-" + Guid.NewGuid().ToString("N");
        lifetime.CancelAfter(duration);
        worker = RunAsync(lifetime.Token);
    }

    // Only a trusted local caller may call this entry point after a local action.
    // Health replies contain no device identity or permissions.
    public static HealthPipeHost StartLocal(TimeSpan duration)
    {
        if(duration <= TimeSpan.Zero || duration > TimeSpan.FromMinutes(15))
            throw new ArgumentOutOfRangeException(nameof(duration));
        return new HealthPipeHost(duration);
    }

    private async Task RunAsync(CancellationToken token)
    {
        try {
            while(!token.IsCancellationRequested)
                await HealthPipe.ServeOnceAsync(PipeName,token).ConfigureAwait(false);
        } catch(OperationCanceledException) when(token.IsCancellationRequested) {
            // Expected on local stop or lease expiry.
        }
    }

    public Task StopAsync()
    {
        lock(sync) {
            if(stopping is not null) return stopping;
            lifetime.Cancel();
            stopping = FinishAsync();
            return stopping;
        }
    }

    private async Task FinishAsync()
    {
        try { await worker.ConfigureAwait(false); }
        finally { lifetime.Dispose(); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());
}
