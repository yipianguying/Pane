using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Pane.Contracts;
using Windows.Graphics;

namespace Pane.Hosting;

public sealed class ScreenshotWindow : IPinWindowHost
{
    internal const string OverlayClassPrefix="PaneScreenshotOverlay";
    readonly string className;
    readonly Native.Proc proc;
    readonly bool pin;
    nint hwnd,child;
    bool closed;
    Microsoft.UI.Xaml.Hosting.DesktopWindowXamlSource? island;
    internal event Action? Closed;
    public event Action<bool>? ActiveChanged;
    internal nint Handle=>hwnd;
    internal ScreenshotWindow(ScreenRect bounds,bool pin)
    {
        this.pin=pin;
        className=(pin?"PaneScreenshotPin":OverlayClassPrefix)+Guid.NewGuid().ToString("N");
        proc=WindowProc;
        var wc=new Native.WndClass {size=(uint)Marshal.SizeOf<Native.WndClass>(),proc=proc,
            name=className,instance=Native.GetModuleHandleW(null),style=pin?0x20000u:0}; // CS_DROPSHADOW
        if(Native.RegisterClassExW(ref wc)==0) throw new Win32Exception();
        try
        {
            // WS_EX_TOOLWINDOW、WS_EX_TOPMOST，保留激活与键盘焦点。
            hwnd=Native.CreateWindowExW(pin?0x80088u:0x88u,className,"Pane",0x80000000,bounds.X,bounds.Y,
                bounds.Width,bounds.Height,0,0,wc.instance,0);
            if(hwnd==0) throw new Win32Exception();
            int noTransition=1,noRound=1;
            Native.DwmSetWindowAttribute(hwnd,3,ref noTransition,4);
            if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
                Native.DwmSetWindowAttribute(hwnd,33,ref noRound,4);
            if(pin) SetOpacity(1);
            island=new();
            island.Initialize(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd));
            island.SiteBridge.MoveAndResize(new RectInt32(0,0,bounds.Width,bounds.Height));
            child=Microsoft.UI.Win32Interop.GetWindowFromWindowId(island.SiteBridge.WindowId);
            island.SiteBridge.Show();
        }
        catch { Close(); throw; }
    }
    nint WindowProc(nint window,uint message,nuint w,nint l)
    {
        if(message==0x10) { Close(); return 0; }
        if(message==5 && island!=null)
            island.SiteBridge.MoveAndResize(new RectInt32(0,0,(int)l&0xffff,((int)l>>16)&0xffff));
        if(message==0x2e4 && pin && Native.GetWindowRect(window,out var current)) // WM_GETDPISCALEDSIZE
        {
            // 贴图缩放以原图物理像素为单位；让系统按当前像素尺寸计算跨屏建议位置。
            Marshal.WriteInt32(l,current.Right-current.Left);
            Marshal.WriteInt32(l,4,current.Bottom-current.Top);
            return 1;
        }
        // 贴图位置由指针拖动决定，内容岛自行处理 DPI 通知。
        if(message==0x2e0 && pin) return 0;
        if(message==6 && pin)
        {
            bool active=(w&0xffff)!=0;
            if(active && child!=0) Native.SetFocus(child);
            ActiveChanged?.Invoke(active);
        }
        if(message==7 && child!=0) Native.SetFocus(child);
        return Native.DefWindowProcW(window,message,w,l);
    }
    internal void SetContent(UIElement view) => island!.Content=view;
    internal void Show(bool focus)
    {
        Native.ShowWindow(hwnd,focus?5:4);
        if(focus)
        {
            Native.SetForegroundWindow(hwnd);
            Native.SetFocus(child);
            if(island!.Content is FrameworkElement root) root.Focus(FocusState.Programmatic);
        }
    }
    public void Close()
    {
        if(closed) return;
        closed=true;
        child=0;
        var source=island;
        island=null;
        if(source!=null) { source.Content=null; source.Dispose(); }
        if(hwnd!=0) { Native.DestroyWindow(hwnd); hwnd=0; }
        Native.UnregisterClassW(className,Native.GetModuleHandleW(null));
        var onClosed=Closed;
        Closed=null;
        ActiveChanged=null;
        onClosed?.Invoke();
    }
    public void Resize(int width,int height)
    {
        if(pin && width>0 && height>0) Native.SetWindowPos(hwnd,-1,0,0,width,height,0x12);
    }
    public void MoveTo(int x,int y)
    {
        if(pin && !closed) Native.SetWindowPos(hwnd,0,x,y,0,0,0x15);
    }
    public void SetVisible(bool visible)
    {
        if(pin && !closed) Native.ShowWindow(hwnd,visible ? 4 : 0);
    }
    public void SetClickThrough(bool on)
    {
        if(pin && !closed) SetMouseTransparent(hwnd,on);
    }
    // 分层顶级窗口的透明命中测试覆盖整个子树，修改样式不重置分层窗口的 alpha。
    internal static void SetMouseTransparent(nint window,bool on)
    {
        if(on)
        {
            var capture=GetCapture();
            if(capture==window || Native.IsChild(window,capture)) ReleaseCapture();
        }
        int style=GetWindowLongW(window,-20);
        SetWindowLongW(window,-20,on ? style | 0x20 : style & ~0x20);
    }
    public void SetOpacity(double opacity)
    {
        if(!pin || closed) return;
        if(double.IsNaN(opacity)) throw new ArgumentOutOfRangeException(nameof(opacity));
        byte alpha=(byte)Math.Round(Math.Clamp(opacity,0.2,1)*255);
        if(!SetLayeredWindowAttributes(hwnd,0,alpha,2)) throw new Win32Exception();
    }
    [DllImport("user32",SetLastError=true)] static extern bool SetLayeredWindowAttributes(nint window,uint key,byte alpha,uint flags);
    [DllImport("user32")] static extern bool ReleaseCapture();
    [DllImport("user32")] static extern nint GetCapture();
    [DllImport("user32")] static extern int GetWindowLongW(nint window,int index);
    [DllImport("user32")] static extern int SetWindowLongW(nint window,int index,int value);
}
