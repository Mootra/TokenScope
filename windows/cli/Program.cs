using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Diagnostics;
using TokenScope;

// Opening either executable in Explorer should show the app without a console flash.
if(args.Length==0)
{
    using var desktop=Process.Start(new ProcessStartInfo(Protocol.Desktop){UseShellExecute=false});
    return desktop==null?1:0;
}
[DllImport("kernel32.dll")] static extern bool AttachConsole(uint pid);
[DllImport("kernel32.dll")] static extern nint GetStdHandle(int which);
if(GetStdHandle(-11) is 0 or -1)AttachConsole(uint.MaxValue);
Console.OutputEncoding=new UTF8Encoding(false);
Console.InputEncoding=new UTF8Encoding(false);
var options=new JsonSerializerOptions{WriteIndented=!args.Contains("--json")};
if(args[0] is "help" or "--help"){
    Console.WriteLine("""
        TokenScope 0.5 · local CLI / MCP
        tokenscope usage [--today | --hours 24 | --days 7 | --from 20:30 --to 20:35] [--channel Codex] [--model ID] [--json]
        tokenscope sessions search [text] [--limit 20] [--offset 0]
        tokenscope sessions get <id>
        tokenscope cache | compare | sources | doctor | sync | open [sessions] | mcp
        tokenscope call <tool> [JSON arguments]
        """);
    return 0;
}
if(args[0]=="mcp"){await Mcp();return 0;}
try
{
    string cmd=args[0];int pos=1;
    string method=cmd switch{
        "usage"=>"get_usage","sessions" when args.ElementAtOrDefault(1)=="get"=>"get_session",
        "sessions"=>"search_sessions","sources"=>"list_sources","cache"=>"analyze_cache",
        "doctor" or "status"=>"diagnose","open"=>"open_view","sync"=>"sync_now","compare"=>"compare_models",
        "call"=>args[1],_=>cmd};
    if(!Protocol.Methods.ContainsKey(method))throw new ArgumentException("Unknown command");
    if(cmd=="sessions" && args.ElementAtOrDefault(1) is "get" or "search")pos++;
    if(cmd=="sources" && args.ElementAtOrDefault(1)=="list")pos++;
    var map=new Dictionary<string,object>();
    if(cmd!="call")for(;pos<args.Length;pos++)
    {
        string key=args[pos];
        if(key=="--json")continue;
        if(key=="--today"){map["days"]=1;continue;}
        if(key=="--estimated"){map["estimated"]=true;continue;}
        if(!key.StartsWith("--")){
            map[method switch{"open_view"=>"view","get_session"=>"id",_=>"query"}]=key;continue;
        }
        key=key[2..];var val=args[++pos];
        map[key]=key is "limit" or "offset" or "days" or "hours"?int.Parse(val):val;
    }
    var response=await Protocol.Call(method,cmd=="call"?JsonSerializer.Deserialize<JsonElement>(args.ElementAtOrDefault(2)??"{}"):map);
    Console.WriteLine(JsonSerializer.Serialize(response,options));
    return response.GetProperty("ok").GetBoolean()?0:1;
}
catch(Exception e)
{
    Console.WriteLine(JsonSerializer.Serialize(new{ok=false,error=e is ArgumentException?"Invalid arguments":"TokenScope unavailable or invalid input",type=e.GetType().Name}));
    return 2;
}

static async Task Mcp()
{
    string[] versions=["2025-11-25","2025-06-18","2025-03-26","2024-11-05"];
    bool initialized=false;
    while(await Console.In.ReadLineAsync() is string line)
    {
        JsonElement? id=null;
        try
        {
            if(line.Length>65536)throw new ArgumentException();
            var req=JsonSerializer.Deserialize<JsonElement>(line);
            var method=req.GetProperty("method").GetString();
            if(!req.TryGetProperty("id",out var rid))continue;
            id=rid;
            req.TryGetProperty("params",out var p);
            object result;
            if(method=="initialize")
            {
                var v=p.GetProperty("protocolVersion").GetString();
                result=new{protocolVersion=versions.Contains(v)?v:versions[0],capabilities=new{tools=new{}},serverInfo=new{name="TokenScope",version="0.5.0"}};
                initialized=true;
            }
            else if(method=="ping")result=new{};
            else if(!initialized){Error(-32002,"Initialize first");continue;}
            else if(method=="tools/list")result=new{tools=Protocol.Schemas()};
            else if(method=="tools/call")
            {
                var name=p.GetProperty("name").GetString()??"";
                if(!Protocol.Methods.ContainsKey(name)){Error(-32602,"Unknown tool");continue;}
                var res=await Protocol.Call(name,p.TryGetProperty("arguments",out var a)?a:new{});
                result=new{content=new[]{new{type="text",text=res.GetRawText()}},isError=!res.GetProperty("ok").GetBoolean()};
            }
            else { Error(-32601,"Unknown method");continue; }
            Console.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,result}));
        }
        catch(JsonException){Error(-32700,"Invalid JSON");}
        catch(Exception e){Error(-32602,e is TimeoutException or IOException?"TokenScope unavailable":"Invalid arguments");}
        void Error(int code,string message)=>Console.WriteLine(JsonSerializer.Serialize(new{jsonrpc="2.0",id,error=new{code,message}}));
    }
}
