"""Inventory of every animation montage and sequence in the FModel export, and cross-weapon / cross-mob aggregates.

usage:
  python -I anim_inventory.py scan   <export root .../Content/DungeonCrawler> <montages.json>
  python -I anim_inventory.py report <montages.json> <inventory.md>

`scan` reads every AM_/AS_/SM_/A_ property JSON under Item/Weapon, Characters/Player and Characters/Monster and keeps,
per montage: length, blend in/out, slots, segments (clip, start, clip range, play rate), sections and every notify
(montage time, duration, class, gameplay tags, scalar payload); per sequence: length, additive type, root motion.
`report` writes the aggregates used by the animation reference rules (Docs/Art/REFERENCE_ANIMATION_RULES.md).
Times are montage seconds at rate 1; the game scales them by action speed at run time. Output stays on D:.
"""
import json
import os
import re
import statistics as st
import sys
from collections import Counter, defaultdict

AREAS = {'weapon': 'Item/Weapon', 'player': 'Characters/Player', 'monster': 'Characters/Monster'}
HIT_ON = 'Event.Attack.Collision.On'


# ------------------------------------------------------------------ reading

def _tagname(v):
    return v.get('TagName') if isinstance(v, dict) else None


def _payload_tags(props):
    tags = []
    for k, v in (props or {}).items():
        t = _tagname(v)
        if t and t != 'None':
            tags.append((k, t))
        elif isinstance(v, dict) and 'GameplayTags' in v:
            tags += [(k, _tagname(x)) for x in v['GameplayTags'] or [] if _tagname(x)]
        elif isinstance(v, list):
            tags += [(k, _tagname(x)) for x in v if _tagname(x)]
    return tags


def owner_of(area, rel_dir):
    """Weapon folder, mob folder (the one holding Animation*), or the player sub-folder."""
    parts = rel_dir.split('/')
    if area == 'player':
        return '/'.join(parts[2:]) or 'Player'
    for i, p in enumerate(parts):
        if i >= 2 and p.lower().startswith('anim'):
            return parts[i - 1]
    return parts[2] if len(parts) > 2 else '?'


def read_asset(path, area, rel_dir):
    """Records (montage or sequence dicts) of one property JSON file."""
    try:
        j = json.load(open(path, encoding='utf-8'))
    except (OSError, ValueError):
        return []
    if not isinstance(j, list):
        return []
    exports = {e.get('Name'): e for e in j}
    out = []
    for e in j:
        typ, p = e.get('Type'), e.get('Properties') or {}
        base = {'area': area, 'dir': rel_dir, 'owner': owner_of(area, rel_dir), 'name': e.get('Name')}
        if typ == 'AnimSequence':
            out.append(dict(base, kind='seq', len=p.get('SequenceLength'), additive=p.get('AdditiveAnimType'),
                            refpose=p.get('RefPoseType'), rootmotion=p.get('bEnableRootMotion'), rate=p.get('RateScale')))
            continue
        if typ != 'AnimMontage':
            continue
        slots, segs = [], []
        for t in p.get('SlotAnimTracks') or []:
            slots.append(t.get('SlotName'))
            for s in (t.get('AnimTrack') or {}).get('AnimSegments') or []:
                ref = (s.get('AnimReference') or {}).get('ObjectName', '')
                segs.append({'slot': t.get('SlotName'), 'ref': ref.split("'")[1] if "'" in ref else ref,
                             'start': s.get('StartPos', 0), 'a0': s.get('AnimStartTime', 0), 'a1': s.get('AnimEndTime', 0),
                             'rate': s.get('AnimPlayRate', 1) or 1, 'loops': s.get('LoopingCount', 1)})
        nots = []
        for n in p.get('Notifies') or []:
            obj = n.get('Notify') or n.get('NotifyStateClass') or {}
            oname = obj.get('ObjectName', '') if isinstance(obj, dict) else ''
            oname = oname.split(':')[-1].rstrip("'") if ':' in oname else oname
            ex = exports.get(oname)
            extra = {}
            if ex:
                for k, v in (ex.get('Properties') or {}).items():
                    if isinstance(v, (int, float, str, bool)):
                        extra[k] = v
                    elif isinstance(v, dict) and 'ObjectName' in v:
                        extra[k] = v['ObjectName']
            nots.append({'t': n.get('LinkValue', 0), 'dur': n.get('Duration', 0) or 0,
                         'cls': ex.get('Type') if ex else n.get('NotifyName'),
                         'tags': _payload_tags(ex.get('Properties')) if ex else [], 'extra': extra})
        length = p.get('SequenceLength') or max([s.get('SegmentLength', 0) for s in p.get('CompositeSections') or []] + [0])
        out.append(dict(base, kind='montage', len=length,
                        blendIn=(p.get('BlendIn') or {}).get('BlendTime'), blendInOpt=(p.get('BlendIn') or {}).get('BlendOption'),
                        blendOut=(p.get('BlendOut') or {}).get('BlendTime'), blendOutOpt=(p.get('BlendOut') or {}).get('BlendOption'),
                        fps=(p.get('CommonTargetFrameRate') or {}).get('Numerator'), slots=slots, segs=segs,
                        secs=[{'name': s.get('SectionName'), 't': s.get('LinkValue', 0), 'next': s.get('NextSectionName')}
                              for s in p.get('CompositeSections') or []],
                        notifies=sorted(nots, key=lambda n: n['t'])))
    return out


