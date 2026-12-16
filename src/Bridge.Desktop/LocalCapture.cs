using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.IO;
using Bridge.Core;

namespace Bridge.Desktop;
// Local user-initiated primary monitor or explicitly selected virtual desktop screenshot. Never called by MCP/network.
internal static class LocalCapture
{
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int width,int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint op);
    public static BitmapSource Capture(bool allMonitors)
    {
        // SM_X/Y/CX/CYVIRTUALSCREEN can have negative origins. Capture dimensions are
        // bounded before allocating GDI objects. Physical mixed-DPI validation is pending.
        var bounds = allMonitors
            ? new CaptureBounds(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79))
            : new CaptureBounds(0,0,GetSystemMetrics(0),GetSystemMetrics(1));
        if(!bounds.IsValid) throw new InvalidOperationException("Unsupported screen size");
        int width=bounds.Width,height=bounds.Height;
        IntPtr screen=GetDC(IntPtr.Zero),mem=IntPtr.Zero,bmp=IntPtr.Zero,old=IntPtr.Zero;
        if(screen==IntPtr.Zero) throw new InvalidOperationException("Screen unavailable");
        try {
            mem=CreateCompatibleDC(screen); if(mem==IntPtr.Zero) throw new InvalidOperationException("DC unavailable");
            bmp=CreateCompatibleBitmap(screen,width,height);if(bmp==IntPtr.Zero) throw new InvalidOperationException("Bitmap unavailable");
            old=SelectObject(mem,bmp);if(old==IntPtr.Zero||old==new IntPtr(-1)) throw new InvalidOperationException("Selection failed");
            if(!BitBlt(mem,0,0,width,height,screen,bounds.X,bounds.Y,0x00CC0020)) throw new InvalidOperationException("Capture failed");
            var image=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            // Copy to managed memory before releasing the GDI object.
            var copy=new WriteableBitmap(image);copy.Freeze();return copy;
        } finally {
            if(old!=IntPtr.Zero&&old!=new IntPtr(-1)) SelectObject(mem,old);
            if(bmp!=IntPtr.Zero) DeleteObject(bmp);
            if(mem!=IntPtr.Zero) DeleteDC(mem);
            ReleaseDC(IntPtr.Zero,screen);
        }
    }
    public static void SavePng(BitmapSource image,string path)
    {
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(image));
        using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);enc.Save(stream);
    }
}
