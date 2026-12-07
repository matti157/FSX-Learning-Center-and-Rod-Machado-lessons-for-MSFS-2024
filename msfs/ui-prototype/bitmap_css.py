"""Gradients for the command center (src/RodMachado.Instructor/wwwroot/app.css) read from the uires bitmaps of
FSX, FS2004 and FS2002: for a control drawn in frames one under the other (btnstd, tab, cbxarrow, lstheader...), the
column in the middle of each frame, magenta (transparent) dropped, written as a CSS linear-gradient with the first and
last pixels as the border colours. Coherent GT (the MSFS panel) has no border-image, so the bitmaps become gradients.

    python bitmap_css.py <uires folder> <bitmap> <frames> [x]
"""
import sys
from PIL import Image

def frames(path, n, x=None):
    im = Image.open(path).convert("RGB")
    h = im.height // n
    out = []
    for i in range(n):
        f = im.crop((0, i * h, im.width, (i + 1) * h))
        cx = f.width // 2 if x is None else x
        col = [f.getpixel((cx, y)) for y in range(h)]
        col = [c for c in col if c != (255, 0, 255)]
        out.append(col)
    return out

def css(col):
    hexes = ["#%02x%02x%02x" % c for c in col]
    inner = hexes[1:-1]
    stops, last = [], None
    for i, c in enumerate(inner):
        if c == last:
            continue
        stops.append(f"{c} {round(100 * i / max(1, len(inner) - 1))}%")
        last = c
    return f"border {hexes[0]} / {hexes[-1]}: linear-gradient(to bottom, {', '.join(stops)})"

if __name__ == "__main__":
    folder, name, n = sys.argv[1], sys.argv[2], int(sys.argv[3])
    x = int(sys.argv[4]) if len(sys.argv) > 4 else None
    for i, col in enumerate(frames(f"{folder}/{name}.bmp", n, x)):
        print(f"{name} {i + 1}: {css(col)}")
