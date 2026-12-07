"""Timing card of one weapon or mob from the reference montages: the numbers an animation must keep.

usage: python -I timing_card.py <export root .../Content/DungeonCrawler> <folder> [--inventory montages.json] [--out card.md]
  folder: Item/Weapon/<Weapon> or Characters/Monster/.../<Mob> (relative to the export root)

Per montage: length, slots, segments with play rates, blend in/out, sections, damage windows, wind-up, active,
transition (earliest next action), combo window close, input enables, stuck check, guard ready, socket swaps,
projectile, homing, trail. Weapons are checked against the shared reaction template; attacks without a transition
mark are flagged (their recovery must end at our pattern's end, not the montage's). With --inventory the card puts
the weapon's or mob's medians among all of them. Every number is decoded from montage data (seconds at rate 1).
"""
import argparse
import json
import os
import statistics as st
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import anim_inventory as inv  # noqa: E402

# Shared reaction template over all weapons, 7 Dec 2026 (Docs/Art/REFERENCE_ANIMATION_RULES.md, rule 3): most weapons
# match it; the exceptions are shorter. A card says 'differs' for those, which needs its montage named in a report.
TEMPLATE = {'Block_Weak': (0.45, 1.0), 'Block_Mid': (0.901, 1.11), 'Block_Heavy': (1.304, 1.15),
            'Deflect': (1.0, 1.0), 'Deflected': (1.267, 1.0)}
GUARD_READY = 0.15

MARKS = [('Event.Item.ImpactGuard.Ready', 'guard ready'), ('Event.Item.Attach.Socket.Equipment', 'to hand'),
         ('Event.Item.Attach.Socket.Sheath', 'to sheath'), ('Event.Attack.FireProjectile', 'projectile'),
         ('Event.Spell.Fire', 'spell'), ('Event.Special.Reload', 'reload'), ('Event.Movement.Homing', 'homing'),
         ('Event.Movement.Dash', 'dash'), ('Event.Attack.SetNextAttack', 'next')]


def f(x, d=3):
    return '-' if x is None else ('%.' + str(d) + 'f') % x


