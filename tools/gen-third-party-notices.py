"""THIRD-PARTY-NOTICES.txt előállítása a PostaPrint.App futásidejű NuGet-függőségeiből.

Használat (a tároló gyökeréből, egy 'dotnet restore' után):
    python tools/gen-third-party-notices.py
A csomagok licencszövegét a helyi NuGet-gyorsítótárból veszi (LICENSE-fájl a csomagban),
ennek hiányában a nuspec licenckifejezése alapján a szabványos MIT/Apache-2.0 szöveget használja.
"""
import json, os, re, sys, glob, xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding="utf-8")

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
assets = json.load(open(os.path.join(root, 'src', 'PostaPrint.App', 'obj', 'project.assets.json'), encoding='utf8'))
cache = assets['project']['restore']['packagesPath']
target = next(k for k in assets['targets'] if '/' not in k)
pkgs = sorted((k for k, v in assets['targets'][target].items() if v.get('type') == 'package'), key=str.lower)

def nuspec(name, ver):
    folder = os.path.join(cache, name.lower(), ver.lower())
    files = glob.glob(os.path.join(folder, '*.nuspec'))
    if not files: return folder, {}
    meta = {}
    tree = ET.parse(files[0]).getroot()
    for el in tree.iter():
        tag = el.tag.split('}')[-1]
        if tag in ('license', 'licenseUrl', 'projectUrl', 'copyright', 'authors') and el.text:
            meta.setdefault(tag, el.text.strip())
            if tag == 'license': meta['licenseType'] = el.get('type', '')
    return folder, meta

def license_file(folder, meta):
    cands = []
    if meta.get('licenseType') == 'file':
        cands.append(os.path.join(folder, meta['license']))
    for pat in ('LICENSE*', 'License*', 'license*'):
        cands += glob.glob(os.path.join(folder, pat))
    for c in cands:
        if os.path.isfile(c):
            try: return open(c, encoding='utf-8-sig', errors='replace').read().strip()
            except OSError: pass
    return None

texts = {}
entries = []
for key in pkgs:
    name, ver = key.split('/')
    folder, meta = nuspec(name, ver)
    lic = meta.get('license') if meta.get('licenseType') == 'expression' else None
    text = license_file(folder, meta)
    if not lic:
        lic = 'lásd a licencszöveget' if text else meta.get('licenseUrl', 'ismeretlen')
    entries.append((name, ver, lic, meta.get('copyright', ''), meta.get('projectUrl', ''), text))
    if text and lic in ('MIT', 'Apache-2.0') and lic not in texts:
        texts[lic] = text

out = []
out.append('PostaPrint – harmadik féltől származó komponensek / Third-party notices')
out.append('=' * 72)
out.append('')
out.append('A PostaPrint (MIT licenc) az alábbi nyílt forrású komponenseket tartalmazza.')
out.append('This software includes the following open-source components.')
out.append('')
out.append('.NET runtime, WPF, Windows Forms (Microsoft, MIT) – önálló kiadásban a programmal együtt terjesztve.')
out.append('  https://github.com/dotnet/runtime, https://github.com/dotnet/wpf, https://github.com/dotnet/winforms')
out.append('  A .NET saját harmadik fél-közleményei: https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT')
out.append('')
out.append('Utcanév-adatok (BeepitettAdatok/Utcanevek-OSM.tsv.gz): © OpenStreetMap-közreműködők / OpenStreetMap contributors,')
out.append('  Open Database License (ODbL) 1.0 – https://www.openstreetmap.org/copyright – lásd Utcanevek-OSM-LICENC.txt')
out.append('')
for name, ver, lic, cr, url, _ in entries:
    out.append(f'- {name} {ver} — {lic}' + (f' — {cr}' if cr else '') + (f' — {url}' if url else ''))
out.append('')
for name, ver, lic, cr, url, text in entries:
    if not text: continue
    out.append('-' * 72)
    out.append(f'{name} {ver} ({lic})')
    out.append('-' * 72)
    out.append(text)
    out.append('')
missing = [e for e in entries if not e[5]]
std_mit = ('MIT License\n\nPermission is hereby granted, free of charge, to any person obtaining a copy of this software and associated '
           'documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights '
           'to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom '
           'the Software is furnished to do so, subject to the following conditions:\n\nThe above copyright notice and this permission '
           'notice shall be included in all copies or substantial portions of the Software.\n\nTHE SOFTWARE IS PROVIDED "AS IS", WITHOUT '
           'WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR '
           'PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER '
           'LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE '
           'USE OR OTHER DEALINGS IN THE SOFTWARE.')
if missing:
    out.append('-' * 72)
    out.append('Licencszöveg a csomagban nem található; a nuspec licenckifejezése szerinti szabványos szöveg érvényes:')
    out.append(', '.join(f'{n} {v} ({l})' for n, v, l, *_ in missing))
    out.append('-' * 72)
    if any(l == 'MIT' for _, _, l, *_ in missing):
        out.append(texts.get('MIT', std_mit)); out.append('')
    if any(l == 'Apache-2.0' for _, _, l, *_ in missing):
        apache = os.path.join(root, 'tools', 'licenses', 'Apache-2.0.txt')
        out.append(texts.get('Apache-2.0') or open(apache, encoding='utf-8').read().strip()); out.append('')
open(os.path.join(root, 'THIRD-PARTY-NOTICES.txt'), 'w', encoding='utf-8', newline='\n').write('\n'.join(out).rstrip() + '\n')
print(f'{len(entries)} csomag, ebből licencszöveg nélkül: {len(missing)}')
for name, ver, lic, *_ in entries: print(f'  {name} {ver}: {lic}')
