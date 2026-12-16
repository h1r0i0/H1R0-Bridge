using System.Runtime.InteropServices;
using System.Threading.Channels;

namespace Bridge.Core;

public enum LocalTaskStatus { Completed, Denied, Cancelled, Busy, Failed }
public sealed record LocalSystemSummary(string Os, string Architecture, int LogicalProcessors);
public sealed record LocalTaskResult(LocalTaskStatus Status, LocalSystemSummary? Summary = null);

// Read-only diagnostic queue. No arbitrary delegates, shell, files, injection or network operations.
// Future side-effectful operations require separate authorization/cancellation design.
public sealed class ReadOnlyTaskQueue : IAsyncDisposable
{
    private sealed record Work(long Lease, long Epoch, CancellationToken Cancellation, TaskCompletionSource<LocalTaskResult> Completion);
    private readonly object sync = new();
    private readonly SessionGate gate;
    private readonly Channel<Work> channel;
    private readonly Task worker;
    private long epoch;
    private bool closed;

    public ReadOnlyTaskQueue(SessionGate gate, int capacity = 8)
    {
        ArgumentNullException.ThrowIfNull(gate);
        if (capacity is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.gate = gate;
        channel = Channel.CreateBounded<Work>(new BoundedChannelOptions(capacity) {
            FullMode = BoundedChannelFullMode.Wait, SingleReader = true, AllowSynchronousContinuations = false
        });
        worker = Task.Run(ProcessAsync);
    }

    public Task<LocalTaskResult> EnqueueDiagnostics(long lease, CancellationToken cancellation = default)
    {
        lock (sync) {
            if (closed || cancellation.IsCancellationRequested)
                return Task.FromResult(new LocalTaskResult(LocalTaskStatus.Cancelled));
            if (!gate.AllowsLease(Permission.Diagnostics, lease))
                return Task.FromResult(new LocalTaskResult(LocalTaskStatus.Denied));
            var completion = new TaskCompletionSource<LocalTaskResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!channel.Writer.TryWrite(new Work(lease, epoch, cancellation, completion)))
                return Task.FromResult(new LocalTaskResult(LocalTaskStatus.Busy));
            return completion.Task;
        }
    }

    public void CancelAll()
    {
        lock (sync) {
            epoch = checked(epoch + 1);
            gate.Stop();
        }
    }

    private LocalTaskStatus? Rejection(Work work)
    {
        if (closed || epoch != work.Epoch || work.Cancellation.IsCancellationRequested)
            return LocalTaskStatus.Cancelled;
        if (!gate.AllowsLease(Permission.Diagnostics, work.Lease))
            return LocalTaskStatus.Denied;
        return null;
    }

    private async Task ProcessAsync()
    {
        await foreach (var work in channel.Reader.ReadAllAsync().ConfigureAwait(false)) {
            LocalTaskStatus? rejected;
            lock (sync) { rejected = Rejection(work); }
            if (rejected.HasValue) {
                work.Completion.TrySetResult(new LocalTaskResult(rejected.Value));
                continue;
            }

            LocalTaskResult result;
            try {
                var data = new LocalSystemSummary(RuntimeInformation.OSDescription,
                    RuntimeInformation.OSArchitecture.ToString(), Environment.ProcessorCount);
                result = new LocalTaskResult(LocalTaskStatus.Completed, data);
            } catch (Exception) {
                // Do not leak diagnostic exception details to callers.
                result = new LocalTaskResult(LocalTaskStatus.Failed);
            }

            lock (sync) {
                rejected = Rejection(work);
                work.Completion.TrySetResult(rejected.HasValue
                    ? new LocalTaskResult(rejected.Value) : result);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (sync) {
            if (!closed) {
                closed = true;
                gate.Stop();
                channel.Writer.TryComplete();
            }
        }
        await worker.ConfigureAwait(false);
    }
}
