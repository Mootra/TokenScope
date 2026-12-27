using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using System.Diagnostics;
using System.Drawing;

namespace TokenScope;

sealed class Tray:ApplicationContext
{
    readonly Control ui=new();
    readonly Service service;
    readonly NotifyIcon icon;
    readonly RegisteredWaitHandle wake;
    readonly bool test;
    MainWindow? window;
    QuickPanel? quick;
    public Tray(EventWaitHandle signal,bool silent,bool verify)
    {
        test=verify;
        _=ui.Handle;
        service=new Service((page,id)=>ui.BeginInvoke(()=>Show(page,id)));
        Application.ThreadException+=OnUiError;
        icon=new NotifyIcon{Text="TokenScope",Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),Visible=!test};
        icon.MouseClick+=(_,e)=>{
            if(e.Button==MouseButtons.Left)Show();
            if(e.Button==MouseButtons.Right){
                quick?.Close();
                quick=new QuickPanel(service,p=>Show(p),ExitThread);
                quick.Popup(Control.MousePosition);
            }
        };
        icon.MouseDoubleClick+=(_,e)=>{if(e.Button==MouseButtons.Left)Show();};
        wake=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>ui.BeginInvoke(()=>Show()),null,Timeout.Infinite,false);
        service.Begin();
        if(!silent)ui.BeginInvoke(()=>Show());
    }
    void OnUiError(object sender,ThreadExceptionEventArgs e)
    {
        Indexer.Log(e.Exception);
        if(window is {IsDisposed:false})window.FailWindow();
    }
    void Show(string? page=null,string id="")
    {
        if(quick is { IsDisposed:false })quick.Close();
        if(window==null || window.IsDisposed)
        {
            window=new MainWindow(service,test,ExitThread);
            if(test)window.Show();
        }
        if(page!=null)window.Navigate(page,id);
        if(!test)WindowHost.Reveal(window);
    }
    protected override void ExitThreadCore()
    {
        wake.Unregister(null);
        Application.ThreadException-=OnUiError;
        icon.Visible=false;icon.Dispose();quick?.Dispose();
        window?.Dispose();service.Dispose();ui.Dispose();
        base.ExitThreadCore();
    }
}

