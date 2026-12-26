using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics;

namespace TokenScope;

sealed class Indexer
{
    readonly Prices prices=new();
    public volatile string Phase="";
    public int Total,Done,Changed,Errors;
    public long Finished;
    int active;
    public bool Busy=>Volatile.Read(ref active)!=0;
    public object Progress=>new { busy=Busy,phase=Phase,total=Total,done=Done,changed=Changed,errors=Errors,finished=Interlocked.Read(ref Finished) };
    public bool Start(CancellationToken ct,bool rebuild=false,Action? finish=null,KeyValuePair<string,Source>[]? changes=null)
    {
        if(Interlocked.Exchange(ref active,1)!=0)return false;
        Task.Run(()=>{
            try{if(changes!=null)Delta(changes,ct);else Scan(ct,rebuild);}
            catch(OperationCanceledException){}
            catch(Exception ex){ Errors++;Log(ex); }
            finally{Phase="";Interlocked.Exchange(ref active,0);finish?.Invoke();}
        });
        return true;
    }
    public static void Log(Exception ex)
    {
        try{
            string log=Path.Combine(Db.Root,"errors.log");
            if(new FileInfo(log) is { Exists:true,Length:>512000 })File.Move(log,log+".old",true);
            File.AppendAllText(log,$"{DateTimeOffset.Now:u} {ex.GetType().Name} {ex.HResult} {ex.TargetSite?.Name} {new StackTrace(ex,false).GetFrame(0)?.GetMethod()?.Name}\n");
        }catch{}
    }
    static string Code(Exception ex)=>ex switch {
        UnauthorizedAccessException=>"permission",InvalidDataException=>"invalid",SqliteException=>"sqlite",
        IOException=>"unavailable",JsonException=>"json",_=>ex.GetType().Name};
    void Delta(KeyValuePair<string,Source>[] changes,CancellationToken ct)
    {
        Total=changes.Length;Done=Changed=Errors=0;
        using var c=Db.Open();
        foreach(var (path,source) in changes)
        {
            ct.ThrowIfCancellationRequested();
            Phase=source.App;
            try{
                if(c.Value("SELECT 1 FROM sources WHERE enabled=1 AND id=@p0",source.Id)==null)continue;
                var f=new FileInfo(path);
                if(!Discovery.ChangedFile(source,f))continue;
                var row=c.Rows("SELECT id,size,stamp,error FROM files WHERE path=@p0",path).FirstOrDefault();
                if(row!=null && (long)row["size"]! == f.Length && (long)row["stamp"]! == f.LastWriteTimeUtc.Ticks && (string)row["error"]! == "")continue;
                ReadFile(c,source,f,row==null?0:(long)row["id"]!,ct,false);
                Changed++;
            }
            catch(Exception ex) when(ex is not OperationCanceledException)
            {
                Errors++;Log(ex);c.Run("UPDATE files SET error=@p1 WHERE path=@p0",path,Code(ex));
            }
            finally{Done++;}
        }
        if(Changed!=0 || Errors!=0){
            Db.Refresh(c);Interlocked.Exchange(ref Finished,Db.Now);
            c.Set("lastScan",Finished.ToString());
        }
    }
    public void Scan(CancellationToken ct,bool rebuild)
    {
        Done=Total=Changed=Errors=0;Phase="Windows";
        using var c=Db.Open();
        var known=c.Rows("SELECT path,id,size,stamp,error,source FROM files").ToDictionary(x=>(string)x["path"]!);
        var primary=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources=Discovery.Windows().ToList();
        var pending=new List<(Source source,FileInfo file,long fid)>();
        var found=new HashSet<string>();
        bool linux=c.Pref("wsl","true")=="true";
        if(linux)
        {
            try{
                foreach(var distro in Discovery.Running())sources.AddRange(Discovery.Wsl(distro));
            } catch(Exception e){ Errors++;Log(e); }
        }
        foreach(var discovered in sources)
        {
            ct.ThrowIfCancellationRequested();
            // Older builds assigned custom profile names to some WSL roots.
            // Keep the existing ID (including its pause state) across an upgrade.
            var s=discovered;
            if(s.Linux && s.App.StartsWith("Antigravity") && s.Profile=="default" &&
                c.Value("SELECT profile FROM sources WHERE app=@p0 AND env=@p1 AND root=@p2 ORDER BY profile='default' DESC LIMIT 1",
                    s.App,s.Env,s.Root) is string profile)
                s=s with {Profile=profile};
            Phase=s.App+" · "+s.Profile;
            found.Add(s.Id);
            c.Run("INSERT INTO sources(id,app,env,profile,root) VALUES(@p0,@p1,@p2,@p3,@p4) ON CONFLICT(id) DO UPDATE SET root=excluded.root",
                s.Id,s.App,s.Env,s.Profile,s.Root);
            if((long)c.Value("SELECT enabled FROM sources WHERE id=@p0",s.Id)! ==0)continue;
            try{
                foreach(var f in Discovery.Files(s,primary))
                {
                    ct.ThrowIfCancellationRequested();
                    var path=f.FullName;
                    if(known.TryGetValue(path,out var old) && !rebuild && (string)old["source"]! == s.Id && (string)old["error"]! ==""
                       && (long)old["size"]! == f.Length && (long)old["stamp"]! == f.LastWriteTimeUtc.Ticks)continue;
                    pending.Add((s,f,old==null?0:(long)old["id"]!));
                }
                c.Run("UPDATE sources SET status='online',checked=@p1,excluded=@p2 WHERE id=@p0",s.Id,Db.Now,s.Excluded);
            }
            catch(Exception ex) when(ex is not OperationCanceledException)
            { Errors++;Log(ex);c.Run("UPDATE sources SET status=@p1 WHERE id=@p0",s.Id,Code(ex)); }
        }
        foreach(var row in c.Rows("SELECT id FROM sources"))
            if(!found.Contains((string)row["id"]!))c.Run("UPDATE sources SET status='offline' WHERE id=@p0",row["id"]);
        Total=pending.Count;
        var disabled=new HashSet<string>();
        foreach(var (s,f,id) in pending.OrderByDescending(a=>a.file.LastWriteTimeUtc))
        {
            ct.ThrowIfCancellationRequested();
            if(Done%40==0)
                disabled=c.Rows("SELECT id FROM sources WHERE enabled=0").Select(a=>(string)a["id"]!).ToHashSet();
            if(disabled.Contains(s.Id)){Done++;continue;}
            Phase=s.App+" · "+s.Profile;
            try
            {
                if(s.App=="Cursor") ReadCursor(c,s,f,ct);
                else ReadFile(c,s,f,id,ct,rebuild);
                Changed++;
            }
            catch(Exception ex) when(ex is not OperationCanceledException)
            {
                Errors++; if(Errors<15) Log(ex);
                c.Run("INSERT INTO files(path,source,error) VALUES(@p0,@p1,@p2) ON CONFLICT(path) DO UPDATE SET error=excluded.error",f.FullName,s.Id,Code(ex));
            }
            Done++;
            if(Done%100==0)Db.Refresh(c);
        }
        Db.Refresh(c);
        Interlocked.Exchange(ref Finished,Db.Now);
        c.Set("lastScan",Finished.ToString());
    }
    static Meta Empty(Source s,FileInfo f)
    {
        string name=f.Name.Split(".jsonl")[0];
        if(s.App.StartsWith("Antigravity"))name=f.Directory!.Parent!.Parent!.Name;
        if(s.App=="Gezhi")name="gezhi-"+s.Profile+"-"+name;
        return new Meta{Sid=Db.Short(name),Project=s.App=="Gezhi"?s.Profile:""};
    }
    void ReadFile(SqliteConnection c,Source s,FileInfo file,long id,CancellationToken ct,bool rebuild)
    {
        bool packed=file.Extension is ".zst" or ".zstd";
        using var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan);
        var meta=Empty(s,file);bool append=false;
        if(!packed && !rebuild && id!=0 && c.Value("SELECT meta FROM files WHERE id=@p0 AND size<@p1",id,file.Length) is string json)
        {
            var old=JsonSerializer.Deserialize<Meta>(json,Db.Json);
            if(old!=null && old.Offset>0 && old.Offset<=stream.Length && old.Tail==Reader.TailHash(stream,old.Offset))
            { meta=old;append=true; }
        }
        stream.Position=meta.Offset;
        var reader=new Reader(s.App,file.FullName,meta);
        reader.Read(stream,packed,ct);
        if(!packed)meta.Tail=Reader.TailHash(stream,meta.Offset);
        if(meta.Project=="")meta.Project=s.App;
        using var tx=c.BeginTransaction();
        Save(c,tx,s,file,file.FullName,reader,append);
        tx.Commit();
    }
    void ReadCursor(SqliteConnection c,Source s,FileInfo file,CancellationToken ct)
    {
        using var src=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=file.FullName,
            Mode=SqliteOpenMode.ReadOnly,Pooling=false,DefaultTimeout=1}.ToString());
        src.Open();
        var readers=new Dictionary<string,Reader>();
        foreach(var row in src.Rows("SELECT value FROM cursorDiskKV WHERE key GLOB 'composerData:*' AND value IS NOT NULL"))
        {
            ct.ThrowIfCancellationRequested();
            using var doc=JsonDocument.Parse(row["value"] is byte[] b?b:System.Text.Encoding.UTF8.GetBytes((string)row["value"]!));
            var j=doc.RootElement;
            var id=j.S("composerId");
            if(!Guid.TryParse(id,out _))continue;
            var ts=Db.Time(j.S("createdAt"));
            var m=new Meta{Sid=id,Start=ts,Last=Db.Time(j.S("lastUpdatedAt",ts.ToString())),Project="Cursor",Model=j.Get("modelConfig").S("modelName")};
            readers[id]=new Reader(s.App,file.FullName,m);
        }
        using(var cmd=src.Cmd("SELECT key,value FROM cursorDiskKV WHERE key GLOB 'bubbleId:*' AND value IS NOT NULL"))
        using(var dr=cmd.ExecuteReader())
            while(dr.Read())
            {
                ct.ThrowIfCancellationRequested();
                var key=dr.GetString(0).Split(':');
                if(key.Length!=3 || !readers.TryGetValue(key[1],out var item)) continue;
                using var doc=JsonDocument.Parse(dr.GetValue(1) is byte[] b?b:System.Text.Encoding.UTF8.GetBytes(dr.GetString(1)));
                item.Cursor(doc.RootElement,key[2],item.M.Start);
            }
        using var tx=c.BeginTransaction();
        foreach(var entry in readers)
            Save(c,tx,s,file,file.FullName+"#"+entry.Key,entry.Value,false);
        Save(c,tx,s,file,file.FullName,new Reader(s.App,file.FullName,new Meta()),false);
        tx.Commit();
    }
    void Save(SqliteConnection c,SqliteTransaction tx,Source s,FileInfo file,string path,Reader reader,bool append)
    {
        var m=reader.M;
        using var store=c.Cmd("""
            INSERT INTO files(path,source,size,stamp,sid,parent,project,model,started,modified,meta,bad,skipped,seen)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12,@p13)
            ON CONFLICT(path) DO UPDATE SET source=excluded.source,size=excluded.size,stamp=excluded.stamp,sid=excluded.sid,
                parent=excluded.parent,project=excluded.project,model=excluded.model,started=excluded.started,
                modified=excluded.modified,meta=excluded.meta,bad=excluded.bad,skipped=excluded.skipped,seen=excluded.seen,error=''
            RETURNING id
            """,path,s.Id,file.Length,file.LastWriteTimeUtc.Ticks,m.Sid,m.Parent,m.Project,m.Model,m.Start,
            m.Last>0?m.Last:new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
            JsonSerializer.Serialize(m,Db.Json),m.Bad,m.Skipped,m.Seen);
        store.Transaction=tx;
        var fid=(long)store.ExecuteScalar()!;
        if(!append)
        {
            using var del=c.Cmd("DELETE FROM events WHERE fid=@p0",fid);
            del.Transaction=tx;del.ExecuteNonQuery();
        }
        using var put=c.Cmd("INSERT OR REPLACE INTO events VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)",fid,"",0L,"",0L,0L,0L,0L,0d,"");
        put.Transaction=tx;put.Prepare();
        var p=put.Parameters;
        foreach(var a in reader.Events.Values)
        {
            p[1].Value=a.Key;p[2].Value=a.Time;p[3].Value=a.Model;
            p[4].Value=a.I;p[5].Value=a.O;p[6].Value=a.R;p[7].Value=a.W;
            p[8].Value=a.Kind=="context-estimate"?DBNull.Value:prices.Estimate(a.Model,a.I,a.O,a.R,a.W) is double v?v:DBNull.Value;
            p[9].Value=a.Kind;put.ExecuteNonQuery();
        }
    }
}
