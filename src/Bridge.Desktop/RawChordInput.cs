using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Bridge.Desktop;

// Opt-in observer: no suppression, injection, text recording or network access.
// A single reusable native buffer avoids per-motion allocations for high-rate mice.
internal sealed class RawChordInput : IDisposable
{
    private const int WmInput=0xFF, WmDeviceChange=0xFE;
    private const uint RidInput=0x10000003, InputSink=0x100, DevNotify=0x2000, Remove=1;
    [StructLayout(LayoutKind.Sequential)] private struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public uint Type, Size; public IntPtr Device, Param; }
    [DllImport("user32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices([In] Device[] devices,uint count,uint size);
    [DllImport("user32.dll", SetLastError=true)]
    private static extern uint GetRawInputData(IntPtr raw,uint command,IntPtr data,ref uint size,uint headerSize);
    private readonly HwndSource source;
    private readonly Action<string,bool> change;
    private readonly Action reset;
    private readonly Func<string,bool> observe;
    private readonly Dictionary<IntPtr,HashSet<string>> held=new();
    private readonly Dictionary<string,int> counts=new(StringComparer.Ordinal);
    private IntPtr buffer;
    private bool disposed;
    private static readonly uint HeaderSize=(uint)Marshal.SizeOf<Header>();
    public RawChordInput(HwndSource source,Action<string,bool> change,Action reset,Func<string,bool> observe)
    {
        this.source=source;this.change=change;this.reset=reset;this.observe=observe;
        buffer=Marshal.AllocHGlobal(128);
        var devices=new[]{new Device{Page=1,Usage=2,Flags=InputSink|DevNotify,Target=source.Handle},new Device{Page=1,Usage=6,Flags=InputSink|DevNotify,Target=source.Handle}};
        if(!RegisterRawInputDevices(devices,2,(uint)Marshal.SizeOf<Device>())) {Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
        source.AddHook(Hook);
    }
    private void Emit(IntPtr device,string key,bool down)
    {
        if(down&&!observe(key))return;
        if(!held.TryGetValue(device,out var keys)) {if(!down)return;held[device]=keys=new(StringComparer.Ordinal);}
        if(down) {if(!keys.Add(key))return;counts.TryGetValue(key,out var n);counts[key]=n+1;if(n==0)change(key,true);}
        else if(keys.Remove(key)) {var n=counts[key]-1;if(n==0){counts.Remove(key);change(key,false);}else counts[key]=n;}
        if(keys.Count==0)held.Remove(device);
    }
    private IntPtr Hook(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled)
    {
        if(disposed)return IntPtr.Zero;
        if(message==WmDeviceChange){Clear();return IntPtr.Zero;}
        if(message!=WmInput)return IntPtr.Zero;
        uint size=128;
        uint read=GetRawInputData(lp,RidInput,buffer,ref size,HeaderSize);
        if(read==uint.MaxValue||read<HeaderSize)return IntPtr.Zero;
        var header=Marshal.PtrToStructure<Header>(buffer);int p=(int)HeaderSize;
        if(header.Type==1 && read>=HeaderSize+16) {
            int scan=(ushort)Marshal.ReadInt16(buffer,p);int flags=(ushort)Marshal.ReadInt16(buffer,p+2);
            if(scan==0||scan==0xFF)return IntPtr.Zero;
            Emit(header.Device,$"K{scan:X2}:{flags&6}",(flags&1)==0);
        } else if(header.Type==0 && read>=HeaderSize+24) {
            int flags=(ushort)Marshal.ReadInt16(buffer,p+4);
            if(flags==0)return IntPtr.Zero;
            for(int i=0;i<5;i++){if((flags&(1<<(i*2)))!=0)Emit(header.Device,$"Mouse {i+1}",true);if((flags&(2<<(i*2)))!=0)Emit(header.Device,$"Mouse {i+1}",false);}
            var delta=Marshal.ReadInt16(buffer,p+6);
            if(delta!=0 && (flags&0x0400)!=0){var key=delta>0?"Wheel Up":"Wheel Down";Emit(header.Device,key,true);Emit(header.Device,key,false);}
            if(delta!=0 && (flags&0x0800)!=0){var key=delta>0?"Wheel Right":"Wheel Left";Emit(header.Device,key,true);Emit(header.Device,key,false);}
        }
        // Do not swallow WM_INPUT; the original window procedure must handle cleanup.
        return IntPtr.Zero;
    }
    public void Clear(){held.Clear();counts.Clear();reset();}
    public void Dispose(){if(disposed)return;disposed=true;source.RemoveHook(Hook);var devices=new[]{new Device{Page=1,Usage=2,Flags=Remove},new Device{Page=1,Usage=6,Flags=Remove}};RegisterRawInputDevices(devices,2,(uint)Marshal.SizeOf<Device>());Marshal.FreeHGlobal(buffer);buffer=IntPtr.Zero;Clear();}
}
