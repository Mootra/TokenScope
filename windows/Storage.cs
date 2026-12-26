using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Globalization;

namespace TokenScope;

static class Db
{
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TokenScope");
    public static readonly string Data = Path.Combine(Root, "usage.db");
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static SqliteConnection Open(bool read = false)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = Data, Mode = read ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            Pooling = true, DefaultTimeout = 8 }.ToString());
        c.Open();
        if (!read) c.Run("PRAGMA synchronous=NORMAL");
        return c;
    }

    public static void Init()
    {
        Directory.CreateDirectory(Root);
        using var c = Open();
        c.Run("""
          PRAGMA journal_mode=WAL;
          CREATE TABLE IF NOT EXISTS sources (
            id TEXT PRIMARY KEY, app TEXT, env TEXT, profile TEXT, root TEXT, enabled INTEGER DEFAULT 1,
            status TEXT DEFAULT 'new', checked INTEGER DEFAULT 0, excluded INTEGER DEFAULT 0);
          CREATE TABLE IF NOT EXISTS files (
            id INTEGER PRIMARY KEY, path TEXT UNIQUE, source TEXT, size INTEGER DEFAULT 0, stamp INTEGER DEFAULT 0,
            sid TEXT, parent TEXT, project TEXT, model TEXT, started INTEGER, modified INTEGER, meta TEXT,
            error TEXT DEFAULT '', bad INTEGER DEFAULT 0, skipped INTEGER DEFAULT 0, seen INTEGER DEFAULT 0);
          CREATE INDEX IF NOT EXISTS fileSource ON files(source);
          CREATE INDEX IF NOT EXISTS fileSession ON files(sid);
          CREATE TABLE IF NOT EXISTS events (
            fid INTEGER NOT NULL, rid TEXT NOT NULL, ts INTEGER, model TEXT, i INTEGER, o INTEGER, r INTEGER, w INTEGER,
            price REAL, kind TEXT, PRIMARY KEY(fid,rid)) WITHOUT ROWID;
          CREATE INDEX IF NOT EXISTS byTime ON events(ts);
          CREATE INDEX IF NOT EXISTS byRequest ON events(rid,fid);
          CREATE TABLE IF NOT EXISTS prefs (k TEXT PRIMARY KEY, v TEXT);
          CREATE TABLE IF NOT EXISTS stars (sid TEXT PRIMARY KEY);
          CREATE TABLE IF NOT EXISTS hourly (
              fid INTEGER, ts INTEGER, model TEXT, kind TEXT, i INTEGER,o INTEGER,r INTEGER,w INTEGER,
              n INTEGER, price REAL, priced INTEGER, last INTEGER);
          CREATE INDEX IF NOT EXISTS byHour ON hourly(ts);
          CREATE INDEX IF NOT EXISTS byFile ON hourly(fid);
          CREATE TABLE IF NOT EXISTS dirty(fid INTEGER PRIMARY KEY);
          CREATE TRIGGER IF NOT EXISTS onSave AFTER UPDATE OF stamp ON files
            BEGIN INSERT OR IGNORE INTO dirty VALUES(NEW.id); END;
          CREATE TRIGGER IF NOT EXISTS onAdd AFTER INSERT ON files
            BEGIN INSERT OR IGNORE INTO dirty VALUES(NEW.id); END;
          CREATE TRIGGER IF NOT EXISTS onLoss BEFORE DELETE ON events
            BEGIN INSERT OR IGNORE INTO dirty SELECT fid FROM events WHERE rid=OLD.rid AND fid>OLD.fid; END;
          CREATE TRIGGER IF NOT EXISTS onChange AFTER INSERT ON events
            BEGIN INSERT OR IGNORE INTO dirty SELECT fid FROM events WHERE rid=NEW.rid AND fid>NEW.fid; END;
          CREATE VIEW IF NOT EXISTS usage AS SELECT e.*,f.sid,f.project,f.source,s.app,s.env,s.profile FROM events e
            JOIN files f ON e.fid=f.id JOIN sources s ON s.id=f.source
            WHERE NOT EXISTS(SELECT 1 FROM events t WHERE t.rid=e.rid AND t.fid<e.fid);
          """);
        if(c.Pref("schema")!="1"){
            c.Run("INSERT OR IGNORE INTO dirty SELECT id FROM files");
            c.Set("schema","1");
        }
        Refresh(c);
    }
    public static void Refresh(SqliteConnection c)
    {
        if(c.Value("SELECT 1 FROM dirty LIMIT 1")==null)return;
        using var tx=c.BeginTransaction();
        using var cmd=c.Cmd("""
          DELETE FROM hourly WHERE fid IN (SELECT fid FROM dirty);
          INSERT INTO hourly SELECT e.fid,(e.ts/3600000)*3600000,e.model,e.kind,
             SUM(e.i),SUM(e.o),SUM(e.r),SUM(e.w),COUNT(*),SUM(e.price),COUNT(e.price),MAX(e.ts)
          FROM events e WHERE e.fid IN (SELECT fid FROM dirty)
          AND NOT EXISTS(SELECT 1 FROM events t WHERE t.rid=e.rid AND t.fid<e.fid)
          GROUP BY e.fid,e.ts/3600000,e.model,e.kind;
          DELETE FROM dirty;
          """);
        cmd.Transaction=tx;cmd.ExecuteNonQuery();tx.Commit();
    }
    public static SqliteCommand Cmd(this SqliteConnection c, string sql, params object?[] values)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (int i=0; i<values.Length; i++) cmd.Parameters.AddWithValue("@p"+i,values[i] ?? DBNull.Value);
        return cmd;
    }
    public static int Run(this SqliteConnection c, string sql, params object?[] values)
    {
        using var cmd=c.Cmd(sql,values); return cmd.ExecuteNonQuery();
    }
    public static object? Value(this SqliteConnection c,string sql, params object?[] values)
    {
        using var cmd=c.Cmd(sql,values); return cmd.ExecuteScalar();
    }
    public static List<Dictionary<string, object?>> Rows(this SqliteConnection c, string sql, params object?[] values) =>
        ReadRows(c,null,sql,values);
    public static List<Dictionary<string, object?>> Rows(this SqliteTransaction tx, string sql, params object?[] values) =>
        ReadRows(tx.Connection!,tx,sql,values);
    static List<Dictionary<string, object?>> ReadRows(SqliteConnection c,SqliteTransaction? tx,string sql,object?[] values)
    {
        using var cmd=c.Cmd(sql,values);
        cmd.Transaction=tx;
        using var dr=cmd.ExecuteReader();
        var rows = new List<Dictionary<string,object?>>();
        var keys = Enumerable.Range(0,dr.FieldCount).Select(dr.GetName).ToArray();
        while(dr.Read())
        {
            var row=new Dictionary<string,object?>();
            for(int i=0;i<keys.Length;i++) row[keys[i]]=dr.IsDBNull(i)?null:dr[i];
            rows.Add(row);
        }
        return rows;
    }
    public static string Pref(this SqliteConnection c, string key, string fallback="") =>
        c.Value("SELECT v FROM prefs WHERE k=@p0",key) as string ?? fallback;
    public static void Set(this SqliteConnection c,string key,string value) =>
        c.Run("INSERT OR REPLACE INTO prefs VALUES(@p0,@p1)",key,value);

    public static JsonElement Get(this JsonElement v,string k) =>
        v.ValueKind==JsonValueKind.Object && v.TryGetProperty(k,out var e)?e:default;
    public static string S(this JsonElement v,string k,string fallback="")
    {
        var e=v.Get(k);
        return e.ValueKind switch { JsonValueKind.String => e.GetString()??fallback,
            JsonValueKind.Number => e.GetRawText(), _ => fallback };
    }
    public static bool Flag(this JsonElement v,string k) => v.Get(k).ValueKind==JsonValueKind.True;
    public static long N(this JsonElement v,string k) => v.Get(k) is {ValueKind:JsonValueKind.Number} e && e.TryGetInt64(out var n) ? n : 0;
    public static long Time(string s)
    {
        if (long.TryParse(s,out long n)) return n>1000000000 && n<10000000000 ? n*1000 : n;
        return DateTimeOffset.TryParse(s,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var dt)?dt.ToUnixTimeMilliseconds():0;
    }
    public static string Short(string s,int n=180) => s.Length<=n?s:s[..n];
    public static string Leaf(string path) => Short(path.TrimEnd('/','\\').Replace('\\','/').Split('/').Last());
}

