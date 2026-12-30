using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace Pane
{
    public sealed partial class App
    {
        async Task ProbeLauncherEdits()
        {
            var panel = panels["launcher"];
            try
            {
                panel.Show(activate: false);
                await Task.Delay(400);
                string result = await launcherView!.MeasureEdits();
                File.WriteAllText(output + ".launcher-edits-result", result);
            }
            catch (Exception e) { File.WriteAllText(output + ".error", e.ToString()); }
            finally { panel.Hide(); }
        }
    }
}

namespace Pane.Views
{
    public sealed partial class LauncherView
    {
        // 仅演示实例。直接驱动 WinUI TextBox，不向桌面发送按键，不打开搜索结果。
        internal async Task<string> MeasureEdits()
        {
            async Task WaitForQuery(string text)
            {
                for (int i = 0; i < 100; i++)
                {
                    if (Input.Text == text && drawnQuery == text && !waitingForEdit && drawn != null) return;
                    await Task.Delay(20);
                }
                throw new TimeoutException("Launcher results did not settle");
            }

            Input.Text = "fadf";
            await WaitForQuery("fadf");
            var original = sections.Single();
            Input.Text = "fadfx";
            await WaitForQuery("fadfx");
            if (sections.Single() != original || original.Label != ActionLabel("fadfx"))
                throw new InvalidOperationException("Action row was replaced or not updated");

            BeginComposition();
            Input.Text = " ";
            await Task.Delay(120);
            if (drawnQuery != "fadfx" || delayedEdit != null)
                throw new InvalidOperationException("IME placeholder started a search");
            Input.Text = "你好";
            await Task.Delay(40);
            EndComposition();
            await WaitForQuery("你好");
            BeginComposition();
            Input.Text = "你好 ";
            await Task.Delay(30);
            EndComposition();
            Input.Text = "你好世界";
            await WaitForQuery("你好世界");

            // 模拟刚发生过慢布局。连续退格到空后立刻重输，不应为中间的首页启动搜索。
            slowRenderUntil = Environment.TickCount64 + 3000;
            foreach (var text in new[] { "你", "", "fa" })
            {
                Input.Text = text;
                await Task.Delay(30);
                if (delayedEdit != text || pending != null || !waitingForEdit)
                    throw new InvalidOperationException("Intermediate edit started a search");
            }
            FlushEdit(); // Enter / Tab 走同一条立即提交路径
            if (delayedEdit != null || pending == null) throw new InvalidOperationException("Edit not flushed");
            await WaitForQuery("fa");
            slowRenderUntil = 0;

            var samples = new List<double>();
            for (int i = 0; i < 10; i++)
            {
                string[] edits = i % 2 == 0
                    ? ["f", "fa", "fad", "fadf", "fad", "fa", "f", ""]
                    : ["你", "你好", "你好世", "你好世界", "你好世", "你好", "你", ""];
                foreach (var text in edits)
                {
                    var frame = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var timer = Stopwatch.StartNew();
                    void Rendered(object? sender, object e) => frame.TrySetResult(timer.Elapsed.TotalMilliseconds);
                    CompositionTarget.Rendering += Rendered;
                    try
                    {
                        Input.Text = text;
                        Input.SelectionStart = text.Length;
                        samples.Add(await frame.Task.WaitAsync(TimeSpan.FromSeconds(2)));
                        if (Input.Text != text) throw new InvalidOperationException("Input changed");
                    }
                    finally { CompositionTarget.Rendering -= Rendered; }
                    await Task.Delay(12);
                }
                await WaitForQuery("");
                if (drawn?.IsHome != true) throw new InvalidOperationException("Stale result after delete");
            }
            samples.Sort();
            return $"PASS edits={samples.Count} actionReuse=True home=True nextFrameP95Ms={samples[samples.Count * 95 / 100 - 1]:F2} maxMs={samples[^1]:F2}";
        }
    }
}
