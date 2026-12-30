"""Derive the overview from evidence. Topic anchors are editorial, never proof of a link."""
from collections import defaultdict, Counter
from pathlib import Path
import re

# Short map label, Russian predicate used next to the exact source, display priority.
VERBS = {
    'engine': ('API Unity', 'использует сборку', 56),
    'send': ('сообщение', 'отправляет сообщение в канал', 99),
    'subscribe': ('подписка', 'подписывается на событие', 94),
    'scene': ('переход', 'загружает сцену', 96),
    'load': ('ресурс', 'запрашивает ресурс', 92),
    'attach': ('компонент', 'добавляет компонент через', 88),
    'new': ('создание', 'создаёт объект', 82),
    'call': ('вызов', 'вызывает', 77),
    'write': ('запись', 'меняет значение', 72),
    'find': ('поиск', 'ищет компонент через', 69),
    'slot': ('в сцене', 'содержит ссылку на скрипт', 84),
    'enabled': ('в списке', 'включает сцену', 80),
    'use': ('пакет', 'обращается к API пакета', 73),
    'requires': ('зависит от', 'зависит от пакета', 76),
    'declared': ('подключён', 'указывает пакет', 62),
    'asm': ('сборка', 'ссылается на сборку', 71),
    'symbol': ('ссылка C#', 'использует символ из файла', 45),
    'path': ('путь', 'указывает путь', 53),
    'mention': ('упоминание', 'упоминает', 24),
    'doc': ('документ', 'ссылается на', 17),
}

# The general sheet covers new code even if a topic has no manually listed examples.
AREAS = {
    'Editor':'tools', 'Tests':'proof', 'ECS/Net':'network','ECS/App':'raid','ECS/Tests':'proof','ECS/View':'view','ECS/UI':'view',
    'ECS/Audio':'view','ECS/Profile':'assets','ECS/Simulation':'game','ECS/Components':'game','ECS/Authoring':'assets',
    'ECS/App/NetLobbyBridge':'network', 'ECS/App/Review':'proof', 'Runtime/Flow':'raid',
    'Runtime/Level':'world','Runtime/AI':'world','Runtime/UI':'view','Runtime/Feedback':'view',
    'Runtime/Core':'events','Runtime/Data':'assets','Runtime/Player':'view','Art':'assets'
}
PACKAGES = {
    'ngo':('netcode',),'utp':('transport',),'input':('inputsystem',),
    'urp':('render-pipelines.universal','render-pipelines.core'),
    'online':('netcode','transport','collections'),
    'io':('ugui','inputsystem'),'render':('render-pipelines.universal','render-pipelines.core'),
    'physics':('modules.physics',),'storage':('modules.jsonserialize',),
    'verify':('test-framework',),'mcp':('pipeline','ai.assistant','ide.rider','ide.visualstudio'),
    'extra':('cinemachine','animation.rigging','timeline','splines','visualeffectgraph','ai.inference')
}


def subject(p):
    return Path(p).stem if str(p).endswith('.cs') else Path(p).name


