using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Security.Principal;
using System.Diagnostics;

namespace TokenScope;

static class Protocol
{
    public static string Pipe => "TokenScope.v1."+WindowsIdentity.GetCurrent().User!.Value;
    public static string Desktop => Path.Combine(AppContext.BaseDirectory,"TokenScope.Desktop.exe");
    public static readonly string[] Pages=["overview","live","sessions","analysis","experiments","health","settings"];
    static readonly Dictionary<string,string> Field=new(){
        ["from"]="Inclusive local YYYY-MM-DD, HH:mm or ISO timestamp",
        ["to"]="Exclusive local date/time (YYYY-MM-DD, HH:mm or ISO)",
        ["channel"]="Exact source ID, profile, or app name (e.g. Codex)",
        ["project"]="Project name",["model"]="Model ID",["query"]="Session ID, project, model or channel",
        ["id"]="Session ID",["view"]="overview, live, sessions, analysis, experiments, health or settings",
        ["limit"]="Page size 1-100",["offset"]="Page offset",["days"]="Recent local calendar days (1-3660)",
        ["estimated"]="Include context estimates (default false)",
        ["hours"]="Rolling window in elapsed hours (1 to 24). Use instead of days, from or to."
    };
    public static readonly Dictionary<string,(string Desc,string Keys)> Methods=new(){
        ["get_usage"]=("Get local usage and estimated USD by channel, model, project and channel-model pair (channelModels), default today. No message bodies.","channel project model from to days hours estimated"),
        ["search_sessions"]=("Search indexed session metadata. Returns all dates by default.","query channel project model from to days limit offset"),
        ["get_session"]=("Get metadata, linked sessions, and request usage by session ID.","id limit offset"),
        ["analyze_cache"]=("Compare cached reads, cache writes, and new input by model and source.","channel project model from to days hours estimated"),
        ["compare_models"]=("Compare actual requests, tokens, cache ratios and estimated cost by model.","channel project from to days hours estimated"),
        ["list_sources"]=("List detected sources and their local sync status.",""),
        ["diagnose"]=("Check sync progress, rejected rows, missing prices and duplication.",""),
        ["sync_now"]=("Start a local incremental scan if the user has enabled this action.",""),
        ["open_view"]=("Open a TokenScope view, optionally selecting one session. Requires opt-in.","view id")
    };
    public static object[] Schemas()=>Methods.Select(x=>(object)new{
        name=x.Key,description=x.Value.Desc,
        inputSchema=new{type="object",additionalProperties=false,
            properties=x.Value.Keys.Split(' ',StringSplitOptions.RemoveEmptyEntries).ToDictionary(k=>k,k=>new{
                type=k is "limit" or "offset" or "days" or "hours"?"integer":k=="estimated"?"boolean":"string",description=Field[k]}),
            required=x.Key=="get_session"?new[]{"id"}:Array.Empty<string>()}
    }).ToArray();

    public static async Task<JsonElement> Call(string method,object args,bool launch=true)
    {
        using var pipe=new NamedPipeClientStream(".",Pipe,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        try { await pipe.ConnectAsync(450); }
        catch(TimeoutException) when(launch)
        {
            using var desktop=Process.Start(new ProcessStartInfo(Desktop,"--background"){UseShellExecute=false,CreateNoWindow=true});
            await pipe.ConnectAsync(15000);
        }
        var line=JsonSerializer.Serialize(new{method,args});
        if(line.Length>16384) throw new ArgumentException("Message too large");
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(line+"\n"));
        using var r=new StreamReader(pipe,Encoding.UTF8);
        using var timeout=new CancellationTokenSource(30000);
        var response=await r.ReadLineAsync(timeout.Token)??throw new IOException();
        return JsonSerializer.Deserialize<JsonElement>(response);
    }
}
