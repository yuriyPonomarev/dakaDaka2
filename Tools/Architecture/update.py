"""Local read-only index of the Unity checkout. Only writes to Logs/local-testing/architecture."""
from pathlib import Path
from collections import defaultdict
from datetime import datetime
import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import time
import traceback
import explain

ROOT = Path(__file__).resolve().parents[2]
HERE = Path('Tools/Architecture')
OUT = Path('Logs/local-testing/architecture')
TOOLS = {'.py','.ps1','.psm1','.cmd','.bat','.sh','.cs','.csx','.js','.cjs','.mjs','.ts','.exe','.jar','.go','.rs'}
CODE = {'.cs','.asmdef','.asmref'}
SKIP = {'node_modules','__pycache__','.venv','.git','obj','bin','_Recovery'}
COOLDOWN = 27


# Only the background watcher defers refreshes. Explicit CLI checks still run on request.
WATCHING = False


class RefreshDeferred(Exception):
    pass


def fullscreen():
    """Check Windows presentation/game mode and borderless windows on their own monitor."""
    if os.name != 'nt':
        return False
    import ctypes as ct
    from ctypes import wintypes as wt

    class MonitorInfo(ct.Structure):
        _fields_ = [('size', wt.DWORD), ('monitor', wt.RECT), ('work', wt.RECT), ('flags', wt.DWORD)]

    user = ct.windll.user32
    state = ct.c_int()
    # QUNS_ACCEPTS_NOTIFICATIONS is the only unrestricted state.
    if ct.windll.shell32.SHQueryUserNotificationState(ct.byref(state)) != 0 or state.value != 5:
        return True
    user.GetForegroundWindow.restype = wt.HWND
    window = wt.HWND(user.GetForegroundWindow())
    if not window:
        return True
    kind = ct.create_unicode_buffer(64)
    user.GetClassNameW(window, kind, len(kind))
    if kind.value in ('Progman', 'WorkerW'):
        return False
    user.MonitorFromWindow.restype = wt.HANDLE
    monitor = wt.HANDLE(user.MonitorFromWindow(window, 2))
    bounds = MonitorInfo()
    bounds.size = ct.sizeof(bounds)
    client = wt.RECT()
    origin = wt.POINT()
    if not (monitor and user.GetMonitorInfoW(monitor, ct.byref(bounds)) and
            user.GetClientRect(window, ct.byref(client)) and user.ClientToScreen(window, ct.byref(origin))):
        return True
    screen = bounds.monitor
    return (origin.x <= screen.left and origin.y <= screen.top and
            origin.x + client.right >= screen.right and origin.y + client.bottom >= screen.bottom)


def hidden_process():
    if os.name != 'nt':
        return {}
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW | 0x80  # STARTF_FORCEOFFFEEDBACK
    startup.wShowWindow = subprocess.SW_HIDE
    return dict(startupinfo=startup, creationflags=subprocess.CREATE_NO_WINDOW)


def defer_if_busy():
    if WATCHING and (fullscreen() or (OUT/'stop').exists()):
        raise RefreshDeferred()


