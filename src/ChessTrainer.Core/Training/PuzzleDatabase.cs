using System.Text;

namespace ChessTrainer.Core.Training;

/// <summary>
/// The Lichess puzzles in a compact file of their own: a theme list, then one record per puzzle (sorted by rating).
/// Opening reads only ratings and theme masks into memory; a puzzle's text is read from disk when it is picked.
/// </summary>
public sealed class PuzzleDatabase : IDisposable
{
    private const int Magic = 0x5A505443; // "CTPZ"
    private const int Version = 1;
    public const int MaxThemes = 128;

    private readonly FileStream _file;
    private readonly BinaryReader _reader;
    private readonly long[] _offsets;
    private readonly short[] _ratings;
    private readonly ulong[] _themesLow, _themesHigh;
    private Dictionary<string, int>? _byId;
    private readonly object _lock = new();

    public IReadOnlyList<string> ThemeNames { get; }
    public int Count => _offsets.Length;

    private PuzzleDatabase(FileStream file, BinaryReader reader, List<string> themes, long[] offsets, short[] ratings, ulong[] low, ulong[] high)
    {
        _file = file;
        _reader = reader;
        ThemeNames = themes;
        _offsets = offsets;
        _ratings = ratings;
        _themesLow = low;
        _themesHigh = high;
    }

