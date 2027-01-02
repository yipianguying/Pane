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
                panel.Hide();
                ShowFiles("报价", null, null, noFolder);
                var files = secondaries[SecondaryId.Files];
                try { result += Environment.NewLine + await ((Views.FilesView)files.View).MeasureFileEdits(); }
                finally { files.Hide(); }
                File.WriteAllText(output + ".launcher-edits-result", result);
            }
            catch (Exception e) { File.WriteAllText(output + ".error", e.ToString()); }
            finally { panel.Hide(); }
        }
    }
}

namespace Pane.Views
{
    public sealed partial class FilesView
    {
        internal async Task<string> MeasureFileEdits()
        {
            async Task WaitForRows()
            {
                for (int i = 0; i < 100; i++)
                {
                    if (rows.Count > 0 && pending?.IsCancellationRequested == false) return;
                    await Task.Delay(20);
                }
                throw new TimeoutException("文件窗口未刷新");
            }

            await Task.Delay(400);
            await WaitForRows();
            foreach (var field in sortFields)
            {
                ToggleSortOptions();
                UpdateLayout();
                if (SortOptions.Children.Count != sortFields.Length || SortOptions.ActualHeight < 20)
                    throw new InvalidOperationException("排序栏未正确展开");
                ApplySort(field);
                await WaitForRows();
                if (sort != field || SortText.Text != SortLabel(field)) throw new InvalidOperationException("排序标签错误");
                if (field == Contracts.FileSort.Relevance) continue;
                bool before = Query("").IsDescending;
                ApplySort(field);
                await WaitForRows();
                if (Query("").IsDescending == before) throw new InvalidOperationException("排序方向未改变");
            }

            var previous = pending;
            BeginComposition();
            Input.Text = "拼";
            await Task.Delay(230);
            if (previous != pending || previous?.IsCancellationRequested != true)
                throw new InvalidOperationException("输入法组词期间发起查询");
            Input.Text = "报价";
            EndComposition();
            await WaitForRows();

            var samples = new List<double>();
            for (int i = 0; i < 10; i++)
            {
                string[] edits = i % 2 == 0 ? ["P","Pa","Pan","Pane","Pan","Pa","P",""] : ["报","报价","报价单","报价","报",""];
                foreach (var edit in edits)
                {
                    var frame = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var watch = Stopwatch.StartNew();
                    void Rendered(object? sender, object e) => frame.TrySetResult(watch.Elapsed.TotalMilliseconds);
                    CompositionTarget.Rendering += Rendered;
                    try
                    {
                        Input.Text = edit;
                        Input.SelectionStart = edit.Length;
                        samples.Add(await frame.Task.WaitAsync(TimeSpan.FromSeconds(2)));
                        if (Input.Text != edit) throw new InvalidOperationException("输入内容错误");
                    }
                    finally { CompositionTarget.Rendering -= Rendered; }
                    await Task.Delay(12);
                }
            }
            await Task.Delay(400);
            if (!recentMode || SortButton.IsEnabled) throw new InvalidOperationException("清空后没有返回最近文件");
            Input.Text = "报价";
            await Task.Delay(400);
            await WaitForRows();
            if (recentMode || rows.Any(row => !row.Hit.Name.Contains("报价"))) throw new InvalidOperationException("旧结果覆盖了新输入");
            samples.Sort();
            return $"文件窗口通过，编辑 {samples.Count} 次，下一帧耗时 P95 为 {samples[samples.Count * 95 / 100]:F2} 毫秒，最大 {samples[^1]:F2} 毫秒";
        }
    }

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
