using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Pane.Contracts;
using Pane.Hosting;
using Pane.Services;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.System;

namespace Pane;

public sealed partial class App
{
    ScreenshotService? screenshot;
    public IScreenshotService? Screenshot=>screenshot;
    public Func<IScreenshotFrame,ScreenshotMonitor,UIElement>? CreateScreenshotView { get; set; }
    readonly List<ScreenshotWindow> screenshotWindows=[];
    readonly Dictionary<ScreenshotWindow,Action> screenshotCleanup=[];
    readonly HashSet<ScreenshotWindow> pins=[];
    IScreenshotFrame? screenshotFrame;
    CancellationTokenSource? screenshotSession;
    Task<IScreenshotFrame>? freezing;
    bool closingScreenshot;
    [System.Runtime.InteropServices.DllImport("dwmapi")] static extern int DwmFlush();
    partial void OnFrameFrozen();

    sealed class ScreenshotModule(App app):Capability(app,ModuleIds.Screenshot,ModuleCategory.System,"scissors")
    {
        public override Task StartAsync(CancellationToken token)
        {
            var service=new ScreenshotService(App.Store.DirectoryPath,!App.demo,store:App.Store) {
                DuplicateLocalKey=key=>Settings.HotkeyPolicy.DuplicateLocalKey(App.Store.Current,key) };
            service.SetRecording(App.recordingHotkey);
            try { service.Apply(Settings.HotkeyPolicy.Screenshot(App.Store.Current)); }
            catch { service.Dispose(); throw; }
            service.Requested+=App.OnScreenshot;
            service.RecordRequested+=App.OnRecordRequested;
            service.ExtractRequested+=App.OnExtractRequested;
            service.DelayRequested+=App.OnDelayRequested;
            service.Countdown+=App.OnScreenshotCountdown;
            service.PinRequested+=App.OnPinRequested;
            service.PinInCapture+=App.OnPinInCapture;
            service.PinsToggleRequested+=App.OnPinsToggleRequested;
            service.PinRestoreRequested+=App.OnPinRestoreRequested;
            service.PinPassThroughOffRequested+=App.OnPinPassThroughOffRequested;
            App.screenshot=service;
            Services.Launcher.CommandSource.RecordingAvailable=App.CanRecord;
            return Task.CompletedTask;
        }
        public override async Task StopAsync(CancellationToken token)
        {
            if(App.screenshot is {} service)
            {
                var pending=App.freezing;
                service.CancelDelayed();
                service.Requested-=App.OnScreenshot;
                service.RecordRequested-=App.OnRecordRequested;
                service.ExtractRequested-=App.OnExtractRequested;
                service.DelayRequested-=App.OnDelayRequested;
                Services.Launcher.CommandSource.RecordingAvailable=false;
                service.Countdown-=App.OnScreenshotCountdown;
                service.PinRequested-=App.OnPinRequested;
                service.PinInCapture-=App.OnPinInCapture;
                service.PinsToggleRequested-=App.OnPinsToggleRequested;
                service.PinRestoreRequested-=App.OnPinRestoreRequested;
                service.PinPassThroughOffRequested-=App.OnPinPassThroughOffRequested;
                App.CloseScreenshot();
                foreach(var pin in App.pins.ToArray()) pin.Close();
                App.ForgetScreenshotState();
                service.Dispose();
                App.screenshot=null;
                if(pending!=null)
                    try { (await pending).Dispose(); } catch(OperationCanceledException) { }
            }
        }
    }
    void OnPinRequested(object? sender, EventArgs args) => PinFromClipboard();
    void OnPinInCapture(object? sender, EventArgs args) => PinFromCapture();
    async void OnScreenshot(object? sender,ScreenshotSource source)
    {
        if(closing || sender is not ScreenshotService service || service.CaptureActive) return;
        using var session=CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
        screenshotSession=session;
        service.OverlayActive=true;
        try
        {
            string? origin=source switch {
                ScreenshotSource.Launcher=>"launcher", ScreenshotSource.SuperPanel=>"super",
                ScreenshotSource.Tray=>"tray", _=>null };
            if(origin!=null)
            {
                if(panels.TryGetValue(origin,out var panel)) panel.HideImmediately();
                System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(DwmFlush());
            }
            RefreshShortcutSuspension();
            gestureService?.SetRecognitionEnabled(false);
            ApplySuperSettings();
            folderJump?.Apply(Store.Current.FolderJump with {Enabled=false});
            // 设计预览（只在演示模式）：用假屏幕代替真实冻结，见 App.ScreenshotDesign.cs
            var pending=DesignFreeze?.Invoke(session.Token)??service.FreezeAsync(session.Token);
            freezing=pending;
            IScreenshotFrame frame;
            try { frame=await pending; }
            finally { if(freezing==pending) freezing=null; }
            if(session.IsCancellationRequested) { frame.Dispose(); return; }
            screenshotFrame=frame;
            OnFrameFrozen();
            Native.GetCursorPos(out var point);
            ScreenshotWindow? focus=null;
            foreach(var monitor in frame.Monitors)
            {
                var bitmapSource=new SoftwareBitmapSource();
                try
                {
                    using var software=CreateSoftwareBitmap(monitor.Image);
                    await bitmapSource.SetBitmapAsync(software);
                }
                catch { bitmapSource.Dispose(); throw; }
                if(session.IsCancellationRequested) { bitmapSource.Dispose(); return; }
                var host=new ScreenshotWindow(monitor.Bounds,false);
                var root=new Grid {IsTabStop=true};
                var background=new Image {Source=bitmapSource,Stretch=Stretch.Fill};
                root.Children.Add(background);
                if(CreateScreenshotView?.Invoke(frame,monitor) is {} controls) root.Children.Add(controls);
                KeyEventHandler keyHandler=(_,e)=>{
                    if(e.Key==VirtualKey.Escape) {e.Handled=true;CloseScreenshot();}
                };
                root.AddHandler(UIElement.KeyDownEvent,keyHandler,false);
                screenshotWindows.Add(host);
                screenshotCleanup[host]=()=>{
                    background.Source=null;
                    bitmapSource.Dispose();
                    root.RemoveHandler(UIElement.KeyDownEvent,keyHandler);
                    root.Children.Clear();
                };
                host.SetContent(root);
                host.Closed+=()=>{DetachScreenshotHost(host);screenshotWindows.Remove(host);CloseScreenshot();};
                if(monitor.Bounds.Contains(point.X,point.Y)) focus=host;
            }
            foreach(var host in screenshotWindows) if(host!=focus) host.Show(false);
            (focus??screenshotWindows[0]).Show(!demo);   // 演示模式不抢前台（截图核对时不打扰正在用的电脑）
            // 取消源随窗口存活；等待关闭或能力停用。
            await Task.Delay(Timeout.Infinite,session.Token);
        }
        catch(OperationCanceledException) when(session.IsCancellationRequested) { }
        catch(Exception error) { ReportFailure(Pane.Localization.Strings.Screenshot_Title,error); }   // 提示写「截图失败：原因」
        finally { if(screenshotSession==session) CloseScreenshot(); }
    }

