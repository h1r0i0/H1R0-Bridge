using System.Diagnostics;
using System.IO;
using System.Text;

namespace Bridge.Desktop;

// Local user-initiated read-only device inventory. No MCP/network entry point.
internal static class AdbDiagnostics
{
    public static async Task<string> ListDevices(string executable,CancellationToken cancel)
    {
        var path=Path.GetFullPath(executable);
        if(!string.Equals(Path.GetFileName(path),"adb.exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))throw new ArgumentException("Select adb.exe");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        var token=limit.Token;
        var start=new ProcessStartInfo(path){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(path)!};
        start.ArgumentList.Add("devices");start.ArgumentList.Add("-l");
        using var process=new Process{StartInfo=start};
        token.ThrowIfCancellationRequested();
        if(!process.Start())throw new InvalidOperationException("ADB start failed");
        try{
            var stdout=ReadBounded(process.StandardOutput,token);var stderr=ReadBounded(process.StandardError,token);
            await Task.WhenAll(stdout,stderr,process.WaitForExitAsync(token));
            token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0)throw new InvalidOperationException($"ADB returned {process.ExitCode}");
            return stdout.Result.Length==0?"ADB не вернул список устройств.":stdout.Result;
        }finally{
            try{if(!process.HasExited)process.Kill(entireProcessTree:true);}catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
        }
    }
    private static async Task<string> ReadBounded(StreamReader reader,CancellationToken token)
    {
        var result=new StringBuilder();var chunk=new char[1024];bool truncated=false;
        while(true){var n=await reader.ReadAsync(chunk.AsMemory(),token);if(n==0)break;var copy=Math.Min(n,16384-result.Length);if(copy>0)result.Append(chunk,0,copy);if(copy<n)truncated=true;}
        return result.ToString()+(truncated?"\n[вывод сокращён]":"");
    }
}
