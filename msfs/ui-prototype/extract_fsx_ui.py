"""Extracts the FSX UI bitmaps used by the UI prototype into fsx-assets/ (not committed: they come from
the user's FSX). Magenta (#FF00FF, also #F800F8 in the 16-bit files) becomes transparent.
Usage: python extract_fsx_ui.py <FSX folder>
"""
import pathlib, sys
from PIL import Image

NAMES = ["dlgstd", "abttitlebanner", "btnstd", "btnclose", "tab", "btnFLYNOW", "dlgmissionlistitem"]

def keyed(path):
    im = Image.open(path).convert("RGBA")
    px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, _ = px[x, y]
            if r >= 0xF0 and b >= 0xF0 and g <= 0x10:
                px[x, y] = (0, 0, 0, 0)
    return im

def main(fsx):
    out = pathlib.Path(__file__).parent / "fsx-assets"
    out.mkdir(exist_ok=True)
    for name in NAMES:
        keyed(pathlib.Path(fsx) / "uires" / f"{name}.bmp").save(out / f"{name}.png")
    keyed(pathlib.Path(fsx) / "uires" / "dlgstd.bmp").crop((0, 0, 212, 66)).save(out / "logo.png")
    print(f"{len(NAMES) + 1} images in {out}")

if __name__ == "__main__":
    main(sys.argv[1])
