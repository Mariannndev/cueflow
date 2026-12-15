using Microsoft.Data.Sqlite;

namespace Cueflow.Core;

/// <summary>A saved desktop video. <see cref="Title"/> null = any song by the artist.</summary>
internal sealed record VideoEntry(long Id, string Path, string Artist, string? Title, DateTime Added);

/// <summary>
/// %USERPROFILE%\Cueflow\cueflow.db: lyrics cache, per-song and global lyrics timing, saved wallpaper videos.
/// One connection, serialized by a lock (every query here is tiny).
/// </summary>
internal sealed class AppDatabase : IDisposable
{
    public static string FilePath { get; } = Core.AppFolders.In("cueflow.db");

    private readonly SqliteConnection _db;
    private readonly object _gate = new();

    public AppDatabase(string? path = null)
    {
        path ??= FilePath;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Cache = SqliteCacheMode.Private }.ToString());
        _db.Open();
        Exec("""
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            CREATE TABLE IF NOT EXISTS lyrics(
                key TEXT PRIMARY KEY, source TEXT NOT NULL, source_id TEXT, synced INTEGER NOT NULL,
                content TEXT NOT NULL, chosen INTEGER NOT NULL DEFAULT 0, fetched TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS lyrics_offset(key TEXT PRIMARY KEY, ms INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT);
            CREATE TABLE IF NOT EXISTS videos(
                id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT NOT NULL UNIQUE, artist TEXT NOT NULL,
                title TEXT, added TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS videos_artist ON videos(artist COLLATE NOCASE);
            """);
    }

    // ---------- lyrics ----------

    public sealed record CachedLyrics(string Source, string? SourceId, bool Synced, string Content, bool Chosen, DateTime Fetched);

    public CachedLyrics? GetLyrics(string key)
    {
        lock (_gate)
        {
            using var cmd = Cmd("SELECT source, source_id, synced, content, chosen, fetched FROM lyrics WHERE key=$k", ("$k", key));
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return new CachedLyrics(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetInt64(2) != 0,
                r.GetString(3), r.GetInt64(4) != 0, DateTime.Parse(r.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind));
        }
    }

    private long _lyricsVersion;
    public long LyricsVersion => Interlocked.Read(ref _lyricsVersion);
    private readonly object _indexGate = new();
    private long _indexed = -1;
    private bool _noIndex;

    // Separate connection keeps large, first-run backfills off the UI connection and its lock.
    public List<(string Key, string Content)> SearchTexts(string query, int limit, Func<string,string> plain)
    {
        lock (_indexGate)
        {
            if (_noIndex) return AllLyricsTexts();
            try
            {
                var v = LyricsVersion;
                using var db = new SqliteConnection(_db.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                if (_indexed < 0)
                {
                    command.CommandText = """
                        CREATE VIRTUAL TABLE IF NOT EXISTS lyric_search USING fts5(words, stamp UNINDEXED, id UNINDEXED, tokenize='trigram');
                        """;
                    command.ExecuteNonQuery();
                }
                if (v != _indexed)
                {
                    db.CreateFunction<string, string>("cf_plain", plain);
                    command.CommandText = """
                        DELETE FROM lyric_search WHERE rowid NOT IN (SELECT rowid FROM lyrics WHERE length(content)>20);
                        INSERT OR REPLACE INTO lyric_search(rowid,words,stamp,id)
                        SELECT l.rowid,cf_plain(l.content),l.fetched,l.key FROM lyrics l
                        LEFT JOIN lyric_search s ON l.rowid=s.rowid
                        WHERE length(l.content)>20 AND (s.rowid IS NULL OR s.stamp<>l.fetched OR s.id<>l.key);
                        """;
                    command.ExecuteNonQuery();
                    _indexed = v;
                }
                var found = new List<(string,string)>();
                if (query.Length == 0) return found;
                command.CommandText = """
                    SELECT l.key,l.content FROM lyric_search JOIN lyrics l ON l.rowid=lyric_search.rowid
                    WHERE lyric_search MATCH $words ORDER BY lyric_search.rowid LIMIT $limit
                    """;
                command.Parameters.AddWithValue("$words", "\"" + query.Replace("\"", "\"\"") + "\"");
                command.Parameters.AddWithValue("$limit", limit);
                using var rows = command.ExecuteReader();
                while (rows.Read()) found.Add((rows.GetString(0), rows.GetString(1)));
                return found;
            }
            catch (SqliteException ex)
            {
                if (ex.Message.Contains("no such module", StringComparison.OrdinalIgnoreCase)) _noIndex = true;
                Log.Warn($"Lyrics index: {ex.Message}");
                return AllLyricsTexts();
            }
        }
    }

    public void PutLyrics(string key, string source, string? sourceId, bool synced, string content, bool chosen)
    {
        lock (_gate)
        {
            using var cmd = Cmd("""
                INSERT INTO lyrics(key, source, source_id, synced, content, chosen, fetched) VALUES($k,$s,$i,$y,$c,$ch,$f)
                ON CONFLICT(key) DO UPDATE SET source=$s, source_id=$i, synced=$y, content=$c, chosen=$ch, fetched=$f
                """, ("$k", key), ("$s", source), ("$i", sourceId), ("$y", synced ? 1 : 0), ("$c", content),
                ("$ch", chosen ? 1 : 0), ("$f", DateTime.UtcNow.ToString("O")));
            cmd.ExecuteNonQuery();
            Interlocked.Increment(ref _lyricsVersion);
        }
    }

    /// <summary>Every cached text that has words (for the search by words).</summary>
    public List<(string Key, string Content)> AllLyricsTexts()
    {
        lock (_gate)
        {
            using var cmd = Cmd("SELECT key, content FROM lyrics WHERE length(content) > 20");
            using var r = cmd.ExecuteReader();
            var all = new List<(string, string)>();
            while (r.Read()) all.Add((r.GetString(0), r.GetString(1)));
            return all;
        }
    }

    public bool HasLyrics(string key)
    {
        lock (_gate) { using var cmd = Cmd("SELECT 1 FROM lyrics WHERE key=$k", ("$k", key)); return cmd.ExecuteScalar() is not null; }
    }

    public void DeleteLyrics(string key)
    {
        lock (_gate) { using var cmd = Cmd("DELETE FROM lyrics WHERE key=$k", ("$k", key)); cmd.ExecuteNonQuery(); Interlocked.Increment(ref _lyricsVersion); }
    }

    public int GetOffset(string key)
    {
        lock (_gate)
        {
            using var cmd = Cmd("SELECT ms FROM lyrics_offset WHERE key=$k", ("$k", key));
            return cmd.ExecuteScalar() is long v ? (int)v : 0;
        }
    }

    public void SetOffset(string key, int ms)
    {
        lock (_gate)
        {
            using var cmd = ms == 0
                ? Cmd("DELETE FROM lyrics_offset WHERE key=$k", ("$k", key))
                : Cmd("INSERT INTO lyrics_offset(key, ms) VALUES($k,$m) ON CONFLICT(key) DO UPDATE SET ms=$m", ("$k", key), ("$m", ms));
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- settings ----------

    public string? GetSetting(string key)
    {
        lock (_gate) { using var cmd = Cmd("SELECT value FROM settings WHERE key=$k", ("$k", key)); return cmd.ExecuteScalar() as string; }
    }

    public void SetSetting(string key, string? value)
    {
        lock (_gate)
        {
            using var cmd = Cmd("INSERT INTO settings(key, value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v", ("$k", key), ("$v", value));
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- videos ----------

    public List<VideoEntry> GetVideos(string? artist = null)
    {
        lock (_gate)
        {
            using var cmd = artist is null
                ? Cmd("SELECT id, path, artist, title, added FROM videos ORDER BY artist COLLATE NOCASE, title COLLATE NOCASE")
                : Cmd("SELECT id, path, artist, title, added FROM videos WHERE artist=$a COLLATE NOCASE ORDER BY title COLLATE NOCASE", ("$a", artist));
            using var r = cmd.ExecuteReader();
            var list = new List<VideoEntry>();
            while (r.Read())
                list.Add(new VideoEntry(r.GetInt64(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
                    DateTime.Parse(r.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind)));
            return list;
        }
    }

    public VideoEntry AddVideo(string path, string artist, string? title)
    {
        lock (_gate)
        {
            using var cmd = Cmd("""
                INSERT INTO videos(path, artist, title, added) VALUES($p,$a,$t,$d)
                ON CONFLICT(path) DO UPDATE SET artist=$a, title=$t
                RETURNING id, added
                """, ("$p", path), ("$a", artist), ("$t", string.IsNullOrWhiteSpace(title) ? null : title), ("$d", DateTime.UtcNow.ToString("O")));
            using var r = cmd.ExecuteReader();
            r.Read();
            return new VideoEntry(r.GetInt64(0), path, artist, string.IsNullOrWhiteSpace(title) ? null : title,
                DateTime.Parse(r.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind));
        }
    }

    public void RemoveVideo(long id)
    {
        lock (_gate) { using var cmd = Cmd("DELETE FROM videos WHERE id=$i", ("$i", id)); cmd.ExecuteNonQuery(); }
    }

    // ---------- plumbing ----------

    private void Exec(string sql)
    {
        lock (_gate) { using var cmd = Cmd(sql); cmd.ExecuteNonQuery(); }
    }

    private SqliteCommand Cmd(string sql, params (string Name, object? Value)[] args)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return cmd;
    }

    public void Dispose()
    {
        lock (_gate) _db.Dispose();
    }
}
