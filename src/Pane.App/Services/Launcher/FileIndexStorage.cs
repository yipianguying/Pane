using System.Buffers;
using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Pane.Services.Launcher;

// Windows 小端。每块独立，父路径只写一次。读写各用一块缓冲，不把索引映射到常驻工作集。
internal static class FileIndexStorage
{
    const int BlockSize = 256 * 1024;
    const int Magic = 0x31464E50; // PNF1
    const int Header = 24;

    internal static uint Mask(ReadOnlySpan<char> name)
    {
        // 英文二元组忽略大小写，汉字按单字预筛。最终仍按 OrdinalIgnoreCase 精确核对。
        uint mask = 0;
        for (int i = 0; i < name.Length; i++)
        {
            int b = name[i];
            if (b is >= 0x3400 and <= 0x9fff) mask |= 1u << (24 + (b & 7));
            if (i > 0 && (name[i - 1] | b) < 128)
                mask |= 1u << (((name[i - 1] | 32) * 13 + (b | 32)) % 24);
        }
        return mask;
    }

    internal static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true, AttributesToSkip = 0, BufferSize = 16384
    };

    internal delegate void Visitor(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long size, long ticks);
    internal static void Walk(string root, string excluded, Visitor visit, CancellationToken token, bool recurse = true)
    {
        // 深度优先，避免广度优先遍历同时打开大量目录句柄。
        var stack = new Stack<IEnumerator<string?>>();
        void Push(string directory)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var entries = new FileSystemEnumerable<string?>(directory, (ref FileSystemEntry entry) =>
                {
                    token.ThrowIfCancellationRequested();
                    bool folder = entry.IsDirectory;
                    if (folder && (entry.FileName.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase) ||
                                   entry.FileName.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase))) return null;
                    bool descend = folder && recurse && (entry.Attributes & FileAttributes.ReparsePoint) == 0;
                    string? next = descend ? entry.ToFullPath() : null;
                    if (next != null && next.Equals(excluded, StringComparison.OrdinalIgnoreCase)) return null;
                    visit(directory, entry.FileName, folder ? -1 : entry.Length, entry.LastWriteTimeUtc.UtcTicks);
                    return next;
                }, Options);
                stack.Push(entries.GetEnumerator());
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or PathTooLongException) { }
        }
        try
        {
            Push(root);
            while (stack.TryPeek(out var entries))
            {
                bool more;
                try { more = entries.MoveNext(); }
                catch (Exception e) when (e is UnauthorizedAccessException or DirectoryNotFoundException or PathTooLongException)
                { more = false; }
                if (!more) stack.Pop().Dispose();
                else if (entries.Current is { } next) Push(next);
            }
        }
        finally { while (stack.TryPop(out var pending)) pending.Dispose(); }
    }

    internal sealed class Writer(Stream stream)
    {
        readonly byte[] buffer = new byte[BlockSize];
        int used;
        string? parent;
        public long Count { get; private set; }

        public void Write(ReadOnlySpan<char> directory, ReadOnlySpan<char> name, long size, long ticks)
        {
            if (used + 4 + directory.Length * 2 + Header + name.Length * 2 > BlockSize) Flush();
            if (!directory.SequenceEqual(parent))
            {
                parent = directory.ToString();
                Put(-directory.Length);
                PutText(directory);
            }
            Put(name.Length);
            Put(Mask(name));
            Put(size);
            Put(ticks);
            PutText(name);
            Count++;
        }

        void Put<T>(T value) where T : unmanaged
        {
            MemoryMarshal.Write(buffer.AsSpan(used), in value);
            used += System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
        }

        void PutText(ReadOnlySpan<char> text)
        {
            MemoryMarshal.AsBytes(text).CopyTo(buffer.AsSpan(used));
            used += text.Length * 2;
        }

        public void Flush()
        {
            if (used == 0) return;
            stream.Write(BitConverter.GetBytes(used));
            stream.Write(buffer.AsSpan(0, used));
            used = 0;
            parent = null;
        }

        public void Finish()
        {
            Flush();
            stream.Write(BitConverter.GetBytes(Magic));
            stream.Write(BitConverter.GetBytes(Count));
            stream.Flush();
        }
    }

    internal static FileStream Open(string path, out long count)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.SequentialScan);
        try
        {
            Span<byte> footer = stackalloc byte[12];
            if (stream.Length < 12) throw new InvalidDataException();
            stream.Seek(-12, SeekOrigin.End);
            stream.ReadExactly(footer);
            count = BitConverter.ToInt64(footer[4..]);
            if (BitConverter.ToInt32(footer) != Magic || count < 0 || count > stream.Length / Header) throw new InvalidDataException();
            stream.Position = 0;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    internal static List<long>? Read(FileStream stream, FileIndexQuery query, CancellationToken token, long? published, List<long>? candidates)
    {
        uint mask = query.Mask;
        List<long>? hits = published == null && query.Prefix != null ? new() : null;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BlockSize);
        try
        {
            long end = published ?? stream.Length - 12;
            Span<byte> size = stackalloc byte[4];
            int cursor = 0;
            while (candidates != null ? cursor < candidates.Count : stream.Position < end)
            {
                token.ThrowIfCancellationRequested();
                if (candidates != null) stream.Position = candidates[cursor++];
                long start = stream.Position;
                query.BlockMatched = false;
                stream.ReadExactly(size);
                int length = BitConverter.ToInt32(size);
                if (length <= 0 || length > BlockSize || stream.Position + length > end) throw new InvalidDataException();
                var block = buffer.AsSpan(0, length);
                stream.ReadExactly(block);
                ReadOnlySpan<char> directory = default;
                while (!block.IsEmpty)
                {
                    if (block.Length < 4) throw new InvalidDataException();
                    int n = BitConverter.ToInt32(block);
                    if (n is 0 or < -32767 or > 32767) throw new InvalidDataException();
                    if (n < 0)
                    {
                        if (4 - n * 2 > block.Length) throw new InvalidDataException();
                        directory = MemoryMarshal.Cast<byte, char>(block.Slice(4, -n * 2));
                        block = block[(4 - n * 2)..];
                        continue;
                    }
                    int bytes = Header + n * 2;
                    if (directory.IsEmpty || bytes > block.Length) throw new InvalidDataException();
                    if ((BitConverter.ToUInt32(block[4..]) & mask) == mask)
                        query.Indexed(directory, MemoryMarshal.Cast<byte, char>(block.Slice(Header, n * 2)),
                            BitConverter.ToInt64(block[8..]), BitConverter.ToInt64(block[16..]));
                    block = block[bytes..];
                }
                if (hits != null && query.BlockMatched)
                {
                    if (hits.Count < 1024) hits.Add(start);
                    else hits = null;
                }
            }
            return hits;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }
}
