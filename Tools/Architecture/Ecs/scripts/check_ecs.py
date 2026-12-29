#!/usr/bin/env python3
"""Проверяет, что код DakaDaka следует принятой ECS-архитектуре.

Запуск из корня проекта:  python <папка скилла>/scripts/check_ecs.py     (в Windows - py -3)
Поиск по справочникам:    ... check_ecs.py --find урон                   (показывает, есть ли это уже в коде)
Код возврата: 0 - нарушений нет, 1 - есть нарушения, 2 - проверка не смогла работать.

Unity не нужна: скрипт читает .asmdef, .cs и три справочника из references/.
Это поиск по тексту, а не компилятор. Он ловит частые нарушения, но не доказывает, что код верен.

Режим выбирается сам. Пока в Packages/manifest.json есть Netcode for GameObjects, идёт переезд:
старые сборки пропускаются, проверяются только новые. Когда пакет удалён, старый код - нарушение.

Осознанное исключение: комментарий `// ecs-ok: причина` в той же строке. Все исключения печатаются.
"""
import argparse
import bisect
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

NGO_PACKAGE = 'com.unity.netcode.gameobjects'
NGO_ASM = 'Unity.Netcode.Runtime'
PREFIX = 'Emberdelve.'
SIM = 'Emberdelve.Simulation.'
CORE = ('Emberdelve.Components', 'Emberdelve.Rules', 'Emberdelve.Net')
SHOW = ('Emberdelve.View', 'Emberdelve.UI', 'Emberdelve.Audio')
FREE = ('Emberdelve.Editor', 'Emberdelve.Tests')      # им можно ссылаться на всё, что они проверяют
PREDICTED = (4, 5, 6)
REUSED = ('Emberdelve.Net', 'Emberdelve.UI')            # эти имена до шага 1 плана занимал старый код

DATA_IFACE = r'IComponentData|IBufferElementData|IEnableableComponent|ISharedComponentData|ICleanupComponentData|' \
             r'ICleanupBufferElementData|IInputComponentData|ICommandData|IRpcCommand'

