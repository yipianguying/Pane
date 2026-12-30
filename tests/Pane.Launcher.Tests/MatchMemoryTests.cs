using System.Diagnostics;
using Pane.Services.Launcher;

static partial class Program
{
    static void MatchMemoryTests()
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        var table = new PinyinTable();
        var names = Enumerable.Range(0, 1000).Select(i => table.Create($"应用 App 银行 {i}")).ToArray();
        long built = GC.GetAllocatedBytesForCurrentThread() - before;
        string[] edits = ["f", "fa", "fad", "fa", "f", "你", "你好", "你", "银", "银行", "银", "yh", "yinhang"];
        int Run()
        {
            int hits = 0;
            foreach (string query in edits)
                foreach (var name in names)
                    if (name.Match(query) != null) hits++;
            return hits;
        }
        int expected = Run();
        var timer = Stopwatch.StartNew();
        before = GC.GetAllocatedBytesForCurrentThread();
        int hits = Run();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        timer.Stop();
        Console.WriteLine($"名称数={names.Length} 建表分配={built} 匹配分配={allocated} 耗时毫秒={timer.Elapsed.TotalMilliseconds:F2} 命中={hits}");
        Check(hits == expected && hits == 5000, "中英文、首字母及多音字命中数量");
        Check(allocated < 2 * 1024 * 1024, "连续搜索不为未命中名称反复分配匹配集合");
        Check(new PinyinTable().Create("𠀀").Match("he")?.Spans is [{ Start: 0, Length: 2 }], "扩展汉字保留完整高亮");
        Check(table.Create("Visual Studio").Match("VS")?.Spans is [{ Start: 0, Length: 1 }, { Start: 7, Length: 1 }], "英文单词首字母");
        Check(table.Create("abcde").Match("ace") is { Score: 10, Spans.Count: 3 }, "离散匹配");
        var localized = table.CreateLocalized("設定", "设置");
        Check(localized.Match("設定")?.Score == 100 && localized.Match("shezhi") != null, "本地化标题和简体拼音");
        Check(PinyinTable.Loads == 1, "重复创建只加载一次拼音表");
    }
}
