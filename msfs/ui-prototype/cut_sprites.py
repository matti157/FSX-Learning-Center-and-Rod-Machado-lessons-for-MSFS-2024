"""Pictures of the command center themes (src/RodMachado.Instructor/wwwroot/img), cut from the uires bitmaps of the
user's own discs (FSX DVD 1, FS2004 and FS2002 CD 1) and from the setup's pictures. Magenta is transparent.

    python cut_sprites.py <uires FSX> <uires FS2004> <uires FS2002> <setup wwwroot/img> <out folder>
"""
import sys, os, shutil
from PIL import Image

def frames(path, n):
    im = Image.open(path).convert("RGBA")
    h = im.height // n
    px = im.load()
    for y in range(im.height):
        for x in range(im.width):
            if px[x, y][:3] == (255, 0, 255):
                px[x, y] = (0, 0, 0, 0)
    return [im.crop((0, i * h, im.width, (i + 1) * h)) for i in range(n)]

def tile(columns, out):
    """A tile from columns of colours (left to right, each a list top to bottom)."""
    im = Image.new("RGB", (len(columns), len(columns[0])))
    for x, col in enumerate(columns):
        for y, c in enumerate(col):
            im.putpixel((x, y), tuple(int(c[i:i + 2], 16) for i in (1, 3, 5)))
    im.save(out)

if __name__ == "__main__":
    fsx, fs2004, fs2002, setup, out = sys.argv[1:6]
    os.makedirs(out, exist_ok=True)
    for theme, folder in (("fsx", fsx), ("fs2004", fs2004), ("fs2002", fs2002)):
        for name, n in (("cbxarrow", 3), ("sldthumb", 3)):
            for i, f in enumerate(frames(os.path.join(folder, name + ".bmp"), n)):
                f.save(os.path.join(out, f"{theme}_{name}_{i + 1}.png"))
    # the filled part of the sliders: FSX Flight Analysis (orange and grey columns, from the author's screenshot),
    # FS2004 Settings - Display (beige columns, from the author's screenshot), the stripes of the FS2004 pages (dlgstd)
    tile([["#bd7300"] * 7, ["#d6d6d6", "#dedede", "#dedede", "#e7e7e7", "#efefef", "#efefef", "#e7e7e7"]], os.path.join(out, "fsx_sldfill.png"))
    tile([["#c4c1bc", "#c4c1b2", "#c3bdad", "#c8c2b6", "#c5beb8"], ["#ebe8e1", "#eae7d8", "#efe9d9", "#ebe5d9", "#f1eae4"]], os.path.join(out, "fs2004_sldfill.png"))
    tile([["#bdcdde", "#eef6ee"]], os.path.join(out, "fs2004_stripes.png"))
    for name in ("logo_fsx.png", "logo_fs2004.png", "logo_fs2002.png", "bg_fs2002.jpg", "chart_fs2004.png"):
        shutil.copy(os.path.join(setup, name), os.path.join(out, name))