# (код, где действует, выражение, что не так и что делать)
BANNED = [
    ('OLD-API', 'all', r'\bEntities\s*\.\s*ForEach\b|\bJob\s*\.\s*WithCode\b',
     'Entities.ForEach устарел: SystemAPI.Query или IJobEntity'),
    ('OLD-API', 'all', r'\bIAspect\b|\bKinematicCharacterAspect\b',
     'Aspects устарели: запрос по компонентам, для тела - KinematicCharacterUtilities'),
    ('OLD-NET', 'all', r'\bUnity\.Netcode\b|\bNetworkBehaviour\b|\bNetworkVariable\b|\bNetworkManager\b',
     'это Netcode for GameObjects; новая сеть - Unity.NetCode (с большой C)'),
    ('OLD-HUB', 'all', r'\bGameServices\b|\bNetRole\b|\bPlayerRig\b|\bRunDirector\b',
     'старый центр проекта: данные бери из компонентов и singleton, роль определяет мир'),
    ('SIM-UNITY', 'sim', r'\bMonoBehaviour\b|\bGameObject\b|\bScriptableObject\b|(?<![\w.])Transform\b|\bAnimator\b|\bCamera\b',
     'симуляция не знает о GameObject: состояние - в компоненте, вид - в Emberdelve.View'),
    ('SIM-PHYSX', 'sim', r'(?<![\w.])(?:UnityEngine\.)?Physics\s*\.\s*(?:\w*[Cc]ast\w*|Overlap\w*|Check\w+|Compute\w+|Closest\w+)\b|\bRigidbody\b|(?<![\w.])(?:UnityEngine\.)?CharacterController\b',
     'PhysX только у картинки: запрос к PhysicsWorldSingleton со слоем из CollisionLayers'),
    ('SIM-TIME', 'sim', r'(?<![\w.])(?:UnityEngine\.)?Time\s*\.\s*(?:deltaTime|fixedDeltaTime|time|unscaled\w+|realtime\w+|frameCount)\b|\bDateTime\s*\.\s*(?:Now|UtcNow)\b|\bStopwatch\b',
     'время в симуляции - тик: SystemAPI.Time.DeltaTime или NetworkTime.ServerTick'),
    ('SIM-RANDOM', 'sim', r'\bUnityEngine\.Random\b|(?<![\w.])Random\s*\.\s*(?:Range|value|insideUnit\w+|onUnitSphere|rotation\w*)\b|\bnew\s+System\.Random\b|\bGuid\s*\.\s*NewGuid\b',
     'случайность - DeterministicRng от seed рейда, иначе клиент и сервер разойдутся'),
    ('SIM-VIEW', 'sim', r'\bWorldAudio\b|\bAudioSource\b|\bAudioClip\b|\bParticleSystem\b|\bUnityEngine\.UI\b|\bTMP_\w+|\bVisualEffect\b',
     'механика не вызывает картинку и звук: положи запись в CueEvent[]'),
    ('SIM-INPUT', 'sim', r'\bUnityEngine\.InputSystem\b|(?<![\w.])Input\s*\.\s*Get\w+',
     'ввод читает только GatherPlayerInputSystem, механика видит PlayerCommand'),
    ('SIM-BASE', 'sim', r':\s*(?:\w+\s*,\s*)*SystemBase\b',
     'в симуляции - partial struct с ISystem; SystemBase только для вида, интерфейса и звука'),
]
STATIC_FIELD = re.compile(r'^[ \t]*(?:\[[^\]\n]*\][ \t]*)*(?:(?:public|private|internal|protected|unsafe|volatile)\s+)*static\s+'
                          r'(?!readonly\b|partial\b|class\b|extern\b|void\b|implicit\b|explicit\b|event\b|unsafe\s+void\b)'
                          r'[\w.<>\[\],? ]+?\s+\w+\s*(?:=(?![=>])|;)', re.M)


def fail(msg):
    print(f'Проверка не запущена: {msg}', file=sys.stderr)
    sys.exit(2)


def strip_code(text):
    """Убирает комментарии и содержимое строк, сохраняя номера строк и длину."""
    out, i, n = [], 0, len(text)
    blank = lambda s: ''.join(c if c == '\n' else ' ' for c in s)
    while i < n:
        two = text[i:i + 2]
        if two == '//':
            j = text.find('\n', i)
            j = n if j < 0 else j
        elif two == '/*':
            j = text.find('*/', i + 2)
            j = n if j < 0 else j + 2
        elif text[i] == '"' or two in ('@"', '$"') or text[i:i + 3] in ('$@"', '@$"'):
            q = text.index('"', i)
            verbatim = '@' in text[i:q]
            j = q + 1
            while j < n:
                if verbatim and text[j:j + 2] == '""':
                    j += 2
                elif not verbatim and text[j] == '\\':
                    j += 2
                elif text[j] == '"' or (not verbatim and text[j] == '\n'):
                    j += 1
                    break
                else:
                    j += 1
            j = min(j, n)
        elif text[i] == "'":
            m = re.match(r"'(?:\\.[^']{0,8}|[^'\\])'", text[i:])
            if not m:
                out.append(text[i])
                i += 1
                continue
            j = i + m.end()
        else:
            out.append(text[i])
            i += 1
            continue
        out.append(blank(text[i:j]))
        i = j
    return ''.join(out)


def table(path, columns):
    """Строки markdown-таблиц, у которых первый столбец - имя в обратных кавычках."""
    rows, group = [], None
    for num, line in enumerate(path.read_text(encoding='utf-8').splitlines(), 1):
        head = re.match(r'##\s+(-?\d+|—)\.', line)
        if head:
            group = -1 if head.group(1) == '—' else int(head.group(1))
        if not re.match(r'\|\s*`', line):
            if re.match(r'Тип в коде:', line):
                rows.append((num, group, None, [line.split(':', 1)[1].strip()]))
            continue
        cells = [c.strip() for c in line.strip().strip('|').split('|')]
        if len(cells) < columns:
            fail(f'{path.name}:{num}: в строке таблицы {len(cells)} столбцов, нужно {columns}')
        rows.append((num, group, cells[0].strip('`'), cells[1:]))
    return rows


