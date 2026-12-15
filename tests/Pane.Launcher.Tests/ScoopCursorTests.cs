using Pane.Services.Launcher;

static partial class Program
{
    static async Task ScoopCursorTests()
    {
        var name = new PinyinTable().Create("Cursor");
        var packageRoot = Path.Combine(TestResults.NewDirectory(), "My Scoop", "apps", "motrix", "current");
        Directory.CreateDirectory(packageRoot);
        var motrix = Path.Combine(packageRoot, "Motrix.exe");
        Check(!WindowsLauncherExecutor.ScoopExecutable(motrix), "不能仅按 apps 目录判断");
        File.WriteAllText(Path.Combine(packageRoot, "scoop-install.json"), "{}");
        Check(WindowsLauncherExecutor.ScoopExecutable(motrix), "识别自定义目录下的 Motrix");
        Check(WindowsLauncherExecutor.ScoopExecutable(Path.Combine(packageRoot, "bin", "Other.exe")), "识别包内子目录");
        Check(!WindowsLauncherExecutor.ScoopExecutable(motrix + ".cmd"), "脚本交给 Shell");
        var app = new IndexedApp("app:cursor", name, @"D:\Start Menu\Scoop Apps\Cursor.lnk", false, null);
        foreach (string package in new[] { "cursor", "cursor3.32.24", "cursor3.32.25", "Cursor-99.1.2" })
        {
            string root = $@"E:\My Scoop\apps\{package}\current";
            string[] args = package == "cursor" ? [] :
                [$@"--user-data-dir={root}\data\user-data", $@"--extensions-dir={root}\data\extensions", "--new-window"];
            var entry = app with { Target = root + @"\Cursor.exe", Arguments = args };
            var start = WindowsLauncherExecutor.ScoopCursorStart(entry);
            Check(start is { UseShellExecute: false } && start.FileName == entry.Target &&
                start.WorkingDirectory == root && start.ArgumentList.SequenceEqual(args), "直接启动并逐项保留参数 " + package);
            Check(WindowsLauncherExecutor.ScoopCursorStart(entry with { Packaged = true }) == null, "保留打包应用激活");
            Check(WindowsLauncherExecutor.ScoopCursorStart(entry with { Launch = @"shell:AppsFolder\editor" })?.FileName == entry.Target,
                "AppsFolder 与快捷方式使用同一个已解析目标");
        }
        foreach (var path in new[] { null, "Cursor.exe", @"D:\Editor\Cursor.exe", @"D:\apps\cursor\current\Other.exe",
            @"\\server\apps\cursor\current\Cursor.exe", @"D:\apps\other\current\Cursor.exe" })
            Check(WindowsLauncherExecutor.ScoopCursorStart(app with { Target = path }) == null, "其他入口保留原启动方式");

        // 目标不存在时必须透传创建失败，不能把失败记成成功或二次调用快捷方式。
        var missing = app with { Target = Path.Combine(TestResults.NewDirectory(), "apps", "cursor", "current", "Cursor.exe") };
        int used = 0;
        var source = new ApplicationSource(new WindowsLauncherExecutor(_ => { }), _ => used++);
        var context = new SourceContext("", new([missing], [], []), Defaults().Launcher, new Dictionary<string, AppUse>());
        var item = ApplicationSource.Item(missing, source.Group);
        try { await source.ExecuteAsync(item, context, default); Check(false, "缺失目标应报告失败"); }
        catch (System.ComponentModel.Win32Exception e) { Check(e.NativeErrorCode is 2 or 3 or 267, "保留 Win32 错误码"); }
        Check(used == 0, "失败不记入最近使用");
        Console.WriteLine("PASS Scoop Cursor direct launch policy, arguments, missing target");
    }
}
