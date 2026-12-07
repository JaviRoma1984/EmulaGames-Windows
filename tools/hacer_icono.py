"""Dibuja el icono de EmulaGames (el invasor verde sobre fondo negro redondeado) en src/EmulaGames/Assets/emulagames.ico.

Uso: python tools/hacer_icono.py   (necesita Pillow: pip install pillow)
"""
from pathlib import Path

from PIL import Image, ImageDraw

INVADER = [
    "..#.....#..",
    "...#...#...",
    "..#######..",
    ".##.###.##.",
    "###########",
    "#.#######.#",
    "#.#.....#.#",
    "...##.##...",
]
SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]


def draw(size: int) -> Image.Image:
    # Se dibuja 4 veces más grande y se reduce: bordes suaves.
    s = size * 4
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((0, 0, s - 1, s - 1), radius=round(s * 0.26), fill=(10, 10, 10, 255), outline=(40, 40, 40, 255), width=max(1, s // 64))
    sprite_w = s * (0.86 if size <= 24 else 0.80)
    cell = sprite_w / 11
    x0 = (s - sprite_w) / 2
    y0 = (s - cell * len(INVADER)) / 2
    gap = 0 if size <= 32 else max(1.0, cell * 0.06)
    for row, line in enumerate(INVADER):
        for col, ch in enumerate(line):
            if ch != "#":
                continue
            x, y = x0 + col * cell, y0 + row * cell
            d.rectangle((x, y, x + cell, y + cell), fill=(23, 198, 23, 255))
            d.rectangle((x + gap, y + gap, x + cell - gap, y + cell - gap), fill=(10, 247, 10, 255))
    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    out = Path(__file__).resolve().parent.parent / "src" / "EmulaGames" / "Assets" / "emulagames.ico"
    images = [draw(n) for n in SIZES]
    images[-1].save(out, format="ICO", sizes=[(n, n) for n in SIZES], append_images=images[:-1])
    print(f"Icono guardado en {out} ({out.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
