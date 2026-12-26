using System.Drawing.Drawing2D;

namespace TokenScope;

static class Ink
{
    public static Color Tone(int n)=>Color.FromArgb(n,n,n);
    public static void Shape(Graphics g,Color color,Rectangle bounds,int r)
    {
        using var path=new GraphicsPath();
        var b=bounds;
        int d=r*2;
        path.AddArc(b.Left,b.Top,d,d,180,90);path.AddArc(b.Right-d,b.Top,d,d,270,90);
        path.AddArc(b.Right-d,b.Bottom-d,d,d,0,90);path.AddArc(b.Left,b.Bottom-d,d,d,90,90);
        path.CloseFigure();
        using var brush=new SolidBrush(color);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(brush,path);
    }
    public static void Text(Graphics g,string s,Rectangle b,Color color,int size,bool bold=false,bool centered=false)
    {
        using var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(g,s,f,b,color,TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|
            TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
            (centered?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
    }
    public static void Mark(Graphics g,Rectangle rect,bool dim)
    {
        Shape(g,dim?Tone(247):Tone(22),rect,Math.Max(4,rect.Width/4));
        using var pen=new Pen(dim?Tone(22):Tone(250),rect.Width*.118f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        for(int i=0;i<3;i++){
            float x=rect.Left+(.246f+i*.22f)*rect.Width;
            float y=rect.Top+new[]{.47f,.26f,.375f}[i]*rect.Height;
            g.DrawLine(pen,x,y,x-.06f*rect.Width,rect.Top+rect.Height*(i==1?.72f:.67f));
        }
    }
}

sealed class InkButton:Control
{
    readonly Action action;
    readonly bool dark,primary;
    bool hot,pressed;
    public InkButton(string name,bool dark,bool primary,Action invoke)
    {
        AccessibleRole=AccessibleRole.PushButton;AccessibleName=Text=name;
        this.dark=dark;this.primary=primary;action=invoke;
        Cursor=Cursors.Hand;
        SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
        TabStop=true;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnClick(EventArgs e){base.OnClick(e);action();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode is Keys.Enter or Keys.Space){e.Handled=true;action();}else base.OnKeyDown(e);}
    protected override void OnPaint(PaintEventArgs e)
    {
        int ScalePx(int x)=>x*DeviceDpi/96;
        var accent=dark?Ink.Tone(244):Ink.Tone(22);
        var on=hot || (Focused && ShowFocusCues);
        var background=primary?accent:Ink.Tone(dark?(pressed?70:on?52:34):(pressed?216:on?235:248));
        Ink.Shape(e.Graphics,background,ClientRectangle,ScalePx(8));
        var box=Rectangle.Inflate(ClientRectangle,-ScalePx(13),0);
        Ink.Text(e.Graphics,Text,box,primary?(dark?Ink.Tone(20):Color.White):Enabled?accent:Ink.Tone(138),ScalePx(13),primary,primary);
        if(on&&!primary)Ink.Text(e.Graphics,"›",box with{X=box.Right-ScalePx(13),Width=ScalePx(13)},accent,ScalePx(18));
    }
}

sealed class QuickPanel:Form
{
    readonly Service service;
    readonly Action<string?> open;
    readonly Action quit;
    readonly bool dark;
    readonly Color ink,muted;
    readonly List<InkButton> buttons=[];
    string requests="…",tokens="…";
    protected override bool ShowWithoutActivation=>Opacity==0;
    int Px(int n)=>(int)Math.Round(n*DeviceDpi/96d);
    public QuickPanel(Service svc,Action<string?> show,Action exit)
    {
        service=svc;open=show;quit=exit;
        using var db=Db.Open(true);
        dark=db.Pref("theme")=="dark";
        BackColor=Ink.Tone(dark?24:255);ink=Ink.Tone(dark?242:20);muted=Ink.Tone(dark?170:105);
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
        Text=Locale.Text("TokenScope · 快捷操作","TokenScope · Quick actions");AccessibleName=Text;KeyPreview=true;DoubleBuffered=true;
        Add(Locale.Text("打开 TokenScope","Open TokenScope"),()=>open(null),true);
        Add(Locale.Text("会话库","Sessions"),()=>open("sessions"));
        Add(Locale.Text("数据健康","Data health"),()=>open("health"));
        Add(svc.Busy?Locale.Text("同步中…","Syncing…"):Locale.Text("立即同步","Sync now"),()=>service.Sync());
        buttons[3].Enabled=!svc.Busy;
        Add(Locale.Text("退出 TokenScope","Quit TokenScope"),quit);
        LayoutPanel();
        Deactivate+=(_,_)=>{if(!IsDisposed && Visible)Close();};
        DpiChanged+=(_,_)=>LayoutPanel();
    }
    void Add(string text,Action action,bool primary=false)
    {
        var btn=new InkButton(text,dark,primary,()=>{Close();action();}){TabIndex=buttons.Count};
        buttons.Add(btn);Controls.Add(btn);
    }
    void LayoutPanel()
    {
        ClientSize=new Size(Px(282),Px(352));
        for(int i=0;i<buttons.Count;i++)buttons[i].Bounds=new Rectangle(Px(15),Px(121+44*i),Px(252),Px(37));
    }
    public void Popup(Point pt)
    {
        var screen=Screen.FromPoint(pt).WorkingArea;
        Location=new Point(Math.Clamp(pt.X-Width+14,screen.Left+4,Math.Max(screen.Left+4,screen.Right-Width-4)),
            Math.Max(screen.Top+4,pt.Y-Height-6>=screen.Top?pt.Y-Height-6:Math.Min(screen.Bottom-Height-4,pt.Y+6)));
        WindowHost.Reveal(this);
        _=ReadUsage();
    }
    public async Task ReadUsage()
    {
        try{
            var totals=await Task.Run(()=>{
                using var c=Db.Open(true);
                return c.Rows("SELECT coalesce(sum(n),0) AS requests,coalesce(sum(i+o+r+w),0) AS tokens FROM hourly WHERE ts>=@p0 AND kind<>'context-estimate'",
                    new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds())[0];
            });
            requests=$"{totals["requests"]:N0}";
            long n=(long)totals["tokens"]!;
            tokens=n switch{>=1000000000=>$"{n/1e9:0.##}B",>=1000000=>$"{n/1e6:0.##}M",>=1000=>$"{n/1e3:0.##}K",_=>n.ToString()};
        }catch{tokens=requests="—";}
        if(!IsDisposed)Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        Rectangle Box(int x,int y,int w,int h)=>new(Px(x),Px(y),Px(w),Px(h));
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
            using var p=new Pen(Ink.Tone(dark?65:210));
            g.DrawRectangle(p,0,0,Width-1,Height-1);
        }
        Ink.Mark(g,Box(18,16,25,25),dark);
        Ink.Text(g,"TokenScope",Box(52,14,143,28),ink,Px(16),true);
        Ink.Text(g,Locale.Text("今日","Today"),Box(230,14,42,30),muted,Px(12));
        Ink.Text(g,Locale.Text("Token","Tokens"),Box(20,56,114,20),muted,Px(12));
        Ink.Text(g,Locale.Text("请求数","Requests"),Box(148,56,114,20),muted,Px(12));
        Ink.Text(g,tokens,Box(20,75,123,30),ink,Px(20),true);
        Ink.Text(g,requests,Box(148,75,116,30),ink,Px(20),true);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
            int round=2,edge=dark?0x414141:0xdddddd;
            WindowHost.DwmSetWindowAttribute(Handle,33,ref round,4);
            WindowHost.DwmSetWindowAttribute(Handle,34,ref edge,4);
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        if(key==Keys.Escape){Close();return true;}
        if(key is Keys.Up or Keys.Down){SelectNextControl(ActiveControl,key==Keys.Down,true,true,true);return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
}

sealed class LoadFailure:Control
{
    readonly bool dark;
    readonly InkButton retry,close;
    public LoadFailure(bool dim,Action again,Action dismiss)
    {
        dark=dim;DoubleBuffered=true;
        BackColor=Ink.Tone(dim?22:255);
        retry=new InkButton(Locale.Text("重新加载","Reload"),dim,true,again);
        close=new InkButton(Locale.Text("收至托盘","Hide to tray"),dim,false,dismiss);
        Controls.AddRange([retry,close]);
        Dock=DockStyle.Fill;AccessibleName=Locale.Text("TokenScope 窗口加载失败","TokenScope window failed to load");
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        int Px(int n)=>n*DeviceDpi/96;
        int x=Width/2,y=Height/2;
        Ink.Mark(e.Graphics,new Rectangle(x-Px(20),y-Px(100),Px(40),Px(40)),dark);
        Ink.Text(e.Graphics,Locale.Text("TokenScope 无法加载窗口","TokenScope could not load the window"),new Rectangle(0,y-Px(44),Width,Px(36)),Ink.Tone(dark?240:20),Px(21),true,true);
        Ink.Text(e.Graphics,Locale.Text("请检查 WebView2 运行时和安装文件。","Check the WebView2 runtime and installation files."),new Rectangle(0,y,Width,Px(24)),Ink.Tone(dark?180:95),Px(14),false,true);
        retry.SetBounds(x-Px(116),y+Px(50),Px(110),Px(38));
        close.SetBounds(x+Px(6),y+Px(50),Px(110),Px(38));
    }
}
