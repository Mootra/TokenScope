using System.Text.Json;

namespace TokenScope;

static class LocalExport
{
    public static Dictionary<string,string> Places()
    {
        var map=new Dictionary<string,string>{
            [Locale.Text("文档","Documents")]=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            [Locale.Text("桌面","Desktop")]=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            [Locale.Text("下载","Downloads")]=Path.Combine(Db.Home,"Downloads"),
            [Locale.Text("应用目录","App folder")]=Db.Root
        };
        return map.Where(x=>Directory.Exists(x.Value) && !x.Value.StartsWith(@"\\")).
            ToDictionary(e=>e.Key,e=>e.Value);
    }
    static bool Local(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!Path.IsPathRooted(path))return false;
        var drive=new DriveInfo(Path.GetPathRoot(path)!);
        return drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady;
    }
    public static object Browse(string path)
    {
        try{
            if(!Local(path))return new{error=Locale.Text("请选择本地文件夹。","Choose a folder on a local drive.")};
            var dir=new DirectoryInfo(path);
            var options=new EnumerationOptions{AttributesToSkip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint};
            var items=dir.EnumerateDirectories("*",options).Take(1001).Select(it=>it.Name)
                .OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
            return new{path=dir.FullName,parent=dir.Parent?.FullName,items=items.Take(1000),limited=items.Length>1000};
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){
            return new{error=Locale.Text("无法打开此文件夹，试试其他路径。","Cannot open this folder. Try another location.")};
        }
    }
    // Renderer provides a local folder and base name only. The payload always comes from our query.
    public static object Write(JsonElement args,string response)
    {
        try{
            using var result=JsonDocument.Parse(response);
            if(!result.RootElement.Flag("ok"))return new{error=Locale.Text("无法读取本次统计。","Unable to read this report.")};
            string folder=args.S("folder").Trim(),name=args.S("filename").Trim();
            if(!Local(folder) || !Directory.Exists(folder))
                return new{error=Locale.Text("请输入已有的本地文件夹路径。","Enter an existing local folder.")};
            if(name.EndsWith(".json",StringComparison.OrdinalIgnoreCase))name=name[..^5];
            if(name.Length is 0 or >120 || name.IndexOfAny(Path.GetInvalidFileNameChars())!=-1 ||
               name.EndsWith(' ') || name.EndsWith('.') || System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|AUX|PRN|NUL|COM\d|LPT\d)(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return new{error=Locale.Text("请更换文件名，避免特殊符号或保留名称。","Choose a valid file name without reserved names or special characters.")};
            var path=Path.Combine(Path.GetFullPath(folder),name+".json");
            using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            JsonSerializer.Serialize(stream,result.RootElement,new JsonSerializerOptions{WriteIndented=true});
            return new{path};
        }catch(UnauthorizedAccessException){return new{error=Locale.Text("该文件夹不可写，请更换保存位置。","Cannot write to that folder. Choose another location.")};}
        catch(IOException ex) when((ex.HResult&65535) is 80 or 183){return new{error=Locale.Text("已有同名文件。请更换文件名，已有内容会保留。","A file with this name already exists. Choose a different name to keep the original.")};}
        catch(Exception ex) when(ex is IOException or ArgumentException or NotSupportedException){return new{error=Locale.Text("写入失败，请检查路径和磁盘空间。","Cannot save the file. Check the path and available disk space.")};}
    }
}
