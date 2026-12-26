using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using System.Collections.Concurrent;

namespace TokenScope;

static class Startup
{
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command=>"\""+Protocol.Desktop+"\" --background";
    static string? Current()=>Registry.CurrentUser.OpenSubKey(Key)?.GetValue("TokenScope") as string;
    public static bool Enabled=>Current()==Command;
    public static void Set(bool on)
    {
        if(Current() is string value && value!=Command)throw new ArgumentException(Locale.Text("自启动名称已被其他程序占用。","Another program uses this startup name."));
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        if(on)key.SetValue("TokenScope",Command);
        else key.DeleteValue("TokenScope",false);
    }
}

sealed class Service(Action<string,string> show):IDisposable
{
    readonly CancellationTokenSource shutdown=new();
    readonly List<FileSystemWatcher> watchers=[];
    readonly ConcurrentDictionary<string,string> titles=new();
    readonly ConcurrentDictionary<string,Source> pending=new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim concurrency=new(4);
    readonly Indexer index=new();
    long touched,previous,lastDelta;
    volatile bool listen=true;
    int scans;
    public bool Busy=>index.Busy;
    public void Begin()
    {
        using var db=Db.Open(true);
        long.TryParse(db.Pref("lastScan"),out index.Finished);
        listen=db.Pref("auto","true")=="true";
        _=Task.Run(Pipes);
        var ct=shutdown.Token;
        _=Task.Run(async()=>{
            if(listen)Sync();
            else LoadTitles();
            while(!ct.IsCancellationRequested)
            {
                await Task.Delay(2000,ct);
                if(!listen || Busy)continue;
                long now=Db.Now,last=Interlocked.Read(ref previous),edited=Interlocked.Read(ref touched);
                if(now-last>=90000 || pending.Count>100){Sync();continue;}
                if(!pending.IsEmpty && now-lastDelta>=6000 && (now-edited>1000 || now-lastDelta>=12000))
                {
                    lastDelta=now;
                    var work=pending.ToArray();
                    foreach(var entry in work)pending.TryRemove(entry.Key,out _);
                    if(!index.Start(ct,changes:work))
                        foreach(var entry in work)pending.TryAdd(entry.Key,entry.Value);
                }
            }
        },ct);
    }
    public bool Sync(bool rebuild=false)
    {
        if(shutdown.IsCancellationRequested)return false;
        if(!index.Start(shutdown.Token,rebuild,()=>{
            try{
                if(shutdown.IsCancellationRequested)return;
                if(++scans%10==1) Watch();
                LoadTitles();
            }catch(Exception e){Indexer.Log(e);}
        }))return false;
        Interlocked.Exchange(ref previous,Db.Now);
        return true;
    }
    void Watch()
    {
        lock(watchers)
        {
            foreach(var f in watchers)f.Dispose();
            watchers.Clear();
            if(shutdown.IsCancellationRequested)return;
            using var db=Db.Open(true);
            foreach(var row in db.Rows("SELECT app,root,profile FROM sources WHERE env='Windows' AND enabled=1"))
            {
                var app=(string)row["app"]!;
                var source=new Source(app,"Windows",(string)row["profile"]!,(string)row["root"]!);
                var dirs=app switch{"Codex"=>new[]{"sessions","archived_sessions"},"Claude" or "WorkBuddy" or "Qoder"=>["projects"],"DSH"=>["sessions"],"Cursor"=>[],_=>[""]};
                foreach(var dir in dirs)
                {
                    var path=Path.Combine((string)row["root"]!,dir);
                    if(!Directory.Exists(path))continue;
                    try{
                        var w=new FileSystemWatcher(path,"*.jsonl*"){IncludeSubdirectories=app!="Gezhi",NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size};
                        void Changed(object sender,FileSystemEventArgs e){
                            if(!listen || e.FullPath.Contains("cc-switch-bridge-"))return;
                            if(app.StartsWith("Antigravity") && !e.FullPath.EndsWith("transcript_full.jsonl"))return;
                            pending[e.FullPath]=source;Interlocked.Exchange(ref touched,Db.Now);
                        }
                        w.Changed+=Changed;w.Created+=Changed;w.Renamed+=Changed;w.EnableRaisingEvents=true;
                        watchers.Add(w);
                    }catch(IOException){}
                }
            }
        }
    }
    void LoadTitles()
    {
        using var c=Db.Open(true);
        foreach(var row in c.Rows("SELECT root FROM sources WHERE app='Codex' AND status='online' AND enabled=1"))
        {
            string idx=Path.Combine((string)row["root"]!,"session_index.jsonl");
            try{
                using var stream=new FileStream(idx,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                using var reader=new StreamReader(stream);
                while(reader.ReadLine() is string line)
                {
                    try{
                        using var doc=JsonDocument.Parse(line);
                        var j=doc.RootElement;
                        if(j.S("id")!="" && j.S("thread_name")!="")titles[j.S("id")]=Db.Short(j.S("thread_name"),140);
                    }catch(JsonException){}
                }
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        }
    }
    async Task Pipes()
    {
        var ct=shutdown.Token;
        while(!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe=null;
            try{
                await concurrency.WaitAsync(ct);
                pipe=new NamedPipeServerStream(Protocol.Pipe,PipeDirection.InOut,6,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(ct);
                _=Respond(pipe,ct);
            }
            catch(OperationCanceledException){pipe?.Dispose();return;}
            catch(Exception e){pipe?.Dispose();Indexer.Log(e);concurrency.Release();await Task.Delay(2000,ct);}
        }
    }
    async Task Respond(NamedPipeServerStream pipe,CancellationToken ct)
    {
        try{
            using(pipe)
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                var buf=new byte[20000]; int n=0;
                while(n<buf.Length)
                {
                    int got=await pipe.ReadAsync(buf.AsMemory(n),deadline.Token);
                    if(got==0)return;
                    int split=Array.IndexOf(buf,(byte)10,n,got);
                    n+=got;
                    if(split<0)continue;
                    var json=Encoding.UTF8.GetString(buf,0,split);
                    var result=await Task.Run(()=>Handle(json,false),deadline.Token);
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes(result+"\n"),deadline.Token);
                    break;
                }
            }
        }
        catch(Exception e) when(e is OperationCanceledException or IOException){}
        finally{concurrency.Release();}
    }
    public string Handle(string raw,bool local)
    {
        long id=0;
        try{
            using var msg=JsonDocument.Parse(raw);
            var j=msg.RootElement; id=j.N("id");
            var method=j.S("method");var a=j.Get("args");
            if(a.ValueKind!=JsonValueKind.Object)throw new ArgumentException(Locale.Text("参数需要是 JSON 对象。","Arguments must be a JSON object."));
            using var db=Db.Open(!local || method is not ("set" or "source" or "star"));
            var q=new Queries(db,a);
            object data;
            if(local && !Protocol.Methods.ContainsKey(method))
            {
                data=method switch{
                    "boot"=>new{language=Locale.Language,sources=q.Sources(true),progress=index.Progress,lastScan=db.Pref("lastScan","0"),
                        firstUsage=db.Value("SELECT coalesce(min(ts),0) FROM hourly"),
                        modelCatalog=db.Rows("SELECT model FROM hourly GROUP BY model COLLATE NOCASE ORDER BY model COLLATE NOCASE").Select(row=>row["model"]),
                        auto=listen,wsl=db.Pref("wsl","true")=="true",startup=Startup.Enabled,theme=db.Pref("theme","light"),
                        ai=db.Pref("ai","true")=="true",control=db.Pref("control")=="true",content=db.Pref("content")=="true",
                        cli=Path.Combine(AppContext.BaseDirectory,"tokenscope.exe"),root=Db.Root,
                        tools=Protocol.Schemas()},
                    "progress"=>index.Progress,"set"=>Set(db,a),"source"=>Source(db,a),
                    "star"=>Star(db,a.S("id")),"recent"=>q.Recent(),
                    "messages" when db.Pref("content")=="true"=>Transcript.Get(db,a.S("id")),
                    "rebuild"=>new{started=Sync(true)},
                    _=>throw new ArgumentException(Locale.Text("该功能未启用。","This feature is disabled."))
                };
            }
            else
            {
                if(!Protocol.Methods.ContainsKey(method))throw new ArgumentException(Locale.Text("未知工具。","Unknown tool."));
                if(!local)
                {
                    if(db.Pref("ai","true")!="true")throw new ArgumentException(Locale.Text("本地 AI 接口已停用。","The local AI interface is disabled."));
                    if((method is "open_view" or "sync_now") && db.Pref("control")!="true")
                        throw new ArgumentException(Locale.Text("当前为只读模式，请在设置中允许同步和打开窗口。","Read-only mode. Enable sync and window control in Settings."));
                    foreach(var p in a.EnumerateObject())
                        if(!Protocol.Methods[method].Keys.Split(' ').Contains(p.Name))throw new ArgumentException(Locale.Text("参数名不受支持。","Unsupported parameter name."));
                }
                data=method switch{
                    "get_usage" or "analyze_cache" or "compare_models"=>q.Usage(local),
                    "list_sources"=>q.Sources(local),"diagnose"=>q.Health(index),
                    "search_sessions"=>q.Search(local?titles:null),"get_session"=>q.Session(),
                    "sync_now"=>new{started=Sync()},"open_view"=>Show(a),
                    _=>throw new ArgumentException(Locale.Text("未找到工具。","Tool not found."))
                };
            }
            return JsonSerializer.Serialize(new{id,ok=true,data},Db.Json);
        }
        catch(Exception e)
        {
            if(e is not ArgumentException)Indexer.Log(e);
            return JsonSerializer.Serialize(new{id,ok=false,error=e is ArgumentException ? e.Message:Locale.Text("本次操作未完成，请检查数据健康。","Operation failed. Check Data health for details.")},Db.Json);
        }
    }
    object Show(JsonElement a)
    {
        var view=a.S("view","overview");
        if(!Protocol.Pages.Contains(view))throw new ArgumentException(Locale.Text("页面名称无效。","Invalid page name."));
        show(view,Db.Short(a.S("id")));return new{view};
    }
    object Source(SqliteConnection c,JsonElement a)
    {
        if(c.Run("UPDATE sources SET enabled=@p1 WHERE id=@p0",a.S("id"),a.Flag("enabled")?1:0)!=1)throw new ArgumentException(Locale.Text("未找到该渠道。","Channel not found."));
        if(a.Flag("enabled"))Sync();
        return true;
    }
    static object Star(SqliteConnection c,string id)
    {
        if(c.Run("DELETE FROM stars WHERE sid=@p0",id)==0)
            c.Run("INSERT OR IGNORE INTO stars SELECT sid FROM files WHERE sid=@p0 AND sid<>''",id);
        return true;
    }
    object Set(SqliteConnection c,JsonElement a)
    {
        var key=a.S("key");
        if(key=="startup")Startup.Set(a.Flag("value"));
        else if(key=="language" && a.S("value") is "zh-CN" or "en")
        {
            c.Set(key,a.S("value"));
            Locale.Language=a.S("value");
        }
        else if(key=="theme")c.Set(key,a.S("value")=="dark"?"dark":"light");
        else if(key is "auto" or "wsl" or "ai" or "control" or "content")
        {
            c.Set(key,a.Flag("value")?"true":"false");
            if(key=="auto")listen=a.Flag("value");
            if(key=="ai" && !a.Flag("value"))c.Set("control","false");
            if(listen && (key is "auto" or "wsl"))Sync();
        }
        else throw new ArgumentException(Locale.Text("设置项无效。","Invalid setting."));
        return true;
    }
    public void Dispose()
    {
        shutdown.Cancel();
        lock(watchers)foreach(var w in watchers)w.Dispose();
    }
}
