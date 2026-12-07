r"""
spb2xml: reads a compiled MSFS mission / property file (.spb) back into XML, for study (23/11/2026).

Usage:  python spb2xml.py <Propdefs folder> <file.spb> [<out.xml>]
        Propdefs folder: <MSFS 2024>\Content\Propdefs (the definitions installed with the simulator).

Format (worked out on our own RML_Bridge.spb, whose source XML we have):
  - u16 0xEBAC, i32 version (20 = MSFS, 16 = older), header ints, the count of definitions used;
  - the definitions: GUID (16 bytes, the id of a SetDef / PropertyDef in the Propdefs) + i32;
  - a tree: i32 definition index + 1 (0 = end); a SetDef has an i32 byte size and its children, a PropertyDef its value
    by type (TEXT = i32 length + bytes, ENUM = i32 index of the EnumVal, BOOL = i32, GUID, FLOAT, LLA, PBH ...);
  - in version 20 every TEXT byte is XOR-ed with a key that depends on its position: k[0..4] = 42 7 43 49 50,
    k[i] = (k[i-1] + k[i-5]) mod 251, repeating every 250 bytes. Found from the strings of RML_Bridge.spb: every
    string ends with a 0, so its last byte is the key at that position.
Nothing of the files read is stored in the project.
"""
import re, struct, uuid, glob, os, sys
from xml.sax.saxutils import escape

def _key():
    k = [42, 7, 43, 49, 50]
    while len(k) < 250:
        k.append((k[-1] + k[-5]) % 251)
    return k

KEY = _key()

def decode_text(raw):
    b = bytes(raw[i] ^ KEY[i % 250] for i in range(len(raw) - 1))
    try:
        return b.decode('utf-8')
    except UnicodeDecodeError:
        return b.decode('cp1252')


def attrs(s):
    return {k: v for k, v in re.findall(r'(\w+)\s*=\s*"([^"]*)"', s)}

class Defs:
    def __init__(self, root):
        self.by_id = {}
        for f in glob.glob(os.path.join(root, '**', '*.xml'), recursive=True):
            s = open(f, encoding='utf-8', errors='replace').read()
            s = re.sub(r'<!--.*?-->', '', s, flags=re.S)
            s = re.sub(r'<cpptext.*?</cpptext>', '', s, flags=re.S)
            m = re.search(r'<SymbolDef\b([^>]*)>', s)
            if not m: continue
            sym = attrs(m.group(1)).get('name', '?')
            for m in re.finditer(r'<(SetDef|PropertyDef)\b([^>]*?)(/>|>(.*?)</\1>)', s, re.S):
                kind, a, body = m.group(1), attrs(m.group(2)), m.group(4) or ''
                gid = a.get('id') or a.get('ID')
                if not gid: continue
                d = {'kind': kind, 'name': a.get('name', '?'), 'sym': sym, 'type': (a.get('type') or '').upper(),
                     'attr': a.get('xml_io', '').lower() == 'attribute'}
                if kind == 'PropertyDef':
                    d['enum'] = [attrs(e).get('xml_name') or attrs(e).get('name') for e in re.findall(r'<EnumVal\b([^>]*)/?>', body)]
                self.by_id.setdefault(uuid.UUID(gid.strip('{}')), d)

