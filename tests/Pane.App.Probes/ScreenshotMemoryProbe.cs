using Pane.Contracts;
using Pane.Services.Clipboard;
using Pane.Views.Screenshot;

namespace Pane.Views.Screenshot
{
    sealed partial class ScreenshotSession
    {
        internal void FinishForMemoryProbe(Func<ScreenshotImage, double, Task> action) => Finish(action);
    }
}

namespace Pane
{
    public sealed partial class App
    {
        int screenshotMemorySeq;
        readonly List<(int Seq, string Kind, WeakReference Ref)> screenshotMemoryTracked = [];

        bool ScreenshotMemoryCommand()
        {
            if (Take("screenshot-memory-shot", out var mode)) { _ = RunScreenshotMemoryShot(mode); return true; }
            if (Take("screenshot-memory-status", out _)) { File.WriteAllText(output + ".screenshot-memory-status-result", FormatScreenshotMemory("status")); return true; }
            if (Take("screenshot-memory-gc", out var opt)) { _ = RunScreenshotMemoryGc(opt); return true; }
            if (Take("screenshot-memory-expire", out _)) { ExpireScreenshotMemoryMemo(); Ack("screenshot-memory-expired"); return true; }
            if (Take("screenshot-memory-clear", out _)) { screenshotMemoryTracked.Clear(); screenshotMemorySeq = 0; Ack("screenshot-memory-cleared"); return true; }
            if (Take("screenshot-post-edits", out _)) { _ = RunPostScreenshotEdits(); return true; }
            return false;
        }

        void ExpireScreenshotMemoryMemo()
        {
            lastCaptureTimer?.Stop();
            lastCapture = null;
            ForgetClosedPins();
            ScheduleIdleCleanup(compactLoh: true);
        }

        string FormatScreenshotMemory(string stage)
        {
            var gc = GC.GetGCMemoryInfo();
            var groups = screenshotMemoryTracked.GroupBy(r => r.Kind).Select(g =>
            {
                var alive = g.Where(r => r.Ref.IsAlive).Select(r => r.Seq).ToList();
                string ids = alive.Count > 0 ? $"[{string.Join(",", alive)}]" : "";
                return $"{g.Key}={alive.Count}/{g.Count()}{ids}";
            });
            return $"{stage}:managed={GC.GetTotalMemory(false)};gcCommitted={gc.TotalCommittedBytes};heap={gc.HeapSizeBytes};gen2={GC.CollectionCount(2)};{string.Join(";", groups)}";
        }

        async Task RunScreenshotMemoryGc(string opt)
        {
            var before = FormatScreenshotMemory("before");
            GC.Collect(2, GCCollectionMode.Forced, true);
            await Task.Delay(500);
            GC.Collect(2, GCCollectionMode.Forced, true);
            await Task.Delay(500);
            var after = FormatScreenshotMemory("after");
            if (opt != "keep") screenshotMemoryTracked.Clear();
            File.WriteAllText(output + ".screenshot-memory-gc-result", before + "\n" + after);
        }

        async Task RunPostScreenshotEdits()
        {
            var resultPath = output + ".screenshot-post-edits-result";
            try
            {
                // 先执行一次真实合成截图，收起后不等 10s 空闲清理，立即呼出启动器并执行 80 次输入/退格/IME 延迟测试。
                await RunScreenshotMemoryShotCore("only");
                var panel = panels["launcher"];
                try
                {
                    panel.Show(activate: false);
                    await Task.Delay(250);
                    string editResult = await launcherView!.MeasureEdits();
                    File.WriteAllText(resultPath, editResult);
                }
                finally { panel.Hide(); }
            }
            catch (Exception e) { File.WriteAllText(resultPath, e.ToString()); }
        }

        async Task RunScreenshotMemoryShot(string spec)
        {
            var resultPath = output + ".screenshot-memory-shot-result";
            try
            {
                string msg = await RunScreenshotMemoryShotCore(spec);
                File.WriteAllText(resultPath, msg);
            }
            catch (Exception e) { File.WriteAllText(resultPath, e.ToString()); }
        }