def scope(nodes,paths):
    keys = {n['k'] for n in nodes}
    owners,dirs = {},[]
    if 'engine' in keys or 'unity' in keys:
        owners['UnityEngine.CoreModule'] = 'engine' if 'engine' in keys else 'unity'
    for key in sorted(keys):
        for pkg in PACKAGES.get(key,()):
            owners['com.unity.'+pkg] = key
    if 'mcp' in keys:
        owners['com.coplaydev.unity-mcp'] = 'mcp'
    # Resolve duplicate anchors deterministically. A shared file alone implies no edge.
    ranks = {}
    for n in nodes:
        key = n['k']
        for pos,r in enumerate(n['r']):
            if isinstance(r,str) and r.endswith('/'):
                dirs.append((r,key))
                continue
            rank = (subject(paths[r]) in n['s'] if isinstance(r,int) else False,-pos)
            if r not in ranks or rank > ranks[r]:
                owners[r],ranks[r] = key,rank
    if 'packages' in keys:
        owners['Packages/manifest.json']='packages'
    if 'upm' in keys:
        owners['Packages/manifest.json']='upm'
    if 'role' in keys:
        for i,p in enumerate(paths):
            if p.endswith('/SliceLauncher.cs'):
                owners[i]='role'
    if 'scene' in keys:
        for i,p in enumerate(paths):
            if p.endswith('/EmberdelveProjectSetup.cs'):
                owners[i]='scene'
    if 'director' in keys:
        for i,p in enumerate(paths):
            if p.endswith('/RunDirector.cs'):
                owners[i]='director'
    if 'settings' in keys:
        owners['ProjectSettings/EditorBuildSettings.asset']='settings'
    if 'proof' in keys:
        dirs += [('Tools/','tools'),('AgentScripts/','tools'),('.agents/skills/','tools')]
    dirs.sort(key=lambda t:-len(t[0]))
    def folder(p):
        return next((k for prefix,k in dirs if p.startswith(prefix)),None)
    for i,p in enumerate(paths):
        if i in owners:
            continue
        rel = p.removeprefix('Assets/Emberdelve/')
        if 'proof' in keys:
            owners[i] = next((v for prefix,v in AREAS.items() if rel.startswith(prefix+'/')),None)
            if not owners[i]:
                owners[i] = 'game' if rel.startswith('Runtime/') else 'tools' if '/Editor/' in p else 'world'
        elif 'upm' in keys:
            if rel.startswith('Runtime/Rules/'):
                owners[i]='pure'
            elif rel.startswith('ECS/Net/'):
                owners[i]='online'
            elif rel.startswith(('Runtime/Input/','Runtime/UI/','ECS/UI/')):
                owners[i]='io'
            elif rel.startswith('Tests/'):
                owners[i]='verify'
            else:
                owners[i]='code'
        elif 'gatesuite' in keys and rel.startswith('Editor/') and rel.endswith('Gate.cs'):
            owners[i]='netproof' if '/EmberdelveNet' in rel else 'gatesuite'
        elif folder(p):
            owners[i]=folder(p)
        else:
            # Partial classes and their new files share the same topic.
            stem=Path(p).stem.split('.')[0]
            if '.' in Path(p).stem:
                main=str(Path(p).with_name(stem+'.cs')).replace('\\','/')
                if main in paths and paths.index(main) in owners:
                    owners[i]=owners[paths.index(main)]
    return owners,folder


