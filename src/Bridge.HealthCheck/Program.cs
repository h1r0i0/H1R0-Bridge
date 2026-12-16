using Bridge.Core.Ipc;
using System.Text.Json;

var status=args.Length==1
    ? await HealthPipeClient.CheckAsync(args[0])
    : HealthCheckStatus.InvalidEndpoint;
Console.WriteLine(JsonSerializer.Serialize(new{v=1,status=status.ToString(),capability="health-only"}));
return status==HealthCheckStatus.Healthy?0:1;