def scan_dir(root, rel):
    """All records under one folder of the export (relative to root)."""
    area = next((a for a, r in AREAS.items() if rel.replace('\\', '/').startswith(r)), 'other')
    recs = []
    for dp, _, fn in os.walk(os.path.join(root, rel)):
        rd = os.path.relpath(dp, root).replace('\\', '/')
        for f in fn:
            if f.endswith('.json') and f.split('_')[0] in ('AM', 'AS', 'SM', 'A'):
                recs += read_asset(os.path.join(dp, f), area, rd)
    return recs


# ------------------------------------------------------------------ montage facts

def windows(r):
    """Damage windows (start, end, tag): Collision.On states, the stuck check left out."""
    ws = []
    for n in r['notifies']:
        for k, t in n['tags']:
            if k == 'BeginEventTag' and t.startswith(HIT_ON) and '.Stuck' not in t and n['dur'] > 0:
                ws.append((n['t'], n['t'] + n['dur'], t))
    return sorted(ws)


def tag_times(r, tag, prefix=False):
    return sorted(n['t'] for n in r['notifies'] for _, t in n['tags'] if (t.startswith(tag) if prefix else t == tag))


def first_time(r, tag, prefix=False):
    ts = tag_times(r, tag, prefix)
    return ts[0] if ts else None


def action_of(r):
    """Montage name without AM_ and its owner, numbers folded to NN (Stand_Attack_NN, Block_Heavy, ...)."""
    n = re.sub(r'^AM_', '', r['name'])
    o = r['owner']
    n = n[len(o) + 1:] if n.startswith(o + '_') else re.sub(r'^[A-Za-z]+_', '', n, count=1)
    return re.sub(r'_?\d+$', '_NN', n)


def phases(r):
    """Wind-up / active / transition facts of an attack montage, or None."""
    ws = windows(r)
    if not ws:
        return None
    tr = first_time(r, 'Event.Attack.Transition')
    return {'wind': ws[0][0], 'active': ws[0][1] - ws[0][0], 'nwin': len(ws), 'off': ws[-1][1], 'tr': tr,
            'stuck': first_time(r, 'Event.Attack.Collision.On.Stuck', True),
            'cwc': first_time(r, 'Event.Attack.ComboWindow.Close'), 'len': r['len']}


# ------------------------------------------------------------------ report

def _q(xs, p):
    xs = sorted(xs)
    k = (len(xs) - 1) * p
    i = int(k)
    return xs[i] if i + 1 >= len(xs) else xs[i] + (xs[i + 1] - xs[i]) * (k - i)


def dist(xs):
    xs = [x for x in xs if x is not None]
    if not xs:
        return 'n=0'
    return 'n=%d med %.3f (p10 %.3f, p90 %.3f, min %.3f, max %.3f)' % (len(xs), _q(xs, .5), _q(xs, .1), _q(xs, .9), min(xs), max(xs))


