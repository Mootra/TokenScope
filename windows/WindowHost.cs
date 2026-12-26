using System.Runtime.InteropServices;

namespace TokenScope;

static class WindowHost
{
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint hwnd,int cmd);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd,nint above,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern nint SendMessage(nint hwnd,int msg,nint wp,nint lp);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(nint hwnd,int attr,ref int value,int size);

    public static void TransferActivation()
    {
        using var self=System.Diagnostics.Process.GetCurrentProcess();
        foreach(var candidate in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
        using(candidate)
        {
            if(candidate.Id==self.Id)continue;
            try{
                if(candidate.SessionId==self.SessionId && string.Equals(candidate.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)){
                    AllowSetForegroundWindow(candidate.Id);
                    return;
                }
            }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
    }

    public static void Reveal(Form form)
    {
        if(!form.Visible)form.Show();
        nint hwnd=form.Handle;
        if(IsIconic(hwnd) || form.WindowState==FormWindowState.Minimized)
            ShowWindow(hwnd,9); // SW_RESTORE
        if(form.WindowState==FormWindowState.Normal)
        {
            var caption=new Rectangle(form.Left,form.Top,form.Width,Math.Max(36,form.DeviceDpi/2));
            if(!Screen.AllScreens.Any(s=>{
                var r=Rectangle.Intersect(caption,s.WorkingArea);
                return r.Width>=128 && r.Height>=18;
            }))
                form.Bounds=Center(Screen.FromHandle(hwnd).WorkingArea,form.Size);
        }
        // A GUI process started with STARTF_USESHOWWINDOW/SW_HIDE can have
        // Form.Visible == true while the HWND is hidden. Activate alone cannot show it.
        if(!IsWindowVisible(hwnd))ShowWindow(hwnd,5); // SW_SHOW
        SetWindowPos(hwnd,0,0,0,0,0,0x0043); // SHOWWINDOW | NOMOVE | NOSIZE
        form.BringToFront();form.Activate();
        SetForegroundWindow(hwnd);
    }

    public static Rectangle Center(Rectangle work,Size requested)
    {
        int w=Math.Min(requested.Width,work.Width),h=Math.Min(requested.Height,work.Height);
        return new Rectangle(work.Left+(work.Width-w)/2,work.Top+(work.Height-h)/2,w,h);
    }
}