sealed class Prices
{
    readonly Dictionary<string,double[]> rates=new(StringComparer.OrdinalIgnoreCase);
    public Prices()
    {
        var file=Path.Combine(Db.Root,"prices.json");
        if(!File.Exists(file)) return;
        try
        {
            using var d=JsonDocument.Parse(File.ReadAllBytes(file));
            foreach(var p in d.RootElement.EnumerateArray())
            {
                var amounts=new[]{"inputCostPerMillion","outputCostPerMillion","cacheReadCostPerMillion","cacheCreationCostPerMillion"}
                    .Select(k=>double.TryParse(p.S(k),NumberStyles.Float,CultureInfo.InvariantCulture,out double x) && x>=0 ? x:double.NaN).ToArray();
                rates[p.S("modelId")]=amounts;
            }
        }
        catch(Exception e) when(e is IOException or JsonException or InvalidOperationException) { rates.Clear(); }
    }
    public double? Estimate(string model,long i,long o,long r,long w)
    {
        if(!rates.TryGetValue(model,out var p) && !rates.TryGetValue(model.Split('/').Last(),out p)) return null;
        var amount=(i*p[0]+o*p[1]+(r==0?0:r*p[2])+(w==0?0:w*p[3]))/1e6;
        return double.IsFinite(amount) ? amount : null;
    }
}
