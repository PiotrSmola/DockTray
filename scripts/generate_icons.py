"""Rysuje ikony aplikacji i traya z makiety (docs/design/ikona-i-menu.png). Wymaga Pillow.

Uruchom po zmianie wyglądu: python3 scripts/generate_icons.py
"""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
OVERSAMPLE = 16

# Sześcian z makiety w układzie 24 x 24.
OUTLINE = [(12, 3), (20, 7.5), (20, 16.5), (12, 21), (4, 16.5), (4, 7.5)]
EDGES = [[(4, 7.5), (12, 12), (20, 7.5)], [(12, 12), (12, 21)]]

THEMES = {
    "dark": {"cube": "#FFFFFF", "off": 0.42, "running": "#6CCB5F", "partial": "#FCE100", "problem": "#FF99A4"},
    "light": {"cube": "#1A1A1A", "off": 0.38, "running": "#0F7B0F", "partial": "#9D5D00", "problem": "#C42B1C"},
}


def draw_cube(size, box, color, stroke, alpha=1.0):
    """Sześcian na przezroczystym tle. box = lewy górny róg i skala układu 24 x 24 w pikselach."""
    n = size * OVERSAMPLE
    mask = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(mask)
    ox, oy, scale = (v * OVERSAMPLE for v in box)
    width = stroke * OVERSAMPLE

    def polyline(points):
        pts = [(ox + x * scale, oy + y * scale) for x, y in points]
        d.line(pts, fill=255, width=round(width))
        for x, y in pts:
            r = width / 2
            d.ellipse((x - r, y - r, x + r, y + r), fill=255)

    polyline(OUTLINE + OUTLINE[:1])
    for edge in EDGES:
        polyline(edge)
    return mask, color, alpha


def compose(size, mask, color, alpha):
    image = Image.new("RGBA", mask.size, color)
    image.putalpha(mask.point(lambda v: round(v * alpha)))
    return image


def tray_icon(size, theme, status):
    colors = THEMES[theme]
    # Sześcian zajmuje niemal cały kwadrat, bo przy 16 px liczy się każdy piksel.
    scale = size / 20
    stroke = max(1.15, size / 14)
    mask, color, _ = draw_cube(size, (-2 * scale, -2 * scale, scale), colors["cube"], stroke)

    if status in ("running", "partial", "problem"):
        n = size * OVERSAMPLE
        diameter = max(6, size * 0.4) * OVERSAMPLE
        ring = max(1, size * 0.075) * OVERSAMPLE
        dot = (n - diameter, n - diameter, n - 1, n - 1)
        # Przerwa wokół kropki jest przezroczysta, więc pasuje do paska w każdym kolorze.
        ImageDraw.Draw(mask).ellipse((dot[0] - ring, dot[1] - ring, dot[2] + ring, dot[3] + ring), fill=0)
        image = compose(size, mask, color, 1.0)
        ImageDraw.Draw(image).ellipse(dot, fill=colors[status])
    else:
        image = compose(size, mask, color, colors["off"] if status == "off" else 1.0)

    return image.resize((size, size), Image.Resampling.LANCZOS)


def mac_icon(size, status):
    """Ikona szablonowa paska menu macOS: system sam dobiera kolor, więc stan pokazuje kształt, a nie barwa."""
    mask, _, _ = draw_cube(size, (0.02 * size, 0.0, size / 24 * 0.96), "#000000", size / 15)
    if status in ("running", "partial", "problem"):
        n = size * OVERSAMPLE
        d = ImageDraw.Draw(mask)
        r = n * 0.17
        cx, cy = n - r, n - r - n * 0.04
        gap = n * 0.06
        d.ellipse((cx - r - gap, cy - r - gap, cx + r + gap, cy + r + gap), fill=0)
        if status == "problem":
            # Wykrzyknik.
            w = r * 0.42
            d.rounded_rectangle((cx - w, cy - r, cx + w, cy + r * 0.25), radius=w, fill=255)
            d.ellipse((cx - w * 1.1, cy + r - w * 2.2, cx + w * 1.1, cy + r), fill=255)
        else:
            d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
            if status == "partial":
                hole = r * 0.5
                d.ellipse((cx - hole, cy - hole, cx + hole, cy + hole), fill=0)
    return compose(size, mask, "#000000", 0.42 if status == "off" else 1.0).resize((size, size), Image.Resampling.LANCZOS)


def app_icon(size, padding=0.0):
    n = size * OVERSAMPLE if size <= 64 else size * 4
    factor = n / size
    image = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    inset = padding * n
    ImageDraw.Draw(image).rounded_rectangle((inset, inset, n - inset - 1, n - inset - 1), radius=(n - 2 * inset) * 0.22, fill="#1F2A36")
    side = n - 2 * inset
    scale = side * 0.78 / 24
    offset = inset + (side - 24 * scale) / 2
    d = ImageDraw.Draw(image)
    width = max(1.3 * factor, scale * 1.7)
    for line in [OUTLINE + OUTLINE[:1], *EDGES]:
        pts = [(offset + x * scale, offset + y * scale) for x, y in line]
        d.line(pts, fill="#4CC2FF", width=round(width))
        for x, y in pts:
            d.ellipse((x - width / 2, y - width / 2, x + width / 2, y + width / 2), fill="#4CC2FF")
    return image.resize((size, size), Image.Resampling.LANCZOS)


def save_ico(path, images):
    path.parent.mkdir(parents=True, exist_ok=True)
    images[-1].save(path, format="ICO", sizes=[i.size for i in images], append_images=images[:-1], bitmap_format="png")


def main():
    windows = ROOT / "src/DockTray.App/Assets"
    for theme in THEMES:
        for status in ("off", "idle", "running", "partial", "problem"):
            save_ico(windows / f"Tray/{status}-{theme}.ico", [tray_icon(s, theme, status) for s in (16, 20, 24, 32, 40, 48)])
    desktop = ROOT / "src/DockTray.Desktop/Assets"
    (desktop / "Tray").mkdir(parents=True, exist_ok=True)
    for status in ("off", "idle", "running", "partial", "problem"):
        for theme in THEMES:
            tray_icon(64, theme, status).save(desktop / f"Tray/{status}-{theme}.png")
        mac_icon(44, status).save(desktop / f"Tray/{status}-mac.png")
    app_icon(256).save(desktop / "DockTray.png")

    packaging = ROOT / "packaging"
    packaging.mkdir(exist_ok=True)
    # Ikony macOS mają margines wokół kształtu.
    app_icon(1024, padding=0.09).save(packaging / "DockTray.icns", sizes=[(s, s) for s in (16, 32, 64, 128, 256, 512, 1024)])

    save_ico(windows / "DockTray.ico", [app_icon(s) for s in (16, 20, 24, 32, 48, 64, 128, 256)])


if __name__ == "__main__":
    main()
