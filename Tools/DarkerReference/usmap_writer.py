"""Write a .usmap mappings file from a reflect_db.py schema, so an asset viewer (FModel/CUE4Parse)
can read the game's unversioned packages without running or injecting anything into the game.

usage: python usmap_writer.py <schema.json> <out.usmap>

Format: usmap version 0 (Initial), uncompressed: names, enums (value = position), structs. Classes and
structs share the struct table; each lists only its own properties, indexed by property slot (static
arrays take ArrayDim slots), and names its parent.

Limits: version 0 has no explicit enum values. Gaps below 255 are filled with placeholder names so a
value still selects its own name; enums with a value of 255 or more are written in order, so their
names may be wrong (bytes read are still correct). Utf8Str/AnsiStr properties are written as Str.
"""
import json
import struct
import sys

TYPE = {
    'Byte': 0, 'Bool': 1, 'Int': 2, 'Float': 3, 'Object': 4, 'Class': 4, 'Name': 5, 'Delegate': 6,
    'Double': 7, 'Array': 8, 'Struct': 9, 'Str': 10, 'Text': 11, 'Interface': 12, 'MulticastDelegate': 13,
    'WeakObject': 14, 'LazyObject': 15, 'SoftObject': 17, 'SoftClass': 17, 'UInt64': 18, 'UInt32': 19,
    'UInt16': 20, 'Int64': 21, 'Int16': 22, 'Int8': 23, 'Map': 24, 'Set': 25, 'Enum': 26, 'FieldPath': 27,
    'Optional': 28, 'Utf8Str': 10, 'AnsiStr': 10,
}


class Names:
    def __init__(self):
        self.index, self.list = {}, []

    def __call__(self, s):
        if s is None:
            return -1
        if s not in self.index:
            if len(s.encode('utf-8')) > 255:
                raise ValueError('name longer than 255 bytes: ' + s[:40])
            self.index[s] = len(self.list)
            self.list.append(s)
        return self.index[s]


def write_type(out, p, names, stats):
    t = p['t']
    if t not in TYPE:
        raise ValueError('unknown property type %r in %r' % (t, p.get('n')))
    enum = p.get('e')
    if t == 'Byte' and enum:
        out += struct.pack('<B', TYPE['Enum'])
        out += struct.pack('<B', TYPE['Byte'])
        out += struct.pack('<i', names(enum))
        return
    if t == 'Enum':
        out += struct.pack('<B', TYPE['Enum'])
        under = p.get('u') or 'Byte'
        out += struct.pack('<B', TYPE[under])
        out += struct.pack('<i', names(enum))
        return
    if t in ('Utf8Str', 'AnsiStr'):
        stats['str_as_str'] += 1
    out += struct.pack('<B', TYPE[t])
    if t == 'Struct':
        out += struct.pack('<i', names(p.get('s')))
    elif t in ('Array', 'Set', 'Optional'):
        write_type(out, p['i'], names, stats)
    elif t == 'Map':
        write_type(out, p['k'], names, stats)
        write_type(out, p['v'], names, stats)


def build(schema):
    names = Names()
    stats = {'enum_gap_filled': 0, 'enum_out_of_range': 0, 'str_as_str': 0, 'name_clash': []}
    body = bytearray()

    enums = bytearray()
    for name, values in schema['enums'].items():
        pairs = sorted((int(k), v) for k, v in values.items())
        top = pairs[-1][0] if pairs else -1
        if pairs and 0 <= pairs[0][0] and top < 255:  # a version-0 enum holds at most 255 entries
            by_value = dict(pairs)
            entries = [by_value.get(i, '%s__Gap%d' % (name, i)) for i in range(top + 1)]
            if len(entries) != len(pairs):
                stats['enum_gap_filled'] += 1
        else:
            entries = [v for _, v in pairs]
            stats['enum_out_of_range'] += 1
        if len(entries) > 255:
            raise ValueError('enum %s has %d entries' % (name, len(entries)))
        enums += struct.pack('<iB', names(name), len(entries))
        for e in entries:
            enums += struct.pack('<i', names(e))

    seen = {}
    structs = bytearray()
    count = 0
    for section in ('classes', 'structs'):
        for name, c in schema[section].items():
            if name in seen:
                stats['name_clash'].append(name)
                continue
            seen[name] = section
            props = c.get('props', [])
            slots = sum(p.get('d', 1) for p in props)
            if slots > 0xFFFF or len(props) > 0xFFFF:
                raise ValueError('too many properties in ' + name)
            structs += struct.pack('<iiHH', names(name), names(c.get('super')), slots, len(props))
            slot = 0
            for p in props:
                dim = p.get('d', 1)
                structs += struct.pack('<HBi', slot, dim, names(p['n']))
                write_type(structs, p, names, stats)
                slot += dim
            count += 1

    for s in names.list:
        b = s.encode('utf-8')
        body += struct.pack('<B', len(b)) + b
    body = struct.pack('<I', len(names.list)) + body
    body += struct.pack('<I', len(schema['enums'])) + enums
    body += struct.pack('<I', count) + structs

    head = struct.pack('<HBBII', 0x30C4, 0, 0, len(body), len(body))
    stats.update(names=len(names.list), enums=len(schema['enums']), structs=count)
    return head + bytes(body), stats


def main():
    with open(sys.argv[1], encoding='utf-8') as f:
        schema = json.load(f)
    data, stats = build(schema)
    with open(sys.argv[2], 'wb') as f:
        f.write(data)
    clash = stats.pop('name_clash')
    print('%d bytes -> %s' % (len(data), sys.argv[2]))
    print(stats, 'name clashes (class kept):', len(clash), clash[:10])


if __name__ == '__main__':
    main()
