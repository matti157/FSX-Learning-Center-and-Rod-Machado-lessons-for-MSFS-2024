"""Builds compat-spec.json: what every Rod Machado lesson expects to find in the world and in the sim.

Usage: python generate_spec.py <FSX folder> [<extra Lessons folder> ...]

  <FSX folder>            FSX root: lessons\\{student,priv,instr,comm,atp,Solo}
  <extra Lessons folder>  optional: only the levels FSX lacks are taken from it (none used: the project
                          ports the FSX lessons only; the FS2004 intro is not part of it, 19/11/2026)

For every lesson (ported or not yet ported):
  - start position, heading, altitude, on ground, aircraft (FLT)
  - radio frequencies: FLT [Avionics.0] NAV/ADF/COM, and every frequency the script sets, compares
    or expects (VOR/ILS, NDB, COM)
  - runway polygons written in the scripts (nPoint[i,LAT/LON] groups of 4)
  - named points (kXxxLat/kXxxLon constants) and literal positions used with DistanceTo/BearingTo
  - latitude/longitude boundaries (a lat/lon value compared with a literal)
  - whether the lesson reads the marker beacons
  - the object members the script uses (Type.Member), to check them against the sim and the engine
The compatibility probe of the instructor (command "compat") checks them against MSFS 2024.
Only numbers, positions and identifiers: no FSX text or media.
"""
import json, os, re, sys

PORTED = ("student", "priv", "instr")
LEVELS = ("student", "priv", "instr", "comm", "atp", "solo")
fsx = sys.argv[1]
extra = sys.argv[2:]
here = os.path.dirname(os.path.abspath(__file__))

def read(path):
    return open(path, "rb").read().replace(b"\0", b"").decode("latin-1")

