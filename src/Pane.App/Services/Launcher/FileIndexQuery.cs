using System.Collections.Frozen;
using System.IO.Enumeration;
using Pane.Contracts;

namespace Pane.Services.Launcher;

// 一次顺序读同时得到各分类总数和当前页。只给进入候选堆的记录分配完整路径和 FileHit。
internal sealed class FileIndexQuery
{
    readonly FileQuery query;
    readonly string[] words;
    readonly bool wildcard, pathQuery;
    readonly string[] learned;
    readonly int[] counts = new int[Enum.GetValues<FileCategory>().Length];
    readonly int skip, take;
    readonly Top files;
    readonly Top? directories;
    readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    readonly string? near;
    readonly FrozenDictionary<string, OpenedFile>? opened;
    readonly FrozenDictionary<string,int>? openCounts;
    readonly HashSet<string> removed;
    readonly HashSet<string> removedTrees;
    readonly bool listing;
    internal uint Mask { get; }
    internal string? Prefix => !listing && !pathQuery && !wildcard && words is [var word] && word.Length is >= 2 and <= 256 ? word : null;
    internal bool BlockMatched { get; set; }

    internal FileIndexQuery(FileQuery query, int offset, int count, string[] ids, bool dialog, bool listing,
        HashSet<string> removed, HashSet<string> removedTrees, FrozenDictionary<string, OpenedFile>? opened = null,
        FrozenDictionary<string,int>? openCounts = null)
    {
        this.query = query;
        near = FileRanking.NearPrefix(query.Near);
        this.opened = opened;
        this.openCounts = openCounts;
        this.removed = removed;
        this.removedTrees = removedTrees;
        this.listing = listing;
        skip = offset;
        take = count;
        learned = ids;
        files = new(checked(skip + take), query, listing);
        directories = dialog ? new(8, query, false) : null;
        var text = query.Text.Trim().Replace('/', '\\');
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        pathQuery = text.Contains('\\');
        wildcard = text.IndexOfAny(['*','?']) >= 0;
        words = listing ? [] : pathQuery || wildcard ? [text] : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (!pathQuery && !wildcard)
            foreach (var word in words) Mask |= FileIndexStorage.Mask(word);
    }

    internal void Indexed(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long size, long ticks)
        => Consider(directory, name, size, ticks, true);

    internal void Live(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long size, long ticks)
        => Consider(directory, name, size, ticks, false);