def command(*args, timeout=240):
    defer_if_busy()
    env = dict(os.environ, DOTNET_CLI_HOME=str(OUT.absolute()), DOTNET_NOLOGO='1',
               DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1')
    result = subprocess.run(args, cwd=ROOT, timeout=timeout, env=env,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
        **hidden_process())
    if result.returncode:
        raise RuntimeError(result.stdout.decode('utf-8','replace')[-1600:])
    return result.stdout.decode('utf-8','replace').strip()


def check_root():
    if Path(command('git','rev-parse','--show-toplevel')).resolve() != ROOT:
        raise RuntimeError('Unexpected checkout')
    if ROOT.name != 'DakaDaka_clean_handoff' or not Path('Assets/Emberdelve').is_dir():
        raise RuntimeError('Run in the development checkout only')


def read(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def dump(d):
    return json.dumps(d, ensure_ascii=False, separators=(',',':')).replace('<',r'\u003c')


def write(name, text):
    dst = OUT / name
    tmp = dst.with_suffix('.tmp')
    tmp.write_text(text, encoding='utf-8')
    os.replace(tmp,dst)


def walk(base):
    for root, dirs, files in os.walk(base):
        dirs[:] = [d for d in dirs if d not in SKIP and Path(root,d) != Path('Tools/External')
                   and not Path(root,d).is_symlink()]
        for f in files:
            if f.endswith('.meta'):
                continue
            yield Path(root,f)


def bee_folder():
    files = list(Path('Library/Bee/artifacts').glob('*.dag/Emberdelve.Runtime.rsp'))
    return max(files,key=lambda p:p.stat().st_mtime_ns).parent if files else Path('Library/Bee/no-inputs')


def inventory():
    paths = [p for p in walk('Assets') if p.suffix in CODE | {'.unity','.inputactions','.shader','.hlsl','.vfx','.shadergraph'}]
    paths += [p for p in walk('Tools') if p.suffix.lower() in TOOLS]
    paths += [p for p in walk('AgentScripts') if p.suffix.lower() in TOOLS]
    paths += [p for p in Path('Tools/External').glob('*') if p.is_dir()]
    paths += list(Path('.agents/skills').glob('*/SKILL.md'))
    paths += list(Path('Packages').glob('*/package.json'))
    paths += [Path('Packages/manifest.json'), Path('Packages/packages-lock.json'),
              Path('ProjectSettings/ProjectVersion.txt'), Path('ProjectSettings/EditorBuildSettings.asset'),
              HERE/'atlas.txt', HERE/'Atlas.csproj']
    # Textual references and Unity object GUIDs also affect overview evidence.
    paths += [p for p in (Path(str(f)+'.meta') for f in paths if f.suffix in CODE and f.parts[0]=='Assets') if p.is_file()]
    for row in (HERE/'atlas.txt').read_text(encoding='utf-8-sig').splitlines():
        if row and row[0] not in '#>':
            paths.extend(Path(r) for r in row.split('|')[6].split() if r.endswith(('.md','.json')) and Path(r).is_file())
    bee = bee_folder()
    paths += [p for p in bee.glob('*.rsp') if not p.name.endswith('.mvfrm.rsp')]
    return sorted(set(paths)), bee


def digest(paths):
    h = hashlib.sha256()
    for p in paths:
        st = p.stat()
        h.update(f'{p.as_posix()}:{st.st_size}:{st.st_mtime_ns}\n'.encode())
    return h.hexdigest()


def assemblies(paths):
    asm, roots, guids = {}, {}, {}
    for p in paths:
        if p.suffix != '.asmdef':
            continue
        a = read(p)
        key = a['name']
        if not re.fullmatch(r'[\w. +()-]+',key) or key in asm:
            raise ValueError(f'Check assembly name in {p}')
        roots[p.parent] = key
        asm[key] = [p.as_posix(), a.get('references',[]), a.get('defineConstraints',[]),a.get('noEngineReferences',False)]
        meta = Path(str(p)+'.meta')
        if meta.exists():
            guid = re.search(r'(?m)^guid: (\w+)',meta.read_text())
            if guid:
                guids['GUID:'+guid[1]] = key
    for a in asm.values():
        a[1] = [guids.get(r,r) for r in a[1]]
    for p in paths:
        if p.suffix == '.asmref':
            ref = read(p)['reference']
            roots[p.parent] = guids.get(ref,ref)
    spec = {}
    for f in paths:
        if f.suffix != '.cs' or f.parts[0] != 'Assets':
            continue
        default = 'Assembly-CSharp-Editor' if 'Editor' in f.parts else 'Assembly-CSharp'
        owner = next((roots[d] for d in f.parents if d in roots),default)
        spec[f.as_posix()] = owner if owner in asm else default
    return asm,spec


def analyze(spec,bee,key):
    if (OUT/'code.json').exists() and (OUT/'code.key').exists() and (OUT/'code.key').read_text() == key:
        return read(OUT/'code.json')
    write('spec.json',dump(spec))
    command('dotnet','build',HERE/'Atlas.csproj','--artifacts-path',OUT/'build',
            '--disable-build-servers','-m:1','-nodeReuse:false','-v:q','-p:RestoreSources='+str(OUT.absolute()))
    dll = OUT/'build/bin/Atlas/debug/Atlas.dll'
    command('dotnet',dll,OUT/'spec.json',bee,OUT/'next.json',timeout=480)
    result = read(OUT/'next.json')
    if set(result['sources']) != set(spec):
        raise ValueError('Source inventory mismatch')
    os.replace(OUT/'next.json',OUT/'code.json')
    write('code.key',key)
    return result


def packages(d):
    pk = read('Packages/packages-lock.json')['dependencies']
    manifest = read('Packages/manifest.json')['dependencies']
    d['pk'] = {k:[a['version'].split('#')[-1],a['depth'],list(a.get('dependencies',{}))]
               for k,a in pk.items() if a['depth'] or k in manifest or a.get('source')=='embedded'}
    d['unresolved'] = []
    for k,version in manifest.items():
        if k not in d['pk'] or (pk[k]['version']!=version and pk[k].get('source')!='embedded'):
            d['pk'][k] = [version.split('#')[-1],0,[]]
            d['unresolved'].append(k)
    owners = {}
    for folder in (Path('Library/PackageCache'),Path('Packages')):
        for p in folder.glob('*/**/*.asmdef'):
            k = p.relative_to(folder).parts[0].split('@')[0]
            if k in d['pk']:
                try:
                    owners[read(p)['name']] = k
                except (ValueError, KeyError, OSError):
                    continue
    d['uses'] = {k:{} for k in d['pk']}
    d['unityCalls'] = {i:x['UnityEngine.CoreModule'] for i,x in enumerate(d['externals']) if 'UnityEngine.CoreModule' in x}
    for i,src in enumerate(d.pop('externals')):
        for a,n in src.items():
            k = owners.get(a)
            if not k and a.startswith('UnityEngine.') and a.endswith('Module'):
                k = 'com.unity.modules.'+a[12:-6].lower()
            if k in d['uses']:
                d['uses'][k][i] = min(n,d['uses'][k].get(i,n))


def group(path):
    p = Path(path)
    if p.parts[0] == 'Assets':
        return p.parent.as_posix().removeprefix('Assets/').removeprefix('Emberdelve/')
    if p.parts[0] == '.agents':
        return '.agents/skills'
    if p.parent == Path('Tools/External'):
        return 'Tools/External'
    return p.parent.as_posix()


def systems(d,paths):
    folders = defaultdict(list)
    for i,name in enumerate(d['sources']):
        folders[group(name)].append(i)
    for p in paths:
        if p.suffix in {'.inputactions','.unity','.shader','.hlsl','.vfx','.shadergraph'} or p.parts[0] in ('Tools','AgentScripts','.agents'):
            if p.suffix not in ('.txt','.csproj'):
                folders[group(p)].append(p.as_posix())
    d['folders'] = dict(sorted(folders.items()))
    d['scenes'] = re.findall(r'(?m)^\s*- enabled: 1\s+path: (.+)$',
                             Path('ProjectSettings/EditorBuildSettings.asset').read_text())
    d['version'] = Path('ProjectSettings/ProjectVersion.txt').read_text().splitlines()[0].split(':')[-1].strip()


def diagrams(d):
    d['maps'],d['missing'] = [],[]
    lookup = defaultdict(list)
    for i,name in enumerate(d['sources']):
        lookup[Path(name).stem].append(i)
    for m in (HERE/'atlas.txt').read_text(encoding='utf-8-sig').strip().lstrip('#').split('\n#'):
        rows = m.strip().splitlines()
        nodes = []
        for r in rows[1:-1]:
            k,g,i,t,sub,desc,paths,*z = r.split('|')
            refs = []
            for p in paths.split():
                if p.startswith('@'):
                    p='Assets/Emberdelve/'+p[1:]
                if Path(p).exists():
                    refs.append(p+('/' if Path(p).is_dir() else ''))
                elif p in lookup:
                    refs.extend(lookup[p])
                else:
                    d['missing'].append(t+' → '+p)
            nodes.append(dict(k=k,g=int(g),i=i,t=t,s=sub,d=desc,r=refs,z=int(z[0]) if z else None))
        edges = []
        for e in rows[-1][1:].split(','):
            a,b,s = e.split(' ',2)
            edges.append([int(a),int(b),s])
        if len(nodes)!=12 or any(not 0<=i<12 for e in edges for i in e[:2]):
            raise ValueError('Invalid diagram layout')
        d['maps'].append(dict(meta=rows[0].split('|'),ns=nodes,edges=edges))
    if len(d['maps'])!=9:
        raise ValueError('Expected nine overview sheets')


def refresh(paths,bee):
    asm,spec = assemblies(paths)
    inputs = [p for p in paths if (p.parts[0]=='Assets' and p.suffix in CODE) or
              (p.suffix=='.rsp' and p.stem in spec.values()) or p in (HERE/'Program.cs',HERE/'Atlas.csproj')]
    key = digest(inputs)
    d = analyze(spec,bee,key)
    d['asm'] = asm
    d['head'] = command('git','rev-parse','--short','HEAD')
    packages(d)
    systems(d,paths)
    diagrams(d)
    explain.explain(d)
    return d


def state(status,revision,detail=''):
    info = dict(status=status,rev=revision,detail=detail,seen=int(time.time()*1000))
    write('state.js','window.atlasStatus='+dump(info)+';')


def scan():
    paths,bee = inventory()
    return paths,bee,digest(paths)


def watch(once):
    rev = ''
    if (OUT/'published.json').exists() and (OUT/'live.js').exists():
        rev = read(OUT/'published.json')['rev']
    candidate = None
    while True:
        try:
            if (OUT/'stop').exists() and not once:
                state('stopped',rev)
                return
            defer_if_busy()
            paths,bee,key = scan()
            if key != rev or once:
                if candidate != key:
                    candidate,changed = key,time.monotonic()
                if once or not rev or time.monotonic()-changed>=COOLDOWN:
                    state('indexing',rev)
                    d = refresh(paths,bee)
                    if scan()[2] != key:
                        if once:
                            raise RuntimeError('Files changed during analysis. Retry after editing.')
                        candidate = None
                        continue
                    d['rev'] = key
                    d['updated'] = datetime.now().strftime('%d.%m.%Y %H:%M:%S')
                    write('live.js','window.atlasPayload='+dump(d)+';')
                    write('published.json',dump(dict(rev=key,time=d['updated'])))
                    rev = key
                    candidate = None
                    if once:
                        print(d['updated'],len(d['sources']),'C#',sum(map(len,d['links'])),'links',
                              len(d['folders']),'folders',len(d['pk']),'packages')
                else:
                    state('waiting',rev)
            if rev == key:
                state('ready',rev)
            if once:
                return
        except RefreshDeferred:
            state('waiting',rev,'fullscreen')
        except Exception as ex:
            if once:
                raise
            try:
                write('last-error.txt',traceback.format_exc())
                state('error',rev,type(ex).__name__)
            except OSError:
                pass
            time.sleep(50)
        time.sleep(16)


def main():
    global WATCHING
    parser = argparse.ArgumentParser()
    parser.add_argument('--watch',action='store_true')
    parser.add_argument('--stop',action='store_true')
    args = parser.parse_args()
    os.chdir(ROOT)
    check_root()
    OUT.mkdir(parents=True,exist_ok=True)
    if args.stop:
        write('stop','stop')
        return
    import msvcrt
    with (OUT/'watch.lock').open('a+b') as lock:
        lock.seek(0)
        try:
            msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
        except OSError:
            if args.watch:
                return
            raise SystemExit('Watcher is running')
        WATCHING = args.watch
        if args.watch:
            (OUT/'stop').unlink(missing_ok=True)
        watch(not args.watch)


if __name__ == '__main__':
    main()

