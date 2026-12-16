using System.IO.Pipes;

namespace Bridge.Core.Ipc;

public enum HealthCheckStatus { Healthy, Denied, InvalidEndpoint, InvalidResponse, Unavailable, Cancelled }

// Independent local client. Accepts only an explicitly supplied Bridge health
// endpoint. No arbitrary operation, remote hostname, identity or permission.
public static class HealthPipeClient
{
    private const string Prefix="H1R0-Bridge-health-";

    public static bool IsEndpoint(string? value)
    {
        if(value is null || !value.StartsWith(Prefix,StringComparison.Ordinal) || value.Length!=Prefix.Length+32)return false;
        return Guid.TryParseExact(value[Prefix.Length..],"N",out var id) &&
            value==Prefix+id.ToString("N");
    }

    public static async Task<HealthCheckStatus> CheckAsync(string? endpoint,CancellationToken cancellation=default)
    {
        if(!IsEndpoint(endpoint))return HealthCheckStatus.InvalidEndpoint;
        if(cancellation.IsCancellationRequested)return HealthCheckStatus.Cancelled;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try {
            using var pipe=new NamedPipeClientStream(".",endpoint!,PipeDirection.InOut,
                PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(deadline.Token).ConfigureAwait(false);
            await HealthPipe.WriteFrameAsync(pipe,"""{"v":1,"op":"health"}"""u8.ToArray(),deadline.Token).ConfigureAwait(false);
            var response=await HealthPipe.ReadFrameAsync(pipe,deadline.Token).ConfigureAwait(false);
            if(cancellation.IsCancellationRequested)return HealthCheckStatus.Cancelled;
            if(response.AsSpan().SequenceEqual("""{"v":1,"status":"ok","capability":"health-only"}"""u8))
                return HealthCheckStatus.Healthy;
            if(response.AsSpan().SequenceEqual("""{"v":1,"status":"denied"}"""u8))
                return HealthCheckStatus.Denied;
            return HealthCheckStatus.InvalidResponse;
        }catch(OperationCanceledException){return cancellation.IsCancellationRequested?HealthCheckStatus.Cancelled:HealthCheckStatus.Unavailable;}
        catch(InvalidDataException){return HealthCheckStatus.InvalidResponse;}
        catch(Exception ex) when(ex is IOException or TimeoutException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){return HealthCheckStatus.Unavailable;}
    }
}