def collect(d):
    sources = d['sources']
    actions = d.pop('actions',[[] for _ in sources])
    signals = d.pop('signals',[[] for _ in sources])
    # Each tuple is (source, destination, verb, symbol or asset, line, second line).
    for i,links in enumerate(d['links']):
        for a in actions[i]:
            yield i,a['Target'],a['Kind'],a['Member'],a['Line'],0
        for j,line in links.items():
            yield i,int(j),'symbol',Path(sources[int(j)]).name,line,0
    for i,line in d.pop('unityCalls',{}).items():
        yield int(i),'UnityEngine.CoreModule','engine','UnityEngine.CoreModule',line,0
    handlers=defaultdict(list)
    for i,items in enumerate(signals):
        for sig in items:
            if sig['Role']=='receive':
                handlers[sig['Name']].append((i,sig['Line']))
    for i,items in enumerate(signals):
        for sig in items:
            name,line,role = sig['Name'],sig['Line'],sig['Role']
            if role=='send':
                for j,other in handlers[name]:
                    yield i,j,'send',name,line,other
            if role=='scene':
                for p in d['scenes']:
                    if p==name or Path(p).stem==name:
                        yield i,p,'scene',name,line,0
            if role=='load' and name:
                yield i,'Assets/Emberdelve/Resources/'+name,'load',name,line,0
    for k,uses in d['uses'].items():
        for i,line in uses.items():
            yield int(i),k,'use',k,line,0
    for k,(v,depth,deps) in d['pk'].items():
        if not depth:
            yield 'Packages/manifest.json',k,'declared',k,0,0
        for dep in deps:
            if dep in d['pk']:
                yield k,dep,'requires',dep,0,0
    for file,refs,*_ in d['asm'].values():
        for key in refs:
            if key in d['asm']:
                yield file,d['asm'][key][0],'asm',key,0,0
    for scene in d['scenes']:
        yield 'ProjectSettings/EditorBuildSettings.asset',scene,'enabled',Path(scene).name,0,0
    guid = {}
    for i,p in enumerate(sources):
        meta=Path(p+'.meta')
        if meta.is_file():
            match=re.search(r'(?m)^guid: (\w+)',meta.read_text(encoding='utf-8-sig'))
            if match:
                guid[match[1]]=i
    refs={r for m in d['maps'] for n in m['ns'] for r in n['r'] if isinstance(r,str)}
    for scene in sorted(set(d['scenes']) | {p for p in refs if p.endswith('.unity')}):
        if not Path(scene).is_file():
            continue
        with open(scene,encoding='utf-8-sig',errors='replace') as f:
            seen=set()
            for line,text in enumerate(f,1):
                if 'm_Script:' not in text:
                    continue
                match=re.search(r'guid: (\w+)',text)
                if match and match[1] in guid and match[1] not in seen:
                    j=guid[match[1]]
                    yield scene,j,'slot',Path(sources[j]).name,line,0
                    seen.add(match[1])
    # Restrict text matches to complete paths or unique filenames, including extensions.
    targets={p:i for i,p in enumerate(sources)}
    targets.update({p:p for p in sorted(refs) if not p.endswith('/')})
    for entries in d['folders'].values():
        for r in entries:
            if isinstance(r,str) and Path(r).suffix:
                targets[r]=r
    files=defaultdict(list)
    for p in targets:
        files[Path(p).name.lower()].append(p)
    pattern=re.compile(r'(?<![\w.-])([\w.-]+\.(?:py|ps1|cjs|js|bat|cs|md|json|unity|asmdef|shader|asset|prefab))(?![\w.-])',re.I)
    prefixes=[p.rstrip('/') for p in sorted(refs) if p.endswith('/') and '/' in p.rstrip('/')]
    for p,src in targets.items():
        doc=p.endswith('.md')
        if doc and p not in refs:
            continue
        if not(doc or p.endswith(('.py','.cs','.ps1','.bat','.cjs','.mjs','.js'))) or not Path(p).is_file():
            continue
        if p.startswith('Tools/Architecture/') or p.startswith('Tools/External/'):
            continue
        seen=set()
        with open(p,encoding='utf-8-sig',errors='replace') as f:
            for line,text in enumerate(f,1):
                text=text.replace('\\','/')
                if '/' not in text and '.' not in text:
                    continue
                if '/' in text:
                    for prefix in prefixes:
                        if prefix+'/' in text and prefix not in seen:
                            yield src,prefix+'/','doc' if doc else 'path',prefix+'/',line,0
                            seen.add(prefix)
                for token in pattern.findall(text):
                    matches=files.get(token.lower(),[])
                    if len(matches)==1:
                        dst=targets[matches[0]]
                        if src!=dst and dst not in seen:
                            yield src,dst,'doc' if doc else 'mention',token,line,0
                            seen.add(dst)



# Domain labels are hints from resolved symbol names, never evidence on their own.
HINTS = (
    ('Inventory|Loadout|Equipment|Hotbar','инвентарь'),('Damage|HitVolume|Health','урон и HP'),
    ('Loot|Corpse|Chest','добыча'),('Door|Doorway','двери'),('Skill|Ability','умения'),
    ('Aim|Bow|Weapon|Blade|Shield','оружие'),('Attack|Combat|Guard|Riposte','бой'),
    ('Avatar|PlayerRig','персонаж'),('Input|Mouse|Keyboard','ввод'),('Move|Predict|Walk','движение'),
    ('Dungeon|MiniMap|MapPlan|map-plan|map-ready','карта'),('Floor|Descent|Portal','этажи'),
    ('Extract|RunEnd|RunResult','итог рейда'),('GameEvent','события'),('Light|Torch','свет'),
    ('Audio|Sound|Music','звук'),('Enemy|Bot','противники'),('Camera|View','камера'),
    ('Register|Subscribe','регистрация'),('Config|Catalog','настройки'),('NavGrid|Pathfind','путь'),
)


def arrow(proof):
    if proof['kind'] not in ('symbol','subscribe','attach','call','find','write','new'):
        return proof['label']
    for pattern,label in HINTS:
        if re.search(pattern,proof['text'].split(' ',1)[-1]):
            return label
    return proof['label']

