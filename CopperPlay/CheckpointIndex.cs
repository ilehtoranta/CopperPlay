using System.Security.Cryptography;
using System.Text;

namespace CopperPlay;

/// <summary>Version must change whenever the source metadata changes.</summary>
public sealed record CheckpointStamp(int Id, long Version, int Length);
public sealed record IndexedCheckpoint(CheckpointStamp Stamp, byte[] Metadata);
public sealed record CheckpointPage(IndexedCheckpoint[] Entries, int Reused, bool Changed);

/// <summary>A disposable cache of checkpoint metadata. Pass one bounded page at a time.
/// The current source manifest always determines membership, including deletions.</summary>
public static class CheckpointIndex
{
    const int Magic = 0x43504901;
    const int MaxEntries = 65536, MaxBytes = 64 * 1024 * 1024;
    const int DigestBytes = 32;

    static void Check(string scope, IReadOnlyList<CheckpointStamp> stamps)
    {
        if (string.IsNullOrWhiteSpace(scope) || scope.Length > 512 || stamps.Count > MaxEntries ||
            stamps.Any(s => s == null || s.Id < 0 || s.Length < 0) ||
            stamps.Sum(s => (long)s.Length) > MaxBytes ||
            stamps.Select(s => s.Id).Distinct().Count() != stamps.Count)
            throw new ArgumentException("Expected a bounded page with distinct checkpoint IDs.");
    }

    public static byte[] Encode(string scope, IReadOnlyList<IndexedCheckpoint> entries)
    {
        Check(scope, entries.Select(e => e.Stamp).ToArray());
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, true);
        writer.Write(Magic);
        writer.Write(scope);
        writer.Write(entries.Count);
        foreach (var e in entries)
        {
            if (e.Metadata.Length != e.Stamp.Length) throw new InvalidDataException("Metadata length changed.");
            writer.Write(e.Stamp.Id);
            writer.Write(e.Stamp.Version);
            writer.Write(e.Stamp.Length);
            writer.Write(e.Metadata);
        }
        writer.Flush();
        buffer.Write(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        return buffer.ToArray();
    }

    static Dictionary<int, IndexedCheckpoint>? Decode(string scope, byte[]? page)
    {
        if (page == null || page.Length < DigestBytes + 9 ||
            page.Length > MaxBytes + MaxEntries * 16 + 4096) return null;
        int end = page.Length - DigestBytes;
        if (!SHA256.HashData(page.AsSpan(0, end)).AsSpan().SequenceEqual(page.AsSpan(end))) return null;
        using var input = new MemoryStream(page, 0, end, false);
        using var reader = new BinaryReader(input, Encoding.UTF8);
        try
        {
            if (reader.ReadInt32() != Magic || reader.ReadString() != scope) return null;
            int count = reader.ReadInt32();
            if (count is < 0 or > MaxEntries) return null;
            var entries = new Dictionary<int, IndexedCheckpoint>();
            for (int i = 0; i < count; i++)
            {
                var stamp = new CheckpointStamp(reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32());
                if (stamp.Id < 0 || stamp.Length < 0 || stamp.Length > end - input.Position ||
                    !entries.TryAdd(stamp.Id, new(stamp, reader.ReadBytes(stamp.Length)))) return null;
            }
            return input.Position == end ? entries : null;
        }
        catch (Exception e) when (e is IOException or FormatException) { return null; }
    }

    /// <summary>Read only missing or modified entries. The loader must verify the source
    /// still matches its stamp. Set parallelism above one only for thread-safe loaders.</summary>
    public static CheckpointPage Refresh(string scope, IEnumerable<CheckpointStamp> manifest, byte[]? cached,
        Func<CheckpointStamp, byte[]> load, int parallelism = 1, CancellationToken cancel = default)
    {
        if (parallelism < 1) throw new ArgumentOutOfRangeException(nameof(parallelism));
        cancel.ThrowIfCancellationRequested();
        var stamps = manifest.Take(MaxEntries + 1).ToArray();
        Check(scope, stamps);
        var old = Decode(scope, cached);
        var entries = new IndexedCheckpoint[stamps.Length];
        int reused = 0;
        void Fill(int i)
        {
            cancel.ThrowIfCancellationRequested();
            var stamp = stamps[i];
            if (old != null && old.TryGetValue(stamp.Id, out var item) && item.Stamp == stamp)
            {
                entries[i] = item;
                Interlocked.Increment(ref reused);
                return;
            }
            var bytes = load(stamp);
            if (bytes == null || bytes.Length != stamp.Length)
                throw new InvalidDataException("Checkpoint changed during indexing.");
            entries[i] = new(stamp, bytes);
        }
        if (parallelism == 1) for (int i = 0; i < stamps.Length; i++) Fill(i);
        else Parallel.For(0, stamps.Length, new ParallelOptions
            { MaxDegreeOfParallelism = parallelism, CancellationToken = cancel }, Fill);
        cancel.ThrowIfCancellationRequested();
        return new(entries, reused, old == null || old.Count != reused || reused != stamps.Length);
    }
}
