using System.Collections.Frozen;
using Pane.Contracts;
namespace Pane.Services.Launcher;

/// <summary>打开过的一项。Count 是在 Pane 里选过几次（不分关键词）；只在 Windows 最近使用里出现的为 0。</summary>
internal sealed record OpenedFile(FileHit Hit, int Count, DateTimeOffset Last);

/// <summary>
/// 打开过的文件和文件夹（issue 126）：搜索记忆加 Windows 的最近使用记录，给文件排序用。
/// 搜索只读内存里的快照，读快捷方式和查文件是否存在都在后台；「记住搜索时的选择」关着时不读也不给。
/// </summary>
internal sealed class FileHabits(Func<SearchMemory?> memory, RecentFiles recent, Func<bool> enabled)
{
    internal const int Limit = 300;
    internal static readonly FrozenDictionary<string, OpenedFile> Empty = FrozenDictionary<string, OpenedFile>.Empty;
    const long FreshMilliseconds = 30000;
    readonly object gate = new();
    FrozenDictionary<string, OpenedFile> snapshot = Empty;
    Task loading = Task.CompletedTask;
    long loadedAt;
    int loadedVersion = -1;

    /// <summary>正在进行的后台读取，测试等它。</summary>
    internal Task Loading { get { lock (gate) return loading; } }

    internal FrozenDictionary<string, OpenedFile> Current
    {
        get
        {
            lock (gate)
            {
                if (!enabled()) { snapshot = Empty; loadedVersion = -1; return Empty; }
                int version = memory()?.Version ?? 0;
                if (loading.IsCompleted && (version != loadedVersion || Environment.TickCount64 - loadedAt >= FreshMilliseconds))
                {
                    loadedVersion = version;
                    loadedAt = Environment.TickCount64;
                    loading = Task.Run(LoadAsync);
                }
                return snapshot;
            }
        }
    }

    // 次数排序只查搜索记忆，不等待最近文件、路径探测或快捷方式解析，也不截断到最近 300 项。
    int countsVersion = -1;
    FrozenDictionary<string,int> counts = FrozenDictionary<string,int>.Empty;
    internal FrozenDictionary<string,int> OpenCounts()
    {
        if (!enabled() || memory() is not { } source) return FrozenDictionary<string,int>.Empty;
        int version = source.Version;
        if (countsVersion != version)
        {
            counts = source.Opened().ToFrozenDictionary(p => p.Key, p => p.Value.Count, StringComparer.OrdinalIgnoreCase);
            countsVersion = version;
        }
        return counts;
    }

    async Task LoadAsync()
    {
        try
        {
            var picks = memory()?.Opened() ?? [];
            var opened = new Dictionary<string, OpenedFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var hit in (await recent.ReadAsync(FileCategory.All, Limit, CancellationToken.None).ConfigureAwait(false)).Items)
            {
                var last = hit.Opened ?? DateTimeOffset.MinValue;
                var pick = picks.GetValueOrDefault(hit.Path);
                opened[hit.Path] = new(hit with { Opened = null }, pick.Count, pick.Last > last ? pick.Last : last);
            }
            var roots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, pick) in picks.OrderByDescending(p => p.Value.Last).Take(Limit))
                // 网络和可移动磁盘上的不探测，免得等慢速位置；删掉的不要。
                if (!opened.ContainsKey(path) && RecentFiles.Hit(new(path, false), pick.Last.UtcDateTime, roots) is { Modified: not null } hit)
                    opened[path] = new(hit with { Opened = null }, pick.Count, pick.Last);
            var ready = opened.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
            lock (gate) if (enabled()) snapshot = ready;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }
}
