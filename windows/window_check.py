"""Exercise foreground launches on a separate, never-activated Windows desktop."""
import ctypes as c
from ctypes import wintypes as w
from pathlib import Path
import sys, time, uuid

u=c.WinDLL("user32",use_last_error=True)
k=c.WinDLL("kernel32",use_last_error=True)
class Startup(c.Structure):
    _fields_=[("cb",w.DWORD),("reserved",w.LPWSTR),("desktop",w.LPWSTR),("title",w.LPWSTR)]+[
        (n,w.DWORD) for n in ["x","y","cx","cy","charsX","charsY","fill","flags"]]+[
        ("show",w.WORD),("count",w.WORD),("data",c.c_void_p),("inp",w.HANDLE),("out",w.HANDLE),("err",w.HANDLE)]
class Proc(c.Structure):
    _fields_=[("handle",w.HANDLE),("thread",w.HANDLE),("pid",w.DWORD),("tid",w.DWORD)]
def api(dll,name,ret,*params):
    f=getattr(dll,name)
    f.argtypes=params
    f.restype=ret
    return f
H=w.HANDLE
D=w.DWORD
B=w.BOOL
P=c.c_void_p
W=w.LPCWSTR
callback=c.WINFUNCTYPE(B,H,w.LPARAM)
create=api(k,'CreateProcessW',B,W,w.LPWSTR,P,P,B,D,P,W,P,P)
make_desktop=api(u,'CreateDesktopW',H,W,P,P,D,D,P)
enum=api(u,'EnumDesktopWindows',B,H,callback,w.LPARAM)
close_desktop=api(u,'CloseDesktop',B,H)
close=api(k,'CloseHandle',B,H)
wait=api(k,'WaitForSingleObject',D,H,D)
stop=api(k,'TerminateProcess',B,H,D)
pid_of=api(u,'GetWindowThreadProcessId',D,H,P)
caption=api(u,'GetWindowTextW',c.c_int,H,w.LPWSTR,c.c_int)
visible=api(u,'IsWindowVisible',B,H)
iconic=api(u,'IsIconic',B,H)
zoomed=api(u,'IsZoomed',B,H)
intersects=api(u,'MonitorFromWindow',H,H,D)
post=api(u,'PostMessageW',B,H,D,w.WPARAM,w.LPARAM)
pos=api(u,'SetWindowPos',B,H,H,c.c_int,c.c_int,c.c_int,c.c_int,D)

exe=Path(sys.argv[1]).resolve()/'TokenScope.Desktop.exe'
if not (exe.parent/'isolated-test.txt').exists(): raise RuntimeError("Use the isolated validation build")
def run(kind):
    name='TokenScopeTest'+uuid.uuid4().hex
    desktop=make_desktop(name,None,None,0,0x1ff,None)
    if not desktop:raise c.WinError(c.get_last_error())
    processes=[]
    def launch(args='',hidden=False,binary=exe):
        si=Startup();si.cb=c.sizeof(si);si.desktop=name;si.flags=1;si.show=0 if hidden else 1
        pi=Proc()
        if not create(str(binary),c.create_unicode_buffer('"'+str(binary)+'" '+args),None,None,False,0,None,str(binary.parent),c.byref(si),c.byref(pi)):
            raise c.WinError(c.get_last_error())
        processes.append(pi)
        close(pi.thread)
        return pi
    def windows():
        results=[]
        @callback
        def get(hwnd,_):
            pid=D();pid_of(hwnd,c.byref(pid))
            if pid.value==first.pid:
                buf=c.create_unicode_buffer(200)
                caption(hwnd,buf,len(buf))
                if buf.value=="TokenScope": results.append(hwnd)
            return True
        enum(desktop,get,0)
        return results
    def until(fn):
        for _ in range(75):
            if fn():return
            time.sleep(.08)
        raise AssertionError('window transition timeout')
    def reopen(alias=False):
        second=launch(binary=exe.parent/'tokenscope.exe' if alias else exe)
        assert wait(second.handle,7500)==0,'second launch hung'
    def check():
        until(lambda:len(windows())==1)
        h=windows()[0]
        time.sleep(.35)
        print(kind,'visible',visible(h),'minimized',iconic(h),'on-screen',bool(intersects(h,0)),flush=True)
        assert visible(h) and not iconic(h) and intersects(h,0),'main window hidden or off-screen'
        return h
    try:
        first=launch('' if kind=='cold' else '--background',kind!='normal')
        time.sleep(1.2)
        if kind!='cold':
            assert not any(map(visible,windows())), 'background startup showed a window'
            reopen()
        window=check()
        if kind=='hidden':
            post(window,0x112,0xf020,0)
            until(lambda:iconic(window))
            reopen();assert check()==window
            post(window,0x112,0xf030,0)
            until(lambda:zoomed(window))
            post(window,0x112,0xf120,0)
            until(lambda:not zoomed(window))
            pos(window,None,-31000,-31000,0,0,0x15)
            assert not intersects(window,0)
            reopen();assert check()==window
            post(window,0x10,0,0)
            until(lambda:not windows())
            reopen(True);check()
        print('PASS',kind,flush=True)
    finally:
        for p in processes:
            if wait(p.handle,0)!=0:stop(p.handle,0);wait(p.handle,4000)
            close(p.handle)
        close_desktop(desktop)
errors=[]
for case in ['normal','hidden','cold']:
    try:run(case)
    except AssertionError as e:errors.append((case,str(e)))
if errors:raise AssertionError(errors)
