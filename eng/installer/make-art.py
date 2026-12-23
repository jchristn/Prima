#!/usr/bin/env python3
"""Make the installer artwork in assets/installer from the brand kit in assets/brand.

Run it after the brand kit changes: python3 eng/installer/make-art.py (needs Pillow: pip install pillow).
It writes the Windows wizard bitmaps, the macOS installer backgrounds, the Linux menu icons and copies the
app icons, so no one edits a dozen image files by hand.
"""
import os
import shutil
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BRAND = os.path.join(ROOT, "assets", "brand")
OUT = os.path.join(ROOT, "assets", "installer")
PURPLE = (45, 4, 84)
DEEP = (24, 2, 46)
IDENTIFIER = "ai.latticetech.prima"


def fit(image, width, height):
    """Scale an image to fit inside width x height, keeping its shape."""
    scale = min(width / image.width, height / image.height)
    return image.resize((max(1, round(image.width * scale)), max(1, round(image.height * scale))), Image.LANCZOS)


def gradient(width, height):
    """A vertical gradient from Prima Purple to a deeper purple."""
    image = Image.new("RGB", (width, height))
    for y in range(height):
        t = y / max(1, height - 1)
        color = tuple(round(PURPLE[i] + (DEEP[i] - PURPLE[i]) * t) for i in range(3))
        image.paste(color, (0, y, width, y + 1))
    return image


def wizard(width, height):
    """The tall image on the first and last pages of the Windows installer."""
    image = gradient(width, height)
    logo = Image.open(os.path.join(BRAND, "Logo", "Prima-Logo-Light-Grey.png")).convert("RGBA")
    logo = fit(logo, width * 0.56, height * 0.4)
    image.paste(logo, ((width - logo.width) // 2, round(height * 0.3 - logo.height / 2)), logo)
    image.save(os.path.join(OUT, "wizard-%dx%d.bmp" % (width, height)))


def wizard_small(width, height):
    """The small image in the corner of the other Windows installer pages."""
    image = Image.new("RGB", (width, height), (255, 255, 255))
    icon = Image.open(os.path.join(BRAND, "App-Icons", "Purple", "png", "1024.png")).convert("RGBA")
    icon = fit(icon, width * 0.9, height * 0.9)
    image.paste(icon, ((width - icon.width) // 2, (height - icon.height) // 2), icon)
    image.save(os.path.join(OUT, "wizard-small-%dx%d.bmp" % (width, height)))


def pkg_background(name, logo_file):
    """The macOS Installer background: the logo in the bottom left, transparent elsewhere."""
    image = Image.new("RGBA", (620, 418), (0, 0, 0, 0))
    logo = Image.open(os.path.join(BRAND, "Horizontal", logo_file)).convert("RGBA")
    logo = fit(logo, 140, 46)
    image.paste(logo, (24, 418 - 24 - logo.height), logo)
    image.save(os.path.join(OUT, name))


def main():
    os.makedirs(OUT, exist_ok=True)
    for width, height in ((164, 314), (246, 459), (328, 604)):
        wizard(width, height)
    for width, height in ((55, 58), (83, 80), (110, 106)):
        wizard_small(width, height)
    pkg_background("pkg-background.png", "Prima-Horizontal-Purple.png")
    pkg_background("pkg-background-dark.png", "Prima-Horizontal-Light-Grey.png")

    shutil.copyfile(os.path.join(BRAND, "App-Icons", "Purple", "Prima-Purple.ico"), os.path.join(OUT, "icon.ico"))
    shutil.copyfile(os.path.join(BRAND, "App-Icons", "Purple", "Prima-Purple.icns"), os.path.join(OUT, "icon.icns"))
    for size in (48, 64, 128, 256, 512):
        folder = os.path.join(OUT, "hicolor", "%dx%d" % (size, size), "apps")
        os.makedirs(folder, exist_ok=True)
        shutil.copyfile(os.path.join(BRAND, "App-Icons", "Purple", "png", "%d.png" % size), os.path.join(folder, IDENTIFIER + ".png"))


if __name__ == "__main__":
    main()
