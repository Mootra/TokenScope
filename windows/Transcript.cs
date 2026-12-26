using Microsoft.Data.Sqlite;
using System.Text.Json;
using ZstdSharp;

namespace TokenScope;

static class Transcript
{
    // Only the trusted window can ask for this projection. Never forward tool payloads to the renderer.
    public static object Get(SqliteConnection db,string id)
    {
        var rows=db.Rows("""
           SELECT f.path,s.app,s.env,s.status,s.enabled FROM files f JOIN sources s ON s.id=f.source
           WHERE f.sid=@p0 AND f.sid<>'' ORDER BY f.modified DESC LIMIT 4
           """,id);
        var output=new List<object>();
        foreach(var row in rows)
        {
            var app=(string)row["app"]!;
            if(app is "Cursor" or "DSH" or "Gezhi")return new{messages=output,notice="此来源目前仅展示用量和请求明细。"};
            if((long)row["enabled"]! == 0 || (string)row["status"]! != "online")throw new ArgumentException("该渠道已暂停或离线。");
            if((string)row["env"]! != "Windows" && (db.Pref("wsl","true")!="true" ||
                !Discovery.Running().Any(dist=>((string)row["env"]!).StartsWith("WSL · "+dist+" · "))))
                throw new ArgumentException("WSL 当前未运行。");
            var path=(string)row["path"]!;
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new ArgumentException("不读取重定向的文件。");
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            using var z=Path.GetExtension(path) is ".zst" or ".zstd"?new DecompressionStream(file,leaveOpen:true):null;
            using var text=new StreamReader((Stream?)z??file);
            var messages=new Queue<object>();
            while(text.ReadLine() is string line)
            {
                if(line.Length>1000000)continue;
                if(app=="Codex" && !line.Contains("\"user_message\"") && !line.Contains("\"agent_message\""))continue;
                try{
                    using var doc=JsonDocument.Parse(line);
                    var j=doc.RootElement;string role="",body="";
                    if(app=="Codex" && j.S("type")=="event_msg"){
                        var p=j.Get("payload");role=p.S("type") switch{"user_message"=>"user","agent_message"=>"assistant",_=>""};
                        body=p.S("message");
                    }
                    else if(app.StartsWith("Antigravity")){
                        role=j.S("type") switch{"USER_INPUT"=>"user","PLANNER_RESPONSE"=>"assistant",_=>""};body=j.S("content");
                    }
                    else if(app is "Claude" or "WorkBuddy" or "Qoder"){
                        var m=app=="WorkBuddy"?j:j.Get("message");role=m.S("role");body=m.S("content");
                        if(m.Get("content") is {ValueKind:JsonValueKind.Array} blocks)
                            body=string.Join("\n",blocks.EnumerateArray().Where(b=>b.S("type")=="text").Select(b=>b.S("text")));
                    }
                    if(role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(body))continue;
                    messages.Enqueue(new{role,body=Db.Short(body,5000)});
                    if(messages.Count>60)messages.Dequeue();
                }catch(JsonException){}
            }
            output.InsertRange(0,messages);
            if(output.Count>=60)break;
        }
        return new{messages=output.TakeLast(60),notice="仅显示最近 60 条可读文本，每条最多 5,000 字。"};
    }
}