class Registry:
    def __init__(self, folder):
        for name in ('assemblies.md', 'systems.md', 'data.md'):
            if not (folder / name).is_file():
                fail(f'нет справочника {folder / name}')
        self.asm = {}
        for _, _, name, (_, refs) in table(folder / 'assemblies.md', 3):
            self.asm[name] = None if refs.startswith('всё') else {PREFIX + r.strip() for r in refs.split(',') if r.strip() not in ('—', '')}
        self.systems, self.group_types, self.dup, self.about = {}, defaultdict(set), [], {}
        for num, group, name, cells in table(folder / 'systems.md', 3):
            if name is None:
                self.group_types[group] |= {t.strip(' `') for t in cells[0].split(',')} - {'—', ''}
                continue
            if name in self.systems:
                self.dup.append(f'systems.md:{num}: {name} записана дважды')
            self.systems[name] = (group, cells[0])
            self.about[name] = f'группа {group}, {cells[0]}: {cells[1]}' if group >= 0 else f'запекание, {cells[0]}: {cells[1]}'
        self.data = {}
        for num, _, name, (kind, net, owner, about) in table(folder / 'data.md', 5):
            key = name.replace('[]', '')
            if key in self.data:
                self.dup.append(f'data.md:{num}: {name} записан дважды')
            self.data[key] = (kind, net == 'да', set(re.findall(r'\w+', owner)))
            self.about[key] = f'{kind}, по сети: {net}, {"отправители" if kind == "Входящий" else "меняет"}: {owner}. {about}'.replace('`', '')


class Source:
    def __init__(self, path, rel):
        raw = path.read_text(encoding='utf-8-sig', errors='replace')
        self.rel, self.lines, self.code = rel, raw.split('\n'), strip_code(raw)
        self.starts = [0] + [m.end() for m in re.finditer('\n', self.code)]

    def line(self, pos):
        return bisect.bisect_right(self.starts, pos)

    def body(self, pos):
        """Тело объявления: от первой { после pos до парной }."""
        a = self.code.find('{', pos)
        if a < 0:
            return ''
        depth = 0
        for i in range(a, len(self.code)):
            depth += {'{': 1, '}': -1}.get(self.code[i], 0)
            if depth == 0:
                return self.code[a:i + 1]
        return self.code[a:]

    def attrs(self, pos):
        """Атрибуты прямо перед объявлением."""
        m = re.search(r'(?:\[[^\[\]]*(?:\[[^\]]*\][^\[\]]*)*\]\s*|(?:public|internal|private|unsafe|readonly|partial|sealed)\s+)*$', self.code[:pos])
        return m.group(0) if m else ''


