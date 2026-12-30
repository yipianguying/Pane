// 截图的演示数据（设计负责人，2026-11-27）：设计预览（PANE_DESIGN_OPEN=screenshot）用的假冻结画面，不截用户真实的屏幕。
// 画面来自原型 prototype/screenshot.html?s=screen 渲染出的 PNG（截图脚本生成，PANE_DESIGN_SCREEN=png 路径，旁边同名 .json 是窗口和控件的矩形）；
// 没给就画一张渐变底加两块灰窗口。每块真实显示器一张，按显示器物理尺寸缩放。
using Pane.Contracts;
using System.Runtime.InteropServices;
using System.Text.Json;
using Windows.Graphics.Imaging;

namespace Pane.DesignData;

sealed class ScreenshotSample : IScreenshotFrame
{
    readonly List<ScreenshotMonitor> monitors;
    readonly List<(ScreenRect Window, List<ScreenRect> Controls)> windows = [];
    public IReadOnlyList<ScreenshotMonitor> Monitors => monitors;
    /// <summary>主显示器上两块示意窗口（群公告、记事本）的矩形，设计预览摆选区和标注用。</summary>
    public ScreenRect Notice { get; private set; }
    public ScreenRect Notes { get; private set; }
    /// <summary>主显示器上，原型 PNG 的 1 个像素对应多少物理像素。</summary>
    public double Factor { get; private set; } = 1;

    ScreenshotSample(List<ScreenshotMonitor> monitors) => this.monitors = monitors;

    public static async Task<IScreenshotFrame> CreateAsync(string? png, CancellationToken token)
    {
        var screens = Screens();
        int pw = 2560, ph = 1440;
        byte[]? source = null;
        JsonElement? layout = null;
        if (png is { Length: > 0 } && File.Exists(png))
        {
            using var stream = File.OpenRead(png).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            pw = (int)decoder.PixelWidth; ph = (int)decoder.PixelHeight;
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            source = data.DetachPixelData();
            var json = Path.ChangeExtension(png, ".json");
            if (File.Exists(json)) layout = JsonDocument.Parse(await File.ReadAllTextAsync(json, token)).RootElement.Clone();
        }
        token.ThrowIfCancellationRequested();
        var monitors = new List<ScreenshotMonitor>();
        foreach (var (rect, scale, primary) in screens)
        {
            var pixels = new byte[rect.Width * rect.Height * 4];
            for (int y = 0; y < rect.Height; y++)
            {
                int sy = Math.Min(ph - 1, (int)((long)y * ph / rect.Height));
                for (int x = 0; x < rect.Width; x++)
                {
                    int o = (y * rect.Width + x) * 4;
                    if (source != null)
                    {
                        int sx = Math.Min(pw - 1, (int)((long)x * pw / rect.Width)), s = (sy * pw + sx) * 4;
                        pixels[o] = source[s]; pixels[o + 1] = source[s + 1]; pixels[o + 2] = source[s + 2];
                    }
                    else
                    {
                        double t = (double)y / rect.Height;
                        pixels[o] = (byte)(150 - 60 * t); pixels[o + 1] = (byte)(90 + 30 * t); pixels[o + 2] = (byte)(70 + 140 * t);
                    }
                    pixels[o + 3] = 255;
                }
            }
            monitors.Add(new ScreenshotMonitor(new ScreenshotImage(rect.Width, rect.Height, pixels), rect, scale, primary));
        }
        var sample = new ScreenshotSample(monitors);
        var main = monitors.FirstOrDefault(m => m.Primary) ?? monitors[0];
        double f = (double)main.Bounds.Width / pw, fy = (double)main.Bounds.Height / ph;
        sample.Factor = f;
        ScreenRect Map(int x, int y, int w, int h) => new(main.Bounds.X + (int)Math.Round(x * f), main.Bounds.Y + (int)Math.Round(y * fy), (int)Math.Round(w * f), (int)Math.Round(h * fy));
        if (layout is { } l)
        {
            // --dump-dom 的视口比截图窄一点；窗口按页面中线摆，横向补上一半差值
            int shift = (pw - l.GetProperty("width").GetInt32()) / 2;
            foreach (var w in l.GetProperty("windows").EnumerateArray())
            {
                ScreenRect R(JsonElement e) => Map(e.GetProperty("x").GetInt32() + shift, e.GetProperty("y").GetInt32(), e.GetProperty("w").GetInt32(), e.GetProperty("h").GetInt32());
                sample.windows.Add((R(w), w.GetProperty("controls").EnumerateArray().Select(R).ToList()));
            }
        }
        else
        {
            sample.windows.Add((Map(1676, 440, 600, 372), [Map(1676, 504, 600, 308)]));
            sample.windows.Add((Map(340, 220, 1280, 924), [Map(340, 220, 1280, 64), Map(340, 284, 1280, 860)]));
            if (source == null) DrawWindows(main, sample.windows);
        }
        // 顺序：Z 序从上到下（记事本在上）
        sample.Notes = sample.windows[0].Window;
        sample.Notice = sample.windows[^1].Window;
        return sample;
    }

    static void DrawWindows(ScreenshotMonitor m, List<(ScreenRect Window, List<ScreenRect> Controls)> list)
    {
        foreach (var (w, controls) in Enumerable.Reverse(list))
        {
            Fill(m, w, 0xF3, 0xF2, 0xF1);
            if (controls.Count > 1) Fill(m, controls[0], 0xF4, 0xF0, 0xEE);
        }
    }

    static void Fill(ScreenshotMonitor m, ScreenRect r, byte b, byte g, byte red)
    {
        var img = m.Image;
        for (int y = Math.Max(0, r.Y - m.Bounds.Y); y < Math.Min(img.Height, r.Bottom - m.Bounds.Y); y++)
            for (int x = Math.Max(0, r.X - m.Bounds.X); x < Math.Min(img.Width, r.Right - m.Bounds.X); x++)
            {
                int o = (y * img.Width + x) * 4;
                img.Pixels[o] = b; img.Pixels[o + 1] = g; img.Pixels[o + 2] = red;
            }
    }

    public IReadOnlyList<ScreenshotElement> WindowsAt(int x, int y)
    {
        foreach (var (w, _) in windows)
            if (w.Contains(x, y)) return [new ScreenshotElement(w, ScreenshotElementKind.Window, null)];
        return [];
    }

    public async Task<IReadOnlyList<ScreenshotElement>> ElementsAtAsync(int x, int y, CancellationToken cancellationToken)
    {
        await Task.Delay(30, cancellationToken);   // 像真的一样晚一点细化到控件
        foreach (var (w, controls) in windows)
            if (w.Contains(x, y))
                return [.. controls.Where(c => c.Contains(x, y)).Reverse().Select(c => new ScreenshotElement(c, ScreenshotElementKind.Control, null)), new ScreenshotElement(w, ScreenshotElementKind.Window, null)];
        return [];
    }

    public void Dispose() { monitors.Clear(); windows.Clear(); }

    // ---------- 真实显示器的位置和缩放 ----------

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    delegate bool MonitorProc(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    static List<(ScreenRect Rect, double Scale, bool Primary)> Screens()
    {
        var list = new List<(ScreenRect, double, bool)>();
        EnumDisplayMonitors(0, 0, (m, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(m, ref info)) return true;
            double scale = GetDpiForMonitor(m, 0, out var dx, out _) == 0 ? dx / 96.0 : 1;
            var r = info.Monitor;
            list.Add((new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), scale, (info.Flags & 1) != 0));
            return true;
        }, 0);
        return list;
    }
}
