from PIL import Image, ImageDraw, ImageFilter, ImageFont
import math
import os
import random

S = 2
BASE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(BASE)
FONT_DIR = os.path.join(ROOT, "Resources", "Fonts")

FONTS = {
    "apple": r"C:\Windows\Fonts\segoeuisl.ttf",
    "apple_bold": r"C:\Windows\Fonts\segoeuib.ttf",
    "ms": r"C:\Windows\Fonts\segoeui.ttf",
    "ms_bold": r"C:\Windows\Fonts\segoeuib.ttf",
    "netflix": r"C:\Windows\Fonts\ARIALNB.TTF",
    "adobe": r"C:\Windows\Fonts\segoeuiz.ttf",
    "cn": os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Medium.ttf"),
    "cn_bold": os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Bold.ttf"),
}


def s(v):
    return v * S


def f(key, size):
    return ImageFont.truetype(FONTS[key], s(size))


def vgrad(size, top, bottom):
    m = Image.linear_gradient("L").resize(size)
    return Image.composite(Image.new("RGB", size, bottom), Image.new("RGB", size, top), m)


def spaced(d, xy, content, font, color, tracking=4, anchor="lm"):
    widths = [d.textlength(c, font=font) for c in content]
    total = sum(widths) + tracking * (len(content) - 1)
    x, y = xy
    if anchor == "mm":
        x -= total / 2
    for c, w in zip(content, widths):
        d.text((x, y), c, font=font, fill=color, anchor="lm")
        x += w + tracking


def grain(img, amount=0.045):
    n = Image.effect_noise(img.size, 18)
    layer = Image.new("RGBA", img.size, (255, 255, 255, 0))
    layer.putalpha(n.point(lambda v: int(v * amount)))
    img.alpha_composite(layer)


def shadow_card(img, box, radius, blur, alpha, offset=(0, 0)):
    x0, y0, x1, y1 = box
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(lay).rounded_rectangle((x0 + offset[0], y0 + offset[1], x1 + offset[0], y1 + offset[1]),
                                          radius=s(radius), fill=(0, 0, 0, alpha))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(blur))))


def tile(w, h, colors, label, seed):
    rnd = random.Random(seed)
    a, b, c, d = colors
    img = vgrad((w, h), a, b).convert("RGBA")
    lay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    dr = ImageDraw.Draw(lay)
    kind = seed % 8
    if kind == 0:
        dr.ellipse((w * 0.16, h * 0.10, w * 0.94, h * 0.74), fill=c + (190,))
        dr.polygon([(0, h * 0.62), (w, h * 0.38), (w, h), (0, h)], fill=d + (170,))
    elif kind == 1:
        cx, cy = w * 0.52, h * 0.40
        for i in range(4):
            r = w * (0.14 + i * 0.11)
            dr.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c + (150 - i * 22,), width=s(4))
        dr.ellipse((cx - w * 0.07, cy - w * 0.07, cx + w * 0.07, cy + w * 0.07), fill=c + (230,))
    elif kind == 2:
        for i in range(4):
            x = w * (0.14 + i * 0.19)
            top = h * (0.14 + (i % 2) * 0.12)
            dr.rounded_rectangle((x, top, x + w * 0.10, h * 0.84), radius=s(8), fill=c + (110 + i * 22,))
        dr.ellipse((w * 0.30, h * 0.12, w * 0.70, h * 0.48), fill=d + (190,))
    elif kind == 3:
        dr.ellipse((w * 0.55, h * 0.14, w * 0.84, h * 0.43), fill=c + (220,))
        dr.polygon([(0, h * 0.86), (w * 0.42, h * 0.34), (w, h * 0.86)], fill=d + (205,))
        dr.polygon([(0, h * 0.94), (w * 0.55, h * 0.52), (w, h * 0.94)], fill=b + (235,))
    elif kind == 4:
        dr.ellipse((w * 0.18, h * 0.14, w * 0.82, h * 0.78), outline=c + (190,), width=s(10))
        dr.line((0, h * 0.52, w, h * 0.52), fill=c + (200,), width=s(6))
        dr.rectangle((w * 0.44, h * 0.24, w * 0.56, h * 0.80), fill=d + (180,))
    elif kind == 5:
        dr.ellipse((-w * 0.18, h * 0.20, w * 0.78, h * 1.10), fill=c + (160,))
        dr.ellipse((w * 0.38, -h * 0.12, w * 1.24, h * 0.72), fill=d + (150,))
        dr.line((0, h * 0.70, w, h * 0.36), fill=(255, 255, 255, 70), width=s(3))
    elif kind == 6:
        for i in range(1, 6):
            x = w * i / 6
            dr.line((x, 0, x, h), fill=c + (55,), width=s(2))
        for i in range(1, 8):
            y = h * i / 9
            dr.line((0, y, w, y), fill=c + (55,), width=s(2))
        dr.ellipse((w * 0.28, h * 0.26, w * 0.72, h * 0.64), fill=c + (215,))
    else:
        for i in range(3):
            y = h * (0.30 + i * 0.17)
            pts = [(0, y), (w * 0.25, y - h * 0.10), (w * 0.50, y), (w * 0.75, y + h * 0.09), (w, y)]
            dr.line(pts, fill=c + (200 - i * 40,), width=s(8), joint="curve")
        dr.ellipse((w * 0.62, h * 0.10, w * 0.86, h * 0.34), fill=d + (200,))
    for _ in range(6):
        x = rnd.randint(int(w * 0.08), int(w * 0.92))
        y = rnd.randint(int(h * 0.05), int(h * 0.36))
        r = rnd.randint(2, 5)
        dr.ellipse((x - r, y - r, x + r, y + r), fill=(255, 255, 255, 120))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(2))))
    dr = ImageDraw.Draw(img)
    dr.rectangle((0, h - s(52), w, h), fill=(8, 8, 10, 115))
    dr.text((s(16), h - s(44)), label, font=f("apple_bold", 13), fill=(255, 255, 255, 235), anchor="la")
    return img