    // 直接写入 SoftwareBitmap 原生缓冲，避免 Pixels.AsBuffer() 产生包裹托管大数组的 WinRT CCW 延迟释放。
    internal static unsafe SoftwareBitmap CreateSoftwareBitmap(ScreenshotImage image) => CreateSoftwareBitmap(image.Width,image.Height,image.Pixels);

    internal static unsafe SoftwareBitmap CreateSoftwareBitmap(int width,int height,byte[] pixels,BitmapAlphaMode alphaMode=BitmapAlphaMode.Ignore)
    {
        var software=new SoftwareBitmap(BitmapPixelFormat.Bgra8,width,height,alphaMode);
        try
        {
            using var buffer=software.LockBuffer(BitmapBufferAccessMode.Write);
            using var reference=buffer.CreateReference();
            var plane=buffer.GetPlaneDescription(0);
            var iid=new Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");
            nint unknown=((WinRT.IWinRTObject)reference).NativeObject.ThisPtr;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown,in iid,out nint access));
            try
            {
                byte* dest=null;
                uint capacity=0;
                var getBuffer=(delegate* unmanaged[Stdcall]<nint,byte**,uint*,int>)(*(nint**)access)[3];
                Marshal.ThrowExceptionForHR(getBuffer(access,&dest,&capacity));
                int rowBytes=checked(width*4);
                long needed=(long)plane.StartIndex+(long)(height-1)*plane.Stride+rowBytes;
                if(dest==null || needed>capacity) throw new InvalidOperationException("位图缓冲区大小不足");
                fixed(byte* src=pixels)
                {
                    if(plane.StartIndex==0 && plane.Stride==rowBytes)
                        Buffer.MemoryCopy(src,dest,capacity,(long)rowBytes*height);
                    else
                        for(int y=0;y<height;y++)
                            Buffer.MemoryCopy(src+(long)y*rowBytes,dest+plane.StartIndex+(long)y*plane.Stride,rowBytes,rowBytes);
                }
            }
            finally { Marshal.Release(access); }
            return software;
        }
        catch { software.Dispose(); throw; }
    }

    void DetachScreenshotHost(ScreenshotWindow host)
    {
        if(screenshotCleanup.Remove(host,out var cleanup)) cleanup();
    }

    public void CloseScreenshot()
    {
        if(closingScreenshot || screenshotSession==null) return;
        closingScreenshot=true;
        try
        {
            screenshotSession.Cancel();
            screenshotSession=null;
            if(screenshotUi is { } ui)
            {
                screenshotUi=null;
                ui.Release();
            }
            foreach(var host in screenshotWindows.ToArray())
            {
                DetachScreenshotHost(host);
                host.Close();
            }
            screenshotWindows.Clear();
            foreach(var cleanup in screenshotCleanup.Values.ToArray()) cleanup();
            screenshotCleanup.Clear();
            screenshotFrame?.Dispose();
            screenshotFrame=null;
            if(screenshot!=null) screenshot.OverlayActive=false;
            if(closing) return;
            ScheduleIdleCleanup(compactLoh:true);
            RefreshShortcutSuspension();
            gestureService?.SetRecognitionEnabled(gestureModule);
            ApplySuperSettings();
            folderJump?.Apply(Store.Current.FolderJump);
        }
        finally { closingScreenshot=false; }
    }
    public ScreenshotWindow OpenScreenshotPin(ScreenRect bounds,Func<ScreenshotWindow,UIElement> createView)
    {
        if(screenshot==null) throw new InvalidOperationException("截图能力已停用");
        var host=new ScreenshotWindow(bounds,true);
        try
        {
            host.SetContent(createView(host));
            host.Closed+=()=>pins.Remove(host);
            pins.Add(host);
            host.Show(false);
            return host;
        }
        catch { host.Close(); throw; }
    }
}
