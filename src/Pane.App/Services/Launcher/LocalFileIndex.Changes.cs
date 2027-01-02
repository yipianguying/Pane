namespace Pane.Services.Launcher;

internal sealed partial class LocalFileIndex
{
    const int MaxChanges = 8192;
    static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    readonly List<FileSystemWatcher> watchers = [];
    readonly object eventsLock = new();
    Dictionary<string,bool> pending = new(Paths);
    Changes current = new(), snapshotChanges = new();
    Changes? next;
    bool dirty;

    sealed class Changes
    {
        internal readonly HashSet<string> Removed = new(Paths), Trees = new(Paths);
        internal readonly Dictionary<string,(long Size,long Ticks)> Added = new(Paths);

        internal Changes Copy()
        {
            var copy = new Changes();
            copy.Removed.UnionWith(Removed);
            copy.Trees.UnionWith(Trees);
            foreach (var pair in Added) copy.Added.Add(pair.Key,pair.Value);
            return copy;
        }

        internal bool Apply(string path,bool tree,(long Size,long Ticks)? item)
        {
            if (Removed.Count >= MaxChanges && !Removed.Contains(path)) return false;
            Removed.Add(path);
            if (tree)
            {
                Trees.Add(path);
                string prefix = path + Path.DirectorySeparatorChar;
                foreach (var key in Added.Keys)
                    if (key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) Added.Remove(key);
            }
            Added.Remove(path);
            if (item != null) Added[path] = item.Value;
            return true;
        }
    }

    // 重建期间的通知同时应用于旧快照和新快照，切换文件时不丢失已经扫过的目录的变更。
    void BeginChanges() { lock (sync) next = new(); }

    void StopWatching()
    {
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
    }

    void Watch(string[] drives)
    {
        StopWatching();
        foreach (string root in drives)
        foreach (bool tree in new[]{false,true})
        {
            try
            {
                var watcher = new FileSystemWatcher(root)
                {
                    IncludeSubdirectories = true, InternalBufferSize = 65536,
                    NotifyFilter = tree ? NotifyFilters.DirectoryName : NotifyFilters.FileName | NotifyFilters.LastWrite
                };
                watchers.Add(watcher);
                watcher.Created += (_,e) => Queue(e.FullPath,tree);
                watcher.Deleted += (_,e) => Queue(e.FullPath,tree);
                watcher.Renamed += (_,e) => { Queue(e.OldFullPath,tree); Queue(e.FullPath,tree); };
                if (!tree) watcher.Changed += (_,e) => Queue(e.FullPath,false);
                watcher.Error += (_,_) => Missed();
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
            { incomplete = true; }
        }
    }

    void Missed()
    {
        incomplete = true;
        RequestScan();
    }

    void Queue(string path,bool tree)
    {
        if ((path.Length > cache.Length && path[cache.Length] == Path.DirectorySeparatorChar &&
            path.StartsWith(cache,StringComparison.OrdinalIgnoreCase)) ||
            path.Contains(@"\$RECYCLE.BIN\",StringComparison.OrdinalIgnoreCase) ||
            path.Contains(@"\System Volume Information\",StringComparison.OrdinalIgnoreCase)) return;
        lock (eventsLock)
        {
            if (pending.Count >= MaxChanges) { if (!incomplete) Missed(); return; }
            bool wasTree = pending.GetValueOrDefault(path);
            pending.Remove(path);
            pending[path] = tree || wasTree;
        }
    }

    void Apply(string path,bool tree,(long Size,long Ticks)? value)
    {
        lock (sync)
        {
            bool updated = current.Apply(path,tree,value);
            if (next != null) updated = next.Apply(path,tree,value);
            if (!updated && !incomplete) Missed();
            dirty = true;
        }
    }

    async Task UpdateLoop(CancellationToken token)
    {
        while (true)
        {
            await Task.Delay(750,token).ConfigureAwait(false);
            Dictionary<string,bool> batch;
            lock (eventsLock)
            {
                if (pending.Count == 0) continue;
                batch = pending;
                pending = new(Paths);
            }
            foreach (var (path,tree) in batch)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists) Apply(path,tree,(info.Length,info.LastWriteTimeUtc.Ticks));
                    else if (Directory.Exists(path))
                    {
                        var directory = new DirectoryInfo(path);
                        // 子项更新也会产生父目录的 LastWrite 通知，只更新目录元数据，保留已索引的子项。
                        Apply(path,tree,(-1,directory.LastWriteTimeUtc.Ticks));
                        if (!tree) continue;
                        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        int remaining = MaxChanges;
                        FileIndexStorage.Walk(path,cache,(dir,name,size,ticks) =>
                        {
                            if (--remaining < 0) throw new IOException();
                            Apply(Path.Join(dir,name),false,(size,ticks));
                        },token);
                    }
                    else Apply(path,tree,null);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Missed(); }
            }
        }
    }
}
