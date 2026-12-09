"""Membuat ikon aplikasi McpPilotUI (ICO multi-ukuran + PNG).

Pemakaian: python tools/make_icon.py
Ikon digambar dengan Pillow pada kanvas besar lalu diperkecil agar halus.
Motif: tumpukan server dengan lampu status dan panah sinyal (MCP + tunnel).
"""
import os

from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets")
S = 1024  # ukuran kanvas kerja

BG = (40, 44, 52, 255)        # #282c34
SURFACE = (33, 37, 43, 255)   # #21252b
BORDER = (62, 68, 81, 255)    # #3e4451
ACCENT = (97, 175, 239, 255)  # #61afef
GREEN = (152, 195, 121, 255)  # #98c379


def draw() -> Image.Image:
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # Latar rounded square dengan bingkai
    d.rounded_rectangle((24, 24, S - 24, S - 24), radius=220, fill=BORDER)
    d.rounded_rectangle((48, 48, S - 48, S - 48), radius=200, fill=BG)
    # Tiga unit server
    for i, y in enumerate((180, 420, 660)):
        d.rounded_rectangle((190, y, 834, y + 180), radius=36, fill=SURFACE)
        d.rounded_rectangle((190, y, 834, y + 180), radius=36, outline=BORDER, width=6)
        # Lampu status: dua hijau menyala, satu aksen
        color = ACCENT if i == 1 else GREEN
        d.ellipse((240, y + 70, 310, y + 140), fill=color)
        # Slot garis (kesan rak server)
        d.rounded_rectangle((350, y + 72, 760, y + 108), radius=18, fill=BORDER)
    # Panah sinyal naik di kanan atas
    d.line((700, 330, 880, 150), fill=ACCENT, width=44)
    d.polygon([(880, 150), (790, 150), (880, 240)], fill=ACCENT)
    return img


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    big = draw()
    big.resize((256, 256), Image.LANCZOS).save(os.path.join(OUT, "app-icon.png"))
    sizes = [16, 24, 32, 48, 64, 128, 256]
    frames = [big.resize((s, s), Image.LANCZOS) for s in sizes]
    frames[-1].save(os.path.join(OUT, "app-icon.ico"), format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    print("Ikon dibuat.")


if __name__ == "__main__":
    main()
