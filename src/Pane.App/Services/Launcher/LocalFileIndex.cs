using Pane.Contracts;
using Pane.Localization;

namespace Pane.Services.Launcher;

internal sealed partial class LocalFileIndex : ILauncherFiles, IFileSearchStatus, IDisposable
{
    readonly string cache, snapshot, building;
    readonly string[]? roots;
    readonly Func<SearchMemory?>? memory;
    readonly Func<FileHabits?>? habits;
    readonly Func<Task<string?>>? near;
    readonly CancellationTokenSource stop = new();
    readonly SemaphoreSlim request = new(0, 1), readers = new(1, 1);
    readonly object sync = new();
    volatile bool available, scanning, failed, incomplete;
    long progress, published;
    int generation;
    // 查询已由 readers 串行化。只缓存最近六个词的命中块位置，缩小搜索时可跳过无关磁盘块。
    readonly List<(int Generation,string Word,List<long> Blocks)> prefixes = [];
    // 读取已串行化，固定复用一块缓冲，避免不同工作线程分别在数组池中留下大块内存。
    byte[]? readBuffer;
    public FileSearchState State => available || Volatile.Read(ref published) > 0 ? FileSearchState.Ready :
        failed ? FileSearchState.Unsupported : FileSearchState.NotRunning;
    public string Version => string.Format(failed ? Strings.Index_Failed : scanning ? Strings.Index_Building :
        incomplete ? Strings.Index_Partial : Strings.Index_Ready, Interlocked.Read(ref progress));
    public event EventHandler? Changed;
    internal Task Completion { get; }
    internal bool Scanning => scanning;
    internal long Entries => Interlocked.Read(ref progress);
    internal string Snapshot => snapshot;

