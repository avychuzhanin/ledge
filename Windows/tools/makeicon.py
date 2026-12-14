#!/usr/bin/env python3
"""Иконка Ledge для Windows: тот же знак, что и на macOS (Packaging/makeicon.swift).

    python3 tools/makeicon.py Ledge/Assets/Ledge.ico

Нужен Pillow (pip install pillow).
"""
import math
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]


def arc(cx, cy, r, a0, a1, steps=24):
    """Дуга в координатах «y вниз», углы в градусах по часовой от оси x."""
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / steps)),
             cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / steps))) for i in range(steps + 1)]


def ledge(x, y, w, h):
    """Силуэт полки с губой; ось y смотрит вниз."""
    bw, lip = w * 0.64, h * 0.24
    r = min(w, h) * 0.11
    lr = r * 0.7
    pts = [(x, y)]
    pts += arc(x + bw - r, y + r, r, -90, 0)
    pts += arc(x + bw + lr, y + h - lip - lr, lr, 180, 90)
    pts += arc(x + w - lr, y + h - lip + lr, lr, -90, 0)
    pts += arc(x + w - lr, y + h - lr, lr, 0, 90)
    pts.append((x, y + h))
    return pts


def vgradient(size, top, bottom):
    g = Image.new("RGBA", (1, 256))
    for i in range(256):
        t = i / 255
        g.putpixel((0, i), tuple(round(top[k] + (bottom[k] - top[k]) * t) for k in range(4)))
    return g.resize(size, Image.BILINEAR)


def render(side):
    k = 4 if side < 128 else 2
    s = side * k
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))

    # тёмная плашка со скруглением
    plate = Image.new("L", (s, s), 0)
    ImageDraw.Draw(plate).rounded_rectangle([0, 0, s - 1, s - 1], radius=s * 0.2237, fill=255)
    bg = vgradient((s, s), (37, 33, 30, 255), (14, 12, 11, 255))
    # свет сверху-справа
    light = Image.new("RGBA", (s, s), (255, 255, 255, 0))
    lm = Image.new("L", (s, s), 0)
    ld = ImageDraw.Draw(lm)
    for i in range(s):
        a = max(0.0, 1 - i / (s * 0.9)) * 28
        ld.line([(s - i * 0.6, 0), (s, i)], fill=int(a), width=2)
    light.putalpha(lm.filter(ImageFilter.GaussianBlur(s * 0.04)))
    bg = Image.alpha_composite(bg, light)
    img.paste(bg, (0, 0), plate)

    # знак
    mx, my, mw, mh = s * 0.215, s * 0.255, s * 0.57, s * 0.49
    pts = ledge(mx, my, mw, mh)
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).polygon(pts, fill=255)

    shadow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    sm = mask.filter(ImageFilter.GaussianBlur(s * 0.03)).point(lambda v: int(v * 0.5))
    off = round(s * 0.012)
    shadow.putalpha(ImageChops.offset(sm, off, off))
    img = Image.alpha_composite(img, Image.composite(shadow, Image.new("RGBA", (s, s)), plate))

    cream = vgradient((s, s), (242, 239, 234, 255), (216, 210, 201, 255))
    img.paste(cream, (0, 0), mask)

    # сигнальная риска на губе
    bx = mx + mw * 0.665
    by = my + mh - mh * 0.093 - max(1, s * 0.021)
    bar = [bx, by, bx + mw * 0.235, by + max(k, s * 0.021)]
    ImageDraw.Draw(img).rounded_rectangle(bar, radius=s * 0.011, fill=(212, 96, 54, 255))

    return img.resize((side, side), Image.LANCZOS)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else "Ledge.ico"
    frames = [render(n) for n in SIZES]
    frames[-1].save(out, format="ICO", sizes=[(n, n) for n in SIZES], append_images=frames[:-1])
    if len(sys.argv) > 2:
        render(512).save(sys.argv[2])
    print("icon ready:", out)


if __name__ == "__main__":
    main()