class Checker:
    def __init__(self, root, reg):
        self.root, self.reg = root, reg
        self.errors, self.warnings, self.waived = [], [], []
        self.seen_systems = {}
        self.stale = []
        manifest = root / 'Packages' / 'manifest.json'
        self.migrating = manifest.is_file() and NGO_PACKAGE in manifest.read_text(encoding='utf-8-sig')

    def report(self, code, src, pos, text, warn=False):
        num = src.line(pos) if pos is not None else 1
        line = src.lines[num - 1] if num <= len(src.lines) else ''
        waiver = re.search(r'//\s*ecs-ok:\s*(\S.*)', line)
        item = f'{src.rel}:{num}: [{code}] {text}'
        if waiver:
            self.waived.append(f'{src.rel}:{num}: [{code}] {waiver.group(1).strip()}')
        else:
            (self.warnings if warn else self.errors).append(item)

    # --- сборки ---
    def load_asmdefs(self):
        guid, defs = {}, {}
        for path in sorted((self.root / 'Assets').rglob('*.asmdef')):
            try:
                data = json.loads(path.read_text(encoding='utf-8-sig'))
            except ValueError as e:
                fail(f'{path}: не разобрать asmdef: {e}')
            name = data.get('name', path.stem)
            meta = path.with_name(path.name + '.meta')
            m = re.search(r'guid:\s*(\w+)', meta.read_text(encoding='utf-8')) if meta.is_file() else None
            if m:
                guid[m.group(1)] = name
            if name.startswith(PREFIX) or name == PREFIX[:-1]:
                if name in defs:
                    self.errors.append(f'{path.relative_to(self.root).as_posix()}: [ASM-NAME] сборка {name} уже объявлена, Unity не примет две с одним именем')
                defs[name] = (path, data)
        out = {}
        for name, (path, data) in defs.items():
            refs = [guid.get(r[5:], r) if r.startswith('GUID:') else r for r in data.get('references', [])]
            out[name] = (path, refs, data)
        return out

    def is_test(self, name):
        return name.endswith('.Tests') or '.Tests.' in name

    def check_asmdefs(self, defs):
        target, legacy = {}, set()
        for name, (path, refs, data) in sorted(defs.items()):
            rel = path.relative_to(self.root).as_posix()
            err = lambda code, text: self.errors.append(f'{rel}: [{code}] {text}')
            if self.is_test(name):
                target[name] = path.parent
                continue
            old = [r for r in refs if r == NGO_ASM or (r.startswith(PREFIX) and r not in self.reg.asm)]
            if name not in self.reg.asm or (old and name not in FREE):
                if self.migrating and (name not in self.reg.asm or name in REUSED):
                    legacy.add(name)
                    continue
                if name not in self.reg.asm:
                    err('ASM-NEW', f'сборки {name} нет в assemblies.md: новую сборку принимает человек')
                    legacy.add(name)
                    continue
            target[name] = path.parent
            allowed = self.reg.asm[name]
            for r in refs:
                if name in FREE and self.migrating:
                    continue
                if r == NGO_ASM:
                    err('OLD-NET', 'ссылка на Netcode for GameObjects')
                elif r.startswith(PREFIX) and allowed is not None and r not in allowed:
                    err('ASM-REF', f'{name} не может ссылаться на {r}: механики общаются через компоненты и входящие буферы')
                elif r.startswith(PREFIX) and name not in FREE and (self.is_test(r) or r == 'Emberdelve.Editor'):
                    err('ASM-REF', f'игровая сборка ссылается на {r}')
            if name == 'Emberdelve.Rules' and not data.get('noEngineReferences'):
                err('ASM-RULES', 'у правил должно стоять noEngineReferences: true, они проверяются без Unity')
        return target, legacy

    def files(self, defs, target, legacy):
        """Каждый .cs относится к ближайшему asmdef вверх по папкам."""
        where = {path.parent: name for name, (path, _, _) in defs.items()}
        anyasm = {p.parent for p in (self.root / 'Assets').rglob('*.asmdef')}
        old = 0
        for path in sorted((self.root / 'Assets').rglob('*.cs')):
            name = None
            for up in path.parents:
                if up in where:
                    name = where[up]
                    break
                if up in anyasm or up == self.root:
                    break
            rel = path.relative_to(self.root).as_posix()
            if name in target and not self.is_test(name) and name not in FREE:
                yield name, Source(path, rel)
            elif name in legacy or (name is None and '/Emberdelve/' in rel and '/Editor/' not in rel):
                old += 1
                if not self.migrating:
                    self.errors.append(f'{rel}: [OLD-CODE] файл вне сборок из assemblies.md, а Netcode for GameObjects уже удалён')
        self.old_files = old

    # --- код ---
    def check_file(self, asm, src):
        sim = asm.startswith(SIM) or asm in CORE
        for code, scope, rx, text in BANNED:
            if scope == 'sim' and not sim:
                continue
            for m in re.finditer(rx, src.code):
                self.report(code, src, m.start(), text)
        if sim:
            for m in STATIC_FIELD.finditer(src.code):
                self.report('SIM-STATIC', src, m.end() - 1, 'изменяемое static-поле переживает мир и общее для клиента и сервера: singleton-компонент')
        if asm == 'Emberdelve.Rules':
            for m in re.finditer(r'\busing\s+(?:static\s+)?(Unity(?:Engine|Editor)?\b[\w.]*)', src.code):
                self.report('RULES-PURE', src, m.start(), f'правила не зависят от Unity, а здесь {m.group(1)}')
        self.check_data(asm, src)
        self.check_systems(asm, src)

    def check_data(self, asm, src):
        for m in re.finditer(r'\b(class|struct)\s+(\w+)\s*(?:<[^>]*>)?\s*:\s*([^{;]*)', src.code):
            kind, name, bases = m.groups()
            if not re.search(rf'\b(?:{DATA_IFACE})\b', bases):
                continue
            attrs = src.attrs(m.start())
            if asm == 'Emberdelve.Authoring' and re.search(r'BakingType', attrs):
                continue
            if kind == 'class':
                self.report('DATA-MANAGED', src, m.start(), f'{name} - класс: компонент должен быть unmanaged-структурой')
            if asm != 'Emberdelve.Components':
                self.report('DATA-PLACE', src, m.start(), f'{name} объявлен в {asm}: данные живут в Emberdelve.Components, иначе их не увидит другая механика')
            if name not in self.reg.data:
                self.report('DATA-REG', src, m.start(), f'{name} нет в references/data.md: добавь строку с видом, репликой и хозяином')
                continue
            what, net, _ = self.reg.data[name]
            ghost = re.search(r'\bGhostField\b', src.body(m.end() - 1)) or 'GhostEnabledBit' in attrs
            if what in ('Метка', 'RPC', 'Команда', 'Blob'):
                continue
            if net and not ghost:
                self.report('DATA-NET', src, m.start(), f'{name} по справочнику уходит по сети, а [GhostField] или [GhostEnabledBit] нет')
            if ghost and not net:
                self.report('DATA-NET', src, m.start(), f'{name} отправляется по сети, а по справочнику не должен: лишний трафик или утечка')

    def check_systems(self, asm, src):
        systems = []
        for m in re.finditer(r'\b(struct|class)\s+(\w+)\s*:\s*([^{;]*\b(?:ISystem|SystemBase)\b)', src.code):
            name = m.group(2)
            systems.append(name)
            attrs = src.attrs(m.start())
            group = re.findall(r'UpdateInGroup\s*\(\s*typeof\s*\(\s*([\w.]+)', attrs)
            known = self.reg.systems.get(name)
            if not known:
                self.report('SYS-REG', src, m.start(), f'{name} нет в references/systems.md: выбери группу и место в ней, добавь строку')
            else:
                self.seen_systems[name] = src.rel
                if known[1] != asm:
                    self.report('SYS-PLACE', src, m.start(), f'{name} лежит в {asm}, а по справочнику - в {known[1]}')
                types = self.reg.group_types.get(known[0])
                if group and types and group[0].split('.')[-1] not in types:
                    self.report('SYS-GROUP', src, m.start(), f'{name} стоит в {group[0]}, а группа {known[0]} - это {", ".join(sorted(types))}')
                if known[0] in PREDICTED:
                    self.check_predicted(src, m, name)
            if not group and (not known or known[0] != 0):
                self.report('SYS-GROUP', src, m.start(), f'у {name} нет [UpdateInGroup]: порядок в тике задаётся явно')
        self.check_writers(asm, src, systems)

    def check_predicted(self, src, m, name):
        if re.search(r'\bSystemAPI\s*\.\s*Query\b|\bIJobEntity\b|\bEntityQueryBuilder\b', src.code) and not re.search(r'\bSimulate\b', src.code):
            self.report('NET-SIMULATE', src, m.start(), f'{name} работает в прогнозе, а запрос не берёт только сущности с Simulate')
        make = re.search(r'\.\s*(?:Instantiate|CreateEntity)\s*\(', src.code)
        if make and 'IsFirstTimeFullyPredictingTick' not in src.code:
            self.report('NET-ONCE', src, make.start(), f'{name} создаёт сущность в прогнозе без IsFirstTimeFullyPredictingTick: при пересчёте она появится несколько раз')

    def check_writers(self, asm, src, systems):
        """Один хозяин у компонента. Если в файле несколько систем, они проверяются вместе."""
        # A baker owns the initial enabled bit only when explicitly listed in the data registry.
        if asm == 'Emberdelve.Authoring':
            systems = [*systems, *re.findall(r'\bclass\s+(\w+)\s*:\s*Baker\s*<', src.code)]
        who = ', '.join(systems) or asm
        found = []
        for rx, inbox in ((r'\bRefRW\s*<\s*([\w.]+)\s*>', False), (r'\bEnabledRefRW\s*<\s*([\w.]+)\s*>', False),
                          (r'\bGet(?:Component|Singleton)RW\s*<\s*([\w.]+)\s*>', False),
                          (r'\bSetComponentEnabled\s*<\s*([\w.]+)\s*>', False), (r'\bSetSingleton\s*<\s*([\w.]+)\s*>', False),
                          (r'\bGet(?:Component|Buffer)Lookup\s*<\s*([\w.]+)\s*>\s*\(\s*(?:false\s*)?\)', True)):
            found += [(m.start(), m.group(1), inbox, 'Lookup' in rx) for m in re.finditer(rx, src.code)]
        for e in re.finditer(r'\bvoid\s+Execute\s*\(([^)]*)\)', src.code):
            found += [(e.start(1) + p.start(), p.group(1), False, False) for p in re.finditer(r'\bref\s+([\w.]+)\s+\w+', e.group(1))]
        if asm in SHOW:
            for m in re.finditer(r'\b(?:Set|Add)Component(?:Data)?\s*(?:<\s*([\w.]+)\s*>)?\s*\([^;]*?(?:new\s+([\w.]+))?[^;]*;', src.code):
                n = m.group(1) or m.group(2)
                if n:
                    found.append((m.start(), n, False, False))
        for pos, full, inbox, lookup in found:
            name = full.split('.')[-1]
            if name not in self.reg.data:
                continue
            kind, _, owners = self.reg.data[name]
            if kind == 'RPC' or (kind == 'Входящий' and not inbox) or kind == 'Реакция':
                continue
            if owners & set(systems):
                continue
            if kind == 'Входящий':
                self.report('ONE-WRITER', src, pos, f'{who} берёт {name} на запись. Если только читаешь, передай true; если отправляешь запрос - допиши себя в отправители в references/data.md')
            elif lookup:
                self.report('ONE-WRITER', src, pos, f'{who} берёт {name} на запись. Если только читаешь, передай true; если меняешь - клади запрос во входящий буфер хозяина ({", ".join(sorted(owners))})')
            else:
                self.report('ONE-WRITER', src, pos, f'{who} меняет {name}, а его хозяин - {", ".join(sorted(owners))}. Положи запрос во входящий буфер хозяина')

    def finish(self):
        for text in self.reg.dup:
            self.errors.append(f'references/{text}')
        self.planned = [n for n, (_, asm) in self.reg.systems.items() if asm.startswith(PREFIX) and not n.endswith(('Baker', 'Bootstrap'))]
        self.stale = [n for n in self.planned if n not in self.seen_systems]


