using System.Text.Json;
using Pane.Contracts;
using Pane.Gestures;
using Pane.Services.Launcher;
using Pane.Settings;

static partial class Program
{
    sealed class WindowFixture180(string? logRoot = null) : AppWindows(logRoot)
    {
        internal List<nint> Handles = [], Activated = [], Restored = [];
        internal List<(string Identity, bool Packaged)> Queries = [];
        internal nint MinimizedWindow;
        internal bool Denied;
        public override List<nint> Find(string identity, bool packaged)
        {
            Queries.Add((identity, packaged));
            return [.. Handles];
        }
        protected override nint Foreground => Activated.LastOrDefault();
        protected override bool Minimized(nint window) => window == MinimizedWindow;
        protected override void Restore(nint window) => Restored.Add(window);
        protected override bool Activate(nint window) { Activated.Add(window); return !Denied; }
    }

    static async Task SwitchWindow180Tests()
    {
        int before = checks;
        await AppHotkeyTests();
        var root = TestResults.NewDirectory("switch-");
        var store = new SettingsStore(root, Defaults());
        var windows = new WindowFixture180(root);
        var platform = new ActionPlatform();
        var executor = new FakeExecutor();
        var process = new Process037();
        var app = new IndexedApp("app:desk", new("Desk", []), "desk.lnk", false, null);
        var packaged = app with { Id = "app:store", Launch = "Fixture!App", Packaged = true };
        var missing = app with { Id = "app:missing", Launch = "missing" };
        using var search = new LauncherSearch(store, new Index076([app, packaged, missing]), new FakeFiles(),
            executor, process: process, actionPlatform: platform, appWindows: windows);
        await search.Indexing;
        foreach (bool enabled in new[] { false, true })
        foreach (bool present in new[] { false, true })
        {
            store.Update(s => s with { Launcher = s.Launcher with { SwitchToOpenWindow = enabled } });
            windows.Handles = present ? [42] : [];
            var row = (await search.SearchAsync("desk", default)).Items.Single(i => i.Id == app.Id);
            int queries = windows.Queries.Count;
            var actions = await search.GetActionsAsync(row, default);
            bool switches = enabled && present;
            Check(actions.Contains(LauncherItemAction.NewWindow) == switches &&
                (!switches || actions[0] == LauncherItemAction.NewWindow), "菜单根据当前窗口和开关提供新窗口");
            search.SearchMemory.Clear();
            int opened = executor.Calls.Count, activated = windows.Activated.Count;
            await search.ExecuteAsync(row, default);
            Check(search.SearchMemory.Ranked("desk").Contains(app.Id), "默认打开和切换都记搜索选择");
            await search.LaunchAsync(app.Id, default);
            Check(windows.Queries.Count - queries == (enabled ? 3 : 0) &&
                executor.Calls.Count - opened == (switches ? 0 : 2) &&
                windows.Activated.Count - activated == (switches ? 2 : 0), "启动器及超级面板开关组合");
        }

        Check(windows.Queries.All(q => q == (@"C:\Fixture\app.exe", false)), "桌面程序查找解析后的目标");
        var item = (await search.SearchAsync("desk", default)).Items.Single(i => i.Id == app.Id);
        search.SearchMemory.Clear();
        int uses = UseCount(), opens = executor.Calls.Count, finds = windows.Queries.Count;
        await search.RunAsync(item, LauncherItemAction.NewWindow, default);
        Check(executor.Calls.Count == opens + 1 && windows.Queries.Count == finds && UseCount() == uses + 1 &&
            search.SearchMemory.Ranked("desk").Contains(app.Id), "新窗口记使用和搜索选择");
        store.Update(s => s with { Launcher = s.Launcher with { AdminApps = [app.Id] } });
        await search.RunAsync(item, LauncherItemAction.NewWindow, default);
        await search.ExecuteElevatedAsync(item, default);
        await search.RunAsync(item, LauncherItemAction.RunAsAdmin, default);
        Check(windows.Queries.Count == finds && process.Requests.Count == 3 &&
            process.Requests.All(r => r.Elevated), "新窗口遵循管理员设置、显式提权跳过找窗");
        windows.Denied = true;
        await search.ExecuteAsync(item, default);
        Check(process.Requests.Count == 3 && executor.Calls.Count == opens + 1 &&
            File.Exists(Path.Combine(root, "logs", "app-window.log")), "拒绝切换仅写日志");
        Check(UseCount() == uses + 5, "切换与启动每次只记一次");
        windows.Handles = [];
        await search.ExecuteAsync(item, default);
        Check(process.Requests.Count == 4, "管理员应用无窗口才提权");
        windows.Denied = false;
        windows.Handles = [84];
        await search.LaunchAsync(packaged.Id, default);
        Check(windows.Queries[^1] == (packaged.Launch, true), "商店应用按包身份查找");
        finds = windows.Queries.Count;
        await search.ExecuteElevatedAsync(ApplicationSource.Item(packaged, LauncherGroups.Applications), default);
        await search.LaunchAsync(missing.Id, default);
        Check(windows.Queries.Count == finds && executor.Calls.TakeLast(2).SequenceEqual(
            ["open:Fixture!App:True", "open:missing:False"]), "不支持提权的应用与无法解析的快捷方式直接打开");
        var slow = app with { Id = "app:slow", Target = @"D:\Apps\slow.exe" };
        using var cold = new LauncherSearch(store, new Index076([slow]), new FakeFiles(),
            executor, process: process, actionPlatform: platform, appWindows: windows);
        await cold.Indexing;
        windows.Handles = [];
        var start = ApplicationSource.Item(slow, LauncherGroups.Applications);
        int prior = executor.Calls.Count;
        await cold.ExecuteAsync(start, default);
        await cold.ExecuteAsync(start, default);
        Check(executor.Calls.Count == prior + 1, "窗口尚未出现时再次搜索不会创建第二个进程");
        windows.Handles = [99];
        await cold.ExecuteAsync(start, default);
        Check(windows.Activated.Last() == 99 && executor.Calls.Count == prior + 1, "窗口出现后切换到现有窗口");
        await cold.RunAsync(start, LauncherItemAction.NewWindow, default);
        Check(executor.Calls.Count == prior + 2, "显式新窗口仍可执行");
        Console.WriteLine($"PASS 180 assertions={checks-before}");

        int UseCount() => JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(root, "launcher-usage.json")),
            LauncherJson.Default.DictionaryStringAppUse)![app.Id].Count;
    }
}