PALETTES = [
    ((28, 46, 86), (10, 18, 38), (242, 186, 122), (18, 28, 54)),
    ((92, 28, 44), (26, 10, 18), (238, 138, 92), (58, 16, 28)),
    ((22, 62, 70), (8, 24, 30), (126, 214, 196), (12, 38, 44)),
    ((70, 40, 96), (22, 12, 34), (206, 150, 228), (40, 20, 60)),
    ((104, 72, 28), (34, 22, 10), (244, 206, 124), (62, 40, 16)),
    ((26, 48, 82), (10, 20, 38), (124, 176, 236), (16, 30, 56)),
    ((88, 22, 32), (28, 8, 12), (232, 112, 96), (54, 12, 18)),
    ((18, 68, 56), (6, 26, 22), (148, 222, 164), (10, 40, 34)),
]

LABELS = ["NOCTURNE", "AFTERGLOW", "TIDELINE", "VIOLET HOUR", "GOLDEN FIELD", "BLUE HOUR", "SCARLET", "GREEN ROOM"]


def poster_grid(cols, rows, tw, th, gap, radius, seed_start=0):
    tiles = []
    for i in range(cols * rows):
        p = PALETTES[(i + seed_start) % len(PALETTES)]
        t = tile(tw, th, p, LABELS[(i + seed_start) % len(LABELS)], i + seed_start + 1)
        mask = Image.new("L", (tw, th), 0)
        ImageDraw.Draw(mask).rounded_rectangle((0, 0, tw - 1, th - 1), radius=s(radius), fill=255)
        layer = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
        layer.paste(t, (0, 0), mask)
        tiles.append(layer)
    return tiles


def render_apple():
    W, H = 1920, 1080
    img = vgrad((W * S, H * S), (250, 250, 252), (234, 234, 238)).convert("RGBA")
    glow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((s(300), s(-260), s(1700), s(760)), fill=(255, 255, 255, 150))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(s(130))))

    card = (s(900), s(170), s(1800), s(930))
    shadow_card(img, card, 30, 46, 54, (0, 26))
    shadow_card(img, card, 30, 110, 28, (0, 48))
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle(card, radius=s(30), fill=(255, 255, 255, 255), outline=(228, 228, 232, 255), width=s(2))
    img.alpha_composite(lay)

    tw, th, gap = s(240), s(330), s(22)
    tiles = poster_grid(3, 2, tw, th, 22, 10)
    x0, y0 = s(936), s(220)
    for i, t in enumerate(tiles):
        col, row = i % 3, i // 3
        shadow_card(img, (x0 + col * (tw + gap), y0 + row * (th + gap),
                          x0 + col * (tw + gap) + tw, y0 + row * (th + gap) + th), 10, 12, 34, (0, 8))
        img.alpha_composite(t, (x0 + col * (tw + gap), y0 + row * (th + gap)))

    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)
    spaced(d, (s(140), s(112)), "FILMFIELD FOR WINDOWS", f("apple", 20), (120, 120, 126, 255), s(5))
    d.text((s(136), s(252)), "FilmField", font=f("apple", 154), fill=(29, 29, 32, 255), anchor="la")
    d.text((s(144), s(474)), "你的私人影院。", font=f("cn", 46), fill=(86, 86, 92, 255), anchor="la")
    d.line((s(146), s(560), s(250), s(560)), fill=(214, 177, 126, 255), width=s(3))
    d.text((s(144), s(600)), "把你的视频收藏，变成一座电影馆。", font=f("cn", 26), fill=(140, 140, 146, 255), anchor="la")
    d.text((s(144), s(950)), "Windows 10 / 11   ·   开源免费", font=f("cn", 22), fill=(150, 150, 156, 255), anchor="la")
    img.alpha_composite(ui)
    grain(img, 0.02)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(os.path.join(BASE, "FilmField-Apple-1920x1080.png"), "PNG")