    internal LocalFileIndex(string cache, Func<SearchMemory?>? memory = null, string[]? roots = null,
        Func<FileHabits?>? habits = null, Func<Task<string?>>? near = null)
    {
        this.cache = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cache));
        snapshot = Path.Combine(this.cache,"names-v1.bin");
        building = snapshot + ".new";
        this.memory = memory;
        this.habits = habits;
        this.near = near;
        this.roots = roots;
        scanning = true;
        Completion = Task.Run(Run);
    }

    internal static string[] FixedRoots() => DriveInfo.GetDrives()
        .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
        .Select(d => d.RootDirectory.FullName)
        .OrderBy(p => p.Equals(Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase)).ToArray();

    public Task RefreshAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!scanning) RequestScan();
        return Task.CompletedTask;
    }

    void RequestScan()
    {
        try { request.Release(); } catch (SemaphoreFullException) { }
    }

    async Task Run()
    {
        var token = stop.Token;
        try
        {
            Directory.CreateDirectory(cache);
            // 同一缓存只允许一个写入者；进程异常退出后自动释放。
            using var lease = new FileStream(snapshot + ".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
            if (File.Exists(snapshot))
            {
                try
                {
                    using var previous = FileIndexStorage.Open(snapshot,out var count);
                    Interlocked.Exchange(ref progress,count);
                    available = true;
                }
                catch (Exception e) when (e is InvalidDataException or IOException) { }
            }
            using var monitor = CancellationTokenSource.CreateLinkedTokenSource(token);
            var updates = Task.Run(() => UpdateLoop(monitor.Token));
            try
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    scanning = true;
                    failed = incomplete = false;
                    Changed?.Invoke(this,EventArgs.Empty);
                    try
                    {
                        var drives = roots ?? FixedRoots();
                        if (drives.Length == 0) throw new IOException();
                        BeginChanges();
                        Watch(drives);
                        // 单个低优先级线程建库，输入和应用查找不必与全盘遍历争用线程池。
                        await Task.Factory.StartNew(() => Build(drives,token),token,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        failed = true;
                        lock (sync) { published = 0; next = null; }
                    }
                    scanning = false;
                    Changed?.Invoke(this,EventArgs.Empty);
                    // 大量变更或监视溢出时合并补扫，避免持续编译触发连续全盘扫描。
                    await request.WaitAsync(TimeSpan.FromHours(incomplete || failed ? 1 : 12),token);
                    if (incomplete) await Task.Delay(TimeSpan.FromMinutes(2),token);
                }
            }
            finally
            {
                monitor.Cancel();
                StopWatching();
                try { await updates; } catch (OperationCanceledException) { }
                try { File.Delete(building); } catch (IOException) { }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failed = true;
            scanning = false;
            Changed?.Invoke(this,EventArgs.Empty);
        }
    }

    void Build(string[] drives, CancellationToken token)
    {
        Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
        using (var stream = new FileStream(building, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 65536))
        {
            var writer = new FileIndexStorage.Writer(stream);
            long last = Environment.TickCount64;
            void Visit(ReadOnlySpan<char> dir, ReadOnlySpan<char> name, long size, long ticks)
            {
                writer.Write(dir,name,size,ticks);
                if ((writer.Count & 4095) != 0) return;
                Interlocked.Exchange(ref progress,writer.Count);
                if (Environment.TickCount64 - last < 750) return;
                last = Environment.TickCount64;
                if (!available)
                {
                    writer.Flush();
                    stream.Flush();
                    Volatile.Write(ref published,stream.Position);
                }
            }
            foreach (var root in drives)
                FileIndexStorage.Walk(root,cache,Visit,token);
            token.ThrowIfCancellationRequested();
            writer.Finish();
            Interlocked.Exchange(ref progress,writer.Count);
        }
        lock (sync)
        {
            token.ThrowIfCancellationRequested();
            File.Move(building,snapshot,true);
            generation++;
            available = true;
            published = 0;
            current = next!;
            snapshotChanges = new();
            dirty = true;
            next = null;
        }
    }

    public async Task<IReadOnlyList<LauncherItem>> SearchAsync(string query,int limit,CancellationToken token)
    {
        if (query.Length < 2) return [];
        try
        {
            // 短促输入先交给应用搜索，避免每次按键都读取全盘索引。
            await Task.Delay(65,token).ConfigureAwait(false);
            var folder = near == null ? null : await CurrentFolder.Within(near(),30,token).ConfigureAwait(false);
            var page = await QueryAsync(new(query,FileCategory.All,FileSort.Relevance,Near:folder),0,limit,token).ConfigureAwait(false);
            return new LauncherFileRows(page.Items.Select(hit => FileSource.Item(hit,LauncherGroups.Files,hit.Highlights)).ToArray(),page.Total);
        }
        catch (FileSearchUnavailableException) { return []; }
    }

    internal async Task<FilePage> QueryAsync(FileQuery query,int offset,int count,CancellationToken token,bool dialog=false,string? parent=null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token,stop.Token);
        await readers.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            return await Task.Run(() => Query(query,offset,count,dialog,parent,linked.Token),linked.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if (parent == null && !scanning) RequestScan();
            throw new FileSearchUnavailableException(Strings.Index_ReadError);
        }
        finally { readers.Release(); }
    }

    FilePage Query(FileQuery query,int offset,int count,bool dialog,string? parent,CancellationToken token)
    {
        var ids = query.Sort == FileSort.Relevance && parent == null ? memory?.Invoke()?.FileIds(query.Text) ?? [] : [];
        var counts = query.Sort == FileSort.OpenCount ? habits?.Invoke()?.OpenCounts() : null;
        if (parent != null)
        {
            var listing = new FileIndexQuery(query,offset,count,ids,false,true,[],[],openCounts:counts);
            FileIndexStorage.Walk(parent,cache,listing.Live,token,false);
            return listing.Result();
        }
        FileStream reader;
        int version;
        long? length = null;
        Changes changes;
        lock (sync)
        {
            version = generation;
            if (available) reader = FileIndexStorage.Open(snapshot,out _);
            else if ((length = Volatile.Read(ref published)) > 0)
                reader = new FileStream(building, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            else throw new FileSearchUnavailableException(Version);
            if (dirty) { snapshotChanges = current.Copy(); dirty = false; }
            changes = snapshotChanges;
        }
        using (reader)
        {
            var opened = query.Sort == FileSort.Relevance ? habits?.Invoke()?.Current : null;
            var search = new FileIndexQuery(query,offset,count,ids,dialog,false,changes.Removed,changes.Trees,opened,counts);
            string? word = search.Prefix;
            var candidates = word == null ? null : prefixes.Where(p => p.Generation == version &&
                word.StartsWith(p.Word,StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Blocks.Count).FirstOrDefault().Blocks;
            readBuffer ??= new byte[FileIndexStorage.BlockSize];
            var hits = FileIndexStorage.Read(reader,readBuffer,search,token,length,candidates);
            if (hits != null && word != null)
            {
                prefixes.RemoveAll(p => p.Generation != version || p.Word.Equals(word,StringComparison.OrdinalIgnoreCase));
                if (prefixes.Count == 6) prefixes.RemoveAt(0);
                prefixes.Add((version,word,hits));
            }
            foreach (var (path,item) in changes.Added)
            {
                token.ThrowIfCancellationRequested();
                search.Live(Path.GetDirectoryName(path.AsSpan()),Path.GetFileName(path.AsSpan()),item.Size,item.Ticks);
            }
            token.ThrowIfCancellationRequested();
            return search.Result();
        }
    }

    public void Dispose() => stop.Cancel();
}