def find(root, reg, words):
    """Что по этим словам есть в справочниках и что из этого уже написано."""
    declared = defaultdict(list)
    for path in sorted((root / 'Assets').rglob('*.cs')):
        code = strip_code(path.read_text(encoding='utf-8-sig', errors='replace'))
        for m in re.finditer(r'\b(?:struct|class|enum|interface)\s+(\w+)', code):
            declared[m.group(1)].append(f'{path.relative_to(root).as_posix()}:{code.count(chr(10), 0, m.start()) + 1}')
    words = [w.lower() for w in words]
    hit = lambda s: any(w in s.lower() for w in words)
    rows = [(n, a) for n, a in reg.about.items() if hit(n + ' ' + a)]
    rows.sort(key=lambda r: not hit(r[0]))
    for name, about in rows:
        print(f'{name} - {about}\n    ' + ('в коде: ' + ', '.join(declared[name]) if name in declared else 'в коде НЕТ, только в справочнике'))
    extra = [n for n in declared if hit(n) and n not in reg.about]
    if extra:
        print('\nВ коде есть, в справочниках нет:')
        for n in extra:
            print(f'  {n}: {", ".join(declared[n])}')
    if not rows and not extra:
        print('Ничего не найдено. Попробуй корень слова или английское имя: --find урон damage')


