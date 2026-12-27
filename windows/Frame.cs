using System.Runtime.InteropServices;
using System.Text.Json;

namespace TokenScope;

sealed partial class MainWindow
{
    bool frameReady,failed,dark;
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    int frameDpi=96;
    int Rim=>WindowState==FormWindowState.Maximized ? 0 : Math.Max(4,frameDpi/22);
    void FitFrame(int dpi,Rectangle work)
    {
        frameDpi=dpi;
        MinimumSize=new Size(Math.Min(880*dpi/96,work.Width),Math.Min(620*dpi/96,work.Height));
        Padding=new Padding(Rim);
    }

    // Keep the window manager's resize, restore and keyboard behavior. Draw
    // the entire non-client area ourselves, including the four resize edges.
    protected override CreateParams CreateParams
    {
        get{
            var p=base.CreateParams;
            p.Style=(p.Style & ~0x00C00000) | 0x000F0000;
            return p;
        }
    }
    void PrepareFrame()
    {
        frameReady=true;
        FitFrame(DeviceDpi,Screen.FromControl(this).WorkingArea);
        view.DefaultBackgroundColor=BackColor;
        var state=WindowState;
        Resize+=(_,_)=>{
            if(IsDisposed || WindowState==FormWindowState.Minimized)return;
            if(Padding.Left!=Rim)Padding=new Padding(Rim);
            if(state!=WindowState){state=WindowState;SendFrameState();}
        };
        DpiChanged+=(_,e)=>FitFrame(e.DeviceDpiNew,Screen.FromRectangle(e.SuggestedRectangle).WorkingArea);
        Activated+=(_,_)=>SendFrameState();
        Deactivate+=(_,_)=>SendFrameState();
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // The HWND can be created on a different monitor from the one used
        // by the form constructor, before a DPI change event ever fires.
        if(frameReady)FitFrame((int)GetDpiForWindow(Handle),Screen.FromHandle(Handle).WorkingArea);
        ApplyFrameTheme(dark);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
        {
            int round=2;
            WindowHost.DwmSetWindowAttribute(Handle,33,ref round,4);
        }
    }
    void ApplyFrameTheme(bool dim)
    {
        dark=dim;
        BackColor=dim?Color.FromArgb(22,22,22):Color.White;
        if(view is not null && !view.IsDisposed)view.DefaultBackgroundColor=BackColor;
        if(IsHandleCreated && OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)){
            int color=dim?0x383838:0xd6d6d6;
            WindowHost.DwmSetWindowAttribute(Handle,34,ref color,4);
        }
    }
    void SendFrameState(bool menu=false)
    {
        if(!ready || failed || IsDisposed || Disposing || view.IsDisposed || view.CoreWebView2 is not { } web)return;
        web.PostWebMessageAsJson(JsonSerializer.Serialize(new{frame=true,menu,
            maximized=WindowState==FormWindowState.Maximized,active=ContainsFocus || ActiveForm==this}));
    }
    object FrameAction(string action)
    {
        switch(action){
            case "minimize":WindowState=FormWindowState.Minimized;break;
            case "maximize":WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;break;
            case "close":BeginInvoke(Close);break;
            case "exit":BeginInvoke(exit);break;
            case "state":break;
            default:throw new ArgumentException();
        }
        return new{maximized=WindowState==FormWindowState.Maximized};
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys)
    {
        if(keys==(Keys.Alt|Keys.Space)){SendFrameState(true);return true;}
        return base.ProcessCmdKey(ref msg,keys);
    }
    protected override void WndProc(ref Message m)
    {
        const int NcCalcSize=0x83,NcHitTest=0x84,SysCommand=0x112;
        switch(m.Msg){
            case NcCalcSize:
                if(m.WParam!=0 && WindowHost.IsZoomed(m.HWnd)){
                    var area=Screen.FromHandle(m.HWnd).WorkingArea;
                    Marshal.WriteInt32(m.LParam,0,area.Left);
                    Marshal.WriteInt32(m.LParam,4,area.Top);
                    Marshal.WriteInt32(m.LParam,8,area.Right);
                    Marshal.WriteInt32(m.LParam,12,area.Bottom);
                }
                m.Result=0;return;
            case NcHitTest when frameReady:
                var p=PointToClient(new Point(unchecked((short)(long)m.LParam),unchecked((short)((long)m.LParam>>16))));
                int r=Rim;
                bool l=p.X<r,t=p.Y<r,b=p.Y>=Height-r,rt=p.X>=Width-r;
                m.Result=t?(l?13:rt?14:12):b?(l?16:rt?17:15):l?10:rt?11:1;
                return;
            case 0xA4: // WM_NCRBUTTONDOWN
                m.Result=0;return;
            case 0xA5: // WM_NCRBUTTONUP
            case 0x7B: // WM_CONTEXTMENU
                SendFrameState(true);m.Result=0;return;
            case SysCommand when (((long)m.WParam)&0xfff0) is 0xf090 or 0xf100:
                SendFrameState(true);m.Result=0;return;
        }
        base.WndProc(ref m);
    }

    internal void FailWindow()
    {
        if(failed||IsDisposed)return;
        failed=true;ready=false;
        if(test){Environment.ExitCode=1;BeginInvoke(exit);return;}
        view.Hide();
        var error=new LoadFailure(dark,()=>{
            // Retry through the tray owner, so that subsequent launches target the same window.
            Close();
            using var signal=EventWaitHandle.OpenExisting(@"Local\"+Protocol.Pipe+".open");
            signal.Set();
        },Close);
        Controls.Add(error);error.BringToFront();error.Focus();
    }
}
