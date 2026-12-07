"""Reads VOR/ILS, NDB and marker records from FSX navdata BGL files (NVX*.bgl).

Developer tool for the navaid scenery: FSX had 2006 navdata, MSFS 2024 has current data where some
navaids used by the lessons no longer exist. Prints the records near a position.
Usage: python fsx_navdata.py <FSX folder> [lat lon radius_km]
"""
import glob, math, os, struct, sys

def lon(v): return v * 360.0 / (3 * 0x10000000) - 180.0
def lat(v): return 90.0 - v * 180.0 / (2 * 0x10000000)

def ident(v, shift=5):
    v >>= shift
    out = ""
    while v > 0:
        c = v % 38
        v //= 38
        out = (" " if c == 0 else str(c - 2) if c < 12 else chr(ord("A") + c - 12)) + out
    return out.strip()

def records(path):
    d = open(path, "rb").read()
    count = struct.unpack_from("<I", d, 0x14)[0]
    for s in range(count):
        stype, _flag, nsub, off, _size = struct.unpack_from("<5I", d, 0x38 + 20 * s)
        if stype not in (0x13, 0x17, 0x18):
            continue
        for k in range(nsub):
            _sid, nrec, roff, rsize = struct.unpack_from("<4I", d, off + 16 * k)
            p, end = roff, roff + rsize
            while p + 6 <= end:
                rid, rlen = struct.unpack_from("<HI", d, p)
                if rlen < 6:
                    break
                yield rid, d[p:p + rlen]
                p += rlen

def parse(fsx):
    for f in sorted(glob.glob(os.path.join(fsx, "Scenery", "*", "scenery", "[NA][VP]X*.bgl"))):
        for rid, r in records(f):
            if rid == 0x13:  # VOR / ILS
                typ, flags = r[6], r[7]
                lo, la, alt, freq = struct.unpack_from("<IIiI", r, 8)
                rng, magvar, icao, reg = struct.unpack_from("<ffII", r, 24)
                rec = {"kind": "ILS" if typ == 4 else "VOR", "type": typ, "flags": flags, "lat": lat(la), "lon": lon(lo),
                       "alt_m": alt / 1000, "freq": freq / 1e6, "range_m": rng, "magvar": magvar,
                       "ident": ident(icao), "region": ident(reg & 0x7FF, 0), "airport": ident(reg >> 11, 0), "file": os.path.basename(f)}
                # sub-records: 0x14 localizer, 0x15 glide slope, 0x16 DME, 0x19 name
                q = 40
                while q + 6 <= len(r):
                    sid, slen = struct.unpack_from("<HI", r, q)
                    if slen < 6: break
                    sub = r[q:q + slen]
                    if sid == 0x14:
                        rec["loc_runway"] = sub[6]; rec["loc_designator"] = sub[7]
                        rec["loc_heading"], rec["loc_width"] = struct.unpack_from("<ff", sub, 8)
                    elif sid == 0x15:
                        glo, gla, galt, grng, gpitch = struct.unpack_from("<IIiff", sub, 8)  # id 2, size 4, unknown 2
                        rec.update(gs_lat=lat(gla), gs_lon=lon(glo), gs_alt_m=galt / 1000, gs_pitch=gpitch)
                    elif sid == 0x16:
                        dlo, dla, dalt, drng = struct.unpack_from("<IIif", sub, 8)
                        rec.update(dme_lat=lat(dla), dme_lon=lon(dlo), dme_alt_m=dalt / 1000)
                    elif sid == 0x19:
                        rec["name"] = sub[6:].split(b"\0")[0].decode("latin-1")
                    q += slen
                yield rec
            elif rid == 0x17:  # NDB
                typ = struct.unpack_from("<H", r, 6)[0]
                freq, lo, la, alt, rng, magvar, icao, reg = struct.unpack_from("<IIIiffII", r, 8)
                rec = {"kind": "NDB", "type": typ, "freq": freq / 1000, "lat": lat(la), "lon": lon(lo), "alt_m": alt / 1000,
                       "range_m": rng, "magvar": magvar, "ident": ident(icao), "region": ident(reg & 0x7FF, 0),
                       "airport": ident(reg >> 11, 0), "file": os.path.basename(f)}
                if len(r) > 40:
                    sid, slen = struct.unpack_from("<HI", r, 40)
                    if sid == 0x19: rec["name"] = r[46:40 + slen].split(b"\0")[0].decode("latin-1")
                yield rec
            elif rid == 0x18:  # marker
                # 28 bytes (decoded on FSX APX files): 0x06 heading (byte, x360/256), 0x07 type (byte: 0 inner,
                # 1 middle, 2 outer, 3 back course), 0x08 lon, 0x0C lat, 0x10 altitude (mm), 0x14 ident, 0x18 region
                if len(r) < 28: continue
                lo, la, alt, icao, reg = struct.unpack_from("<IIiII", r, 8)
                yield {"kind": "MKR", "type": r[7], "heading": r[6] * 360 / 256, "lat": lat(la), "lon": lon(lo), "alt_m": alt / 1000,
                       "ident": ident(icao), "region": ident(reg & 0x7FF, 0), "file": os.path.basename(f)}

def km(a, b, c, d):
    p = math.pi / 180
    h = math.sin((c - a) * p / 2) ** 2 + math.cos(a * p) * math.cos(c * p) * math.sin((d - b) * p / 2) ** 2
    return 12742 * math.asin(math.sqrt(h))

if __name__ == "__main__":
    fsx = sys.argv[1]
    la0, lo0, rad = (float(x) for x in sys.argv[2:5]) if len(sys.argv) >= 5 else (47.5, -122.5, 120)
    for r in parse(fsx):
        if km(la0, lo0, r["lat"], r["lon"]) <= rad:
            extra = {k: v for k, v in r.items() if k not in ("kind", "ident", "freq", "lat", "lon", "file")}
            print(f'{r["kind"]:4} {r["ident"]:5} {r.get("freq", 0):8.2f} {r["lat"]:9.5f} {r["lon"]:11.5f} {r["file"]} {extra}')
