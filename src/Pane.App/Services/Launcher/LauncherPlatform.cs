using Pane.Localization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Pane.Contracts;
namespace Pane.Services.Launcher;

internal static class LauncherNative
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)] internal delegate void AppRow([MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string id,[MarshalAs(UnmanagedType.LPWStr)]string target,[MarshalAs(UnmanagedType.LPWStr)]string args,[MarshalAs(UnmanagedType.LPWStr)]string parsing,int source);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)] internal delegate void FileRow([MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string folder,int isFolder);
    [DllImport("Pane.Native.dll",CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherEnumerate(AppRow callback);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherResolveEntry(string parsing,StringBuilder target,StringBuilder args,StringBuilder icon,out int index,StringBuilder startLink);
    [DllImport("Pane.Native.dll",CallingConvention=CallingConvention.Cdecl)] internal static extern void PaneLauncherImeWatch(int enabled);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherResolve(string parsing,StringBuilder target,StringBuilder args,StringBuilder icon,out int index);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherResourceIcon(string path,int index,string output,out int width,out int height);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherIcon(string parsing,string output);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherPackagePath(string id,StringBuilder path,int capacity);
    [DllImport("Pane.Native.dll",CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneEverythingVersion([Out]int[] version);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneEverythingQuery(string query,int limit,FileRow callback);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherOpen(string target,int packaged);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherReveal(string path);
    [DllImport("Pane.Native.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherCopy(string text,int mode);
    [DllImport("Pane.Native.dll",CallingConvention=CallingConvention.Cdecl)] internal static extern int PaneLauncherCommand(int command);
}
internal sealed record IndexedApp(string Id,SearchName Name,string Launch,bool Packaged,string? Icon) { public string? StartMenuFolder {get;init;} public SearchName[] SecondaryNames {get;init;}=[]; public string? DarkIcon {get;init;} public string? LightIcon {get;init;} public string? Target {get;init;} public string[] Arguments {get;init;}=[]; public string? PortablePath {get;init;} public Pane.Settings.PortableKind? PortableKind {get;init;} }
internal sealed record IndexMetrics(int AppsFolder,int Shortcuts,int Filtered,int Duplicates,int Total,int Icons,double Milliseconds)
{
    public Dictionary<string,string> Aliases {get;init;}=[];
    public Dictionary<string,PortableStatus> PortableStatus {get;init;}=[];
    public string[] TruncatedPortableFolders {get;init;}=[];
    public int AcceptedAppsFolder {get;init;}
    public int AcceptedShortcuts {get;init;}
    public int UnresolvedIconMetadata {get;init;}
    public Dictionary<int,int> IconFailures {get;init;}=[];
}
internal sealed record AppIndex(IndexedApp[] Apps,IndexMetrics Metrics);
internal interface IAppCatalog { AppIndex Build(PinyinTable table,CancellationToken token); }
internal sealed class WindowsAppCatalog(string directory,IReadOnlyList<IIconProcessingStep>? steps=null,Pane.Settings.PortableEntry[]? portable=null):IAppCatalog
{
    // Win10 的 AppsFolder 在 ShellExecuteExW 内可能一直不返回。直接打开原快捷方式，
    // 让 Shell 保留工作目录、原始引号和运行方式；绝不在超时后再启动第二次。
    internal static string LaunchEntry(CatalogEntry[] rows, bool windows10)
    {
        var app = rows[0];
        if (app.Id.Contains('!')) return app.Id;
        if (!windows10 || app.Source != 0 || !app.Parsing.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
            return app.Parsing;

        static bool IsLink(string? path) => !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path)
            && path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
        if (IsLink(app.StartLink)) return app.StartLink!;
        // 同名、同 exe 的入口可能指向不同配置。只有参数也逐字相同时才可替代。
        return rows.FirstOrDefault(r => r.Source == 1 && IsLink(r.Parsing) && app.Target.Length > 0
            && string.Equals(r.Target, app.Target, StringComparison.OrdinalIgnoreCase) && r.Args == app.Args)?.Parsing ?? app.Parsing;
    }

    internal static string DisplayName(string name,string id,bool packaged){
        if(!packaged)return name;
        int end=id.IndexOf('!');
        string package=end<0?id:id[..end];
        int publisher=package.LastIndexOf('_');
        if(publisher>=0)package=package[..publisher];
        int dash=package.LastIndexOf('-');
        if(dash<1||package.Length-dash!=9||!package[..dash].Contains('.'))return name;
        foreach(char digit in package.AsSpan(dash+1))if(!Uri.IsHexDigit(digit))return name;
        return string.Format(Strings.Launcher_WebAppName,name);
    }
    internal static bool IsAuxiliaryName(string name)=>SecondaryAppNames.Auxiliary(name);
    internal static string? StartFolder(string path, IEnumerable<string> roots)
    {
        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(path)) continue;
            string relative = Path.GetRelativePath(root, path);
            int slash = relative.IndexOf(Path.DirectorySeparatorChar);
            if (slash > 0 && !Path.IsPathRooted(relative) && relative[..slash] != "..") return relative[..slash];
        }
        return null;
    }

    public AppIndex Build(PinyinTable table,CancellationToken token)
    {
        var watch=Stopwatch.StartNew();var apps=new List<IndexedApp>();var candidates=new List<CatalogEntry>();
        string[] roots = [Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)];
        int shell=0,links=0,filtered=0,icons=0,unresolvedMetadata=0;Exception? failure=null;var iconFailures=new Dictionary<int,int>();
        var cache=Path.Combine(directory,"launcher-icons");Directory.CreateDirectory(cache);
        var registered=UninstallMatching.Executables(new WindowsLauncherActionPlatform().ReadUninstall());
        var startLink = new StringBuilder(32768);
        LauncherNative.AppRow row=(name,id,target,args,parsing,source)=>{
            if(token.IsCancellationRequested||failure!=null)return;
            try {
                if(source==0)shell++;else links++;
                bool packaged=id.Contains('!');string ext=Path.GetExtension(target);
                if(source==0&&id.Length>0)parsing="shell:AppsFolder\\"+id;
                if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(parsing)||(!packaged&&ext.Length>0&&!new[]{".exe",".com",".msc",".cpl",".lnk"}.Contains(ext,StringComparer.OrdinalIgnoreCase))||source==1&&string.IsNullOrEmpty(target)&&string.IsNullOrEmpty(id)){filtered++;return;}
                string stable=AppDeduplication.StableId(AppDeduplication.Identity(id,target,args,parsing));
                var resolved=new StringBuilder(32768);var arguments=new StringBuilder(32768);var resource=new StringBuilder(32768);
                startLink.Clear();
                if(LauncherNative.PaneLauncherResolveEntry(parsing,resolved,arguments,resource,out int iconIndex,startLink)==1){if(resolved.Length>0)target=resolved.ToString();args=arguments.ToString();}
                if(SecondaryAppNames.Auxiliary(name,target,registered)){filtered++;return;}
                candidates.Add(new(name,id,target,args,parsing,source,stable,resource.ToString(),iconIndex) {
                    StartMenuFolder=StartFolder(source==1 ? parsing : startLink.ToString(),roots),
                    StartLink=source==0 && startLink.Length>0 ? startLink.ToString() : null
                });
            }catch(Exception e){failure=e;}
        };
        int hr=LauncherNative.PaneLauncherEnumerate(row);GC.KeepAlive(row);token.ThrowIfCancellationRequested();if(failure!=null)throw failure;if(hr<0)Marshal.ThrowExceptionForHR(hr);
        var scan=PortableCatalog.Scan(portable??[],token);
        candidates.AddRange(scan.Candidates.Select(c=>c.Row));
        var groups=AppDeduplication.Resolve(candidates);var aliases=new Dictionary<string,string>();var evidence=new List<CatalogEvidence>();
        foreach(var group in groups){
            token.ThrowIfCancellationRequested();var app=group.Rows[0];bool packaged=app.Id.Contains('!');
            foreach(var old in group.MergedIds)aliases[old]=group.StableId;
            var packagePath=new StringBuilder(32768);if(packaged)LauncherNative.PaneLauncherPackagePath(app.Id,packagePath,packagePath.Capacity);
            var fingerprint=IconCache.Fingerprint("resource-v3:"+AppDeduplication.Key(app)+":"+app.IconIndex,app.Target,app.Parsing,app.IconResource,packagePath.Length>0?Path.Combine(packagePath.ToString(),"AppxManifest.xml"):"");
            string key=fingerprint.Key;if(!fingerprint.HasMetadata){unresolvedMetadata++;key+="-"+Guid.NewGuid().ToString("N");}
            int width=0,height=0;bool direct=false;
            string? image=IconCache.GetOrCreate(cache,key,output=>{
                int result=LauncherNative.PaneLauncherResourceIcon(app.IconResource,app.IconIndex,output,out width,out height);direct=result==1;
                // 自定义图标移走后，外壳可能仍返回成功的白纸图标，先尝试程序自身的资源。
                if(!direct&&!packaged&&Path.IsPathFullyQualified(app.Target)&&app.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                    &&(app.IconIndex!=0||!string.Equals(app.IconResource,app.Target,StringComparison.OrdinalIgnoreCase))){
                    File.Delete(output);
                    result=LauncherNative.PaneLauncherResourceIcon(app.Target,0,output,out width,out height);
                    direct=result==1;
                }
                if(!direct){File.Delete(output);result=LauncherNative.PaneLauncherIcon(app.Parsing,output);}
                if(result==1)File.WriteAllText(Path.Combine(cache,key+".png.source"),$"{width},{height},{direct}");return result;
            },out int iconResult);
            if(image!=null&&File.Exists(image+".source")){var info=File.ReadAllText(image+".source").Split(',');width=int.Parse(info[0]);height=int.Parse(info[1]);direct=bool.Parse(info[2]);}
            if(iconResult!=1)iconFailures[iconResult]=iconFailures.GetValueOrDefault(iconResult)+1;
            if(image!=null){foreach(var step in steps??[])image=step.Process(image,token);icons++;}
            var origin=app.Source==2?scan.Candidates.First(c=>c.Row==app):null;
            var launch=LaunchEntry(group.Rows,!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000));
            apps.Add(new(group.StableId,table.Create(DisplayName(app.Name,app.Id,packaged)),launch,packaged,image){StartMenuFolder=group.Rows.Select(r=>r.StartMenuFolder).FirstOrDefault(f=>f!=null),SecondaryNames=SecondaryAppNames.Collect(table,DisplayName(app.Name,app.Id,packaged),app.Target,packaged),Target=app.Target,Arguments=app.Args.Length==0?[]:WindowsCommandLine.Split("placeholder.exe "+app.Args)[1..],PortablePath=origin?.Owner,PortableKind=origin?.Kind});
            evidence.Add(new(app.Name,AppDeduplication.Key(app),group.Rows.Select(g=>g.Name).ToArray(),app.IconResource,app.IconIndex,width,height,direct));
        }
        File.WriteAllText(Path.Combine(directory,"catalog-evidence.json"),System.Text.Json.JsonSerializer.Serialize(evidence,CatalogEvidenceJson.Default.ListCatalogEvidence));
        return new(apps.ToArray(),new(shell,links,filtered,candidates.Count-groups.Length,apps.Count,icons,watch.Elapsed.TotalMilliseconds){Aliases=aliases,PortableStatus=PortableCatalog.Counts(scan,groups),TruncatedPortableFolders=scan.Truncated,AcceptedAppsFolder=groups.Count(g=>g.Rows[0].Source==0),AcceptedShortcuts=groups.Count(g=>g.Rows[0].Source==1),UnresolvedIconMetadata=unresolvedMetadata,IconFailures=iconFailures});
    }
}
internal interface ILauncherExecutor
{
    Task OpenAsync(string target,bool packaged,CancellationToken token);
    Task OpenAppAsync(IndexedApp app,CancellationToken token)=>OpenAsync(app.Launch,app.Packaged,token);
    Task OpenComponentAsync(string target,CancellationToken token)=>OpenAsync(target,false,token);
    Task RevealAsync(string path,CancellationToken token);
    Task CopyAsync(string value,CancellationToken token);
    Task CommandAsync(string id,CancellationToken token);
}
internal sealed class WindowsLauncherExecutor(Action<string> showPanel,Func<string,int,int>? copy=null):ILauncherExecutor
{
    static readonly object logLock=new();
    // 失败记录同时落两处：数据目录 logs\launcher.log 为主；它写不进去（被安全软件拦截、目录权限变化等）时
    // 改写到临时目录，保证任何一次「打开失败」都留下原始返回码，不再无迹可查。
    static void LogFailure(int result,string? target)
    {
        string line=$"{DateTime.UtcNow:O} result={result} target={(string.IsNullOrEmpty(target)?"-":target)}\n";
        try{lock(logLock){
            var directory=Path.Combine(Pane.Hosting.RuntimeMode.Current.DataDirectory,"logs");
            Directory.CreateDirectory(directory);
            var file=Path.Combine(directory,"launcher.log");
            if(File.Exists(file)&&new FileInfo(file).Length>=65536)File.Move(file,file+".old",true);
            File.AppendAllText(file,line);
        }}
        catch(Exception error){
            try{File.AppendAllText(Path.Combine(Path.GetTempPath(),"Pane-launcher.log"),line+$"    dataLogError={error.GetType().Name}:{error.HResult:X8}\n");}catch(Exception){}
        }
    }
    internal static void CheckResult(int result,string? target=null)
    {
        if(result==1)return;
        LogFailure(result,target);
        if(result==-1223)throw new System.ComponentModel.Win32Exception(1223);
        if(result==-1460)throw new TimeoutException();
        if(result==-170)throw new InvalidOperationException(Strings.Common_TryAgain);
        if(result<0)throw new System.ComponentModel.Win32Exception(-result);
        throw new InvalidOperationException(Strings.Common_SystemOperationFailed);
    }
    static Task Run(Func<int> action,CancellationToken token,string? target=null)=>LauncherAppOpener.BackgroundAsync(()=>{
        token.ThrowIfCancellationRequested();
        CheckResult(action(),target);
        return Task.CompletedTask;
    },token);
    public Task OpenAsync(string target,bool packaged,CancellationToken token)=>Run(()=>LauncherNative.PaneLauncherOpen(target,packaged?1:0),token,target);

    [DllImport("Pane.Native.dll", CharSet=CharSet.Unicode, CallingConvention=CallingConvention.Cdecl)]
    static extern int PaneLauncherPlainShortcut(string path, string expected, StringBuilder directory, StringBuilder arguments);

    internal static bool ScoopExecutable(string target)
    {
        if (!Path.IsPathFullyQualified(target) || target.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return false;

        // 支持自定义根目录、版本目录以及包内的 bin 等子目录。
        for (var dir = Directory.GetParent(target); dir != null; dir = dir.Parent)
        {
            if (dir.Parent?.Parent?.Name.Equals("apps", StringComparison.OrdinalIgnoreCase) != true) continue;
            if (File.Exists(Path.Combine(dir.FullName, "scoop-install.json")) ||
                (File.Exists(Path.Combine(dir.FullName, "install.json")) && File.Exists(Path.Combine(dir.FullName, "manifest.json"))))
                return true;
        }
        return false;
    }

    internal static ProcessStartInfo? ScoopAppStart(IndexedApp app)
    {
        if (app.Packaged || app.Target is not { Length: > 0 } target) return null;
        if (!app.Launch.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !ScoopExecutable(target))
            return ScoopCursorStart(app);

        var directory = new StringBuilder(32768);
        var arguments = new StringBuilder(32768);
        if (PaneLauncherPlainShortcut(app.Launch, target, directory, arguments) != 1) return null;
        var cwd = Environment.ExpandEnvironmentVariables(directory.ToString());
        if (!Path.IsPathFullyQualified(cwd)) return null;
        return new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = cwd, Arguments = arguments.ToString() };
    }

    // 保留没有快捷方式或安装标记的旧版 Cursor 入口。
    internal static ProcessStartInfo? ScoopCursorStart(IndexedApp app)
    {
        if (app.Packaged || app.Target is not { Length: > 0 } target ||
            !Path.IsPathFullyQualified(target) || target.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetFileName(target).Equals("Cursor.exe", StringComparison.OrdinalIgnoreCase)) return null;

        // 只识别 Scoop 的 apps\<包名>\current 或版本目录，不限定盘符和版本号。
        var directory = Path.GetDirectoryName(target)!;
        var package = Path.GetDirectoryName(directory);
        if (package == null || !Path.GetFileName(package).StartsWith("cursor", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetFileName(Path.GetDirectoryName(package)), "apps", StringComparison.OrdinalIgnoreCase))
            return null;

        var start = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = directory };
        // 参数已按 Windows 命令行规则拆分。不能拼成字符串或从其他同名应用推断配置目录。
        foreach (var argument in app.Arguments) start.ArgumentList.Add(argument);
        return start;
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    public Task OpenAppAsync(IndexedApp app, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return LauncherAppOpener.BackgroundAsync(async () =>
        {
            var start = ScoopAppStart(app);
            token.ThrowIfCancellationRequested();
            if (start == null) { await OpenAsync(app.Launch, app.Packaged, token); return; }
            try
            {
                using var child = Process.Start(start);
                CheckResult(child == null ? 0 : 1, start.FileName);
                // 与 Shell 分支一致，把前台权限交给这一次创建的子进程。
                if (child != null) AllowSetForegroundWindow(child.Id);
            }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 740)
            {
                // CreateProcess 确认未创建进程且需要提升权限，交给 Shell 显示 UAC。
                await OpenAsync(app.Launch, app.Packaged, token);
            }
            catch (System.ComponentModel.Win32Exception error) { CheckResult(-error.NativeErrorCode, start.FileName); }
        }, token);
    }
    // 内置系统组件可能等待用户回应 UAC；保留普通文件打开的超时，组件不按该超时判失败。
    public Task OpenComponentAsync(string target,CancellationToken token)=>Run(()=>LauncherNative.PaneLauncherOpen(target,2),token,target);
    public Task RevealAsync(string path,CancellationToken token)=>Run(()=>LauncherNative.PaneLauncherReveal(path),token,path);
    public Task CopyAsync(string value,CancellationToken token)=>Run(()=>(copy??LauncherNative.PaneLauncherCopy)(value,0),token);
    public Task CommandAsync(string id,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(id is "clipboard" or "settings" or "memo" or "memo-new" or "app-library" or "json"){showPanel("show-"+id);return Task.CompletedTask;}
        int command=id switch{"lock"=>0,"sleep"=>1,"restart"=>2,"shutdown"=>3,"recycle"=>4,"logoff"=>5,"hibernate"=>6,_=>throw new NotSupportedException(id)};
        return Run(()=>LauncherNative.PaneLauncherCommand(command),token);
    }
}
internal sealed class LauncherFileRows(IReadOnlyList<LauncherItem> rows,int total):List<LauncherItem>(rows) { public int Total {get;}=total; }
internal interface ILauncherFiles { Task<IReadOnlyList<LauncherItem>> SearchAsync(string query,int limit,CancellationToken token); }
internal sealed class EverythingSearch(IEverythingIpc? ipc=null, Func<SearchMemory?>? memory=null, Func<FileHabits?>? habits=null, Func<Task<string?>>? near=null):ILauncherFiles,IFileSearchStatus
{
    readonly SemaphoreSlim gate=new(1);readonly object sync=new();
    public FileSearchState State {get;private set;}=FileSearchState.NotRunning;
    public string? Version {get;private set;}
    public event EventHandler? Changed;
    void Set(FileSearchState state,string? version){bool changed;lock(sync){changed=State!=state||Version!=version;State=state;Version=version;}if(changed)Changed?.Invoke(this,EventArgs.Empty);}
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if(!await gate.WaitAsync(0,cancellationToken))return;
        try {await Task.Run(()=>{cancellationToken.ThrowIfCancellationRequested();var v=new int[4];int result=LauncherNative.PaneEverythingVersion(v);Set(result==1?FileSearchState.Ready:result==0?FileSearchState.NotRunning:FileSearchState.Unsupported,result==1?string.Join('.',v):null);},cancellationToken);}finally{gate.Release();}
    }
    public async Task<IReadOnlyList<LauncherItem>> SearchAsync(string query,int limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();if(query.Length<2||!await gate.WaitAsync(0,token))return [];
        try{
            var endpoint = ipc ?? new EverythingIpc();
            EverythingPage page;
            bool rank = FileRanking.Plain(query) && !string.IsNullOrWhiteSpace(query);
            if (rank)
            {
                string? folder = near == null ? null : await CurrentFolder.Within(near(),30,token).ConfigureAwait(false);
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
                budget.CancelAfter(150);
                try
                {
                    var head = await FileRanking.HeadAsync(endpoint,query.Trim(),q => q,memory?.Invoke()?.FileIds(query) ?? [],budget.Token,150,true,125,
                        near: folder, opened: habits?.Invoke()?.Current, acceptOpened: _ => true).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    page = new(head.Items.Take(limit).ToArray(),head.Total);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return []; }
            }
            else page = await endpoint.QueryAsync(query,0,limit,1,token,150).ConfigureAwait(false);
            return new LauncherFileRows(page.Items.Select(hit=>FileSource.Item(hit,LauncherGroups.Files,rank ? hit.Highlights : FileSearch.Highlights(hit.Name,query))).ToArray(),page.Total);
        }catch(TimeoutException){return [];}
        catch(FileSearchUnavailableException){Set(FileSearchState.Unsupported,null);return [];}
        finally{gate.Release();}
    }
}
