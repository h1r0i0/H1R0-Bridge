using Bridge.Core;
int count=0;
void Check(bool ok,string name) { if(!ok) throw new Exception(name); Console.WriteLine("PASS "+name); count++; }
var clock=new FakeTime(); var gate=new SessionGate(clock);
Check(!gate.Allows(Permission.Diagnostics),"default deny");
gate.GrantLocal(Permission.Diagnostics|Permission.Screen,TimeSpan.FromSeconds(10));
Check(gate.Allows(Permission.Screen),"explicit permission");
Check(!gate.Allows(Permission.Input),"ungranted input");
clock.Advance(10); Check(!gate.Allows(Permission.Screen),"lease expiry");
gate.GrantLocal(Permission.Screen,TimeSpan.FromSeconds(10)); gate.SetGaming(true); Check(!gate.Allows(Permission.Screen),"game revokes");
bool blocked=false;try{gate.GrantLocal(Permission.Screen,TimeSpan.FromSeconds(10));}catch(InvalidOperationException){blocked=true;}
Check(blocked,"cannot grant screen while gaming");
gate.SetGaming(false); Check(!gate.Allows(Permission.Screen),"game exit does not restore");
gate.GrantLocal(Permission.Diagnostics,TimeSpan.FromSeconds(10)); gate.Stop(); Check(!gate.Allows(Permission.Diagnostics),"stop");
var chords=new ChordEngine(); chords.Set("assistant",["mouse4","mouse5"]);
Check(chords.Change("mouse5",true).Count==0,"first mouse button");
Check(chords.Change("mouse4",true).SequenceEqual(new[]{"assistant"}),"two mouse buttons");
Check(chords.Change("mouse4",true).Count==0,"repeat ignored");
chords.Change("mouse5",false); Check(chords.Change("mouse5",true).Count==1,"rearm on release");
chords.Reset(); chords.Change("mouse4",true,true); Check(chords.Change("mouse5",true).Count==0,"synthetic ignored");
bool conflict=false;try { chords.Set("bad",["mouse4"]); } catch(InvalidOperationException){conflict=true;}
Check(conflict,"subset conflict");
chords.Remove("assistant");chords.Set("wheel",["mouse4","wheel-up"]);chords.Change("mouse4",true);Check(chords.Change("wheel-up",true).Count==1,"wheel chord");chords.Change("wheel-up",false);Check(chords.Change("wheel-up",true).Count==1,"wheel pulse rearm");
Check(new CaptureBounds(-1920,0,4480,1440).IsValid,"dual monitor negative origin");
Check(new CaptureBounds(0,-1080,2560,2520).IsValid,"vertical monitor arrangement");
Check(!new CaptureBounds(0,0,0,1440).IsValid,"zero screen rejected");
Check(!new CaptureBounds(0,0,int.MaxValue,int.MaxValue).IsValid,"oversized screen rejected");
Check(!new CaptureBounds(int.MaxValue,0,100,100).IsValid,"coordinate overflow rejected");
var fast = new ChordEngine(); fast.Set("mouse",["Mouse 4","Mouse 5"]);
// The budget is for the warmed input path. Record cold and warm-up samples too;
// do not mix first-use runtime/JIT initialization with steady-state allocation.
// No outlier removal, retries or changed allocation limit for measured samples.
static long SampleChordAllocations(ChordEngine engine)
{
    long before=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++){
        engine.Change("Mouse 4",true);engine.Change("Mouse 4",false);
        engine.Change("unused",true);engine.Change("unused",false);
    }
    return GC.GetAllocatedBytesForCurrentThread()-before;
}
for(int i=0;i<5;i++){
    long warmup=SampleChordAllocations(fast);
    Console.WriteLine($"Chord warmup {i+1}: {warmup} bytes / 40000 events");
}
long[] allocationSamples=new long[5];
for(int i=0;i<allocationSamples.Length;i++)allocationSamples[i]=SampleChordAllocations(fast);
for(int i=0;i<allocationSamples.Length;i++)Console.WriteLine($"Chord synthetic allocation sample {i+1}: {allocationSamples[i]} bytes / 40000 events");
Check(allocationSamples.All(n=>n<=1024),"all five warmed chord samples <=1 KiB per 40000 events");
fast.Change("unused",true);fast.Set("mouse",["unused","Mouse 5"]);
Check(fast.Change("Mouse 5",true).Count==0,"untracked input not retained after rebind");
fast.Change("unused",true);Check(fast.Change("Mouse 5",true).Count==0,"repeat is ignored after rebind");
fast.Change("Mouse 5",false);Check(fast.Change("Mouse 5",true).Count==1,"rebound chord fires");
var leaseGate=new SessionGate(clock);
long oldLease=leaseGate.GrantLocalLease(Permission.Screen,TimeSpan.FromSeconds(10));
Check(leaseGate.AllowsLease(Permission.Screen,oldLease),"lease permits own action");
leaseGate.Stop();
Check(!leaseGate.AllowsLease(Permission.Screen,oldLease),"stop invalidates existing lease");
long newLease=leaseGate.GrantLocalLease(Permission.Screen,TimeSpan.FromSeconds(10));
Check(!leaseGate.AllowsLease(Permission.Screen,oldLease),"new grant does not revive old action");
leaseGate.StopLease(oldLease);
Check(leaseGate.AllowsLease(Permission.Screen,newLease),"stale cleanup preserves new lease");
Check(!leaseGate.AllowsLease(Permission.Input,newLease),"lease cannot expand scope");
leaseGate.SetGaming(true);leaseGate.SetGaming(false);
Check(!leaseGate.AllowsLease(Permission.Screen,newLease),"gaming revokes lease permanently");
long expiring=leaseGate.GrantLocalLease(Permission.Screen,TimeSpan.FromSeconds(10));clock.Advance(10);
Check(!leaseGate.AllowsLease(Permission.Screen,expiring),"lease expires on monotonic clock");
var taskGate=new SessionGate(clock);
await using (var queue=new ReadOnlyTaskQueue(taskGate,2)) {
    Check((await queue.EnqueueDiagnostics(0)).Status==LocalTaskStatus.Denied,"queue denies missing authorization");
    long diagnosticLease=taskGate.GrantLocalLease(Permission.Diagnostics,TimeSpan.FromSeconds(10));
    var diagnostic=await queue.EnqueueDiagnostics(diagnosticLease);
    Check(diagnostic.Status==LocalTaskStatus.Completed && diagnostic.Summary is { LogicalProcessors: >0 },"queue returns real system diagnostics");
    using var cancelled=new CancellationTokenSource();cancelled.Cancel();
    Check((await queue.EnqueueDiagnostics(diagnosticLease,cancelled.Token)).Status==LocalTaskStatus.Cancelled,"queue rejects cancelled request");
    queue.CancelAll();
    Check((await queue.EnqueueDiagnostics(diagnosticLease)).Status==LocalTaskStatus.Denied,"queue stop revokes authorization");
    long nextLease=taskGate.GrantLocalLease(Permission.Diagnostics,TimeSpan.FromSeconds(10));
    Check((await queue.EnqueueDiagnostics(diagnosticLease)).Status==LocalTaskStatus.Denied,"queue old lease not revived");
    Check((await queue.EnqueueDiagnostics(nextLease)).Status==LocalTaskStatus.Completed,"queue accepts new explicit grant");
    clock.Advance(10);
    Check((await queue.EnqueueDiagnostics(nextLease)).Status==LocalTaskStatus.Denied,"queue rejects expired lease");
    await queue.DisposeAsync();
    Check((await queue.EnqueueDiagnostics(nextLease)).Status==LocalTaskStatus.Cancelled,"queue closed rejects new work");
}
var health = """{"v":1,"op":"health"}"""u8.ToArray();
Check(Bridge.Core.Ipc.HealthPipe.IsHealthRequest(health),"IPC accepts exact health contract");
Check(!Bridge.Core.Ipc.HealthPipe.IsHealthRequest("""{"v":1,"op":"shell"}"""u8.ToArray()),"IPC rejects unknown operation");
Check(!Bridge.Core.Ipc.HealthPipe.IsHealthRequest("""{"v":1,"op":"health","args":{}}"""u8.ToArray()),"IPC rejects additional fields");
Check(!Bridge.Core.Ipc.HealthPipe.IsHealthRequest("""{"v":1,"v":1,"op":"health"}"""u8.ToArray()),"IPC rejects duplicate fields");
Check(!Bridge.Core.Ipc.HealthPipe.IsHealthRequest("""{"v":2,"op":"health"}"""u8.ToArray()),"IPC rejects unsupported version");
Check(!Bridge.Core.Ipc.HealthPipe.IsHealthRequest("{"u8.ToArray()),"IPC rejects malformed JSON");
using(var frame=new MemoryStream()){
    await Bridge.Core.Ipc.HealthPipe.WriteFrameAsync(frame,health,CancellationToken.None);
    frame.Position=0;
    Check((await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(frame,CancellationToken.None)).SequenceEqual(health),"IPC frame roundtrip");
}
bool oversized=false;
using(var frame=new MemoryStream(new byte[]{1,4,0,0})){
    try{await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(frame,CancellationToken.None);}catch(InvalidDataException){oversized=true;}
}
Check(oversized,"IPC rejects oversized length before allocation");
bool truncated=false;
using(var frame=new MemoryStream(new byte[]{3,0,0,0,1})){
    try{await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(frame,CancellationToken.None);}catch(EndOfStreamException){truncated=true;}
}
Check(truncated,"IPC rejects truncated payload");
using(var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10))){
    string pipeName="H1R0-Bridge-test-"+Guid.NewGuid().ToString("N");
    var serving=Bridge.Core.Ipc.HealthPipe.ServeOnceAsync(pipeName,deadline.Token);
    using var client=new System.IO.Pipes.NamedPipeClientStream(".",pipeName,System.IO.Pipes.PipeDirection.InOut,System.IO.Pipes.PipeOptions.Asynchronous|System.IO.Pipes.PipeOptions.CurrentUserOnly);
    await client.ConnectAsync(deadline.Token);
    await Bridge.Core.Ipc.HealthPipe.WriteFrameAsync(client,health,deadline.Token);
    var response=await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(client,deadline.Token);
    Check(System.Text.Encoding.UTF8.GetString(response).Contains("\"capability\":\"health-only\""),"actual same-user named-pipe roundtrip");
    await serving;
}
var multi=new ChordEngine();
multi.Set("first",["A","B"]);multi.Set("second",["A","C"]);
Check(multi.Change("A",true).Count==0,"partial overlap does not trigger");
Check(multi.Change("B",true).SequenceEqual(new[]{"first"}),"overlap first chord correct");
Check(multi.Change("C",true).SequenceEqual(new[]{"second"}),"overlap second chord correct");
multi.Change("A",false);Check(multi.Change("A",true).Count==2,"shared key release rearms both chords");
bool invalidDuration=false;
try { await using var rejectedHost=Bridge.Core.Ipc.HealthPipeHost.StartLocal(TimeSpan.FromMinutes(16)); }
catch(ArgumentOutOfRangeException){invalidDuration=true;}
Check(invalidDuration,"IPC host rejects excessive lifetime");
async Task<string> PingHost(string pipeName, byte[] request)
{
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
    using var client=new System.IO.Pipes.NamedPipeClientStream(".",pipeName,System.IO.Pipes.PipeDirection.InOut,System.IO.Pipes.PipeOptions.Asynchronous|System.IO.Pipes.PipeOptions.CurrentUserOnly);
    await client.ConnectAsync(timeout.Token);
    await Bridge.Core.Ipc.HealthPipe.WriteFrameAsync(client,request,timeout.Token);
    var data=await Bridge.Core.Ipc.HealthPipe.ReadFrameAsync(client,timeout.Token);
    return System.Text.Encoding.UTF8.GetString(data);
}
await using(var host=Bridge.Core.Ipc.HealthPipeHost.StartLocal(TimeSpan.FromSeconds(20))){
    Check(host.IsRunning,"IPC explicit start");
    Check((await PingHost(host.PipeName,health)).Contains("health-only"),"IPC host first request");
    Check((await PingHost(host.PipeName,"""{"v":1,"op":"shell"}"""u8.ToArray())).Contains("denied"),"IPC host denies unsupported action");
    Check((await PingHost(host.PipeName,health)).Contains("health-only"),"IPC host serves subsequent connection");
    // A connected client with no request must not prevent cancellation.
    using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
    using var stalled=new System.IO.Pipes.NamedPipeClientStream(".",host.PipeName,System.IO.Pipes.PipeDirection.InOut,System.IO.Pipes.PipeOptions.Asynchronous|System.IO.Pipes.PipeOptions.CurrentUserOnly);
    await stalled.ConnectAsync(timeout.Token);
    await host.StopAsync().WaitAsync(timeout.Token);
    Check(!host.IsRunning&&host.Completion.IsCompletedSuccessfully,"IPC stop cancels idle connected client");
    await host.StopAsync();
    Check(!host.IsRunning,"IPC repeated stop is safe");
}
await using(var host=Bridge.Core.Ipc.HealthPipeHost.StartLocal(TimeSpan.FromMilliseconds(100))){
    await host.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    Check(!host.IsRunning,"IPC host expires without clients");
}
Check(!Bridge.Core.Ipc.HealthPipeClient.IsEndpoint("remote\\pipe"),"health client rejects arbitrary endpoint");
Check(!Bridge.Core.Ipc.HealthPipeClient.IsEndpoint("H1R0-Bridge-health-"+new string('A',32)),"health client rejects noncanonical endpoint");
Check(await Bridge.Core.Ipc.HealthPipeClient.CheckAsync(null)==Bridge.Core.Ipc.HealthCheckStatus.InvalidEndpoint,"health client invalid endpoint result");
await using(var host=Bridge.Core.Ipc.HealthPipeHost.StartLocal(TimeSpan.FromSeconds(20))){
    Check(Bridge.Core.Ipc.HealthPipeClient.IsEndpoint(host.PipeName),"health client accepts generated endpoint");
    Check(await Bridge.Core.Ipc.HealthPipeClient.CheckAsync(host.PipeName)==Bridge.Core.Ipc.HealthCheckStatus.Healthy,"independent client real pipe health");
    using var cancelled=new CancellationTokenSource();cancelled.Cancel();
    Check(await Bridge.Core.Ipc.HealthPipeClient.CheckAsync(host.PipeName,cancelled.Token)==Bridge.Core.Ipc.HealthCheckStatus.Cancelled,"health client caller cancellation");
    if(args.Length==1){
        using var process=new System.Diagnostics.Process{StartInfo=new System.Diagnostics.ProcessStartInfo("dotnet"){
            UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true}};
        process.StartInfo.ArgumentList.Add(System.IO.Path.GetFullPath(args[0]));
        process.StartInfo.ArgumentList.Add(host.PipeName);
        if(!process.Start())throw new Exception("health CLI process failed to start");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var stdout=process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr=process.StandardError.ReadToEndAsync(timeout.Token);
        try{await process.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){if(!process.HasExited)process.Kill(entireProcessTree:true);throw;}
        string response=await stdout;string errors=await stderr;
        using var json=System.Text.Json.JsonDocument.Parse(response);
        Check(process.ExitCode==0&&errors.Length==0&&json.RootElement.GetProperty("status").GetString()=="Healthy","separate health CLI real pipe roundtrip");
    }
    await host.StopAsync();
    Check(await Bridge.Core.Ipc.HealthPipeClient.CheckAsync(host.PipeName)==Bridge.Core.Ipc.HealthCheckStatus.Unavailable,"stopped endpoint becomes unavailable");
}
// Isolated private pairing core; no network or device authentication is claimed.
var pairClock=new FakeTime();
var pairing=new Bridge.Core.Transport.PairingGate(pairClock);
string peer=new string('a',64),otherPeer=new string('b',64);
Check(pairing.TryClaim(new string('0',64),peer)==null,"pairing denies without local invitation");
var offer=pairing.CreateLocal(TimeSpan.FromSeconds(60));
Check(offer.Length==64&&offer.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f'),"pairing invitation random canonical format");
Check(pairing.TryClaim(offer,"invalid")==null,"pairing rejects invalid fingerprint");
var claim=pairing.TryClaim(offer,peer);
Check(claim!=null&&claim.PeerKeySha256==peer,"pairing claims exact verified peer");
Check(pairing.TryClaim(offer,peer)==null,"pairing invitation replay denied");
Check(!pairing.ApproveLocal(claim!.Id,otherPeer),"pairing cannot switch fingerprint");
Check(pairing.ApproveLocal(claim.Id,peer),"pairing explicit local approval");
Check(!pairing.ApproveLocal(claim.Id,peer),"pairing approval replay denied");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));pairClock.Advance(10);
Check(pairing.TryClaim(offer,peer)==null,"pairing expired invitation denied");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));claim=pairing.TryClaim(offer,peer);pairClock.Advance(10);
Check(claim!=null&&!pairing.ApproveLocal(claim.Id,peer),"pairing pending approval expires");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));claim=pairing.TryClaim(offer,peer);pairing.RevokeLocal();
Check(claim!=null&&!pairing.ApproveLocal(claim.Id,peer),"pairing revoke invalidates pending claim");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));var replacement=pairing.CreateLocal(TimeSpan.FromSeconds(10));
Check(pairing.TryClaim(offer,peer)==null&&pairing.TryClaim(replacement,peer)!=null,"new pairing invitation supersedes previous");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));
for(int i=0;i<8;i++)Check(pairing.TryClaim("bad",peer)==null,"pairing rejects invalid attempt "+i);
Check(pairing.TryClaim(offer,peer)==null,"pairing bounded failed attempts invalidate offer");
offer=pairing.CreateLocal(TimeSpan.FromSeconds(10));
var racers=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>Task.Run(()=>pairing.TryClaim(offer,peer))));
Check(racers.Count(x=>x!=null)==1,"pairing concurrent claim only one winner");
bool pairingDurationDenied=false;try{pairing.CreateLocal(TimeSpan.FromMinutes(3));}catch(ArgumentOutOfRangeException){pairingDurationDenied=true;}
Check(pairingDurationDenied,"pairing rejects excessive invitation lifetime");
Console.WriteLine($"{count} checks passed");
sealed class FakeTime : TimeProvider { long stamp; public override long TimestampFrequency=>1; public override long GetTimestamp()=>stamp; public void Advance(long seconds)=>stamp+=seconds; }
