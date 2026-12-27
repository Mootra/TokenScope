"""Compile the original Elastic UI shell and motion helpers without any demo state."""
import json, pathlib, re, struct, sys, zlib
root=pathlib.Path(__file__).resolve().parent
out=pathlib.Path(sys.argv[1])
out.mkdir(parents=True,exist_ok=True)
web=root/'web'
def bundle(paths):
    return '\n'.join((root/name).read_text('utf-8') for name in paths)
slots={
    'styles':bundle(['desktop.css','chrome.css','usage.css','charts.css']),
    'scripts':bundle(['app.js','chrome.js','usage.js','charts.js']),
}
for name in ['elastic/render.css','elastic/fragments.js','elastic/NOTICE.txt',
             'base.css','monochrome.css','workspace.css','i18n.js','components.js','motion.js']:
    slots[name]=(web/name).read_text('utf-8')
# The English catalog is a JSON object inside the JavaScript module. Catch
# untranslated UI labels while building, including those behind closed menus.
labels, _ = json.JSONDecoder().raw_decode(slots['i18n.js'].split('const englishLabels=Object.freeze(',1)[1].lstrip())
used = set(re.findall(r"\bT\('([^'\n]+)'", slots['scripts']+slots['components.js']))
missing = sorted(label for label in used if not labels.get(label))
if missing:
    raise ValueError(f'Missing English labels: {missing}')
html=(web/'index.html').read_text('utf-8')
for key,data in slots.items():
    placeholder='@@'+key+'@@'
    assert html.count(placeholder)==1, key
    html=html.replace(placeholder,data)
assert 'Math.random' not in html and 'function positionMarkers' in html and 'function updateMarkup' in html
(out/'index.html').write_text(html,'utf-8',newline='\n')
def png(n):
    def chunk(name,data):
        return struct.pack('>I',len(data))+name+data+struct.pack('>I',zlib.crc32(name+data))
    def pixel(x,y):
        u,v=x*36/n,y*36/n
        if max(0,abs(u-18)-9)**2+max(0,abs(v-18)-9)**2>81:return (0,0,0,0)
        white=any(abs(u-c)<2.2 and t<=v<27 for c,t in [(10,18),(18,9),(26,14)])
        return (250,250,250,255) if white else (23,23,23,255)
    data=bytearray()
    for y in range(n):
        data.append(0)
        for x in range(n):
            samples=[pixel(x+(a+.5)/3,y+(b+.5)/3) for a in range(3) for b in range(3)]
            data.extend(sum(channel)//9 for channel in zip(*samples))
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>2I5B',n,n,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(data,9))+chunk(b'IEND',b'')
sizes=[16,24,32,48,64,128]
hdr=struct.pack('<HHH',0,1,len(sizes))
data=b''
for n in sizes:
    image=png(n)
    hdr+=struct.pack('<BBBBHHII',n,n,0,0,1,32,len(image),6+16*len(sizes)+len(data))
    data+=image
(out/'TokenScope.ico').write_bytes(hdr+data)