def render_microsoft():
    W, H = 1920, 1080
    img = vgrad((W * S, H * S), (16, 24, 46), (7, 11, 22)).convert("RGBA")
    for box, color, alpha, blur in [
        ((s(680), s(-160), s(1800), s(720)), (56, 110, 210), 95, 150),
        ((s(1000), s(420), s(2100), s(1240)), (38, 158, 176), 70, 160),
        ((s(-200), s(700), s(800), s(1500)), (118, 74, 188), 60, 170),
    ]:
        lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
        ImageDraw.Draw(lay).ellipse(box, fill=color + (alpha,))
        img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(blur))))
    grain(img, 0.035)

    card = (s(900), s(160), s(1800), s(920))
    shadow_card(img, card, 28, 60, 95, (0, 30))
    crop = img.crop((card[0] - s(40), card[1] - s(40), card[2] + s(40), card[3] + s(40))).filter(ImageFilter.GaussianBlur(s(26)))
    mask = Image.new("L", (crop.width, crop.height), 0)
    ImageDraw.Draw(mask).rounded_rectangle((s(40), s(40), crop.width - s(40), crop.height - s(40)), radius=s(28), fill=255)
    img.paste(crop, (card[0] - s(40), card[1] - s(40)), mask)
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle(card, radius=s(28), fill=(255, 255, 255, 26), outline=(255, 255, 255, 78), width=s(2))
    d.rounded_rectangle((card[0] + s(3), card[1] + s(3), card[2] - s(3), card[3] - s(3)),
                        radius=s(25), outline=(255, 255, 255, 26), width=s(2))
    img.alpha_composite(lay)

    tw, th, gap = s(248), s(330), s(24)
    tiles = poster_grid(2, 2, tw, th, 24, 12, 2)
    x0, y0 = s(948), s(212)
    for i, t in enumerate(tiles):
        col, row = i % 2, i // 2
        px, py = x0 + col * (tw + gap), y0 + row * (th + gap)
        img.alpha_composite(t, (px, py))

    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)
    spaced(d, (s(130), s(158)), "FILMFIELD  ·  FLUENT DESIGN", f("ms", 20), (146, 190, 246, 255), s(5))
    d.text((s(126), s(292)), "FilmField", font=f("ms_bold", 148), fill=(255, 255, 255, 255), anchor="la")
    d.text((s(134), s(500)), "你的私人影院。", font=f("cn", 46), fill=(226, 236, 250, 255), anchor="la")
    d.line((s(136), s(586), s(300), s(586)), fill=(64, 158, 238, 255), width=s(4))
    d.text((s(134), s(626)), "为 Windows 打造的本地视频播放器。", font=f("cn", 25), fill=(176, 190, 212, 240), anchor="la")
    d.text((s(134), s(960)), "Windows 10 / 11   ·   Mica & Acrylic", font=f("cn", 21), fill=(150, 166, 190, 220), anchor="la")
    img.alpha_composite(ui)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(os.path.join(BASE, "FilmField-Microsoft-1920x1080.png"), "PNG")