def card(recs, folder, invrecs=None):
    M = sorted((r for r in recs if r['kind'] == 'montage'), key=lambda r: r['name'])
    S = [r for r in recs if r['kind'] == 'seq']
    o = ['# Timing card: %s' % folder, '',
         'Source: FModel export `%s`, %d montages, %d sequences with JSON. Decoded montage seconds at rate 1. '
         'A blend of "-" is the engine default (not stored in the asset); input P/S are the primary and secondary '
         '(guard) input enables.' % (folder, len(M), len(S)), '',
         '| Montage | length | slots | segments (clip time x rate) | blend in/out | windows | wind-up | active | transition | combo close | input P/S | stuck | marks |',
         '|---|---|---|---|---|---|---|---|---|---|---|---|---|']
    flags = []
    for r in M:
        ws = inv.windows(r)
        ph = inv.phases(r)
        segs = [s for s in r['segs'] if not r['slots'] or s['slot'] == r['slots'][0]]
        segtxt = '; '.join('%s..%s x%g' % (f(s['a0'], 2), f(s['a1'], 2), s['rate']) for s in segs) if len(segs) > 1 or (
            segs and segs[0]['rate'] != 1) else ('1 seg' if segs else '-')
        marks = []
        for tag, label in MARKS:
            ts = inv.tag_times(r, tag, prefix=label == 'next')
            if ts:
                marks.append('%s %s' % (label, ','.join(f(t, 2) for t in ts[:3])))
        trails = [n for n in r['notifies'] if n['cls'] == 'AnimNotifyState_Trail' and n['dur'] > 0]
        if trails:
            marks.append('trail %s..%s' % (f(trails[0]['t'], 2), f(trails[0]['t'] + trails[0]['dur'], 2)))
        secs = [s['name'] for s in r['secs'] if s['name'] != 'Default']
        if secs:
            marks.append('sections ' + '/'.join(secs))
        o.append('| %s | %s | %s | %s | %s/%s | %s | %s | %s | %s | %s | %s/%s | %s | %s |' % (
            r['name'], f(r['len'], 3), '+'.join(r['slots']), segtxt, f(r['blendIn'], 2), f(r['blendOut'], 2),
            ', '.join('%s..%s' % (f(a), f(b)) for a, b, _ in ws) or '-',
            f(ph['wind']) if ph else '-', f(ph['active']) if ph else '-', f(ph['tr']) if ph else f(inv.first_time(r, 'Event.Attack.Transition')),
            f(inv.first_time(r, 'Event.Attack.ComboWindow.Close')),
            f(inv.first_time(r, 'Event.Input.PrimaryAttack.Enable'), 2), f(inv.first_time(r, 'Event.Input.SecondaryAttack.Enable'), 2),
            f(ph['stuck']) if ph else '-', '; '.join(marks)))
        if ph and ph['tr'] is None:
            flags.append('- `%s` has no transition mark: end its recovery at our pattern\'s end and keep the rest of the clip '
                         'as the way back to ready (rules, item 2).' % r['name'])
        if r['area'] == 'weapon':
            act = inv.action_of(r)
            if act in TEMPLATE:
                ln, rate = TEMPLATE[act]
                rates = sorted({round(s['rate'], 3) for s in segs}) or [1.0]
                same = abs(r['len'] - ln) < 0.01 and all(abs(x - rate) < 0.01 for x in rates)
                flags.append('- `%s`: %s the shared template (%.3f s at x%g; here %.3f s at %s).' % (
                    r['name'], 'matches' if same else '**differs from**', ln, rate, r['len'], ','.join('x%g' % x for x in rates)))
            if act == 'Guard':
                gr = inv.first_time(r, 'Event.Item.ImpactGuard.Ready')
                flags.append('- `%s`: guard ready at %s s (template %.2f).' % (r['name'], f(gr), GUARD_READY))
    if flags:
        o += ['', '## Checks'] + flags
    if S:
        add = [r['name'] for r in S if r['additive']]
        rm = [r['name'] for r in S if r['rootmotion']]
        o += ['', '## Sequences', '- additive: %s' % (', '.join(add) or 'none'), '- root motion: %s' % (', '.join(rm) or 'none')]
    if invrecs:
        mine = [inv.phases(r) for r in M]
        mine = [p for p in mine if p]
        area = M[0]['area'] if M else 'weapon'
        allp = [inv.phases(r) for r in invrecs if r['kind'] == 'montage' and r['area'] == area]
        allp = [p for p in allp if p]
        if mine and allp:
            def where(key):
                xs = sorted(p[key] for p in allp)
                m = st.median(p[key] for p in mine)
                rank = sum(1 for x in xs if x <= m) / len(xs)
                return '%s %.3f (all %s: p10 %.3f, median %.3f, p90 %.3f; this sits at %d%%)' % (
                    key, m, area, inv._q(xs, .1), inv._q(xs, .5), inv._q(xs, .9), round(100 * rank))
            o += ['', '## Among all %s attacks' % area, '- ' + where('wind'), '- ' + where('active')]
    return '\n'.join(o) + '\n'


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('root')
    ap.add_argument('folder')
    ap.add_argument('--inventory')
    ap.add_argument('--out')
    a = ap.parse_args()
    recs = inv.scan_dir(a.root, a.folder)
    if not recs:
        print('no montage or sequence JSON under', os.path.join(a.root, a.folder))
        return 1
    invrecs = json.load(open(a.inventory, encoding='utf-8'))['records'] if a.inventory else None
    text = card(recs, a.folder.replace('\\', '/'), invrecs)
    if a.out:
        os.makedirs(os.path.dirname(os.path.abspath(a.out)), exist_ok=True)
        open(a.out, 'w', encoding='utf-8').write(text)
        print('wrote', a.out)
    else:
        sys.stdout.reconfigure(encoding='utf-8')
        print(text)
    return 0


if __name__ == '__main__':
    sys.exit(main())
