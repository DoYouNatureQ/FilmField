from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance
import math
import os
import random

S = 2
BASE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(BASE)
FONT_DIR = os.path.join(ROOT, "Resources", "Fonts")

SEGOE = r"C:\Windows\Fonts\segoeui.ttf"
SEGOE_BOLD = r"C:\Windows\Fonts\segoeuib.ttf"
ARIAL_NB = r"C:\Windows\Fonts\ARIALNB.TTF"
CN = os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Medium.ttf")
CN_BOLD = os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Bold.ttf")
SHOT_MOVIES = os.path.join(BASE, "screenshots", "movies.jpg")

THEMES = {
    "aurora": dict(glow=(72, 176, 255), glow2=(126, 92, 242), accent=(120, 210, 255), text=(236, 246, 255)),
    "ember": dict(glow=(255, 154, 72), glow2=(232, 72, 92), accent=(255, 196, 128), text=(255, 244, 234)),
    "nebula": dict(glow=(236, 88, 196), glow2=(96, 116, 255), accent=(255, 156, 220), text=(252, 238, 255)),
}


def s(v):
    return v * S


def font(path, size):
    return ImageFont.truetype(path, s(size))


def vgrad(size, top, bottom):
    m = Image.linear_gradient("L").resize(size)
    return Image.composite(Image.new("RGB", size, bottom), Image.new("RGB", size, top), m)


def glow_layer(img, box, color, alpha, blur):
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(lay).ellipse(box, fill=tuple(color) + (alpha,))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(blur))))


def spaced(d, xy, content, fnt, color, tracking=4, anchor="lm"):
    widths = [d.textlength(c, font=fnt) for c in content]
    total = sum(widths) + tracking * (len(content) - 1)
    x, y = xy
    if anchor == "mm":
        x -= total / 2
    for c, w in zip(content, widths):
        d.text((x, y), c, font=fnt, fill=color, anchor="lm")
        x += w + tracking


def backdrop(img, theme, light_box):
    W, H = img.size
    img.paste(vgrad((W, H), (16, 16, 22), (5, 5, 8)).convert("RGBA"), (0, 0))
    x0, y0, x1, y1 = light_box
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    w, h = x1 - x0, y1 - y0
    glow_layer(img, (cx - w * 0.68, cy - h * 0.80, cx + w * 0.68, cy + h * 0.80), theme["glow"], 180, 130)
    glow_layer(img, (cx - w * 0.48, cy - h * 0.56, cx + w * 0.48, cy + h * 0.56), theme["glow2"], 150, 120)
    glow_layer(img, (cx - w * 0.32, cy - h * 0.38, cx + w * 0.32, cy + h * 0.38), theme["glow"], 130, 90)
    rays = Image.new("RGBA", img.size, (0, 0, 0, 0))
    dr = ImageDraw.Draw(rays)
    for i in range(16):
        ang = i * math.pi / 8
        r0 = w * 0.30
        r1 = w * (0.92 + (i % 3) * 0.16)
        px0, py0 = cx + math.cos(ang) * r0, cy + math.sin(ang) * r0 * 0.62
        px1, py1 = cx + math.cos(ang) * r1, cy + math.sin(ang) * r1 * 0.62
        dr.line((px0, py0, px1, py1), fill=tuple(theme["glow"]) + (14,), width=s(26))
    img.alpha_composite(rays.filter(ImageFilter.GaussianBlur(s(34))))
    n = Image.effect_noise(img.size, 20)
    grain = Image.new("RGBA", img.size, (255, 255, 255, 0))
    grain.putalpha(n.point(lambda v: int(v * 0.04)))
    img.alpha_composite(grain)


def poster(w, h, colors, label, seed):
    rnd = random.Random(seed)
    a, b, c, d = colors
    img = vgrad((w, h), a, b).convert("RGBA")
    lay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    dr = ImageDraw.Draw(lay)
    kind = seed % 5
    if kind == 0:
        dr.ellipse((w * 0.14, h * 0.12, w * 0.90, h * 0.74), fill=c + (205,))
        dr.polygon([(0, h * 0.66), (w, h * 0.42), (w, h), (0, h)], fill=d + (180,))
    elif kind == 1:
        cx, cy = w * 0.5, h * 0.40
        for i in range(4):
            r = w * (0.13 + i * 0.11)
            dr.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (170 - i * 24,), width=s(4))
        dr.ellipse((cx - w * 0.08, cy - w * 0.08, cx + w * 0.08, cy + w * 0.08), fill=c + (235,))
    elif kind == 2:
        dr.ellipse((w * 0.52, h * 0.12, w * 0.86, h * 0.44), fill=c + (225,))
        dr.polygon([(0, h * 0.88), (w * 0.42, h * 0.36), (w, h * 0.88)], fill=d + (215,))
        dr.polygon([(0, h * 0.96), (w * 0.55, h * 0.54), (w, h * 0.96)], fill=b + (240,))
    elif kind == 3:
        dr.ellipse((-w * 0.12, h * 0.24, w * 0.80, h * 1.06), fill=c + (170,))
        dr.ellipse((w * 0.40, -h * 0.08, w * 1.20, h * 0.68), fill=d + (155,))
        dr.line((0, h * 0.72, w, h * 0.38), fill=(255, 255, 255, 80), width=s(3))
    else:
        for i in range(3):
            y = h * (0.32 + i * 0.17)
            dr.line([(0, y), (w * 0.25, y - h * 0.10), (w * 0.50, y), (w * 0.75, y + h * 0.09), (w, y)],
                    fill=c + (205 - i * 42,), width=s(8), joint="curve")
        dr.ellipse((w * 0.62, h * 0.10, w * 0.88, h * 0.36), fill=d + (210,))
    for _ in range(6):
        x = rnd.randint(int(w * 0.08), int(w * 0.92))
        y = rnd.randint(int(h * 0.05), int(h * 0.34))
        r = rnd.randint(2, 5)
        dr.ellipse((x - r, y - r, x + r, y + r), fill=(255, 255, 255, 125))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(2))))
    dr = ImageDraw.Draw(img)
    dr.rectangle((0, h - s(48), w, h), fill=(6, 6, 10, 130))
    dr.text((s(14), h - s(40)), label, font=font(SEGOE_BOLD, 12), fill=(255, 255, 255, 240), anchor="la")
    return img