def derive(d, sheet, facts):
    nodes=sheet['ns']
    topics={n['k']:i for i,n in enumerate(nodes)}
    sources=d['sources']
    owners,folder=scope(nodes,sources)
    def topic(ref):
        key=owners.get(ref)
        if key is None and isinstance(ref,str):
            if ref in d['pk']:
                key='packages' if 'packages' in topics else None
            else:
                key=folder(ref)
        return topics.get(key)

    # Keep one representative per observed operation. Prefer named anchors and actual calls.
    preferred={r for n in nodes for r in n['r']}
    pairs=defaultdict(dict)
    counts=Counter()
    for src,dst,op,what,line,other in facts:
        a,b=topic(src),topic(dst)
        if a is None or b is None or a==b:
            continue
        label,verb,weight=VERBS[op]
        rank=weight+8*(src in preferred)+6*(dst in preferred)
        if isinstance(src,int) and '/Tests/' in sources[src]:
            rank-=12
        if isinstance(src,int) and '/Editor/' in sources[src]:
            rank-=9
        if op=='call' and what.endswith(('.ToString','.Equals','.GetHashCode')):
            rank-=17
        if op=='path' and isinstance(dst,str) and dst.endswith('/'):
            rank-=4
        key=(a,b)
        counts[key]+=1
        if op not in pairs[key] or pairs[key][op][0]<rank:
            name=subject(sources[src] if isinstance(src,int) else src)
            line_text=f'{name} {verb} {what}'
            pairs[key][op]=(rank,dict(kind=op,label=label,text=line_text,src=src,dst=dst,line=line,other=other))

    links=[]
    for (a,b),examples in pairs.items():
        proofs=[f for _,f in sorted(examples.values(),key=lambda x:-x[0])]
        if len(proofs)>1:
            proofs=[p for p in proofs if p['kind']!='symbol']
        links.append([a,b,arrow(proofs[0]),proofs, max(v[0] for v in examples.values())])
    links.sort(key=lambda e:(-e[4],-counts[e[0],e[1]],e[0],e[1]))
    sheet['manual']=sheet['edges']
    sheet['relations']=links
    # Draw one direction per pair; the side panel lists the other observations too.
    visible=[]
    for a,b,label,*_ in links:
        x,y=a%4,a//4
        dx,dy=b%4-x,b//4-y
        if max(abs(dx),abs(dy))!=1:
            continue
        if any({a,b}=={u,v} or (a%4+b%4==u%4+v%4 and a//4+b//4==u//4+v//4)
               for u,v,_ in visible):
            continue
        visible.append([a,b,label])
    sheet['edges']=visible
    for j,node in enumerate(nodes):
        node['note']=node['d']
        outgoing=[e for e in links if e[0]==j]
        incoming=[e for e in links if e[1]==j]
        sentences=[]
        for edge in (outgoing[:1]+incoming[:1] if incoming and outgoing else (outgoing or incoming)[:2]):
            first=edge[3][0]
            text=first['text']
            if first['kind']=='send':
                text+=f". Обработчик регистрирует {subject(sources[first['dst']])}"
            sentences.append(text+'.')
        files=[sources[i] for i in range(len(sources)) if topic(i)==j]
        node['fileCount']=len(files)
        if node['k']=='settings':
            sentences=['В настройках сборки включены '+', '.join(Path(x).stem for x in d['scenes'])+'.'] if d['scenes'] else ['В настройках сборки нет включённых сцен.']
        if node['k'] in ('upm','packages'):
            direct=sum(not p[1] for p in d['pk'].values())
            sentences.insert(0,f'Прямых пакетов — {direct}, транзитивных — {len(d["pk"])-direct}.')
        if not sentences:
            examples=[subject(sources[r] if isinstance(r,int) else r) for r in node['r'][:3]]
            if examples:
                sentences.append('В проекте найдены '+', '.join(examples)+'.')
            sentences.append('Между этой карточкой и остальными прямых связей не найдено.')
        node['d']=' '.join(sentences)
        node['summary']=f'Входящие · {len(incoming)}   /   Исходящие · {len(outgoing)}'


def explain(d):
    facts=list(collect(d))
    for sheet in d['maps']:
        derive(d,sheet,facts)
    d['evidenceVersion']=1