sealed partial class MainWindow:Form
{
    readonly WebView2 view=new(){Dock=DockStyle.Fill};
    readonly Service api;
    readonly Action exit;
    readonly bool test;
    string initial="overview",selected="";
    new const string Site="https://tokenscope.invalid/index.html";
    bool ready;
    protected override bool ShowWithoutActivation=>test;
    public MainWindow(Service service,bool smoke,Action done)
    {
        api=service;test=smoke;exit=done;
        Text="TokenScope";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.None;
        using(var db=Db.Open(true))ApplyFrameTheme(db.Pref("theme")=="dark");
        var bounds=(Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1280,800));
        double scale=DeviceDpi/96d;
        Size=new Size(Math.Min((int)(1410*scale),bounds.Width-32),Math.Min((int)(930*scale),bounds.Height-40));
        StartPosition=FormStartPosition.CenterScreen;
        if(test){Opacity=0;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Location=new Point(bounds.Left+8,bounds.Top+8);Size=new Size(1360,870);}
        Controls.Add(view);
        PrepareFrame();
        Shown+=async(_,_)=>await LoadWeb();
    }
    public void Navigate(string page,string id)
    {
        initial=page;selected=id;
        if(ready)view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{page,id}));
    }
    async Task LoadWeb()
    {
        try{
            var opt=new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-sync --disable-extensions");
            var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Db.Root,test?"WebView2-Smoke":"WebView2"),opt);
            if(IsDisposed)return;
            await view.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var web=view.CoreWebView2;
            web.Settings.AreDevToolsEnabled=false;web.Settings.AreDefaultContextMenusEnabled=false;
            web.Settings.IsStatusBarEnabled=false;web.Settings.IsPasswordAutosaveEnabled=false;
            web.Settings.IsGeneralAutofillEnabled=false;web.Settings.IsWebMessageEnabled=true;
            web.Settings.IsSwipeNavigationEnabled=false;web.Settings.IsBuiltInErrorPageEnabled=false;
            web.Settings.AreDefaultScriptDialogsEnabled=false;web.Settings.AreBrowserAcceleratorKeysEnabled=false;
            web.Settings.IsZoomControlEnabled=false;web.Settings.IsPinchZoomEnabled=false;
            web.Settings.IsNonClientRegionSupportEnabled=true;
            web.ProcessFailed+=(_,e)=>{
                if(!IsDisposed && e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
                    FailWindow();
            };
            if(test)await web.AddScriptToExecuteOnDocumentCreatedAsync("window.addEventListener('error',e=>window.smokeError=[e.message,e.lineno]);");
            web.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=Site;
            web.NewWindowRequested+=(_,e)=>e.Handled=true;
            web.DownloadStarting+=(_,e)=>e.Cancel=true;
            web.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            web.SetVirtualHostNameToFolderMapping("tokenscope.invalid",Path.Combine(AppContext.BaseDirectory,"www"),CoreWebView2HostResourceAccessKind.Deny);
            web.WebMessageReceived+=async(_,e)=>{
                if(e.Source!=Site)return;
                var raw=e.WebMessageAsJson;
                if(raw.Length>65536)return;
                string result;
                try{
                    using var doc=JsonDocument.Parse(raw);
                    var j=doc.RootElement;var method=j.S("method");
                    if(method is "frame" or "export" or "places" or "folders" or "copy" or "try")
                    {
                        var args=j.Get("args");
                        object answer=true;
                        if(method=="frame")answer=FrameAction(args.S("action"));
                        if(method=="places")answer=LocalExport.Places();
                        if(method=="folders")answer=await Task.Run(()=>LocalExport.Browse(args.S("folder")));
                        if(method=="try")
                        {
                            if(!Protocol.Methods.ContainsKey(args.S("name")))throw new ArgumentException();
                            answer=await Protocol.Call(args.S("name"),args.Get("input"),false);
                        }
                        if(method=="copy")Clipboard.SetText(args.S("value"));
                        if(method=="export")
                        {
                            var request=JsonSerializer.Serialize(new{method="get_usage",args=args.Get("filters")});
                            var r=await Task.Run(()=>api.Handle(request,true));
                            if(IsDisposed)return;
                            answer=await Task.Run(()=>LocalExport.Write(args,r));
                        }
                        result=JsonSerializer.Serialize(new{id=j.N("id"),ok=true,data=answer});
                    }
                    else result=await Task.Run(()=>api.Handle(raw,true));
                    if(method=="set" && j.Get("args").S("key")=="theme" && !IsDisposed)
                        ApplyFrameTheme(j.Get("args").S("value")=="dark");
                    if(!IsDisposed && web.Source==Site)web.PostWebMessageAsJson(result);
                }
                catch(Exception failure){
                    Indexer.Log(failure);
                    if(!IsDisposed && web.Source==Site){
                        using var d=JsonDocument.Parse(raw);
                        web.PostWebMessageAsJson(JsonSerializer.Serialize(new{id=d.RootElement.N("id"),ok=false,error=Locale.Text("操作未完成。","The operation could not be completed.")}));
                    }
                }
            };
            web.NavigationCompleted+=async(_,e)=>{
                if(IsDisposed)return;
                if(!e.IsSuccess){FailWindow();return;}
                ready=true;Navigate(initial,selected);
                SendFrameState();
                if(test)await Verify(web);
            };
            web.Navigate(Site);
        }
        catch(Exception ex)
        {
            if(IsDisposed)return;
            Indexer.Log(ex);
            if(test){Environment.ExitCode=1;exit();return;}
            FailWindow();
        }
    }
    async Task Verify(CoreWebView2 web)
    {
        try{
            var path=AppContext.BaseDirectory;
            string diagnostic=await web.ExecuteScriptAsync("({url:location.href,loaded:document.readyState,js:!!window.tsReady,body:!!document.querySelector('#shell'),err:window.smokeError})");
            File.AppendAllText(Path.Combine(path,"smoke.log"),diagnostic+"\n");
            foreach(var page in Protocol.Pages)
            {
                bool ok=false;
                for(int i=0;i<60 && !ok;i++)
                {
                    await Task.Delay(200);
                    if(await web.ExecuteScriptAsync("!!window.tsReady")!="true")continue;
                    if(await web.ExecuteScriptAsync($"document.body.dataset.page==='{page}'")=="true")ok=true;
                    else if(i%10==0)Navigate(page,"");
                }
                if(!ok)throw new InvalidOperationException("Page failed "+page+" "+await web.ExecuteScriptAsync("({page:document.body.dataset.page,error:document.body.dataset.failure,state:window.smokeError,pending:typeof calls==='object'?calls.size:-1})"));
                await Task.Delay(350);
                var report=await web.ExecuteScriptAsync("({w:innerWidth,h:innerHeight,overflow:document.documentElement.scrollWidth-innerWidth,cards:document.querySelectorAll('.card').length,rows:document.querySelectorAll('tbody tr').length,err:document.body.dataset.failure})");
                File.AppendAllText(Path.Combine(path,"smoke.log"),page+" "+report+"\n");
                if(report.Contains("\"err\":"))throw new Exception("Renderer error");
                if(page is "overview" or "health" or "analysis"){
                    using var png=File.Create(Path.Combine(path,page+".png"));
                    await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
                }
            }
            async Task VerifyAction(string action,string condition)
            {
                if(await web.ExecuteScriptAsync(action)!="true")throw new Exception("Unreachable control "+action);
                for(int i=0;i<40;i++){
                    await Task.Delay(130);
                    if(await web.ExecuteScriptAsync("!!("+condition+")")=="true")return;
                }
                throw new Exception("Failed "+condition+" "+await web.ExecuteScriptAsync("document.body.dataset.failure"));
            }
            string Click(string act,string id="")=>"(()=>{const b=document.querySelector('[data-act=\""+act+"\"]"+(id.Length==0?"":"[data-id=\""+id+"\"]")+"');if(!b)return false;b.click();return true})()";
            await VerifyAction(Click("settings","channels"),"document.querySelectorAll('[data-act=source]').length>=1");
            await VerifyAction(Click("healthTab","wsl"),"document.querySelector('[data-act=healthTab][data-id=wsl].on')");
            await VerifyAction(Click("settings","ai"),"document.querySelector('[name=arg]')");
            await VerifyAction(Click("protocol","cli"),"document.querySelector('.ts-out').textContent.includes('--hours 24')");
            await VerifyAction(Click("run"),"document.querySelector('#response')?.textContent.includes('\"requests\"')");
            await VerifyAction(Click("settings","privacy"),"document.querySelector('[data-id=content]')");
            await VerifyAction(Click("page","sessions"),"document.querySelector('.session-pick')");
            await VerifyAction(Click("detailTab","requests"),"document.querySelector('[data-act=detailTab][data-id=requests].on')");
            await VerifyAction(Click("detailTab","content"),"document.querySelector('.body-opt')");
            await VerifyAction(Click("detailTab","related"),"document.querySelector('[data-act=detailTab][data-id=related].on')");
            await VerifyAction("(()=>{const q=document.querySelector('[name=q]');q.value='tokenscope__no_such_session__';q.dispatchEvent(new Event('input',{bubbles:true}));return true})()","document.querySelector('.inbox .empty')");
            await VerifyAction(Click("home"),"document.querySelector('.ts-graph')");
            bool isolated=File.Exists(Path.Combine(path,"isolated-test.txt")) && Db.Root.StartsWith(path,StringComparison.OrdinalIgnoreCase);
            async Task Snapshot(string label)
            {
                if(!isolated)return;
                await Task.Delay(320);
                using var png=File.Create(Path.Combine(path,label+".png"));
                await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,png);
            }
            string Press(string selector)=>"(()=>{const b=document.querySelector('"+selector+"');if(!b)return false;b.click();return true})()";
            if(isolated){
                Size=new Size(1250*frameDpi/96+2*Rim,855*frameDpi/96+2*Rim);
                await VerifyAction(Click("period","24h"),"document.querySelector('#rollingRange') && document.querySelectorAll('[data-bin]').length===24 && document.querySelector('.kpi[data-id=requests]').textContent.includes('40')");
                await Snapshot("rolling");
                await VerifyAction(Click("language","en"),"document.documentElement.lang==='en' && document.querySelector('h1').textContent==='Overview' && document.querySelector('#rollingRange')");
                using(var settings=Db.Open(true))if(settings.Pref("language")!="en")throw new Exception("Language was not saved");
                await Snapshot("rolling-en");
                // Exercise the live WebView on both sides of the old rail breakpoint.
                async Task<double> CheckLayout(int width,int height)
                {
                    Size=new Size((int)Math.Round(width*frameDpi/96d)+2*Rim,(int)Math.Round(height*frameDpi/96d)+2*Rim);
                    await Task.Delay(200);
                    var result=await web.ExecuteScriptAsync("""
                        (()=>{
                          const el=q=>document.querySelector(q),box=q=>el(q).getBoundingClientRect();
                          const axis=el('.ts-axis'), m=axis.getScreenCTM();
                          return {width:innerWidth,height:innerHeight,dpr:devicePixelRatio,
                            plot:box('.ts-graph').width,ratio:m.a/m.d,
                            overflow:Math.max(...['#shell','.top-actions','.kpis','.graphs','.ts-graph','.ts-mix']
                              .map(q=>el(q).scrollWidth-el(q).clientWidth)),
                            overlapping:box('.top-actions').bottom>box('#rollingRange').top+1,
                            offscreen:box('#frameButtons').right>innerWidth+1||box('aside').bottom>innerHeight+1};
                        })()
                        """);
                    File.AppendAllText(Path.Combine(path,"smoke.log"),$"resize {width}x{height} frame {frameDpi} device {DeviceDpi} hwnd {GetDpiForWindow(Handle)} viewDpi {GetDpiForWindow(view.Handle)} web {view.ClientSize.Width}x{view.ClientSize.Height} {result}\n");
                    using var report=JsonDocument.Parse(result);
                    var r=report.RootElement;
                    if(Math.Abs(r.Get("dpr").GetDouble()*96-frameDpi)>1 ||
                       Math.Abs(r.Get("width").GetDouble()*r.Get("dpr").GetDouble()-view.ClientSize.Width)>2 ||
                       Math.Abs(r.Get("height").GetDouble()*r.Get("dpr").GetDouble()-view.ClientSize.Height)>2 ||
                       Math.Abs(r.Get("ratio").GetDouble()-1)>.02 || r.N("overflow")>1 ||
                       r.Flag("overlapping") || r.Flag("offscreen"))
                        throw new Exception("Responsive layout "+result);
                    return r.Get("plot").GetDouble();
                }
                var narrow=await CheckLayout(960,658);
                var wider=await CheckLayout(961,658);
                if(wider<narrow-2)throw new Exception("Plot shrank while widening the window");
                await CheckLayout(888,620);
                await Snapshot("narrow");
                foreach(var display in Screen.AllScreens){
                    // Keep the non-activating, fully transparent test form on a real
                    // monitor. Off-screen HWNDs and WebView2 can pick different DPIs.
                    Location=WindowHost.Center(display.WorkingArea,Size).Location;
                    await Task.Delay(350);
                    await CheckLayout(1004,640);
                }
                Location=Screen.PrimaryScreen?.WorkingArea.Location??Point.Empty;
                await Task.Delay(300);
                await CheckLayout(1430,785);
                await CheckLayout(1250,855);
                await VerifyAction("(()=>{const g=document.querySelector('.ts-graph');g.focus();g.dispatchEvent(new KeyboardEvent('keydown',{key:'Home',bubbles:true}));return true})()",
                    "document.querySelector('.ts-graph').getAttribute('aria-valuenow')==='0' && !document.querySelector('.ts-tooltip').hidden");
                await web.ExecuteScriptAsync("document.querySelector('.ts-graph').blur()");
                await VerifyAction(Click("chartMode","bars"),"document.querySelectorAll('#chart .column').length===4");
                await VerifyAction(Click("component","cacheRead"),"document.querySelector('.trend h2').textContent.includes('Cache read')");
                await Snapshot("bars");
                await VerifyAction(Click("component","cacheRead"),"document.querySelector('.trend h2').textContent.includes('Total tokens')");
                await VerifyAction(Click("chartMode","line"),"document.querySelector('#chart .current-line')");
                await VerifyAction(Press(".peak"),"document.querySelectorAll('.ts-sess tbody tr').length===1 && document.querySelector('#scope')");
                await VerifyAction(Click("returnUsage"),"document.querySelector('#rollingRange')");
                await VerifyAction(Click("page","experiments"),"document.querySelector('h1').textContent==='Compare' && document.querySelector('#rollingRange')");
                await VerifyAction(Click("labGroup","channels"),"document.querySelectorAll('.compare-row .score').length===14");
                Size=new Size(882*frameDpi/96,635*frameDpi/96);
                await Snapshot("compare-en");
                if(await web.ExecuteScriptAsync("Math.abs(document.querySelectorAll('.score span')[0].clientWidth-document.querySelectorAll('.score span')[1].clientWidth)<2")!="true")
                    throw new Exception("Mismatched comparison scales");
                await VerifyAction(Click("page","analysis"),"document.querySelector('.column-mode')?.offsetWidth>0");
                await VerifyAction(Click("columns","tokens"),"document.querySelector('th[data-col=cacheRead]').offsetWidth>0 && !document.querySelector('th[data-col=usd]').offsetWidth");
                await Snapshot("columns-en");
                await VerifyAction(Click("columns","summary"),"document.querySelector('th[data-col=usd]').offsetWidth>0 && !document.querySelector('th[data-col=cacheRead]').offsetWidth");
                if(await web.ExecuteScriptAsync("document.querySelector('.rank-table').scrollWidth<=document.querySelector('.rank-table').clientWidth+1")!="true")
                    throw new Exception("Clipped compact usage columns");
                Size=new Size(1440*frameDpi/96,865*frameDpi/96);
                await VerifyAction(Click("page","overview"),"document.querySelectorAll('[data-bin]').length===24");
                await VerifyAction(Click("period","week"),"document.querySelectorAll('[data-bin]').length===7");
                await Snapshot("week-en");
                await VerifyAction(Click("page","analysis"),"document.querySelectorAll('.rank-main').length===10");
                await VerifyAction(Click("expandStat"),"document.querySelectorAll('.rank-sub').length===2");
                await Snapshot("channels-en");
                await VerifyAction(Click("language","zh-CN"),"document.documentElement.lang==='zh-CN' && document.querySelectorAll('.rank-sub').length===2 && document.querySelector('h1').textContent==='用量分析'");
                await VerifyAction(Click("home"),"document.querySelectorAll('[data-bin]').length===24");
                await VerifyAction(Click("period","week"),"document.querySelectorAll('[data-bin]').length===7");
                await Snapshot("week");
                await VerifyAction(Click("page","analysis"),"document.querySelectorAll('.rank-main').length===10");
                await VerifyAction(Click("expandStat"),"document.querySelectorAll('.rank-sub').length===2");
                await Snapshot("channels");
                await VerifyAction(Click("home"),"document.querySelectorAll('[data-bin]').length===24");
                await VerifyAction(Click("period","24h"),"document.querySelector('#rollingRange')");
                await VerifyAction(Click("language","en"),"document.querySelector('h1').textContent==='Overview' && document.querySelector('#rollingRange')");
            }
            await VerifyAction(Press("[data-frame=more]"),"document.querySelector('[role=menu]')");
            await VerifyAction(Press("[data-frame=more]"),"!document.querySelector('[role=menu]')");
            await VerifyAction(Press("[data-select=channel]"),"document.querySelector('[role=listbox]')");
            await Snapshot("picker");
            await VerifyAction(Press("[role=option]"),"!document.querySelector('[role=listbox]')");
            await VerifyAction(Click("period","calendar"),"document.querySelectorAll('.calendar-month').length===2");
            await Snapshot("calendar");
            await VerifyAction(Press("[data-day]:not(:disabled)"),"document.querySelectorAll('[data-day][aria-pressed=true]').length===1");
            await VerifyAction(Press("[data-dismiss]"),"!document.querySelector('.ts-modal')");
            await VerifyAction(Click("export"),"document.querySelector('#saveForm')");
            await Snapshot("export");
            if(isolated){
                string folder=JsonSerializer.Serialize(path);
                var f=Guid.NewGuid().ToString("N");
                await VerifyAction("(()=>{document.querySelector('#fileFolder').value="+folder+";document.querySelector('#browseFolders').click();return true})()","document.querySelector('#folderTree button[data-folder]')");
                await VerifyAction(Press("#browseFolders"),"document.querySelector('#folderTree').hidden");
                await VerifyAction("(()=>{document.querySelector('#fileFolder').value="+folder+";document.querySelector('#fileBase').value='"+f+"';document.querySelector('#saveForm').requestSubmit();return true})()","!document.querySelector('#saveForm')");
                using var export=JsonDocument.Parse(File.ReadAllText(Path.Combine(path,f+".json")));
                var exportData=export.RootElement.Get("data");
                if(!export.RootElement.Flag("ok") || exportData.Get("channelModels").GetArrayLength()==0 ||
                    exportData.N("hours")!=24 || exportData.N("end")-exportData.N("start")!=86400000 || exportData.Get("total").N("requests")!=40 ||
                    exportData.Get("previous").N("requests")!=20 || exportData.Get("comparison").EnumerateArray().Sum(row=>row.N("requests"))!=20)
                    throw new Exception("Missing channel/model export");
                await VerifyAction(Click("export"),"document.querySelector('#saveForm')");
                await VerifyAction("(()=>{document.querySelector('#fileFolder').value="+folder+";document.querySelector('#fileBase').value='"+f+"';document.querySelector('#saveForm').requestSubmit();return true})()","document.querySelector('#saveInfo.warn')");
                await VerifyAction(Press("[data-dismiss]"),"!document.querySelector('.ts-modal')");
                await VerifyAction(Click("theme"),"document.documentElement.dataset.theme==='dark'");
                await Snapshot("dark");
                await VerifyAction(Click("theme"),"document.documentElement.dataset.theme==='light'");
                using var quick=new QuickPanel(api,_=>{},()=>{}){Opacity=0,Location=new Point(-17000,-17000)};
                quick.Show();
                await quick.ReadUsage();
                await Task.Delay(160);
                if(quick.Controls.Count!=5 || quick.Controls.OfType<InkButton>().Any(b=>!b.Visible || !b.IsHandleCreated || !quick.ClientRectangle.Contains(b.Bounds)))throw new Exception("Tray controls missing");
                using var bitmap=new Bitmap(quick.Width,quick.Height);
                quick.DrawToBitmap(bitmap,quick.ClientRectangle);
                bitmap.Save(Path.Combine(path,"quick.png"),System.Drawing.Imaging.ImageFormat.Png);
                quick.Close();
                Size=new Size(920*frameDpi/96+2*Rim,670*frameDpi/96+2*Rim);
                await Snapshot("small");
                if(await web.ExecuteScriptAsync("document.querySelector('.stats-bar .top-actions').getBoundingClientRect().bottom<=document.querySelector('#rollingRange').getBoundingClientRect().top")!="true")
                    throw new Exception("Date range overlaps controls");
                await VerifyAction(Click("drill"),"document.querySelectorAll('.ts-sess tbody tr').length===4 && document.querySelector('#scope').textContent.includes('Back to Overview')");
                await Snapshot("scoped-en");
                await VerifyAction(Click("returnUsage"),"document.querySelector('#rollingRange')");
                await VerifyAction(Click("page","settings"),"document.querySelector('.ts-menu')");
                await VerifyAction(Click("settings","channels"),"document.querySelector('[data-act=source]')");
                if(await web.ExecuteScriptAsync("document.querySelector('#shell').innerText.includes('1 sessions')")!="false")
                    throw new Exception("Channel session count must use the singular form");
                await Snapshot("sources-en");
                await VerifyAction(Click("page","health"),"document.querySelector('[data-act=rebuild]')");
                await Snapshot("health-en");
                await VerifyAction(Click("page","settings"),"document.querySelector('.ts-menu')");
                await VerifyAction(Click("settings","general"),"document.querySelector('[data-act=setTheme]')");
                await Snapshot("settings-en");
                await VerifyAction(Press(".ts-panels [data-act=language][data-id=zh-CN]"),"document.documentElement.lang==='zh-CN' && document.querySelector('h1').textContent==='设置'");
                if(await web.ExecuteScriptAsync("document.querySelector('#shell').scrollWidth<=innerWidth")!="true")throw new Exception("narrow layout");
            }
            else await VerifyAction(Press("[data-dismiss]"),"!document.querySelector('.ts-modal')");
            await VerifyAction(Click("page","health"),"document.querySelector('[data-act=rebuild]')");
            await VerifyAction(Click("rebuild"),"document.querySelector('.ts-modal')");
            await VerifyAction(Press("[data-dismiss]"),"!document.querySelector('.ts-modal')");
            await VerifyAction(Click("home"),"document.querySelector('.ts-graph')");
            if(await web.ExecuteScriptAsync("!!document.querySelector('select,details,input[type=date],input[type=search],[title]')")=="true")throw new Exception("Default widget still present");
            await VerifyAction(Click("period","week"),"document.querySelectorAll('[data-bin]').length===7");
            await VerifyAction(Click("metric","requests"),"document.querySelector('.kpi[data-id=requests][aria-pressed=true]')");
            if(isolated){
                await VerifyAction(Click("mixGroup","channels"),"document.querySelector('.ts-mix').textContent.includes('Codex')");
                await VerifyAction(Click("rankGroup","models"),"document.querySelector('.rank-name').textContent.includes('model-shared')");
                await VerifyAction(Click("expandStat"),"document.querySelectorAll('.rank-sub').length===10");
                await VerifyAction(Press(".rank-sub .rank-open"),"document.querySelector('#scope') && document.querySelectorAll('.session-pick').length===1 && document.querySelectorAll('.ts-sess tbody tr').length===6");
                if(await web.ExecuteScriptAsync("document.querySelector('.ts-sess tbody tr').getBoundingClientRect().width>0 && document.querySelector('.ts-sess tbody tr').getBoundingClientRect().top<innerHeight")!="true")
                    throw new Exception("Narrow session details hidden");
                await Snapshot("scoped");
                await VerifyAction(Click("returnUsage"),"document.querySelectorAll('.rank-sub').length===10");
                await VerifyAction(Click("rankGroup","channels"),"document.querySelector('.rank-name').textContent.includes('Codex')");
                await VerifyAction(Click("expandStat"),"document.querySelectorAll('.rank-sub').length===2");
                await VerifyAction(Click("group","channels"),"document.querySelectorAll('.rank-main').length===10");
                await VerifyAction(Click("sortStat","tokens"),"document.querySelector('.rank-table th[aria-sort=descending] [data-id=tokens]')");
                if(await web.ExecuteScriptAsync("document.querySelector('.rank-sub .rank-open').getBoundingClientRect().right<=document.querySelector('.rank-table').getBoundingClientRect().right")!="true")
                    throw new Exception("Narrow drill action clipped");
                await Snapshot("expanded");
                await VerifyAction(Click("group","projects"),"document.querySelector('.rank-name').textContent.includes('Project')");
                await VerifyAction(Click("period","all"),"document.querySelector('[data-act=period][data-id=all].on')");
                await VerifyAction(Press("[data-select=model]"),"document.querySelectorAll('[role=option]').length===6");
                await VerifyAction(Press("[role=option]:last-child"),"document.querySelector('[data-act=clearFilters]') && document.querySelectorAll('.rank-main').length===10");
                await VerifyAction(Press("[data-select=channel]"),"document.querySelectorAll('[role=option]').length===11");
                await VerifyAction(Press("[role=option]:nth-child(2)"),"document.querySelectorAll('.rank-main').length===1 && document.querySelector('.rank-name').textContent.includes('model-shared') && document.querySelector('.rank-main td:nth-child(3)').textContent==='6'");
                await VerifyAction(Click("drill"),"document.querySelector('.ts-sess') && document.querySelectorAll('.ts-sess tbody tr').length===6");
                await VerifyAction(Click("returnUsage"),"document.querySelectorAll('.rank-main').length===1 && document.querySelector('[data-id=models].on')");
                await VerifyAction(Click("clearFilters"),"!document.querySelector('[data-act=clearFilters]')");
            }
            await VerifyAction(Click("drill"),"document.querySelector('.session-pick') && document.querySelector('#scope')");
            await VerifyAction(Click("jump"),"!document.querySelector('#scope') && document.querySelector('[data-id=content]')");
            if(await web.ExecuteScriptAsync("!!document.body.dataset.failure")=="true")throw new Exception("View errors");
            File.AppendAllText(Path.Combine(path,"smoke.log"),"Navigation, languages, rolling hours, frame, calendar, export and usage checks OK\nOK\n");
        }
        catch(Exception e){Environment.ExitCode=1;File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"smoke.log"),e.Message+"\n");}
        finally{exit();}
    }
}