    void Consider(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long size, long ticks, bool indexed)
    {
        bool folder = size < 0;
        int tier = 4;
        string? path = null;
        if (pathQuery && !listing && !MatchesPath(directory,name,words[0],wildcard)) return;
        foreach (string word in words)
        {
            if (pathQuery) break;
            ReadOnlySpan<char> field = name;
            if (wildcard)
            {
                if (!FileSystemName.MatchesSimpleExpression(word, field, true)) return;
                continue;
            }
            int pos = field.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (pos < 0) return;
            tier = Math.Min(tier, pos == 0 ? (field.Length == word.Length ? 4 : 3)
                : !char.IsLetterOrDigit(field[pos - 1]) || char.IsLower(field[pos - 1]) && char.IsUpper(field[pos]) ? 2 : 1);
        }
        // 记录位置要早于分类、扩展名与变更过滤，下一次搜索可能来自不同窗口。
        BlockMatched = true;
        if (!folder && query.FoldersOnly) return;
        var ext = Path.GetExtension(name);
        if (!folder && query.Extensions is { } allowed)
        {
            bool found = false;
            if (ext.Length > 1)
                for (int i = 0; i < allowed.Count; i++)
                    if (ext[1..].Equals(allowed[i], StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            if (!found) return;
        }
        if (indexed && (removed.Count > 0 || removedTrees.Count > 0))
        {
            if (Contains(removed, directory, name)) return;
            for (var parent = directory; removedTrees.Count != 0 && !parent.IsEmpty; parent = Path.GetDirectoryName(parent))
                if (removedTrees.GetAlternateLookup<ReadOnlySpan<char>>().Contains(parent)) return;
        }
        FileCategory category = folder ? FileCategory.Folder : FileSearch.Category(ext);
        counts[0]++;
        if (category != FileCategory.All) counts[(int)category]++;
        if (query.Category != FileCategory.All && category != query.Category) return;
        var target = folder && directories != null ? directories : files;
        if (target.Limit == 0) return;
        long score = query.Sort switch
        {
            FileSort.Modified => ticks,
            FileSort.Size => size,
            FileSort.OpenCount when openCounts is { Count: > 0 } => CountOpens(directory,name),
            _ => 0
        };
        if (query.Sort == FileSort.Relevance && !listing)
        {
            int depth = 0;
            bool clutter = false;
            // 与外部搜索的权重一致。本机索引用两倍整数分数保留半分，扫描时直接比较目录切片。
            int proximity = near == null ? 0 : directory.Equals(near.AsSpan(0,near.Length-1),StringComparison.OrdinalIgnoreCase)
                ? 120 : directory.StartsWith(near,StringComparison.OrdinalIgnoreCase) ? 80 : 0;
            foreach (var range in directory.Split('\\'))
            {
                var part = directory[range];
                depth++;
                if ((proximity == 0 || range.Start.Value >= near!.Length) && FileRanking.IsClutter(part)) clutter = true;
            }
            long age = (now.Ticks - ticks) / TimeSpan.TicksPerDay;
            score = tier * 200 + proximity * 2 - (clutter ? 300 : 0) - 4 * Math.Min(depth,10)
                - Math.Clamp(name.Length - query.Text.Length,0,30) + (age < 1 ? 20 : age < 7 ? 12 : age < 30 ? 6 : 0);
            if (opened is { Count: > 0 }) score += 2 * HistoryScore(directory,name);
            foreach (var id in learned)
                if (id.StartsWith("file:", StringComparison.Ordinal) && Path.GetFileName(id.AsSpan(5)).Equals(name,StringComparison.OrdinalIgnoreCase)
                    && id.AsSpan(5).Equals(path ??= Path.Join(directory,name),StringComparison.OrdinalIgnoreCase)) { score += 2000; break; }
        }
        target.Add(directory,name,path,category,size,ticks,score);
    }

    int CountOpens(ReadOnlySpan<char> directory, ReadOnlySpan<char> name)
    {
        int length = directory.Length + name.Length + 1;
        Span<char> path = length <= 512 ? stackalloc char[length] : new char[length];
        return Path.TryJoin(directory,name,path,out int n) && openCounts!.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(path[..n],out int count)
            ? count : 0;
    }

    int HistoryScore(ReadOnlySpan<char> directory, ReadOnlySpan<char> name)
    {
        int length = directory.Length + name.Length + 1;
        Span<char> path = length <= 512 ? stackalloc char[length] : new char[length];
        return Path.TryJoin(directory,name,path,out int n) && opened!.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(path[..n],out var file)
            ? FileRanking.OpenedScore(file,now) : 0;
    }

    static bool MatchesPath(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, string text, bool wildcard)
    {
        int length = directory.Length + name.Length + 1;
        Span<char> path = length <= 512 ? stackalloc char[length] : new char[length];
        return Path.TryJoin(directory,name,path,out int n) && (wildcard
            ? FileSystemName.MatchesSimpleExpression(text,path[..n],true)
            : path[..n].Contains(text,StringComparison.OrdinalIgnoreCase));
    }

    static bool Contains(HashSet<string> paths, ReadOnlySpan<char> directory, ReadOnlySpan<char> name)
    {
        if (paths.Count == 0) return false;
        int length = directory.Length + name.Length + 1;
        Span<char> path = length <= 512 ? stackalloc char[length] : new char[length];
        return Path.TryJoin(directory, name, path, out int n) && paths.GetAlternateLookup<ReadOnlySpan<char>>().Contains(path[..n]);
    }

    internal FilePage Result()
    {
        var items = files.Sorted().Skip(skip).Take(take);
        if (directories != null) items = directories.Sorted().Concat(items);
        var hits = items.Select(h => listing || wildcard || pathQuery ? h : FileRanking.Highlight(h, query.Text)).ToArray();
        return new(hits, counts[(int)query.Category], Enum.GetValues<FileCategory>().ToDictionary(c => c, c => counts[(int)c]));
    }

    sealed class Top(int limit, FileQuery query, bool listing) : IComparer<(FileHit Hit,long Score)>
    {
        PriorityQueue<FileHit,(FileHit Hit,long Score)>? queue;
        public int Limit => limit;

        public int Compare((FileHit Hit,long Score) x, (FileHit Hit,long Score) y)
        {
            return Compare(Path.GetDirectoryName(x.Hit.Path.AsSpan()), x.Hit.Name, x.Score, y);
        }

        // 堆顶是当前页最差的一项。入堆前与堆内使用同一规则，平局按名称和所在目录稳定分页。
        int Compare(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long score, (FileHit Hit,long Score) other)
        {
            // 大多数候选的分数或名称足以判断是否入堆，只有比较路径时才拆出父目录。
            int order = query.Sort switch
            {
                FileSort.Name => name.CompareTo(other.Hit.Name,StringComparison.OrdinalIgnoreCase),
                FileSort.Path => directory.CompareTo(Path.GetDirectoryName(other.Hit.Path.AsSpan()),StringComparison.OrdinalIgnoreCase),
                _ => score.CompareTo(other.Score)
            };
            if (order != 0)
            {
                // 文件夹没有大小，始终放在有大小的文件之后。
                if (query.Sort == FileSort.Size && (score < 0 || other.Score < 0)) return order;
                return query.Sort == FileSort.Relevance || query.IsDescending ? order : -order;
            }
            if (query.Sort == FileSort.Relevance && !listing) order = other.Hit.Name.Length.CompareTo(name.Length);
            if (order == 0) order = other.Hit.Name.AsSpan().CompareTo(name,StringComparison.OrdinalIgnoreCase);
            if (order == 0) order = Path.GetDirectoryName(other.Hit.Path.AsSpan()).CompareTo(directory,StringComparison.OrdinalIgnoreCase);
            return order;
        }

        public void Add(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, string? path, FileCategory category, long size, long ticks, long score)
        {
            queue ??= new(this);
            if (queue.Count == limit)
            {
                queue.TryPeek(out _, out var worst);
                if (Compare(directory,name,score,worst) <= 0) return;
                queue.Dequeue();
            }
            var hit = new FileHit(path ?? Path.Join(directory,name), name.ToString(), category, size < 0 ? null : size,
                ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTimeOffset(ticks,TimeSpan.Zero) : null)
                { OpenCount = query.Sort == FileSort.OpenCount ? (uint)score : null };
            queue.Enqueue(hit,(hit,score));
        }

        public IEnumerable<FileHit> Sorted()
        {
            if (queue == null) return [];
            var result = new FileHit[queue.Count];
            for (int i = result.Length - 1; i >= 0; i--) result[i] = queue.Dequeue();
            return result;
        }
    }
}
