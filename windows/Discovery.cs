using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace TokenScope;

record Source(string App,string Env,string Profile,string Root)
{
    public string Id => $"{Env}/{App}/{Profile}".ToLowerInvariant();
    public int Excluded;
    public bool Linux=>Env!="Windows";
}
static class Discovery
{
    // Optional one-time filename inventory, never a live dependency on a bridge.
    static readonly HashSet<string> OldWindows=Historical();
    static HashSet<string> Historical()
    {
        var list=Path.Combine(Db.Root,"windows-rollouts.txt");
        return File.Exists(list)?File.ReadLines(list).Select(x=>x.Trim().Split(".jsonl")[0]).ToHashSet(StringComparer.OrdinalIgnoreCase):[];
    }
    static readonly EnumerationOptions Local=new(){AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
    static readonly EnumerationOptions Deep=new(){AttributesToSkip=FileAttributes.ReparsePoint,RecurseSubdirectories=true,IgnoreInaccessible=false,MaxRecursionDepth=12};

    public static string[] Running()
    {
        var exe=Path.Combine(Environment.SystemDirectory,"wsl.exe");
        if(!File.Exists(exe))return [];
        using var proc=Process.Start(new ProcessStartInfo(exe,"--list --running --quiet") {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.Unicode });
        if(proc==null)return [];
        var output=proc.StandardOutput.ReadToEndAsync();
        if(!proc.WaitForExit(6000)) { proc.Kill(); return []; }
        if(proc.ExitCode!=0)return [];
        return output.GetAwaiter().GetResult().Replace("\0","").Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Where(name=>Regex.IsMatch(name,@"^[\w. -]+$") && !name.StartsWith("docker-desktop",StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    static IEnumerable<Source> InHome(string home,string env)
    {
        foreach(var dir in new DirectoryInfo(home).EnumerateDirectories(".*",Local))
        {
            var m=Regex.Match(dir.Name,@"^\.(codex|claude|dsh|qoder|workbuddy)(?:-([\w-]+))?$");
            if(!m.Success || dir.Name.Contains("backup") || dir.Name.Contains("session-delete")) continue;
            var (app,sub)=m.Groups[1].Value switch{
                "codex"=>("Codex","sessions"),"claude"=>("Claude","projects"),
                "dsh"=>("DSH","sessions"),"qoder"=>("Qoder","projects"),_=>("WorkBuddy","projects")};
            if(!Directory.Exists(Path.Combine(dir.FullName,sub)) && (app!="Codex" || !Directory.Exists(Path.Combine(dir.FullName,"archived_sessions"))))continue;
            var record=new Source(app,env,m.Groups[2].Success?m.Groups[2].Value:"default",dir.FullName);
            yield return record;
            if(record.Linux && app=="Codex" && OldWindows.Count>0 && Directory.Exists(Path.Combine(dir.FullName,"archived_sessions"))
                && Directory.EnumerateFiles(Path.Combine(dir.FullName,"archived_sessions"),"*.jsonl*",Deep)
                  .Any(f=>OldWindows.Contains(Path.GetFileName(f).Split(".jsonl")[0])))
                yield return record with{Profile="windows-history-"+record.Profile};
        }
        foreach(var sub in new[]{"antigravity","antigravity-cli"})
        {
            var root=Path.Combine(home,".gemini",sub,"brain");
            if(Directory.Exists(root)) yield return new Source(sub=="antigravity"?"Antigravity":"Antigravity CLI",env,"default",root);
        }
    }
    public static IEnumerable<Source> Windows()
    {
        foreach(var s in InHome(Db.Home,"Windows"))yield return s;
        var roaming=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach(var root in new[]{roaming,Path.Combine(roaming,"@gezhi")})
        {
            if(!Directory.Exists(root))continue;
            foreach(var dir in new DirectoryInfo(root).EnumerateDirectories("*",Local))
            {
                if(root==roaming && !Regex.IsMatch(dir.Name,"^(gezhi|格致)",RegexOptions.IgnoreCase)) continue;
                if(dir.EnumerateFiles("*usage.jsonl",Local).Any()) yield return new Source("Gezhi","Windows",root==roaming?dir.Name:"@"+dir.Name,dir.FullName);
            }
        }
        var cursor=Path.Combine(roaming,"Cursor","User","globalStorage","state.vscdb");
        if(File.Exists(cursor))yield return new Source("Cursor","Windows","default",cursor);
    }
    public static IEnumerable<Source> Wsl(string distro)
    {
        var homes=@"\\wsl.localhost\"+distro+@"\home";
        if(!Directory.Exists(homes)) yield break;
        foreach(var home in new DirectoryInfo(homes).EnumerateDirectories("*",Local))
            foreach(var s in InHome(home.FullName,"WSL · "+distro+" · "+home.Name)) yield return s;
    }
    public static IEnumerable<FileInfo> Files(Source s,HashSet<string> primary)
    {
        if(s.App=="Cursor"){yield return new FileInfo(s.Root);yield break;}
        if(s.App.StartsWith("Antigravity")){
            foreach(var parent in new DirectoryInfo(s.Root).EnumerateDirectories("*",Local)){
                var file=new FileInfo(Path.Combine(parent.FullName,".system_generated","logs","transcript_full.jsonl"));
                if(file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint) && Accept(file,s,primary))yield return file;
            }
            yield break;
        }
        var folders=s.App switch { "Codex"=>new[]{"sessions","archived_sessions"},"DSH"=>["sessions"],
            "Claude" or "Qoder" or "WorkBuddy"=>["projects"],_=>[""]};
        if(s.Profile.StartsWith("windows-history-"))folders=["archived_sessions"];
        foreach(var sub in folders)
        {
            var dir=new DirectoryInfo(Path.Combine(s.Root,sub));
            if(!dir.Exists) continue;
            IEnumerable<DirectoryInfo> roots=[dir];
            if(sub!="")
            {
                roots=dir.EnumerateDirectories("*",Local).Where(f=>{
                    bool skip=f.Name.StartsWith("cc-switch-bridge-") || (!s.Linux && s.App=="Claude" && Regex.IsMatch(f.Name,@"^-(wsl-|gezhi-|dsh-desktop-|qoder-)"));
                    if(skip)s.Excluded++;
                    return !skip;
                });
                foreach(var f in dir.EnumerateFiles("*.jsonl*",Local)) if(Accept(f,s,primary))yield return f;
            }
            foreach(var root in roots)
                foreach(var f in root.EnumerateFiles("*.jsonl*",s.App=="Gezhi"?Local:Deep))
                    if(Accept(f,s,primary))yield return f;
        }
    }
    public static bool ChangedFile(Source s,FileInfo f)
    {
        if(s.Linux || !f.Exists || f.Attributes.HasFlag(FileAttributes.ReparsePoint))return false;
        var rel=Path.GetRelativePath(s.Root,f.FullName);
        if(rel.StartsWith("..") || Path.IsPathRooted(rel) || rel.Contains("cc-switch-bridge-"))return false;
        if(s.App=="Claude" && Regex.IsMatch(rel,@"^projects\\-(wsl-|gezhi-|dsh-desktop-|qoder-)"))return false;
        if(s.App.StartsWith("Antigravity") && !rel.EndsWith(@"\.system_generated\logs\transcript_full.jsonl"))return false;
        return Accept(f,s,[]);
    }
    static bool Accept(FileInfo f,Source s,HashSet<string> primary)
    {
        if(!Regex.IsMatch(f.Name,@"\.jsonl(\.zst[d]?)?$"))return false;
        if(s.App=="Gezhi")return Regex.IsMatch(f.Name,@"(^|[._-])usage\.jsonl$",RegexOptions.IgnoreCase);
        if(s.App=="DSH")return f.Name.StartsWith("session.v4.");
        if(s.App=="Codex")
        {
            var key=f.Name.Split(".jsonl")[0];
            if(!s.Linux) primary.Add(key);
            else if(primary.Contains(key)) { s.Excluded++; return false; }
            else if(s.Profile.StartsWith("windows-history-")!=(OldWindows.Contains(key) && f.FullName.Contains("\\archived_sessions\\")))return false;
        }
        if(s.App.StartsWith("Antigravity") && !s.Linux && File.Exists(Path.Combine(f.Directory!.Parent!.Parent!.FullName,".cc-switch-wsl-agy")))
        {s.Excluded++;return false;}
        return true;
    }
}
