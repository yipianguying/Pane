using System.Diagnostics;
using Pane.Contracts;
using Pane.Services.Launcher;

static partial class Program
{
    static async Task LocalIndexTests()
    {
        var root = Directory.CreateDirectory(TestResults.NewDirectory("names-"));
        var cache = Path.Combine(root.FullName,"cache");
        var docs = root.CreateSubdirectory("报告文档");
        var first = Path.Combine(docs.FullName,"预算 报告.PDF");
        File.WriteAllText(first,"content-only-test");
        File.SetLastWriteTimeUtc(first,DateTime.UtcNow.AddDays(-3));
        File.WriteAllText(Path.Combine(docs.FullName,"年度报告.txt"),"new");
        for (int i=0; i<130; i++) File.WriteAllText(Path.Combine(root.FullName,$"abc-{i:000}.txt"),"x");
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache,"names-v1.bin"),"truncated");
        string? near = null;
        bool learn = false;
        using var memory = new SearchMemory(cache);
        var usage = new FileHabits(() => memory, new RecentFiles(() => cache), () => learn);
        using var index = new LocalFileIndex(cache,roots:[root.FullName],habits:()=>usage,near:()=>Task.FromResult(near));
        async Task Wait(Func<Task<bool>> done)
        {
            for (int i=0; i<150; i++) { if (await done()) return; await Task.Delay(75); }
            throw new TimeoutException(index.Version);
        }
        var service = new FileSearch(new EverythingIpc((string q,int o,int c,int s,EverythingIpc.Row row,out int n,int ms,
            Microsoft.Win32.SafeHandles.SafeWaitHandle h,int[] info) => throw new Exception("unexpected IPC")),new FakeExecutor(),local:index);
        Task<FilePage> Find(string q,int offset=0) => service.SearchAsync(new(q,FileCategory.All,FileSort.Relevance),offset,50,default);
        try
        {
            await Wait(() => Task.FromResult(!index.Scanning));
            Check(index.Entries == 133 && index.State == FileSearchState.Ready,"损坏缓存重建且排除自身");
            var page = await Find("报告");
            Check(page.Total == 3 && page.Counts![FileCategory.Pdf] == 1 && page.Counts[FileCategory.Folder] == 1,"分类统计");
            Check((await Find("报告 预算")).Items.Single().Path == first,"多词与大小写");
            Check((await Find("*.pdf")).Items.Single().Size == 17,"通配符与大小");
            Check((await Find("content-only-test")).Total == 0,"不索引内容");
            Check((await Find("报告文档\\预算")).Total == 1,"路径片段");
            var listing = await Find(docs.FullName);
            Check(listing.Folder == docs.FullName && listing.Total == 3 && listing.Items[0].Path == docs.FullName,"目录直达");
            var recent = await service.SearchAsync(new("报告",FileCategory.All,FileSort.Modified,["pdf","txt"]),0,50,default);
            Check(recent.Items.Last().Path == first,"按时间排序");
            var hit = await index.SearchAsync("预算",3,default);
            Check(hit.Single().Id == "file:"+first,"启动器");
            var dialog = new Pane.Services.DialogSearchService(new EverythingIpc(),local:index);
            var context = new FileDialogInfo(1,0,0,0,0,true,false,false,["pdf"],null);
            var result = await dialog.SearchAsync("报告",context,12,default);
            Check(result.Total == 2 && result.Items[0].Category == FileCategory.Folder && result.Items[1].Path == first,"对话框先目录后文件");
            Check((await dialog.SearchAsync("报告",context with { FoldersOnly=true },12,default)).Total == 1,"文件夹限定");
            var pages = new List<string>();
            foreach (int start in new[]{0,50,100}) pages.AddRange((await Find("ABC",start)).Items.Select(h => h.Path));
            Check(pages.Distinct().Count()==130 && pages.Count==130,"分页无重复");
            var nearby = Path.Combine(docs.FullName,"abc-999.txt");
            File.WriteAllText(nearby,"x");
            await Wait(async () => (await Find("abc-999")).Total == 1);
            near = docs.FullName;
            Check((await index.SearchAsync("abc",1,default)).Single().Id == "file:"+nearby,"启动器优先当前目录");
            var localDialog = new Pane.Services.DialogSearchService(new EverythingIpc(),local:index,readFolder:_=>near);
            Check((await localDialog.SearchAsync("abc",context with { Extensions=null },1,default)).Items.Single().Path == nearby,"对话框优先当前目录");
            var preferred = await service.SearchAsync(new("abc",FileCategory.All,FileSort.Relevance,Near:near),0,1,default);
            Check(preferred.Items.Single().Path == nearby && preferred.Total == 131,"文件窗口在分页前按当前目录排序");
            near = null;
            learn = true;
            var frequent = Path.Combine(root.FullName,"abc-129.txt");
            memory.RecordFile("不同的搜索词",frequent);
            _ = usage.Current;
            await usage.Loading;
            Check((await Find("abc")).Items[0].Path == frequent,"跨关键词提升常用文件");
            Task<FilePage> Sort(FileSort field,bool? desc=null,int offset=0,int count=50,string text="abc") =>
                service.SearchAsync(new(text,FileCategory.All,field,Descending:desc),offset,count,default);
            memory.RecordFile("同一文件",frequent);
            memory.RecordFile("另一个",nearby);
            var byCount = await Sort(FileSort.OpenCount);
            Check(byCount.Items[0].Path==frequent && byCount.Items[0].OpenCount==2 && byCount.Items[1].Path==nearby &&
                byCount.Items[1].OpenCount==1,"未加载最近文件也能立即按搜索记忆次数排序");
            Check((await Sort(FileSort.OpenCount,false,130)).Items.Single().Path==frequent,"次数升序翻页");
            Check((await Sort(FileSort.OpenCount,text:root.FullName)).Items[1].Path==frequent,"列目录时首行保留目录本身");
            Check((await Sort(FileSort.Size,text:"报告")).Items[0].Path==first &&
                (await Sort(FileSort.Size,false,text:"报告")).Items[2].Category==FileCategory.Folder,"目录没有大小，正反排序均置后");
            Check((await Sort(FileSort.Modified,false,text:"报告")).Items[0].Path==first,"时间升序");
            Check((await Sort(FileSort.Path,true)).Items[0].Path==nearby &&
                (await Sort(FileSort.Path,false,130)).Items.Single().Path==nearby,"按所在目录排序，覆盖增量索引");
            foreach(var field in Enum.GetValues<FileSort>().Where(f=>f!=FileSort.Relevance))
            foreach(bool descending in new[]{false,true})
            {
                var ordered = (await Sort(field,descending,0,150)).Items;
                var paged = new List<string>();
                for(int start=0;start<131;start+=50)
                    paged.AddRange((await Sort(field,descending,start)).Items.Select(h=>h.Path));
                Check(paged.Distinct().Count()==131 && paged.SequenceEqual(ordered.Select(h=>h.Path)),"单字段排序先排后分页");
            }
            Check((await Sort(FileSort.Name,true)).Items[0].Path==nearby && (await Sort(FileSort.Name)).Items[0].Name=="abc-000.txt","名称双向");
            learn = false;
            Check((await Sort(FileSort.OpenCount)).Items.All(h=>h.OpenCount==0),"关闭学习后不读取历史次数");
            Check((await Find("abc")).Items[0].Path != frequent,"关闭学习后立即撤销加分");
            File.Delete(nearby);
            await Wait(async () => (await Find("abc-999")).Total == 0);
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            try { await index.QueryAsync(new("abc",FileCategory.All,FileSort.Relevance),0,5,cancel.Token); throw new Exception("cancel"); }
            catch (OperationCanceledException) { checks++; }
            string extra = Path.Combine(root.FullName,"watch-file.md");
            File.WriteAllText(extra,"new");
            await Wait(async () => (await Find("watch-file")).Total == 1);
            File.Move(extra,extra+".txt");
            await Wait(async () => (await Find("watch-file")).Items is [{Category:FileCategory.Text,Name:"watch-file.md.txt"}]);
            File.Delete(extra+".txt");
            await Wait(async () => (await Find("watch-file")).Total == 0);
            Directory.Move(docs.FullName,Path.Combine(root.FullName,"new-folder"));
            await Wait(async () => (await Find("预算")).Items is [var h] && h.Path.Contains("new-folder"));
            File.Delete(Path.Combine(root.FullName,"new-folder",Path.GetFileName(first)));
            await Wait(async () => (await Find("预算")).Total == 0);
            await index.RefreshAsync(default);
            await Wait(() => Task.FromResult(!index.Scanning && index.Entries == 132));
            Check((await Find("报告")).Total == 1,"删除与重建");
            Console.WriteLine("PASS local file index: filters, ranking, pagination, launcher, dialog, watcher, cancellation, rebuild");
        }
        finally { index.Dispose(); await index.Completion; }
    }

    // 只读已完成的索引，不启动扫描器或文件监视，不打印用户路径。
    static void ReadIndex(string snapshot)
    {
        using var stream = FileIndexStorage.Open(snapshot,out var entries);
        var buffer = new byte[FileIndexStorage.BlockSize];
        Console.WriteLine($"索引条数 {entries}");
        foreach(string term in new[]{"Pane","文档","a"})
        {
            int? total = null;
            foreach(var field in Enum.GetValues<FileSort>())
            {
                stream.Position = 0;
                var search = new FileIndexQuery(new(term,FileCategory.All,field),0,50,[],false,false,[],[]);
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var timer = Stopwatch.StartNew();
                FileIndexStorage.Read(stream,buffer,search,default,null,null);
                var page = search.Result();
                timer.Stop();
                long bytes = GC.GetAllocatedBytesForCurrentThread()-allocated;
                total ??= page.Total;
                Check(total==page.Total && page.Items.Count==Math.Min(50,page.Total),"排序不改变总数");
                Console.WriteLine($"关键词 {term} 排序 {field} 命中 {total} 耗时 {timer.ElapsedMilliseconds} 毫秒 分配 {bytes/1024} KiB");
            }
        }
    }

    static async Task IndexBenchmark(string cache)
    {
        using var process = Process.GetCurrentProcess();
        var baseline = process.PrivateMemorySize64;
        long max = baseline;
        var sw = Stopwatch.StartNew();
        using var index = new LocalFileIndex(cache);
        while (index.Scanning)
        {
            await Task.Delay(1000);
            process.Refresh();
            max = Math.Max(max,process.PrivateMemorySize64);
            if (sw.Elapsed.TotalSeconds % 10 < 1)
                Console.WriteLine($"scan seconds={sw.Elapsed.TotalSeconds:F1} entries={index.Entries} privateDeltaMiB={(process.PrivateMemorySize64-baseline)/1048576.0:F1}");
        }
        Console.WriteLine($"status={index.Version} seconds={sw.Elapsed.TotalSeconds:F1} diskMiB={new FileInfo(index.Snapshot).Length/1048576.0:F1} peakPrivateDeltaMiB={(max-baseline)/1048576.0:F1}");
        foreach (var word in new[]{"LocalFileIndexTests.cs","pane","文档","test","readme","cs","json","abcdefg","Pane.App.exe","localfile","localfileindex","localfileindextests.cs","localfile"})
        {
            sw.Restart();
            var result = await index.QueryAsync(new(word,FileCategory.All,FileSort.Relevance),0,50,default);
            Console.WriteLine($"query={word} total={result.Total} ms={sw.Elapsed.TotalMilliseconds:F1}");
        }
        var edits = new List<Task<FilePage>>();
        for (int i=0;i<24;i++)
        {
            using var cancel = new CancellationTokenSource();
            edits.Add(index.QueryAsync(new("test",FileCategory.All,FileSort.Relevance),0,50,cancel.Token));
            await Task.Delay(10);
            await cancel.CancelAsync();
        }
        try { await Task.WhenAll(edits); } catch (OperationCanceledException) { }
        var latest = await index.QueryAsync(new("LocalFileIndexTests.cs",FileCategory.All,FileSort.Relevance),0,50,default);
        Console.WriteLine($"burst cancelled={edits.Count(t=>t.IsCanceled)} latest={latest.Total}");
        process.Refresh();
        Console.WriteLine($"privateDeltaMiB={(process.PrivateMemorySize64-baseline)/1048576.0:F1} managedMiB={GC.GetTotalMemory(true)/1048576.0:F1}");
        index.Dispose();
        await index.Completion;
    }
}
