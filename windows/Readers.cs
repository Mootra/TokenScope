using System.Buffers;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using ZstdSharp;

namespace TokenScope;

sealed record Sample(string Key,long Time,string Model,long I,long O,long R,long W,string Kind);
sealed class Meta
{
    public string Sid {get;set;}="";
    public string Parent {get;set;}="";
    public string Project {get;set;}="";
    public string Model {get;set;}="";
    public long Start {get;set;}
    public long Last {get;set;}
    public long Cumulative {get;set;}
    public long Offset {get;set;}
    public string Tail {get;set;}="";
    public int Bad {get;set;}
    public int Skipped {get;set;}
    public int Seen {get;set;}
    public int Window {get;set;}
    public bool Seeded {get;set;}
    public bool Boundary {get;set;}
    public bool Identified {get;set;}
}

sealed class Reader(string app, string file, Meta state)
{
    public Meta M = state;
    public Dictionary<string, Sample> Events = new();
    readonly Dictionary<string,int> retries = new();
    static string Digest(string a)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(a)))[..32];
    public static string TailHash(Stream s,long end)
    {
        int n=(int)Math.Min(256,end);
        Span<byte> bytes=stackalloc byte[n];
        s.Position=end-n; s.ReadExactly(bytes);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
    void Track(long ts)
    {
        if(ts is < 946684800000 or > 4102444800000) return;
        if(M.Start==0 || ts<M.Start) M.Start=ts;
        M.Last=Math.Max(M.Last,ts);
    }
    void Push(string key,long ts,string model,long i,long o,long r=0,long w=0,string kind="log")
    {
        if(model.Length>0) M.Model=Db.Short(model);
        if(i==0 && o==0 && r==0 && w==0){ M.Skipped++; return; }
        if(i<0 || o<0 || r<0 || w<0 || ts is < 946684800000 or > 4102444800000 ||
           i>10000000000 || o>10000000000 || r>10000000000 || w>10000000000){M.Bad++;return;}
        Track(ts); M.Seen++;
        key=Digest(app+"|"+key);
        Events[key]=new(key,ts,M.Model==""?"Unknown":M.Model,i,o,r,w,kind);
    }
    public void Cursor(JsonElement j,string id,long ts)
    {
        var a=j.Get("tokenCount");
        if(j.N("type")==2 && a.ValueKind==JsonValueKind.Object)
            Push(id,ts,j.Get("modelInfo").S("modelName",M.Model),a.N("inputTokens"),a.N("outputTokens"),kind:"session-time");
    }
    void Parse(JsonElement row)
    {
        var type=row.S("type");
        if(app=="Codex")
        {
            var p=row.Get("payload");
            if(type=="session_meta" && !M.Identified)
            {
                // Fork rollouts can contain the parent's full envelope after the child's.
                M.Identified=true;
                M.Sid=Db.Short(p.S("id",M.Sid)); M.Project=Db.Leaf(p.S("cwd",M.Project));
                M.Parent=Db.Short(p.S("parent_thread_id",p.Get("source").Get("subagent").Get("thread_spawn").S("parent_thread_id",p.S("forked_from_id"))));
                Track(Db.Time(row.S("timestamp")));
            }
            else if(type=="turn_context") M.Model=Db.Short(p.S("model",M.Model));
            else if(type=="event_msg" && p.S("type")=="token_count")
            {
                var info=p.Get("info");
                var a=info.Get("last_token_usage");
                if(a.ValueKind!=JsonValueKind.Object) return;
                var cumulative=info.Get("total_token_usage").N("total_tokens");
                if(cumulative>0 && cumulative==M.Cumulative){M.Skipped++;return;}
                M.Cumulative=cumulative;
                long i=a.N("input_tokens"),o=a.N("output_tokens"),r=a.N("cached_input_tokens"),w=a.N("cache_write_input_tokens");
                long ts=Db.Time(row.S("timestamp"));
                Push($"{M.Sid}|{ts}|{cumulative}|{i}|{o}|{r}|{w}",ts,M.Model,i-r-w,o,r,w);
            }
            return;
        }
        if(app=="DSH")
        {
            var d=row.Get("data");
            if(type=="session")
            {
                if(row.N("version")!=4) throw new InvalidDataException("Version");
                M.Sid=Db.Short(row.S("id",M.Sid)); M.Project=Db.Leaf(row.S("cwd"));
                M.Seeded=row.Flag("isSeeded"); return;
            }
            if(type=="request/header") M.Model=Db.Short(d.Get("header").Get("config").S("model",M.Model));
            if(type=="model/selection") M.Model=Db.Short(d.S("model",M.Model));
            if(type=="session/end-seed" && d.Flag("inherited"))
            {
                M.Boundary=true; Events.Clear(); retries.Clear(); M.Seen=0; M.Start=M.Last=0;return;
            }
            if(M.Seeded && !M.Boundary) return;
            string step=d.S("turn")+":"+d.S("step");
            if(type=="llm/retry-started") retries[step]=1+retries.GetValueOrDefault(step);
            if(type is not ("assistant/message" or "assistant/attempt")) return;
            var a=d.Get("usage");
            if(a.ValueKind!=JsonValueKind.Object && d.Get("stream") is {ValueKind:JsonValueKind.Array} stream)
                foreach(var entry in stream.EnumerateArray())
                    if(entry.Get("chunk").S("type")=="usage") a=entry.Get("chunk").Get("usage");
            if(a.ValueKind==JsonValueKind.Object)
                Push(M.Sid+":"+step+":"+retries.GetValueOrDefault(step),Db.Time(row.S("time")),
                    d.Get("message").Get("source").S("model",M.Model),a.N("inputTokens"),a.N("outputTokens"),a.N("cacheReadTokens"),a.N("cacheWriteTokens"));
            return;
        }
        if(app.StartsWith("Antigravity"))
        {
            var stamp=Db.Time(row.S("created_at"));Track(stamp);
            if(row.S("source")=="MODEL" && row.S("status")=="DONE")
                Push(M.Sid+":"+row.S("step_index",stamp.ToString()),stamp,row.S("model"),row.N("input_tokens"),
                    row.N("output_tokens")+row.N("thinking_tokens"),row.N("cache_read_tokens"));
            return;
        }
        if(app=="Gezhi")
        {
            if(!row.Flag("confirmed") || !row.Flag("completed") || row.N("status")!=200){M.Skipped++;return;}
            if(row.N("input")+row.N("output")!=row.N("total")) { M.Bad++;return; }
            long end=Db.Time(row.S("end"));
            Push($"{row.S("model")}|{Db.Time(row.S("start"))}|{end}",end,row.S("model"),row.N("input")-row.N("cached"),row.N("output"),row.N("cached"));
            return;
        }
        if(type=="runtime-config"){ M.Window=(int)row.N("contextWindow");return; }
        var msg=row.Get("message");var u=msg.Get("usage");
        long time=Db.Time(row.S("timestamp"));
        var sid=Db.Short(row.S("sessionId"));
        if(M.Parent!="" || file.Contains("\\subagents\\",StringComparison.OrdinalIgnoreCase))
        {
            if(sid!="" && sid!=M.Sid) M.Parent=sid;
        }
        else if(sid!="") M.Sid=sid;
        if(M.Project=="") M.Project=Db.Leaf(row.S("cwd"));
        Track(time);
        if(u.ValueKind!=JsonValueKind.Object) return;
        var model=msg.S("model");
        long input=u.N("input_tokens"),output=u.N("output_tokens"),read=u.N("cache_read_input_tokens"),write=u.N("cache_creation_input_tokens");
        var id=msg.S("id",row.S("uuid",row.S("id")));
        var mode="log";
        if(app=="WorkBuddy")
        {
            var pd=row.Get("providerData");
            model=pd.S("model",pd.S("requestModelId",model)); id=pd.S("messageId",id);
            if(u.N("total_tokens")==input+output) input-=read+write;
        }
        if(app=="Qoder")
        {
            id=u.S("request_id",id);
            if(input+output+read+write==0 && M.Window>0 && u.Get("context_usage_ratio") is { ValueKind:JsonValueKind.Number } ratio
                && ratio.TryGetDouble(out var x) && x is >0 and <=1)
            {
                input=(long)Math.Round(M.Window*x);mode="context-estimate";
            }
        }
        if(string.IsNullOrWhiteSpace(id)) id=$"{M.Sid}|{time}|{input}|{output}|{read}";
        Push(id,time,model,input,output,read,write,mode);
    }

    // Inspect the envelope first. Large response items and tool output are not deserialized.
    void Line(ReadOnlyMemory<byte> data,bool complete)
    {
        if(data.IsEmpty) return;
        var h=data.Span[..Math.Min(data.Length,256)];
        if(app=="Codex" && h.IndexOf("\"session_meta\""u8)<0 && h.IndexOf("\"turn_context\""u8)<0 && h.IndexOf("\"token_count\""u8)<0) return;
        if((app=="Claude" || app=="Qoder") && data.Span.IndexOf("\"usage\""u8)<0 && h.IndexOf("\"runtime-config\""u8)<0 && M.Project!="")return;
        if(data.Span.StartsWith(new byte[]{239,187,191}))data=data[3..];
        try { using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=256}); Parse(doc.RootElement); }
        catch(JsonException){ if(complete) M.Bad++; }
    }

    public void Read(Stream raw,bool packed,CancellationToken token)
    {
        using var z=packed?new DecompressionStream(raw,leaveOpen:true):null;
        Stream input=z is null?raw:z;
        var pool=ArrayPool<byte>.Shared;
        byte[] chunk=pool.Rent(256*1024);
        var carry=new ArrayBufferWriter<byte>();
        long pos=M.Offset;
        bool tooLong=false;
        try
        {
            int n;
            while((n=input.Read(chunk,0,chunk.Length))!=0)
            {
                token.ThrowIfCancellationRequested();
                for(int start=0;start<n;)
                {
                    int p=Array.IndexOf(chunk,(byte)10,start,n-start);
                    int end=p<0?n:p;
                    int len=end-start;
                    if(carry.WrittenCount+len>64*1024*1024) tooLong=true;
                    if(!tooLong)
                    {
                        if(carry.WrittenCount==0 && p>=0)Line(chunk.AsMemory(start,len),true);
                        else
                        {
                            carry.Write(chunk.AsSpan(start,len));
                            if(p>=0) Line(carry.WrittenMemory,true);
                        }
                    }
                    if(p<0) break;
                    if(tooLong && (app!="Codex" || carry.WrittenSpan[..Math.Min(256,carry.WrittenCount)].IndexOf("\"token_count\""u8)>=0)) M.Bad++;
                    tooLong=false; carry.ResetWrittenCount();
                    if(carry.Capacity>4096*1024)carry=new();
                    M.Offset=pos+p+1;start=p+1;
                }
                pos+=n;
            }
            if(!tooLong && carry.WrittenCount>0) Line(carry.WrittenMemory,packed);
            if(M.Seeded && !M.Boundary) throw new InvalidDataException("Seed");
        }
        finally {pool.Return(chunk);}
    }
}
