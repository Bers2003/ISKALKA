using Avalonia.Controls;
using System.Runtime.InteropServices;

namespace Iskalka;

internal static class WindowChrome
{
    private const int GwlStyle=-16;
    private const int WsMinimizeBox=0x00020000, WsMaximizeBox=0x00010000;
    private const uint FrameChanged=0x0020, NoSize=0x0001, NoMove=0x0002, NoZOrder=0x0004, NoActivate=0x0010;
    [DllImport("user32.dll",EntryPoint="GetWindowLongW",SetLastError=true)] private static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW",SetLastError=true)] private static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    public static void Configure(Window window,bool secondary=false)
    {
        window.Icon=GraphiteTheme.Icon;
        if(secondary)window.ShowInTaskbar=false;
        // Native system frame remains resizable; secondary windows retain their close box only.
        window.Opened+=(_,_)=>ApplyNative(window,secondary);
    }
    private static void ApplyNative(Window window,bool secondary)
    {
        if(!OperatingSystem.IsWindows())return;
        var handle=window.TryGetPlatformHandle();if(handle==null||handle.Handle==IntPtr.Zero||handle.HandleDescriptor!="HWND")return;
        try
        {
            var hwnd=handle.Handle;int enabled=1;
            if(DwmSetWindowAttribute(hwnd,20,ref enabled,4)!=0)DwmSetWindowAttribute(hwnd,19,ref enabled,4);
            // Windows 11 supports explicit caption and text colors; older systems retain native dark chrome.
            int caption=0x222222,text=0xF3F3F3;
            DwmSetWindowAttribute(hwnd,35,ref caption,4);DwmSetWindowAttribute(hwnd,36,ref text,4);
            if(secondary)
            {
                int style=GetWindowLong(hwnd,GwlStyle);int updated=style&~(WsMinimizeBox|WsMaximizeBox);
                if(updated!=style){SetWindowLong(hwnd,GwlStyle,updated);SetWindowPos(hwnd,IntPtr.Zero,0,0,0,0,NoSize|NoMove|NoZOrder|NoActivate|FrameChanged);}
            }
        }
        catch(Exception e){CrashLog.Write(e);}
    }
}