        async Task<string> RunScreenshotMemoryShotCore(string spec)
        {
            var mode = string.IsNullOrWhiteSpace(spec) ? "only" : spec.Trim();
            int seq = ++screenshotMemorySeq;
            int g0 = GC.CollectionCount(2);
            DesignFreeze = ct => DesignData.ScreenshotSample.CreateAsync(null, ct);
            screenshot!.Request(ScreenshotSource.Hotkey);
            for (int i = 0; i < 150 && screenshotUi?.Overlays.Count is not > 0; i++) await Task.Delay(25);
            await Task.Delay(200);
            int g1 = GC.CollectionCount(2);
            var session = screenshotUi ?? throw new InvalidOperationException("No capture session");
            var overlay = session.Overlays.First(o => o.Monitor.Primary);
            var host = screenshotWindows.FirstOrDefault();
            if (host != null) screenshotMemoryTracked.Add((seq, "host", new WeakReference(host)));
            screenshotMemoryTracked.Add((seq, "session", new WeakReference(session)));
            screenshotMemoryTracked.Add((seq, "frame", new WeakReference(session.Frame)));
            screenshotMemoryTracked.Add((seq, "monitor", new WeakReference(overlay.Monitor)));
            screenshotMemoryTracked.Add((seq, "pixels", new WeakReference(overlay.Monitor.Image.Pixels)));
            screenshotMemoryTracked.Add((seq, "overlay", new WeakReference(overlay)));

            if (mode == "esc")
            {
                session.Close();
                for (int i = 0; i < 100 && (screenshotUi != null || screenshotWindows.Count > 0); i++) await Task.Delay(20);
                int g3 = GC.CollectionCount(2);
                return $"ok seq={seq} mode=esc gen2={g0}->{g1}->{g3}";
            }

            var bounds = overlay.Bounds;
            int w = Math.Min(1920, bounds.Width), h = Math.Min(1040, bounds.Height);
            if (mode == "marks" && seq == 2)
            {
                // 验证 Ctrl+Z 恢复上次截图的补丁渲染、选区与标注保留，并在同一轮中纳入内存回收统计。
                if (!session.RestoreLast() || !session.Restored || session.Marks.Count != 3 || session.Selection is null)
                    throw new InvalidOperationException("RestoreLast (Ctrl+Z) failed in marks probe");
            }
            else
            {
                session.SetSelection(overlay, new(bounds.X, bounds.Y, w, h));

                if (mode == "marks")
                {
                    session.Marks.Add(new ScreenMark { Kind = MarkTool.Rect, X1 = bounds.X + 40, Y1 = bounds.Y + 40, X2 = bounds.X + 400, Y2 = bounds.Y + 260, Color = 0, Level = 1, Scale = overlay.Monitor.Scale });
                    session.Marks.Add(new ScreenMark { Kind = MarkTool.Arrow, X1 = bounds.X + 500, Y1 = bounds.Y + 80, X2 = bounds.X + 700, Y2 = bounds.Y + 220, Color = 0, Level = 1, Scale = overlay.Monitor.Scale });
                    session.Marks.Add(new ScreenMark { Kind = MarkTool.Mosaic, X1 = bounds.X + 100, Y1 = bounds.Y + 300, X2 = bounds.X + 500, Y2 = bounds.Y + 500, Color = 0, Level = 1, Scale = overlay.Monitor.Scale });
                    overlay.RenderMosaic();
                    session.Notify();
                }
            }

            await Task.Delay(200);
            int g2 = GC.CollectionCount(2);

            if (mode == "pin")
            {
                var pinDone = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                session.FinishForMemoryProbe(async (image, _) =>
                {
                    try
                    {
                        screenshotMemoryTracked.Add((seq, "result", new WeakReference(image.Pixels)));
                        if (LastCapture != null) screenshotMemoryTracked.Add((seq, "memo", new WeakReference(LastCapture.Pixels)));
                        var pin = PinScreenshot(image, new(bounds.X, bounds.Y, image.Width, image.Height))
                            ?? throw new InvalidOperationException("pin failed");
                        screenshotMemoryTracked.Add((seq, "pin", new WeakReference(pin)));
                        await Task.Delay(120);
                        pin.Close();
                        await Task.Delay(120);
                        if (seq == 1)
                        {
                            // 验证 10 分钟恢复期内贴图恢复可用，再关闭。
                            RestorePins();
                            await Task.Delay(120);
                            if (PinCount != 1 || pinTargets[0] is not ScreenshotPinView restored)
                                throw new InvalidOperationException("pin restore failed");
                            screenshotMemoryTracked.Add((seq, "pin", new WeakReference(restored)));
                            restored.Close();
                            await Task.Delay(120);
                        }
                        int g3 = GC.CollectionCount(2);
                        pinDone.TrySetResult($"ok seq={seq} {image.Width}x{image.Height} mode=pin gen2={g0}->{g1}->{g2}->{g3}");
                    }
                    catch (Exception e) { pinDone.TrySetResult(e.ToString()); }
                });
                return await pinDone.Task.WaitAsync(TimeSpan.FromSeconds(20));
            }

            var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            session.FinishForMemoryProbe(async (image, _) =>
            {
                try
                {
                    screenshotMemoryTracked.Add((seq, "result", new WeakReference(image.Pixels)));
                    if (LastCapture != null) screenshotMemoryTracked.Add((seq, "memo", new WeakReference(LastCapture.Pixels)));
                    // 校验有标注与无标注时 memo 是否按预期隔离/复用。
                    if (mode == "marks" && LastCapture != null && ReferenceEquals(image.Pixels, LastCapture.Pixels))
                        throw new InvalidOperationException("Annotated result incorrectly shared with LastCapture memo");
                    if (mode != "marks" && LastCapture != null && !ReferenceEquals(image.Pixels, LastCapture.Pixels))
                        throw new InvalidOperationException("Unannotated result did not reuse immutable pixels with LastCapture memo");
                    if (mode == "marks" && seq <= 2 && LastCapture != null)
                    {
                        int redPixels = 0, mosaicChanged = 0;
                        for (int py = 35; py <= 45 && py < image.Height; py++)
                            for (int px = 40; px <= 400 && px < image.Width; px++)
                            {
                                int o = (py * image.Width + px) * 4;
                                if (image.Pixels[o + 2] > 180 && image.Pixels[o + 2] > image.Pixels[o] + 80) redPixels++;
                            }
                        for (int py = 320; py <= 480 && py < image.Height; py += 2)
                            for (int px = 120; px <= 480 && px < image.Width; px += 2)
                            {
                                int o = (py * image.Width + px) * 4;
                                if (image.Pixels[o] != LastCapture.Pixels[o] || image.Pixels[o + 1] != LastCapture.Pixels[o + 1] || image.Pixels[o + 2] != LastCapture.Pixels[o + 2])
                                    mosaicChanged++;
                            }
                        if (redPixels < 50) throw new InvalidOperationException($"Mark rendering missing red border pixels (seq={seq}, red={redPixels})");
                        if (mosaicChanged < 100) throw new InvalidOperationException($"Mosaic rendering missing pixel changes (seq={seq}, changed={mosaicChanged})");
                    }

                    string folder = Path.Combine(output + "-data", "shots");
                    string file = await screenshot.SaveAsync(image, folder, CancellationToken.None);
                    if (mode == "store")
                    {
                        await Task.Run(() => new WindowsClipboardImages().Save(File.ReadAllBytes(file), file + ".full.png", file + ".thumb.png"));
                    }
                    else if (mode == "clip")
                    {
                        // 走完整剪贴板历史入库与 Alt+V 面板开关链路，但不覆盖系统剪贴板。
                        var pngBytes = await File.ReadAllBytesAsync(file);
                        // 给每次截图略微不同的尾字节以便测真实新增入库与历史渲染，同时保留去重开关。
                        await Task.Run(() => clipboardService?.Capture(new ClipboardContent(
                            Program: "Pane.exe", Source: "截图", Own: false, Exclude: false,
                            History: null, Cloud: null, Png: pngBytes, Screenshot: true)));
                        if (seq % 5 == 0 || seq == 1)
                        {
                            var clipPanel = panels["clipboard"];
                            clipPanel.Show(activate: false);
                            await Task.Delay(250);
                            clipPanel.Hide();
                            await Task.Delay(350);
                        }
                    }
                    int g3 = GC.CollectionCount(2);
                    done.TrySetResult($"ok seq={seq} {image.Width}x{image.Height} mode={mode} gen2={g0}->{g1}->{g2}->{g3}");
                }
                catch (Exception e) { done.TrySetResult(e.ToString()); }
            });
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
    }
}
