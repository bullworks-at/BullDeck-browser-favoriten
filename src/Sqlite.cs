using System.Runtime.InteropServices;
using System.Text;

namespace BrowserFavoriten;

/// <summary>
/// Kleiner Lesezugriff auf SQLite-Datenbanken der Browser (Firefox-Lesezeichen, Favicons) über die in Windows
/// enthaltene winsqlite3.dll – ohne zusätzliches Paket. Die Datei wird vorher in einen Temp-Ordner kopiert,
/// weil der laufende Browser sie sperrt; das Original wird nie geöffnet oder verändert.
/// </summary>
public sealed class Sqlite : IDisposable
{
    const string Lib = "winsqlite3.dll";
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int len, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr stmt, int idx, byte[] text, int len, IntPtr destructor);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr stmt, int col);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_column_type(IntPtr stmt, int col);

    const int ReadOnly = 1, Row = 100, Null = 5;
    static readonly IntPtr Transient = new(-1);

    IntPtr _db;
    readonly string _dir;

    Sqlite(IntPtr db, string dir) { _db = db; _dir = dir; }

    /// <summary>Kopie der Datenbank (mit -wal/-shm) öffnen; null, wenn es nicht geht.</summary>
    public static Sqlite? OpenCopy(string path)
    {
        if (!File.Exists(path)) return null;
        var dir = Path.Combine(Path.GetTempPath(), "bullworks-at-favoriten", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var copy = Path.Combine(dir, Path.GetFileName(path));
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                if (File.Exists(path + suffix))
                    using (var src = new FileStream(path + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var dst = File.Create(copy + suffix))
                        src.CopyTo(dst);
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(copy + "\0"), out var db, ReadOnly, IntPtr.Zero) != 0)
            {
                if (db != IntPtr.Zero) sqlite3_close(db);
                TryDelete(dir);
                return null;
            }
            return new Sqlite(db, dir);
        }
        catch (Exception e) { Log.Error($"Datenbank {Path.GetFileName(path)}: {e.Message}"); TryDelete(dir); return null; }
    }

    /// <summary>Abfrage ausführen; je Zeile wird <paramref name="row"/> mit einem Leser aufgerufen.</summary>
    public void Query(string sql, Action<Reader> row, params string[] args)
    {
        if (sqlite3_prepare_v2(_db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out var st, IntPtr.Zero) != 0 || st == IntPtr.Zero) return;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                var b = Encoding.UTF8.GetBytes(args[i]);
                sqlite3_bind_text(st, i + 1, b, b.Length, Transient);
            }
            var r = new Reader(st);
            while (sqlite3_step(st) == Row) row(r);
        }
        finally { sqlite3_finalize(st); }
    }

    public readonly struct Reader(IntPtr st)
    {
        public bool IsNull(int c) => sqlite3_column_type(st, c) == Null;
        public long Long(int c) => sqlite3_column_int64(st, c);
        public string? Text(int c)
        {
            if (IsNull(c)) return null;
            var p = sqlite3_column_text(st, c);
            return p == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(p, sqlite3_column_bytes(st, c));
        }
        public byte[]? Blob(int c)
        {
            if (IsNull(c)) return null;
            int n = sqlite3_column_bytes(st, c);
            var p = sqlite3_column_blob(st, c);
            if (p == IntPtr.Zero || n <= 0) return null;
            var a = new byte[n];
            Marshal.Copy(p, a, 0, n);
            return a;
        }
    }

    public void Dispose()
    {
        if (_db != IntPtr.Zero) { sqlite3_close(_db); _db = IntPtr.Zero; }
        TryDelete(_dir);
    }

    static void TryDelete(string dir) { try { Directory.Delete(dir, true); } catch (Exception) { } }
}