def report(recs):
    M = [r for r in recs if r['kind'] == 'montage']
    S = [r for r in recs if r['kind'] == 'seq']
    o = ['# Reference animation inventory', '',
         'Montages %d (%s); sequences with JSON %d. Owners: %s.' % (
             len(M), ', '.join('%s %d' % kv for kv in Counter(r['area'] for r in M).items()), len(S),
             ', '.join('%s %d' % (a, len({r['owner'] for r in M if r['area'] == a})) for a in AREAS)), '']
    o += ['## Slots'] + ['- %s: %s' % (a, '; '.join('%s x%d' % ('+'.join(k), v) for k, v in Counter(
        tuple(r['slots']) for r in M if r['area'] == a).most_common(10))) for a in AREAS] + ['']
    o += ['## Key rate (CommonTargetFrameRate)', '- ' + ', '.join('%s %s' % (a, dict(Counter(
        r['fps'] for r in M if r['area'] == a))) for a in AREAS), '']
    wa = defaultdict(set)
    for r in M:
        if r['area'] == 'weapon':
            wa[action_of(r)].add(r['owner'])
    o += ['## Weapon montage types (number of weapons that have one)'] + [
        '- `%s`: %d' % (k, len(v)) for k, v in sorted(wa.items(), key=lambda kv: -len(kv[1])) if len(v) >= 3] + ['']
    for a in AREAS:
        c = Counter()
        for r in M:
            if r['area'] == a:
                for n in r['notifies']:
                    c.update(re.sub(r'\.(Attack|Lv)\d+$', r'.\1NN', t) for _, t in n['tags'])
        o += ['## Notify tags, %s (top 40)' % a] + ['- `%s` x%d' % kv for kv in c.most_common(40)] + ['']

    rows = []
    for r in M:
        ph = phases(r) if r['area'] == 'weapon' else None
        if ph:
            ph.update(owner=r['owner'], act=re.sub(r'_NN$', '', action_of(r)), bi=r['blendIn'], bo=r['blendOut'])
            rows.append(ph)
    o += ['## Player weapon attacks (%d montages, %d weapons)' % (len(rows), len({x['owner'] for x in rows})),
          '- wind-up ' + dist([x['wind'] for x in rows]),
          '- active (first window) ' + dist([x['active'] for x in rows]),
          '- windows per montage %s' % dict(Counter(x['nwin'] for x in rows)),
          '- transition after the last window ' + dist([x['tr'] - x['off'] for x in rows if x['tr'] is not None]),
          '- transition as share of the montage ' + dist([x['tr'] / x['len'] for x in rows if x['tr'] is not None]),
          '- without a transition mark: %d (%s)' % (sum(1 for x in rows if x['tr'] is None),
                                                   ', '.join(sorted({x['act'] for x in rows if x['tr'] is None}))),
          '- stuck check before the window ' + dist([x['wind'] - x['stuck'] for x in rows if x['stuck'] is not None]),
          '- combo window close after transition ' + dist([x['cwc'] - x['tr'] for x in rows if x['cwc'] and x['tr']]),
          '- blend in (non-default only) ' + dist([x['bi'] for x in rows]) + '; out ' + dist([x['bo'] for x in rows]), '',
          '| Weapon | steps | wind-up | active | transition | length |', '|---|---|---|---|---|---|']
    wb = defaultdict(list)
    for x in rows:
        if x['act'].lower() == 'stand_attack':
            wb[x['owner']].append(x)
    for wind, k, xs in sorted((st.median([x['wind'] for x in xs]), k, xs) for k, xs in wb.items()):
        trs = [x['tr'] for x in xs if x['tr'] is not None]
        o.append('| %s | %d | %.2f | %.3f | %s | %.2f |' % (k, len(xs), wind, st.median([x['active'] for x in xs]),
                                                          '%.2f' % st.median(trs) if trs else '-', st.median([x['len'] for x in xs])))
    o.append('')
    o.append('## Guard and reactions (weapons)')
    guards = [r for r in M if r['area'] == 'weapon' and action_of(r) == 'Guard']
    o.append('- Guard: %d; ImpactGuard.Ready %s; sections %s' % (
        len(guards), dist([first_time(r, 'Event.Item.ImpactGuard.Ready') for r in guards]),
        Counter(tuple(s['name'] for s in r['secs']) for r in guards).most_common(4)))
    for kind in ('Block_Weak', 'Block_Mid', 'Block_Heavy', 'Deflect', 'Deflected', 'Stand_Equip', 'Stand_Unequip'):
        xs = [r for r in M if r['area'] == 'weapon' and action_of(r) == kind]
        if xs:
            o.append('- `%s` n=%d: length %s; blend in %s; segment rates %s' % (
                kind, len(xs), dist([r['len'] for r in xs]), dist([r['blendIn'] for r in xs]),
                Counter(round(s['rate'], 3) for r in xs for s in r['segs']).most_common(3)))
    for kind, tag in (('Stand_Equip', 'Event.Item.Attach.Socket.Equipment'), ('Stand_Unequip', 'Event.Item.Attach.Socket.Sheath')):
        xs = [(first_time(r, tag), r['len']) for r in M if r['area'] == 'weapon' and action_of(r) == kind]
        xs = [(t, ln) for t, ln in xs if t is not None and ln]
        o.append('- `%s` socket swap at %s s, share %s' % (kind, dist([t for t, _ in xs]), dist([t / ln for t, ln in xs])))
    o.append('')

    mm = [r for r in M if r['area'] == 'monster']
    mrows = [(r, phases(r)) for r in mm]
    mrows = [(r, ph) for r, ph in mrows if ph]
    rates = {'wind-up': [], 'strike': [], 'recovery': []}
    hom, trail_a, trail_b = [], [], []
    for r, ph in mrows:
        segs = [s for s in r['segs'] if r['slots'] and s['slot'] == r['slots'][0]]
        w0, w1 = ph['wind'], ph['off']
        if len(segs) > 1:
            for s in segs:
                b = s['start'] + (s['a1'] - s['a0']) / abs(s['rate'])
                rates['wind-up' if b <= w0 + 1e-3 else 'recovery' if s['start'] >= w1 - 1e-3 else 'strike'].append(s['rate'])
        hom += [t - w0 for t in tag_times(r, 'Event.Movement.Homing')]
    for r in M:
        ws = windows(r)
        tr = [n for n in r['notifies'] if n['cls'] == 'AnimNotifyState_Trail' and n['dur'] > 0]
        if ws and tr:
            trail_a.append(ws[0][0] - tr[0]['t'])
            trail_b.append(tr[0]['t'] + tr[0]['dur'] - ws[0][1])
    o += ['## Monsters (%d owners, %d montages)' % (len({r['owner'] for r in mm}), len(mm)),
          '- attacks with a window %d; windows per attack %s' % (len(mrows), dict(Counter(ph['nwin'] for _, ph in mrows))),
          '- wind-up ' + dist([ph['wind'] for _, ph in mrows]),
          '- active ' + dist([ph['active'] for _, ph in mrows])]
    o += ['- %s segment play rate %s' % (k, dist(v)) for k, v in rates.items()]
    o += ['- Event.Movement.Homing minus window open ' + dist(hom),
          '- trail start before the window ' + dist(trail_a) + '; trail end after the window ' + dist(trail_b), '']
    o.append('## Sequences')
    for a in AREAS:
        xs = [r for r in S if r['area'] == a]
        o.append('- %s %d: additive %s; root motion %d' % (
            a, len(xs), dict(Counter(r['additive'].split('::')[-1] for r in xs if r['additive'])), sum(1 for r in xs if r['rootmotion'])))
    return '\n'.join(o) + '\n'


def main(argv):
    if len(argv) == 4 and argv[1] == 'scan':
        recs = []
        for rel in AREAS.values():
            recs += scan_dir(argv[2], rel)
        json.dump({'records': recs}, open(argv[3], 'w', encoding='utf-8'))
        print('montages %d, sequences %d -> %s' % (sum(r['kind'] == 'montage' for r in recs),
                                                   sum(r['kind'] == 'seq' for r in recs), argv[3]))
    elif len(argv) == 4 and argv[1] == 'report':
        recs = json.load(open(argv[2], encoding='utf-8'))['records']
        open(argv[3], 'w', encoding='utf-8').write(report(recs))
        print('wrote', argv[3])
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
