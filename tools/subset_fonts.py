"""Membuat font subset IoskeleyMono untuk McpPilotUI.

Pemakaian: python tools/subset_fonts.py <folder-sumber-ttf-penuh>
Contoh: python tools/subset_fonts.py D:\\Fonts\\IoskeleyMono\\IoskeleyMono\\Normal\\Unhinted
Hasil ditulis ke Assets/Fonts (Regular, Medium, SemiBold, Bold saja).
Hanya 4 weight yang dibutuhkan UI; varian lain (NerdFont, NL, Term,
Italic, zip, WOFF2) sengaja tidak ikut supaya exe tetap kecil.
"""
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTFont

# Rentang karakter yang dipertahankan: Latin, Latin Extended, Yunani, Cyrillic, tanda baca umum
UNICODES = (
    list(range(0x0020, 0x007F))
    + list(range(0x00A0, 0x0250))
    + list(range(0x0370, 0x0400))
    + list(range(0x0400, 0x0460))
    + list(range(0x2010, 0x2028))
    + [0x20AC, 0x2122, 0x2190, 0x2191, 0x2192, 0x2193]
)

WEIGHTS = ["Regular", "Medium", "SemiBold", "Bold"]


def main() -> None:
    if len(sys.argv) < 2:
        print("Berikan folder sumber font sebagai argumen pertama.")
        sys.exit(1)
    src_dir = sys.argv[1]
    out_dir = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "Fonts")
    os.makedirs(out_dir, exist_ok=True)
    for w in WEIGHTS:
        src = os.path.join(src_dir, f"IoskeleyMono-{w}.ttf")
        dst = os.path.join(out_dir, f"IoskeleyMono-{w}.ttf")
        opts = subset.Options()
        opts.layout_features = ["kern", "liga", "calt"]
        opts.name_IDs = [1, 2, 3, 4, 6, 16, 17]
        opts.notdef_outline = True
        opts.hinting = False
        opts.drop_tables += ["DSIG"]
        font = TTFont(src)
        sub = subset.Subsetter(opts)
        sub.populate(unicodes=UNICODES)
        sub.subset(font)
        font.save(dst)
        print(f"{w}: {os.path.getsize(dst) / 1024:.0f} KB")


if __name__ == "__main__":
    main()