PALETTES = [
    ((28, 52, 96), (8, 18, 40), (242, 190, 128), (18, 32, 62)),
    ((104, 26, 44), (28, 8, 16), (240, 142, 96), (62, 14, 26)),
    ((18, 76, 82), (6, 26, 30), (130, 220, 200), (10, 42, 46)),
    ((76, 40, 108), (22, 10, 36), (212, 156, 240), (44, 20, 66)),
    ((112, 78, 26), (34, 22, 8), (248, 212, 128), (66, 42, 14)),
    ((24, 54, 104), (8, 20, 42), (132, 184, 244), (14, 32, 62)),
    ((96, 20, 32), (26, 6, 10), (236, 118, 100), (58, 12, 18)),
    ((16, 76, 60), (4, 28, 22), (152, 228, 168), (8, 44, 34)),
]
LABELS = ["NOCTURNE", "AFTERGLOW", "TIDELINE", "VIOLET", "GOLDEN", "BLUE HOUR", "SCARLET", "GREEN ROOM"]


def app_window(img, box, theme):
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    r = s(20)
    glow_layer(img, (x0 - s(30), y0 - s(30), x1 + s(30), y1 + s(30)), theme["glow"], 78, 46)
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(lay).rounded_rectangle((x0 + s(8), y0 + s(26), x1 + s(8), y1 + s(26)), radius=r, fill=(0, 0, 0, 150))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(44))))

    src = Image.open(SHOT_MOVIES).convert("RGB")
    src = src.crop((48, 128, src.width, src.height - 60))
    scale = max(w / src.width, h / src.height)
    nw, nh = int(src.width * scale), int(src.height * scale)
    src = src.resize((nw, nh), Image.LANCZOS)
    left = (nw - w) // 2
    top = (nh - h) // 2
    shot = src.crop((left, top, left + w, top + h))

    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, w - 1, h - 1), radius=r, fill=255)
    window_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    window_layer.paste(shot, (0, 0), mask)
    img.alpha_composite(window_layer, (x0, y0))
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((x0, y0, x1, y1), radius=r, outline=tuple(theme["accent"]) + (150,), width=s(3))
    d.rounded_rectangle((x0 + s(4), y0 + s(4), x1 - s(4), y1 - s(4)), radius=r - s(4), outline=(255, 255, 255, 38), width=s(2))
    img.alpha_composite(lay)


def particles(img, theme, box, count=48):
    rnd = random.Random(9)
    x0, y0, x1, y1 = box
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    for _ in range(count):
        x = rnd.randint(x0, x1)
        y = rnd.randint(y0, y1)
        r = rnd.choice((2, 3, 3, 4, 5))
        a = rnd.randint(60, 170)
        d.ellipse((x - r, y - r, x + r, y + r), fill=tuple(theme["accent"]) + (a,))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(3))))


def render(name, theme):
    W, H = 1440, 1440
    img = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    cx = s(W / 2)
    wx0, wy0, wx1, wy1 = s(40), s(140), s(1400), s(900)
    backdrop(img, theme, (wx0, wy0, wx1, wy1))
    app_window(img, (wx0, wy0, wx1, wy1), theme)
    particles(img, theme, (s(80), s(80), s(1360), s(980)))

    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)

    word = "FilmField"
    wf = font(ARIAL_NB, 158)
    shadow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((cx, s(1038)), word, font=wf, fill=(0, 0, 0, 140), anchor="mm")
    img.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(s(12))))
    d.text((cx, s(1032)), word, font=wf, fill=tuple(theme["text"]) + (255,), anchor="mm")
    d.text((cx, s(1150)), "你的私人影院。", font=font(CN, 39), fill=tuple(theme["text"]) + (200,), anchor="mm")
    d.line((cx - s(62), s(1238), cx + s(62), s(1238)), fill=tuple(theme["accent"]) + (180,), width=s(3))
    spaced(d, (cx, s(1300)), "海报墙  ·  全格式字幕  ·  观看统计", font(CN, 25),
           tuple(theme["text"]) + (165,), s(3), "mm")
    d.text((cx, s(1390)), "Windows 10 / 11   ·   开源免费", font=font(CN, 25),
           fill=tuple(theme["text"]) + (150,), anchor="mm")

    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.text((cx, s(1032)), word, font=wf, fill=tuple(theme["glow"]) + (70,), anchor="mm")
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(s(16))))
    img.alpha_composite(ui)

    out = os.path.join(BASE, "FilmField-Spotlight-%s.png" % name)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(out, "PNG")
    print("saved:", out)


for key, val in THEMES.items():
    render(key, val)