    public static PuzzleDatabase Open(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadInt32() != Magic || reader.ReadInt32() != Version) throw new InvalidDataException("Not a puzzle file of this version.");
        int themeCount = reader.ReadInt32();
        var themes = new List<string>(themeCount);
        for (int i = 0; i < themeCount; i++) themes.Add(reader.ReadString());
        int count = reader.ReadInt32();
        var offsets = new long[count];
        var ratings = new short[count];
        var low = new ulong[count];
        var high = new ulong[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = file.Position;
            ratings[i] = reader.ReadInt16();
            low[i] = reader.ReadUInt64();
            high[i] = reader.ReadUInt64();
            int length = reader.ReadUInt16();
            file.Seek(length, SeekOrigin.Current);
        }
        return new PuzzleDatabase(file, reader, themes, offsets, ratings, low, high);
    }

    /// <summary>The bit mask for a set of themes (unknown names are ignored).</summary>
    public (ulong Low, ulong High) Mask(IEnumerable<string> themes)
    {
        ulong low = 0, high = 0;
        foreach (string theme in themes)
        {
            int i = ((List<string>)ThemeNames).IndexOf(theme);
            if (i < 0) continue;
            if (i < 64) low |= 1UL << i;
            else high |= 1UL << (i - 64);
        }
        return (low, high);
    }

    /// <summary>How many puzzles a theme has within a rating range (for the list).</summary>
    public int CountWith(int theme, int minRating, int maxRating)
    {
        var (from, to) = Range(minRating, maxRating);
        int n = 0;
        for (int i = from; i < to; i++)
            if (HasTheme(i, theme)) n++;
        return n;
    }

    /// <summary>
    /// A random puzzle within the rating range that has at least one of the themes (any when the mask is empty),
    /// skipping the given ids. Null when none fits.
    /// </summary>
    public Puzzle? Random(int minRating, int maxRating, (ulong Low, ulong High) mask, ISet<string>? skip = null, Random? random = null)
    {
        random ??= System.Random.Shared;
        var (from, to) = Range(minRating, maxRating);
        if (to <= from) return null;
        bool any = mask.Low == 0 && mask.High == 0;
        // Try random picks first (fast for common themes), then walk from a random start.
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int i = random.Next(from, to);
            if (!any && (_themesLow[i] & mask.Low) == 0 && (_themesHigh[i] & mask.High) == 0) continue;
            var puzzle = Read(i);
            if (skip == null || !skip.Contains(puzzle.Id)) return puzzle;
        }
        int start = random.Next(from, to);
        for (int k = 0; k < to - from; k++)
        {
            int i = from + (start - from + k) % (to - from);
            if (!any && (_themesLow[i] & mask.Low) == 0 && (_themesHigh[i] & mask.High) == 0) continue;
            var puzzle = Read(i);
            if (skip == null || !skip.Contains(puzzle.Id)) return puzzle;
        }
        return null;
    }

    public Puzzle? ById(string id)
    {
        lock (_lock)
        {
            if (_byId == null)
            {
                _byId = new Dictionary<string, int>(Count, StringComparer.Ordinal);
                for (int i = 0; i < Count; i++) _byId[ReadUnlocked(i).Id] = i;
            }
        }
        return _byId.TryGetValue(id, out int index) ? Read(index) : null;
    }

    public int RatingAt(int index) => _ratings[index];

    public Puzzle At(int index) => Read(index);

    /// <summary>Every puzzle that comes from a named opening, with its start position and Lichess opening tag.</summary>
    public IEnumerable<(int Index, string Fen, string Tag)> OpeningPuzzles()
    {
        // A stream of its own, so puzzles can be picked while this runs.
        using var file = new FileStream(_file.Name, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        if (Count > 0) file.Seek(_offsets[0], SeekOrigin.Begin);
        var head = new byte[20];
        var text = new byte[ushort.MaxValue];
        for (int i = 0; i < Count; i++)
        {
            file.ReadExactly(head);
            int length = head[18] | head[19] << 8;
            file.ReadExactly(text, 0, length);
            if (length == 0 || text[length - 1] == '|') continue; // no opening
            var parts = Encoding.UTF8.GetString(text, 0, length).Split('|');
            if (parts.Length > 3) yield return (i, parts[1], parts[3]);
        }
    }

    private bool HasTheme(int i, int theme) =>
        theme < 64 ? (_themesLow[i] & (1UL << theme)) != 0 : (_themesHigh[i] & (1UL << (theme - 64))) != 0;

    /// <summary>The index range [from, to) of puzzles rated within the bounds (the file is sorted by rating).</summary>
    private (int From, int To) Range(int minRating, int maxRating)
    {
        int from = LowerBound(minRating), to = LowerBound(maxRating + 1);
        return (from, to);
    }

    private int LowerBound(int rating)
    {
        int lo = 0, hi = _ratings.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (_ratings[mid] < rating) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private Puzzle Read(int index)
    {
        lock (_lock) return ReadUnlocked(index);
    }

    private Puzzle ReadUnlocked(int index)
    {
        _file.Seek(_offsets[index], SeekOrigin.Begin);
        int rating = _reader.ReadInt16();
        ulong low = _reader.ReadUInt64(), high = _reader.ReadUInt64();
        int length = _reader.ReadUInt16();
        string text = Encoding.UTF8.GetString(_reader.ReadBytes(length));
        var parts = text.Split('|');
        var themes = new List<string>();
        for (int t = 0; t < ThemeNames.Count; t++)
            if (t < 64 ? (low & (1UL << t)) != 0 : (high & (1UL << (t - 64))) != 0) themes.Add(ThemeNames[t]);
        return new Puzzle(parts[0], parts[1], parts[2].Split(' '), rating, themes) { Opening = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null };
    }

    public void Dispose()
    {
        _reader.Dispose();
        _file.Dispose();
    }

    #region Import

    /// <summary>Which Lichess puzzles are kept: well rated, often played and liked, so the set is good and smaller.</summary>
    public sealed record ImportFilter(int MinPopularity = 92, int MinPlays = 1500, int MaxDeviation = 80);

    /// <summary>
    /// Reads the Lichess CSV (PuzzleId,FEN,Moves,Rating,RatingDeviation,Popularity,NbPlays,Themes,GameUrl,OpeningTags)
    /// and writes the compact file. Reports the number of rows read so far. Returns how many puzzles were kept.
    /// </summary>
    public static int Import(TextReader csv, string path, ImportFilter? filter = null, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        filter ??= new ImportFilter();
        var themes = new List<string>();
        var themeIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<(short Rating, ulong Low, ulong High, byte[] Text)>();
        long read = 0;
        string? line = csv.ReadLine();
        if (line != null && !line.StartsWith("PuzzleId", StringComparison.Ordinal)) ParseRow(line);
        while ((line = csv.ReadLine()) != null)
        {
            ParseRow(line);
            if (++read % 50_000 == 0)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Report(read);
            }
        }
        progress?.Report(read);
        rows.Sort((a, b) => a.Rating.CompareTo(b.Rating));

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
        using (var writer = new BinaryWriter(stream, Encoding.UTF8))
        {
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(themes.Count);
            foreach (string theme in themes) writer.Write(theme);
            writer.Write(rows.Count);
            foreach (var row in rows)
            {
                writer.Write(row.Rating);
                writer.Write(row.Low);
                writer.Write(row.High);
                writer.Write((ushort)row.Text.Length);
                writer.Write(row.Text);
            }
        }
        File.Move(temp, path, overwrite: true);
        return rows.Count;

        void ParseRow(string row)
        {
            var f = row.Split(',');
            if (f.Length < 8) return;
            if (!int.TryParse(f[3], out int rating) || !int.TryParse(f[4], out int deviation) ||
                !int.TryParse(f[5], out int popularity) || !int.TryParse(f[6], out int plays)) return;
            if (popularity < filter.MinPopularity || plays < filter.MinPlays || deviation > filter.MaxDeviation) return;
            ulong low = 0, high = 0;
            foreach (string theme in f[7].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!themeIndex.TryGetValue(theme, out int i))
                {
                    if (themes.Count >= MaxThemes) continue;
                    themeIndex[theme] = i = themes.Count;
                    themes.Add(theme);
                }
                if (i < 64) low |= 1UL << i;
                else high |= 1UL << (i - 64);
            }
            string opening = f.Length > 9 ? f[9].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "" : "";
            rows.Add(((short)Math.Clamp(rating, 0, short.MaxValue), low, high, Encoding.UTF8.GetBytes($"{f[0]}|{f[1]}|{f[2]}|{opening}")));
        }
    }

    /// <summary>The Lichess puzzle file, zstd-packed.</summary>
    public const string LichessUrl = "https://database.lichess.org/lichess_db_puzzle.csv.zst";

    /// <summary>Imports straight from the packed Lichess file (a download stream or a file), without unpacking to disk.</summary>
    public static int ImportCompressed(Stream zst, string path, ImportFilter? filter = null, IProgress<long>? progress = null, CancellationToken cancel = default)
    {
        using var unpacked = new ZstdSharp.DecompressionStream(zst, leaveOpen: true);
        using var reader = new StreamReader(unpacked, Encoding.UTF8, false, 1 << 16);
        return Import(reader, path, filter, progress, cancel);
    }

    #endregion
}

/// <summary>Passes reads through and reports how many bytes came by (for download progress).</summary>
public sealed class CountingStream(Stream inner, Action<long> onProgress) : Stream
{
    private long _read;

    public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
    public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

    private int Count(int n)
    {
        _read += n;
        onProgress(_read);
        return n;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
