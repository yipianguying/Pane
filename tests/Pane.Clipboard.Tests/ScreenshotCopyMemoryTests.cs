using System.Diagnostics;
using Pane.Contracts;
using Pane.Services.Clipboard;
using Pane.Settings;

static partial class Program
{
    // 在匿名隔离窗口站内连续 30 次执行真实截图复制链路：
    // 1920x1040 PNG 写入系统剪贴板（PNG + CF_DIBV5 + CF_DIB）→ 监听读出（PaneClipImageAlloc）→ 历史入库保存原图与缩略图（PaneClipSaveImage）。
    static void ScreenshotCopyMemory30Cases()
    {
        string root = TestRoot();
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("TMP", root);
        Environment.SetEnvironmentVariable("TEMP", root);
        Environment.SetEnvironmentVariable("PANE_DATA_DIR", root);

        var store = new SettingsStore(Path.Combine(root, "data"), Defaults());
        store.Save(store.Current with { Clipboard = store.Current.Clipboard with { RecordImages = true, Dedupe = true, Limit = 500 } });
        var source = new FakeSource();
        var platform = new WindowsClipboardCapture(store);
        var images = new WindowsClipboardImages();
        using var history = new ClipboardHistory(store, source, new FakeWriter(), images);
        history.Ready.GetAwaiter().GetResult();

        using var proc = Process.GetCurrentProcess();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        proc.Refresh();
        double startPrivate = proc.PrivateMemorySize64 / 1048576.0;
        double peakPrivate = startPrivate;

        string shotsDir = Path.Combine(root, "shots");
        Directory.CreateDirectory(shotsDir);

        for (int i = 1; i <= 30; i++)
        {
            string shotPath = Path.Combine(shotsDir, $"shot-{i:D2}.png");
            File.WriteAllBytes(shotPath, Png(1920, 1040, i));
            Check(NativeClip.PaneClipWrite(null, shotPath, null, 0, ClipboardWriteMode.Screenshot) == 1, $"写入隔离剪贴板 #{i}");

            ClipboardContent captured;
            Check(platform.Open(), $"打开隔离剪贴板 #{i}");
            try { captured = platform.Read(platform.Metadata()); }
            finally { platform.Close(); }

            Check(captured.Screenshot && captured.Png is { Length: > 0 }, $"读出截图 PNG #{i}");
            source.Emit(captured);
            File.Delete(shotPath);

            proc.Refresh();
            double cur = proc.PrivateMemorySize64 / 1048576.0;
            if (cur > peakPrivate) peakPrivate = cur;
        }

        // 清空独立剪贴板后再测进程空闲内存。
        Check(platform.Open(), "打开隔离剪贴板清空");
        try { Check(EmptyClipboard(), "清空隔离剪贴板"); }
        finally { platform.Close(); }

        Check(history.Snapshot().Count(e => e.Kind == ClipKind.Image) == 30, "30 张不同截图全部入库");
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        proc.Refresh();
        double endPrivate = proc.PrivateMemorySize64 / 1048576.0;
        double delta = endPrivate - startPrivate;
        Console.WriteLine($"screenshot-copy-30: startPrivate={startPrivate:F2}MiB; peakPrivate={peakPrivate:F2}MiB; endPrivate={endPrivate:F2}MiB; delta={delta:F2}MiB; managed={GC.GetTotalMemory(false) / 1048576.0:F2}MiB");
        Check(delta < 40.0, $"30 次隔离剪贴板截图复制后私有提交增量过大: +{delta:F2} MiB");
    }
}