class Reader:
    def __init__(self, data, defs, decode):
        self.b, self.p, self.defs, self.decode = data, 0, defs, decode
    def u16(self): v = struct.unpack_from('<H', self.b, self.p)[0]; self.p += 2; return v
    def i32(self): v = struct.unpack_from('<i', self.b, self.p)[0]; self.p += 4; return v
    def u32(self): v = struct.unpack_from('<I', self.b, self.p)[0]; self.p += 4; return v
    def f32(self): v = struct.unpack_from('<f', self.b, self.p)[0]; self.p += 4; return v
    def f64(self): v = struct.unpack_from('<d', self.b, self.p)[0]; self.p += 8; return v
    def raw(self, n): v = self.b[self.p:self.p + n]; self.p += n; return v
    def guid(self): return uuid.UUID(bytes_le=self.raw(16))

    def read(self):
        assert self.u16() == 0xEBAC, 'not an SPB'
        ver = self.i32()
        n, k = (12, 6) if ver == 20 else (10, 4)
        self.encoded = ver == 20
        count = 0
        for i in range(1, n):
            v = self.i32()
            if i == k: count = v
        self.tags = []
        for _ in range(count - 1):
            g = self.guid(); self.i32()
            d = self.defs.by_id.get(g)
            if d is None: raise Exception(f'unknown definition {g}')
            self.tags.append(d)
        out = []
        self.node(None, out, 0)
        return '\n'.join(out)

    def node(self, ctx, out, depth):
        idx = self.i32() - 1
        if idx == -1: return None
        d = self.tags[idx]
        if d['kind'] == 'SetDef':
            size = self.i32(); end = self.p + size
            if ctx is None or d['sym'] != ctx: name, ctx = d['sym'] + '.' + d['name'], d['sym']
            else: name = d['name']
            attrs_, kids = [], []
            while self.p < end:
                r = self.node(ctx, kids, depth + 1)
                if isinstance(r, tuple): attrs_.append(r)
            pad = '    ' * depth
            a = ''.join(f' {k}="{escape(v)}"' for k, v in attrs_)
            if kids: out.append(f'{pad}<{name}{a}>'); out.extend(kids); out.append(f'{pad}</{name}>')
            else: out.append(f'{pad}<{name}{a} />')
            return None
        val = self.value(d)
        if d['attr']: return (d['name'], val)
        name = d['name'] if d['sym'] == ctx else d['sym'] + '.' + d['name']
        out.append('    ' * depth + f'<{name}>{escape(val)}</{name}>')
        return None

    def value(self, d):
        t = d['type']
        if t in ('TEXT', 'MLTEXT'):
            n = self.i32()
            if n <= 0: return ''
            raw = self.raw(n)
            return self.decode(raw) if self.encoded else raw[:-1].decode('utf-8', 'replace')
        if t == 'ENUM':
            i = self.i32(); e = d.get('enum') or []
            return e[i] if 0 <= i < len(e) else f'#{i}'
        if t == 'BOOL': return 'True' if self.i32() == 1 else 'False'
        if t == 'LONG': return str(self.i32())
        if t == 'ULONG': return str(self.u32())
        if t == 'FLOAT': return f'{self.f32():.3f}'
        if t == 'DOUBLE': return f'{self.f64():.3f}'
        if t == 'GUID': return '{' + str(self.guid()).upper() + '}'
        if t in ('PBH', 'PBH32'):
            v = [self.u32() / 4294967296 * 360 for _ in range(3)]; self.i32(); return ','.join(f'{x:.3f}' for x in v)
        if t == 'LLA':
            lat, lon = struct.unpack_from('<qq', self.b, self.p); self.p += 16; alt = self.u32(); alt2 = self.i32()
            return f'LLA({lat},{lon},{alt},{alt2})'
        if t in ('FLOAT2', 'FLOAT4'):
            return ','.join(f'{self.f32():.3f}' for _ in range(2 if t == 'FLOAT2' else 4))
        if t in ('LONG2', 'LONG4'): return ','.join(str(self.i32()) for _ in range(2 if t == 'LONG2' else 4))
        if t == 'BYTE4': return ','.join(str(x) for x in self.raw(4))
        if t == 'FILETIME': return ''
        if t == 'BEZIERCURVE':
            n = self.i32(); return self.raw(n)[:-1].decode('utf-8', 'replace') if n > 0 else ''
        if t in ('INPUTFLOAT', 'INPUTVARIANT'): g = self.guid(); return f'{{{str(g).upper()}}}, {self.f32():.3f}'
        if t == 'INPUTFLOAT2': g = self.guid(); return f'{{{str(g).upper()}}}, {self.f32():.3f},{self.f32():.3f}'
        if t == 'INPUTFLOAT3': g = self.guid(); return f'{{{str(g).upper()}}}, ' + ','.join(f'{self.f32():.3f}' for _ in range(3))
        if t == 'INPUTULONG': g = self.guid(); return f'{{{str(g).upper()}}}, {self.u32()}'
        if t == 'INPUTCOLOR': g = self.guid(); return f'{{{str(g).upper()}}}, ' + ', '.join(f'{x/255:.3f}' for x in self.raw(4))
        if t == 'OUTPUTVALUE': return '{' + str(self.guid()).upper() + '}'
        raise Exception(f'unknown type {t} ({d["name"]}) at {self.p}')

if __name__ == '__main__':
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    xml = Reader(open(sys.argv[2], 'rb').read(), Defs(sys.argv[1]), decode_text).read()
    if len(sys.argv) > 3:
        open(sys.argv[3], 'w', encoding='utf-8').write(xml)
    else:
        print(xml)
