using System.Globalization;
using System.Text;
using Pane.Contracts;
namespace Pane.Services.Launcher;

internal sealed class PinyinTable
{
    internal static int Loads;
    // 多个命令来源和应用库共用一份只读表。按码点高位分配页，相同的读音组合共用数组。
    sealed record Reading(string[] Full,string[] Initials);
    static readonly Lazy<Reading?[][]> shared = new(Load);
    readonly Reading?[][] pages = shared.Value;

    static Reading?[][] Load()
    {
        Interlocked.Increment(ref Loads);
        var pages = new Reading?[0x1100][];
        var groups = new Dictionary<string,Reading>(StringComparer.Ordinal);
        var lookup = groups.GetAlternateLookup<ReadOnlySpan<char>>();
        var data = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"LauncherData","pinyin.tsv"));
        foreach (var line in data.AsSpan().EnumerateLines())
        {
            if (line.IsEmpty) continue;
            int tab = line.IndexOf('\t');
            if (tab <= 0) throw new InvalidDataException("拼音表缺少码点或分隔符");
            int code = int.Parse(line[..tab], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var key = line[(tab+1)..];
            if (!lookup.TryGetValue(key, out var reading))
            {
                string text = key.ToString();
                string[] full = text.Split(',');
                reading = new(full, full.Select(s => s[..1]).Distinct().ToArray());
                groups.Add(text, reading);
            }
            (pages[code >> 8] ??= new Reading?[256])[code & 255] = reading;
        }
        for (int i = 0; i < 128; i++)
        {
            string[] literal = [char.ToLowerInvariant((char)i).ToString()];
            (pages[0] ??= new Reading?[256])[i] ??= new(literal, literal);
        }
        return pages;
    }
    public SearchName Create(string name)
    {
        var tokens=new List<NameToken>(name.Length);int offset=0;
        foreach(var rune in name.EnumerateRunes()) {
            if(!Rune.IsWhiteSpace(rune)) {
                if (pages[rune.Value >> 8]?[rune.Value & 255] is { } reading)
                    tokens.Add(new(offset,rune.Utf16SequenceLength,reading.Full,reading.Initials));
                else
                {
                    string literal = rune.ToString().ToLowerInvariant();
                    tokens.Add(new(offset,rune.Utf16SequenceLength,[literal],[literal[..1]]));
                }
            }
            offset+=rune.Utf16SequenceLength;
        }
        return new(name,tokens.ToArray());
    }
    public SearchName CreateLocalized(string display, string simplified) => Create(simplified).WithDisplayName(display);
}
internal sealed record NameToken(int Offset,int Length,string[] Full,string[] Initials);
internal sealed record NameMatch(int Score,IReadOnlyList<TextSpan> Spans)
{
    // 文字整名和开头命中最优先，其次是连续文字和拼音，再是离散字符。
    public int Band => Score >= 100 ? 2 : Score >= 35 ? 1 : 0;
}
internal sealed class SearchName
{
    public SearchName(string name,NameToken[] tokens)
    {
        Name=name;
        Tokens=tokens;
        lower=name.ToLowerInvariant();
        characters=Characters(lower,tokens);
        wordInitials=WordInitials(tokens);
    }
    bool phoneticHighlights = true;
    // 简繁标题长度不同时不把简体位置套到显示文字上；直接文字匹配仍有正常高亮。
    public SearchName WithDisplayName(string display) => new(display, Tokens) { phoneticHighlights = display.Length == Name.Length };
    public string Name {get;}
    readonly string lower;
    // 位图只用于排除不可能命中的名称。简繁显示名、原文、多音字和缩写都必须覆盖。
    readonly ulong characters;
    static ulong Characters(string name, NameToken[] tokens)
    {
        ulong mask=0;
        foreach(char ch in name)mask |= 1UL << ch;
        foreach(var token in tokens)
        {
            foreach(string text in token.Full)
                foreach(char ch in text)mask |= 1UL << ch;
            foreach(string text in token.Initials)
                foreach(char ch in text)mask |= 1UL << ch;
        }
        return mask;
    }
    public NameToken[] Tokens {get;}
    internal string SortKey()
    {
        var key = new StringBuilder();
        int end = 0;
        foreach (var token in Tokens)
        {
            if (token.Offset > end && token.Offset <= Name.Length) key.Append(Name.AsSpan(end,token.Offset-end));
            key.Append(token.Full[0]);
            end = token.Offset + token.Length;
        }
        if (end < Name.Length) key.Append(Name.AsSpan(end));
        return key.ToString();
    }
    readonly NameToken[]? wordInitials;
    static NameToken[]? WordInitials(NameToken[] tokens)
    {
        List<NameToken>? result = null;
        for (int i = 1; i < tokens.Length; i++)
        {
            if (Latin(tokens[i]) && Latin(tokens[i-1]) && tokens[i-1].Offset+1 == tokens[i].Offset)
                result ??= [.. tokens.AsSpan(0,i)];
            else result?.Add(tokens[i]);
        }
        return result?.ToArray();
    }
    static bool Latin(NameToken t)=>t.Length==1&&t.Full.Length==1&&t.Full[0].Length==1&&t.Full[0][0] is >= 'a' and <= 'z';
    public NameMatch? Match(string query)
    {
        var q=query.ToLowerInvariant();if(q.Length==0)return null;
        foreach(char ch in q)if((characters & (1UL << ch))==0)return null;
        int i=lower.IndexOf(q,StringComparison.Ordinal);
        if(i==0)return new(100,[new(0,q.Length)]);
        var spans=Initials(q,true);if(spans!=null)return new(90,phoneticHighlights?spans:[]);
        if(i>=0)return new(70,[new(i,q.Length)]);
        spans=Phonetic(q,false,true);if(spans!=null)return new(60,phoneticHighlights?spans:[]);
        spans=Initials(q,false);if(spans!=null)return new(45,phoneticHighlights?spans:[]);
        spans=Phonetic(q,false,false);if(spans!=null)return new(35,phoneticHighlights?spans:[]);
        if(q.Length<2 || q.Length>lower.Length)return null;
        int cursor=0;
        foreach(char ch in q)
        {
            int next=lower.IndexOf(ch,cursor);
            if(next<0)return null;
            cursor=next+1;
        }
        // 只在确认离散匹配成功后构造高亮区间。
        var hits=new List<TextSpan>();
        for(int n=0,j=0;n<cursor;n++)if(lower[n]==q[j]){Append(hits,new(n,1));j++;}
        return new(10,hits);
    }
    IReadOnlyList<TextSpan>? Initials(string q,bool prefix) =>
        Phonetic(q,true,prefix) ?? (wordInitials==null ? null : Phonetic(q,true,prefix,wordInitials));
    IReadOnlyList<TextSpan>? Phonetic(string q,bool initials,bool prefix,NameToken[]? selected=null)
    {
        var tokens=selected??Tokens;
        // 按查询推进读音图，不展开多音字的笛卡尔积；失败状态合并，避免指数增长。
        HashSet<(int,int)>? failed=null;
        for(int start=0;start<tokens.Length;start++) {
            foreach(var reading in initials?tokens[start].Initials:tokens[start].Full)
                for(int offset=0;offset<(prefix?1:reading.Length);offset++) {
                    int take=Math.Min(reading.Length-offset,q.Length);
                    if(!q.AsSpan(0,take).SequenceEqual(reading.AsSpan(offset,take)))continue;
                    int end=take==q.Length?start:Walk(start+1,take);
                    if(end>=0)
                    {
                        if(start==end)return [new(tokens[start].Offset,tokens[start].Length)];
                        var hits=new List<TextSpan>();
                        for(int i=start;i<=end;i++)Append(hits,new(tokens[i].Offset,tokens[i].Length));
                        return hits;
                    }
                }
            if(prefix)break;
        }
        return null;
        int Walk(int index,int position) {
            if(index>=tokens.Length)return -1;
            // 首字母已去重且长度为一；只有全拼的多音分支才需要记录访问状态。
            if(!initials && tokens[index].Full.Length>1 && !(failed??=[]).Add((index,position)))return -1;
            foreach(var reading in initials?tokens[index].Initials:tokens[index].Full) {
                int take=Math.Min(reading.Length,q.Length-position);
                if(!q.AsSpan(position,take).SequenceEqual(reading.AsSpan(0,take)))continue;
                if(position+take==q.Length)return index;
                int result=Walk(index+1,position+take);if(result>=0)return result;
            }
            return -1;
        }
    }
    static void Append(List<TextSpan> output,TextSpan s)
    {
        if(output.Count>0&&output[^1].Start+output[^1].Length==s.Start)
            output[^1]=output[^1] with{Length=output[^1].Length+s.Length};
        else output.Add(s);
    }
}
