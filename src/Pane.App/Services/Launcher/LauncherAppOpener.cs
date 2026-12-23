using Pane.Contracts;

namespace Pane.Services.Launcher;

internal sealed class LauncherAppOpener(ILauncherSearch search, Action hide, Action<string, Exception> reportFailure)
{
    // 文件搜索与图标读取可能占满线程池。一次 Enter 只分派一次，查窗、核对快捷方式和
    // 创建进程都在同一后台线程上完成。标记不经过 ExecutionContext 传给异步续体。
    [ThreadStatic] static bool launching;
    internal static Task<T> Background<T>(Func<T> work, CancellationToken token) =>
        launching ? Task.FromResult(work()) : Task.Run(work, token);
    internal static Task BackgroundAsync(Func<Task> work, CancellationToken token) =>
        launching ? work() : Task.Run(work, token);

    public async Task OpenAsync(LauncherItem item, LauncherItemAction? action = null)
    {
        // 在本次输入回调内启动收起动画。后台只使用选中项，不再访问窗口或搜索框。
        hide();
        try
        {
            await Task.Factory.StartNew(() =>
            {
                launching = true;
                try
                {
                    return action is {} requested
                        ? ((ILauncherItemActions)search).RunAsync(item, requested, CancellationToken.None)
                        : search.ExecuteAsync(item, CancellationToken.None);
                }
                finally { launching = false; }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
        }
        catch (Exception e) { reportFailure(item.Title, e); }
    }
}