def find_root(start):
    for p in (start, *start.parents):
        if (p / 'Assets').is_dir() and (p / 'Packages').is_dir():
            return p
    fail(f'не нашёл проект Unity (папки Assets и Packages) от {start} вверх. Укажи --root')


def main():
    for s in (sys.stdout, sys.stderr):
        s.reconfigure(encoding='utf-8', errors='replace')
    ap = argparse.ArgumentParser(description='Проверка кода DakaDaka на соответствие ECS-архитектуре')
    ap.add_argument('--root', type=Path, help='корень проекта Unity; по умолчанию ищется от текущей папки вверх')
    ap.add_argument('--finished', action='store_true', help='считать переезд законченным: старый код - нарушение')
    ap.add_argument('--stale', action='store_true', help='перечислить системы, которые есть в справочнике, но не в коде')
    ap.add_argument('--find', nargs='+', metavar='СЛОВО', help='найти данные и системы по слову и показать, написаны ли они')
    a = ap.parse_args()
    root = (a.root or find_root(Path.cwd())).resolve()
    if not (root / 'Assets').is_dir():
        fail(f'в {root} нет папки Assets')
    reg = Registry(Path(__file__).resolve().parent.parent / 'references')
    if a.find:
        find(root, reg, a.find)
        return
    c = Checker(root, reg)
    if a.finished:
        c.migrating = False
    defs = c.load_asmdefs()
    target, legacy = c.check_asmdefs(defs)
    count = 0
    for asm, src in c.files(defs, target, legacy):
        count += 1
        c.check_file(asm, src)
    c.finish()
    if c.stale and not c.migrating:
        c.warnings.append(f'references/systems.md: [REG-STALE] систем из справочника нет в коде: {len(c.stale)}. Переименованы, удалены или ещё не написаны. '
                          + (', '.join(c.stale) if a.stale or len(c.stale) <= 5 else 'Список: --stale'))
    print('Режим: ' + ('идёт переезд - старые сборки пропущены, новые проверены' if c.migrating else 'только ECS - Netcode for GameObjects в проекте нет, старый код считается нарушением'))
    if c.migrating and legacy:
        print('Старые сборки: ' + ', '.join(sorted(legacy)))
    print(f'Проверено файлов: {count}. Сборок из справочника: {len([n for n in target if not c.is_test(n)])} из {len(c.reg.asm)}. Старых файлов: {c.old_files}.')
    print(f'Систем из справочника написано: {len(c.planned) - len(c.stale)} из {len(c.planned)}. Написана ли нужная тебе, покажет --find <слово>.')
    if a.stale and c.migrating and c.stale:
        print('Ещё не написаны: ' + ', '.join(c.stale))
    for title, items in (('Нарушения', c.errors), ('Предупреждения', c.warnings), ('Исключения ecs-ok', c.waived)):
        if items:
            print(f'\n{title}: {len(items)}')
            print('\n'.join('  ' + i for i in items))
    if not count:
        print('\nНовых файлов пока нет: проверять нечего, это не значит, что всё в порядке.')
    elif not c.errors:
        print('\nНарушений не найдено.')
    sys.exit(1 if c.errors else 0)


if __name__ == '__main__':
    main()
