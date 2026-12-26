"""Check the Windows archive without installing it or opening a user profile."""
from hashlib import sha256
from pathlib import Path
import sys
import zipfile

root = Path(__file__).resolve().parent
archive = Path(sys.argv[1])
digest = sha256(archive.read_bytes()).hexdigest()
expected = (archive.parent / 'SHA256SUMS').read_text('ascii').strip()
assert expected == f'{digest}  {archive.name}'
names = set((root / 'runtime-files.txt').read_text('utf8').splitlines())
names.update(('catalog.ps1','install.ps1','runtime-files.txt','LICENSE','THIRD_PARTY.md'))
names.update(f'licenses/{name}.txt' for name in (
    'Microsoft.Data.Sqlite','SQLitePCLRaw','WebView2-LICENSE','WebView2-NOTICE',
    'zstd','ZstdSharp','Elastic-UI'))
with zipfile.ZipFile(archive) as z:
    assert z.testzip() is None
    files = {entry.filename.replace('\\','/'):entry for entry in z.infolist() if not entry.is_dir()}
    assert set(files) == names and len(z.infolist()) == len(names), 'Unexpected archive contents'
    assert z.read(files['licenses/Elastic-UI.txt']) == (root / 'web/elastic/NOTICE.txt').read_bytes()
    page = z.read(files['www/index.html']).decode()
    assert 'window.tsReady=true' in page and 'Elastic License 2.0' in page
    for name, info in files.items():
        assert info.file_size > 0, name
        if name.startswith(('TokenScope.Desktop.', 'tokenscope.', 'www/')):
            body = z.read(info).lower()
            for path in (str(Path.home()), str(archive.parent), str(root)):
                for encoding in ('utf-8', 'utf-16-le'):
                    assert path.lower().encode(encoding) not in body, f'Local path in {name}'
print(f'{archive.name}: {len(names)} files, SHA-256 {digest}')