def code(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return "\n".join(line.split("//")[0] for line in text.splitlines())

def angle(value):
    """FSX FLT angle: N047\xb0 29' 45.9283" (the degree sign may come out as any character)."""
    v = value.strip()
    m = re.match(r"([NSEW])(\d+)\D+?(\d+)'\s*([\d.]+)", v)          # N047* 29' 45.9283"
    if m:
        deg = int(m.group(2)) + int(m.group(3)) / 60 + float(m.group(4)) / 3600
    else:
        m = re.match(r"([NSEW])(\d+)\D+?([\d.]+)'", v)                # N047* 29.84'
        if not m:
            raise ValueError(f"unexpected FLT angle {value!r}")
        deg = int(m.group(2)) + float(m.group(3)) / 60
    return -deg if m.group(1) in "SW" else deg

def number(value):
    """Leading number of an FSX value ("121.039781 '99", "+000534.00")."""
    return float(re.match(r"\s*([-+]?[\d.]+)", value).group(1))

def ini(text):
    sections, cur = {}, None
    for line in text.splitlines():
        line = line.strip()
        if line.startswith("[") and line.endswith("]"):
            cur = sections.setdefault(line[1:-1].lower(), {})
        elif "=" in line and cur is not None:
            k, v = line.split("=", 1)
            cur.setdefault(k.strip().lower(), v.strip())
    return sections

def kind(freq, obj_type=""):
    t = obj_type.lower()
    if "adf" in t or 190 <= freq <= 1750:
        return "NDB"
    if "com" in t or 118.0 <= freq < 137.0:
        return "COM"
    tenth = int(round(freq * 100)) // 10 % 10   # 108.10-111.95 with an odd tenth is a localizer
    return "ILS" if 108.0 <= freq < 112.0 and tenth % 2 == 1 else "VOR"

SCALARS = {"number", "string", "boolean", "integer", "real", "char", "const", "return", "endcase", "endif", "endfor", "endwhile", "else", "module", "function", "var", "static"}

def declarations(src):
    """name -> type for ABL object declarations: "Cockpit cpOffice;", "EngineController[4] ecEngines;"."""
    decl = {}
    for m in re.finditer(r"(?im)^\s*(?:static\s+)?([A-Za-z]\w*)(?:\[[^\]]*\])?\s+(\w+)\s*;", src):
        if m.group(1).lower() not in SCALARS:
            decl[m.group(2).lower()] = m.group(1)
    return decl

def library_declarations():
    decl = {}
    for root, _, names in os.walk(os.path.join(fsx, "script")):
        for n in names:
            if n.lower().endswith(".abl"):
                decl.update(declarations(code(read(os.path.join(root, n)))))
    return decl

LIB_DECL = library_declarations()
NUM = r"(-?\d+(?:\.\d+)?)"

def script_facts(src):
    decl = dict(LIB_DECL)
    decl.update(declarations(src))
    def typ(name):
        return decl.get(name.lower(), name)
    consts = {m.group(1).lower(): float(m.group(2)) for m in re.finditer(r"\b(\w+)\s*=\s*" + NUM + r"\s*;", src)}
    radios = []
    def radio(obj, value, source):
        if not re.fullmatch(NUM, value):
            if value.lower() not in consts:
                return
            source += f" {value}"
            value = str(consts[value.lower()])
        f = float(value)
        if f <= 0:
            return
        radios.append({"freq": round(f, 2), "kind": kind(f, typ(obj)), "source": source})
    for m in re.finditer(r"\b(\w+)\.(Frequency|StandbyFrequency)\s*=(?!=)\s*(-?[\d.]+|[A-Za-z]\w*)", src, re.I):
        radio(m.group(1), m.group(3), "script (sets)" if m.group(2).lower() == "frequency" else "script (sets standby)")
    for m in re.finditer(r"\b(\w+)\.(Frequency|StandbyFrequency)\s*(?:==|<>|<=|>=)\s*(-?[\d.]+|[A-Za-z]\w*)", src, re.I):
        radio(m.group(1), m.group(3), "script (expected tuning)")
    for m in re.finditer(r"Diff\s*\(\s*(\w+)\.(?:Standby)?Frequency\s*,\s*(-?[\d.]+|[A-Za-z]\w*)", src, re.I):
        radio(m.group(1), m.group(2), "script (expected tuning)")

    # runway polygons; case-insensitive: Private 5 and Instrument 1 (KPAE) write "nPoint[3,Lon]"
    polygons, poly = [], {}
    for idx, axis, val in re.findall(r"nPoint\[(\d)\s*,\s*(LAT|LON)\]\s*=\s*(-?[\d.]+)", src, re.I):
        poly.setdefault(int(idx), {})[axis.upper()] = float(val)
        if len(poly) == 4 and all(len(p) == 2 for p in poly.values()):
            pg = [[poly[i]["LAT"], poly[i]["LON"]] for i in range(4)]
            if pg not in polygons:
                polygons.append(pg)
            poly = {}

    # named points: kXxxLat / kXxxLon constants with the same prefix
    consts = {m.group(1): float(m.group(2)) for m in re.finditer(r"\b(\w+)\s*=\s*" + NUM + r"\s*;", src)}
    points = []
    for name, lat in consts.items():
        m = re.fullmatch(r"(\w*?)_?lat(\w*)", name, re.I)
        if not m:
            continue
        lon_name = next((n for n in consts if re.fullmatch(re.escape(m.group(1)) + r"_?lon" + re.escape(m.group(2)), n, re.I)), None)
        if lon_name and -90 <= lat <= 90 and abs(lat) > 1:
            points.append({"name": m.group(1) + m.group(2), "lat": lat, "lon": consts[lon_name], "source": "constants"})
    for m in re.finditer(r"\.(DistanceTo|BearingTo)\s*\(\s*" + NUM + r"\s*,\s*" + NUM + r"\s*\)", src, re.I):
        p = {"name": f"{m.group(1)} literal", "lat": float(m.group(2)), "lon": float(m.group(3)), "source": "script"}
        if not any(abs(q["lat"] - p["lat"]) < 1e-6 and abs(q["lon"] - p["lon"]) < 1e-6 for q in points):
            points.append(p)

    # boundaries: a latitude/longitude value compared with a literal
    boundaries = []
    for m in re.finditer(r"\b([\w.]*(?:lat|lon)\w*)\s*(<=|>=|<|>)\s*" + NUM, src, re.I):
        var, op, val = m.group(1), m.group(2), float(m.group(3))
        axis = "lat" if re.search(r"lat", var, re.I) else "lon"
        if (axis == "lat" and 1 < abs(val) <= 90) or (axis == "lon" and 1 < abs(val) <= 180):
            b = {"axis": axis, "op": op, "value": val, "var": var}
            if b not in boundaries:
                boundaries.append(b)

    # object members used (Type.Member), for the feature check
    members = set()
    for m in re.finditer(r"\b([A-Za-z]\w*)(?:\[[^\]]*\])?\.([A-Za-z]\w*)", src):
        if m.group(1).lower() in ("script", "messages"):
            continue
        if m.group(1).lower() not in decl:
            continue   # not a declared object: a file name or similar
        members.add(f"{typ(m.group(1))}.{m.group(2)}")
    uses_markers = re.search(r"\.Marker\b", src, re.I) is not None
    return radios, polygons, points, boundaries, sorted(members, key=str.lower), uses_markers

def includes_text(src, root):
    """Text of the libraries the script includes (script\\lib\\*.abl), for the members they use."""
    out = []
    for m in re.finditer(r'#include\s+"([^"]+\.abl)"', src, re.I):
        rel = m.group(1).replace("\\", "/")
        path = os.path.join(root, *rel.split("/"))
        if not os.path.exists(path):   # case-insensitive lookup (Windows paths)
            cur = root
            for part in rel.split("/"):
                hit = next((n for n in (os.listdir(cur) if os.path.isdir(cur) else []) if n.lower() == part.lower()), None)
                if hit is None:
                    cur = None
                    break
                cur = os.path.join(cur, hit)
            path = cur
        if path and os.path.exists(path):
            out.append(code(read(path)))
    return "\n".join(out)

def folders():
    """(level, folder, source, root) for every lesson folder: FSX first, extra roots only for missing levels."""
    seen = set()
    roots = [(os.path.join(fsx, "lessons"), "FSX", fsx)] + [(e, "extra:" + os.path.abspath(e), os.path.dirname(os.path.abspath(e))) for e in extra]
    for lessons_root, source, root in roots:
        if not os.path.isdir(lessons_root):
            continue
        for d in sorted(os.listdir(lessons_root)):
            level = d.lower()
            if level in LEVELS and level not in seen and os.path.isdir(os.path.join(lessons_root, d)):
                seen.add(level)
                yield level, os.path.join(lessons_root, d), ("FSX" if source == "FSX" else "FS2004" if "2004" in source else source), root

lessons = []
for level, folder, source, root in folders():
    for flt in sorted(f for f in os.listdir(folder) if f.lower().endswith(".flt")):
        name = flt[:-4]
        ablp = next((os.path.join(folder, f) for f in os.listdir(folder) if f.lower() == name.lower() + ".abl"), None)
        raw = read(os.path.join(folder, flt))
        s = ini(raw)
        sv = s.get("simvars.0", {})
        lat, lon = angle(sv["latitude"]), angle(sv["longitude"])
        av = s.get("avionics.0", {})
        radios = []
        for key in ("nav1active", "nav1standby", "nav2active", "nav2standby", "comm1active", "comm1standby", "comm2active", "comm2standby"):
            if key in av:
                f = round(float(av[key]), 3 if key.startswith("com") else 2)
                radios.append({"freq": f, "kind": "COM" if key.startswith("com") else kind(f), "source": f"FLT {key}"})
        if "adfactive" in av:
            f = round(float(av["adfactive"]), 1)
            radios.append({"freq": f, "kind": "NDB", "source": "FLT adfactive"})
        polygons, points, boundaries, members, markers = [], [], [], [], False
        if ablp:
            src = code(read(ablp))
            r, polygons, points, boundaries, members, markers = script_facts(src)
            radios += r
            lib = includes_text(src, root)
            if lib:
                members = sorted(set(members) | set(script_facts(lib)[4]), key=str.lower)
        uniq = {}
        for r in radios:
            uniq.setdefault((r["freq"], r["kind"]), r)
        aircraft = next(iter(re.findall(r"(?im)^\s*Aircraft\s*=\s*(.+?)\s*$", raw)), "") or s.get("sim.0", {}).get("sim", "")
        lessons.append({
            "id": f"{level}/{name}",
            "level": level,
            "ported": level in PORTED,
            "source": source,
            "script": ablp is not None,
            "aircraft": aircraft,
            "start": {"lat": round(lat, 6), "lon": round(lon, 6), "alt": number(sv.get("altitude", "0")),
                      "onGround": sv.get("simonground", "").lower() == "true",
                      "heading": number(sv.get("heading", "0"))},
            "radios": sorted(uniq.values(), key=lambda r: (r["kind"], r["freq"])),
            "runwayPolygons": polygons,
            "points": points,
            "boundaries": boundaries,
            "usesMarkers": markers,
            "members": members,
        })

out = os.path.join(here, "compat-spec.json")
json.dump({"lessons": lessons}, open(out, "w"), indent=1)
by_level = {}
for l in lessons:
    by_level[l["level"]] = by_level.get(l["level"], 0) + 1
print(f"{out}: {len(lessons)} lessons ({', '.join(f'{k} {v}' for k, v in by_level.items())}), "
      f"{sum(len(l['radios']) for l in lessons)} radios, {sum(len(l['runwayPolygons']) for l in lessons)} runway polygons, "
      f"{sum(len(l['points']) for l in lessons)} points, {sum(len(l['boundaries']) for l in lessons)} boundaries, "
      f"{sum(l['usesMarkers'] for l in lessons)} lessons with markers")
