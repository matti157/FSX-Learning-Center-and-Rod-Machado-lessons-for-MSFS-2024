"""Writes msfs/compat/fsx-navaids.json for the compatibility probe ("compat geo"): the VOR/ILS/NDB/marker records
(fsx_navdata.py) and the airport reference points of the user's FSX, around the lessons (Pacific Northwest). Developer tool: FSX data stays on the developer's PC and in this generated file
(numbers and positions only).
Usage: python dump_fsx_navaids.py <FSX folder> [output.json]
"""
import glob, json, os, struct, sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "navaids"))
import fsx_navdata as nav  # noqa: E402

def near(lat, lon):
    return nav.km(47.0, -121.0, lat, lon) <= 420

def airports(fsx):
    # APX section type 0x03, record 0x3C (FSX airport) / 0x56 (FSX airport, newer): 12 lon, 16 lat, 20 alt (mm),
    # 36 magvar (float, 340 = 20 E), 40 ICAO ident
    for path in sorted(glob.glob(os.path.join(fsx, "Scenery", "*", "scenery", "APX*.bgl"))):
        d = open(path, "rb").read()
        for s in range(struct.unpack_from("<I", d, 0x14)[0]):
            stype, _f, nsub, off, _sz = struct.unpack_from("<5I", d, 0x38 + 20 * s)
            if stype != 0x3:
                continue
            for k in range(nsub):
                _sid, _n, roff, rsize = struct.unpack_from("<4I", d, off + 16 * k)
                p, end = roff, roff + rsize
                while p + 6 <= end:
                    rid, rlen = struct.unpack_from("<HI", d, p)
                    if rlen < 6:
                        break
                    if rid in (0x3C, 0x56):
                        r = d[p:p + rlen]
                        lo, la, alt = struct.unpack_from("<IIi", r, 12)
                        yield {"kind": "APT", "ident": nav.ident(struct.unpack_from("<I", r, 40)[0]), "lat": nav.lat(la),
                               "lon": nav.lon(lo), "alt_m": alt / 1000, "magvar": struct.unpack_from("<f", r, 36)[0]}
                    p += rlen

if __name__ == "__main__":
    fsx = sys.argv[1]
    out_path = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "fsx-navaids.json")
    out = [dict((k, v) for k, v in r.items() if k != "file") for r in nav.parse(fsx) if near(r["lat"], r["lon"])]
    out += [a for a in airports(fsx) if near(a["lat"], a["lon"])]
    json.dump(out, open(out_path, "w"), indent=0)
    print(f"{len(out)} records -> {out_path}")