def render_netflix():
    W, H = 1920, 1080
    img = vgrad((W * S, H * S), (18, 6, 8), (6, 6, 7)).convert("RGBA")
    for box, color, alpha, blur in [
        ((s(-240), s(140), s(980), s(1200)), (214, 18, 28), 130, 170),
        ((s(1180), s(-220), s(2200), s(700)), (128, 12, 20), 110, 150),
    ]:
        lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
        ImageDraw.Draw(lay).ellipse(box, fill=color + (alpha,))
        img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(blur))))
    beam = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(beam).polygon([(0, s(220)), (s(1180), s(760)), (s(1180), s(860)), (0, s(330))], fill=(232, 40, 48, 24))
    img.alpha_composite(beam.filter(ImageFilter.GaussianBlur(s(60))))
    grain(img, 0.05)

    tw, th = s(520), s(730)
    t = tile(tw, th, ((74, 10, 18), (18, 6, 10), (232, 62, 58), (120, 14, 24)), "FILMFIELD", 3)
    mask = Image.new("L", (tw, th), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, tw - 1, th - 1), radius=s(14), fill=255)
    layer = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    layer.paste(t, (0, 0), mask)
    px, py = s(1180), s(150)
    shadow_card(img, (px, py, px + tw, py + th), 14, 60, 150, (0, 30))
    img.alpha_composite(layer, (px, py))
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    dl = ImageDraw.Draw(lay)
    dl.rounded_rectangle((px, py, px + tw, py + th), radius=s(14), outline=(255, 255, 255, 80), width=s(2))
    cx, cy = px + tw / 2, py + th / 2
    dl.ellipse((cx - s(62), cy - s(62), cx + s(62), cy + s(62)), fill=(255, 255, 255, 235))
    dl.polygon([(cx - s(18), cy - s(28)), (cx + s(30), cy), (cx - s(18), cy + s(28))], fill=(214, 18, 28, 255))
    img.alpha_composite(lay)

    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)
    d.rectangle((s(110), s(160), s(114), s(212)), fill=(229, 9, 20, 255))
    spaced(d, (s(136), s(170)), "NOW ON WINDOWS", f("apple_bold", 20), (229, 9, 20, 255), s(5))
    d.text((s(104), s(250)), "FILMFIELD", font=f("netflix", 166), fill=(250, 248, 246, 255), anchor="la")
    d.text((s(112), s(462)), "你的私人影院。", font=f("cn_bold", 48), fill=(255, 255, 255, 255), anchor="la")
    d.text((s(112), s(552)), "每一部收藏，都是你的主场。", font=f("cn", 28), fill=(206, 196, 196, 235), anchor="la")
    d.line((s(112), s(632), s(260), s(632)), fill=(229, 9, 20, 255), width=s(4))
    d.text((s(112), s(950)), "Windows 10 / 11   ·   纯本地播放", font=f("cn", 22), fill=(168, 156, 156, 220), anchor="la")
    img.alpha_composite(ui)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(os.path.join(BASE, "FilmField-Netflix-1920x1080.png"), "PNG")


def render_adobe():
    W, H = 1920, 1080
    img = vgrad((W * S, H * S), (36, 20, 62), (12, 12, 32)).convert("RGBA")
    for box, color, alpha, blur in [
        ((s(-160), s(-200), s(820), s(620)), (255, 110, 72), 150, 130),
        ((s(1180), s(-120), s(2200), s(760)), (72, 140, 255), 140, 140),
        ((s(560), s(620), s(1620), s(1500)), (238, 62, 152), 120, 160),
    ]:
        lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
        ImageDraw.Draw(lay).ellipse(box, fill=color + (alpha,))
        img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(blur))))
    shapes = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ds = ImageDraw.Draw(shapes)
    ds.rounded_rectangle((s(1040), s(90), s(1500), s(550)), radius=s(30), outline=(255, 255, 255, 50), width=s(3))
    ds.ellipse((s(1460), s(700), s(1860), s(1100)), outline=(255, 255, 255, 45), width=s(3))
    ds.line((s(940), s(990), s(1880), s(420)), fill=(255, 255, 255, 35), width=s(2))
    img.alpha_composite(shapes)
    grain(img, 0.04)

    positions = [(1120, 130, 220, 300, -7), (1400, 210, 220, 300, 6),
                 (1000, 470, 220, 300, 5), (1320, 580, 220, 300, -5), (1600, 640, 200, 274, 8)]
    for i, (tx, ty, tw, th, ang) in enumerate(positions):
        t = tile(s(tw), s(th), PALETTES[(i + 3) % len(PALETTES)], LABELS[(i + 3) % len(LABELS)], i + 11)
        rot = t.rotate(ang, resample=Image.BICUBIC, expand=True)
        shadow_card(img, (s(tx) + 12, s(ty) + 20, s(tx) + 12 + rot.width, s(ty) + 20 + rot.height), 12, 24, 90, (0, 0))
        img.alpha_composite(rot, (s(tx), s(ty)))

    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)
    spaced(d, (s(120), s(168)), "CURATE YOUR COLLECTION", f("apple_bold", 20), (255, 226, 208, 255), s(5))
    d.text((s(112), s(270)), "FilmField", font=f("adobe", 172), fill=(255, 255, 255, 255), anchor="la")
    d.text((s(122), s(510)), "你的私人影院。", font=f("cn_bold", 48), fill=(255, 240, 232, 255), anchor="la")
    d.text((s(122), s(600)), "为热爱电影的人，重新设计本地播放。", font=f("cn", 26), fill=(232, 218, 232, 230), anchor="la")
    d.line((s(122), s(684), s(226), s(684)), fill=(255, 154, 112, 255), width=s(4))
    d.text((s(122), s(960)), "Windows 10 / 11   ·   Open Source", font=f("cn", 22), fill=(220, 206, 226, 220), anchor="la")
    img.alpha_composite(ui)
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(os.path.join(BASE, "FilmField-Adobe-1920x1080.png"), "PNG")


render_apple()
render_microsoft()
render_netflix()
render_adobe()
