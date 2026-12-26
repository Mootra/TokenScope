using System.Text.Json;
namespace TokenScope;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try{
            ApplicationConfiguration.Initialize();
            if(args.Contains("--smoke") && (!File.Exists(Path.Combine(AppContext.BaseDirectory,"isolated-test.txt")) ||
                !Db.Root.StartsWith(AppContext.BaseDirectory,StringComparison.OrdinalIgnoreCase)))return 2;
            string name=@"Local\"+Protocol.Pipe;
            using var mutex=new Mutex(true,name,out var first);
            using var open=new EventWaitHandle(false,EventResetMode.AutoReset,name+".open");
            if(!first){
                if(args.Contains("--background") || args.Contains("--index") || args.Contains("--smoke"))return 2;
                WindowHost.TransferActivation();
                open.Set();
                return 0;
            }
            Db.Init();
            using(var db=Db.Open(true))Locale.Language=db.Pref("language","zh-CN");
            if(args.Contains("--index"))
            {
                using var cancel=new CancellationTokenSource();
                var index=new Indexer();
                index.Start(cancel.Token,args.Contains("--rebuild"));
                do{
                    File.WriteAllText(Path.Combine(Db.Root,"import.json"),JsonSerializer.Serialize(index.Progress));
                    Thread.Sleep(1200);
                }while(index.Busy);
                File.WriteAllText(Path.Combine(Db.Root,"import.json"),JsonSerializer.Serialize(index.Progress));
                return index.Errors>0?1:0;
            }
            using var tray=new Tray(open,args.Contains("--background"),args.Contains("--smoke"));
            Application.Run(tray);
            return Environment.ExitCode;
        }
        catch(Exception e){Indexer.Log(e);return 1;}
    }
}
