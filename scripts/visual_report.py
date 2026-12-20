"""Build the Windows review packet from captured windows, preserving all originals."""
import argparse
import hashlib
import re
from functools import lru_cache
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont, ImageOps

SCREENS = ("Главная", "Устройства", "Wi-Fi", "Оптимизация", "OpenWrt", "Безопасность", "Настройки")
PALETTES = ("Aura Nexus", "Deep Ocean", "Graphite")
THEMES = ("Светлая", "Тёмная")
BASE = "12c15b0a440d2c7821fb623ca136e8a2bfd20ae4"
REFERENCES = Path(__file__).resolve().parents[1] / "docs/design/references"
INK, MUTED, ACCENT = "#152039", "#495972", "#5142BD"


@lru_cache(None)
def font(size, bold):
    try:
        return ImageFont.truetype("segoeuib.ttf" if bold else "segoeui.ttf", size)
    except OSError:
        return ImageFont.truetype("DejaVuSans-Bold.ttf" if bold else "DejaVuSans.ttf", size)


def label(canvas, x, y, text, size, width, color=INK, bold=False):
    draw = ImageDraw.Draw(canvas)
    while draw.textlength(text, font=font(size, bold)) > width:
        size -= 1
        if size < 12:
            raise ValueError(f"Caption too long: {text}")
    draw.text((x, y), text, anchor="lt", fill=color, font=font(size, bold))


def sheet(index, title, note, height):
    canvas = Image.new("RGB", (1800, height), "#F0F3F8")
    label(canvas, 48, 40, "H1R0 NETWORK    /    WINDOWS", 24, 1200, ACCENT, True)
    label(canvas, 1620, 40, f"{index:02}  /  09", 24, 132, MUTED, True)
    label(canvas, 48, 93, title, 53, 1704, bold=True)
    label(canvas, 48, 172, note, 27, 1704, MUTED)
    label(canvas, 48, height - 60, "Материалы для ручной проверки. Решение о приёмке принимает владелец.", 23, 1704, MUTED)
    return canvas


def panel(canvas, x, y, width, height, image, title, lines):
    ImageDraw.Draw(canvas).rounded_rectangle((x, y, x + width, y + height), 22, "white")
    inner = width - 48
    label(canvas, x + 24, y + 24, title, 30, inner, ACCENT, True)
    for i, line in enumerate(lines):
        label(canvas, x + 24, y + 74 + 33*i, line, 22, inner, INK if i == 0 else MUTED)
    fitted = ImageOps.contain(image, (inner, height - 212), Image.Resampling.LANCZOS)
    canvas.paste(fitted, (x + (width - fitted.width)//2, y + 188))


def screenshot(canvas, box, path, title, screen, palette, theme, monitor, sha):
    with Image.open(path, formats=["PNG"]) as source:
        image = source.convert("RGB")
    panel(canvas, *box, image, title or f"{palette}  /  {theme}", (
        f"{screen}  ·  {path.name}" if title is None else f"{screen}  ·  {palette}  ·  {theme}",
        f"Окно {image.width} × {image.height} px  ·  {monitor}",
        f"SHA  {sha}",
    ))


def reference():
    # Keep a common scale. Cut above the messaging overlay and resume at Tools.
    blocks = []
    for number, top, bottom in ((6199, 192, 1120), (6200, 387, 1217)):
        with Image.open(REFERENCES / f"IMG_{number}.webp") as src:
            if src.size != (710, 1536):
                raise ValueError(f"Review crop coordinates for reference {number}")
            blocks.append(src.crop((36, top, 666, bottom)).convert("RGB"))
    merged = Image.new("RGB", (630, sum(block.height for block in blocks)), "black")
    merged.paste(blocks[0])
    merged.paste(blocks[1], (0, blocks[0].height))
    return merged


def build(folder, sha):
    monitor = (folder / "monitor.txt").read_text(encoding="utf-8-sig").strip()
    if not monitor or len(monitor.splitlines()) != 1:
        raise ValueError("Expected one line with monitor resolution and DPI")
    pages = []

    def save(canvas, name):
        canvas.save(folder / name)
        pages.append(canvas)

    left, right = (48, 240, 836, 1500), (916, 240, 836, 1500)
    canvas = sheet(1, "Главная до и после изменений",
                   "Сравните пропорции окна, ширину навигации и расположение показателей. Масштаб снимков различается.", 1830)
    screenshot(canvas, left, folder / "before.png", "BEFORE", SCREENS[0], PALETTES[0],
               THEMES[0], "Монитор и DPI не записаны", BASE)
    screenshot(canvas, right, folder / "p0-t0-s0.png", "AFTER", SCREENS[0], PALETTES[0],
               THEMES[0], monitor, sha)
    save(canvas, "before-after.png")

    canvas = sheet(2, "Главная и эталон компоновки",
                   "Сверьте шапку, семь иконок, сетку показателей, график и три ряда инструментов. Цвета не зафиксированы.", 1830)
    panel(canvas, *left, reference(), "REFERENCE", (
        "Главная  ·  фрагменты концепта Windows",
        "Верх из IMG_6199, блок инструментов из IMG_6200",
        "Изображения совмещены по заголовку «Инструменты».",
    ))
    screenshot(canvas, right, folder / "p0-t1-s0.png", "ACTUAL", SCREENS[0], PALETTES[0],
               THEMES[1], monitor, sha)
    save(canvas, "reference-actual.png")

    for s, screen in enumerate(SCREENS):
        canvas = sheet(s + 3, screen,
                       "Светлая тема сверху, тёмная снизу. Проверьте читаемость, выравнивание и отсутствие обрезанных строк.", 2670)
        for t, theme in enumerate(THEMES):
            for p, palette in enumerate(PALETTES):
                box = (48 + p*576, 240 + t*1182, 552, 1158)
                path = folder / f"p{p}-t{t}-s{s}.png"
                screenshot(canvas, box, path, None, screen,
                           palette, theme, monitor, sha)
        save(canvas, f"contact-s{s}.png")

    pages[0].save(folder / "visual-report.pdf", save_all=True, append_images=pages[1:],
                  resolution=160, quality=96, subsampling=0, title="H1R0 Network | Windows")
    (folder / "audit.txt").write_text(
        f"Revision {sha}\n{monitor}\n"
        "42 WPF captures. See geometry.txt, structural.json, restart.txt and checks.txt.\n"
        "extra-synthetic-device and extra-synthetic-router use isolated test data. "
        "extra-overload and extra-unavailable exercise injected UI error states.\n"
        "Compare reference-actual.png and before-after.png. Inspect text clipping, gaps, "
        "keyboard focus and palette contrast on contact sheets before signoff.\n"
        "Pending expert acceptance and physical Windows, Safari and OpenWrt tests.\n",
        encoding="utf-8", newline="\n")
    manifest = folder / "manifest.sha256"
    with manifest.open("w", encoding="utf-8", newline="\n") as out:
        for path in sorted(folder.iterdir()):
            if path.is_file() and path != manifest:
                out.write(f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("sha")
    args = parser.parse_args()
    if not re.fullmatch("[0-9a-fA-F]{40}", args.sha):
        parser.error("Expected a full Git SHA")
    build(args.folder, args.sha)
