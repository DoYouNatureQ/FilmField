from PIL import Image, ImageDraw, ImageFilter, ImageFont
import os

S = 2
BASE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(BASE)
FONT_DIR = os.path.join(ROOT, "Resources", "Fonts")
SHOT = os.path.join(BASE, "screenshots", "player.png")

SEGOE_SB = [r"C:\Windows\Fonts\seguisb.ttf", r"C:\Windows\Fonts\seguib.ttf", r"C:\Windows\Fonts\arialbd.ttf"]
HARMONY = [os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Bold.ttf"), os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Medium.ttf")]

WHITE = (247, 245, 241)
CREAM = (233, 216, 188)
AMBER = (214, 177, 126)
MUTED = (168, 156, 141)

LAYOUTS = {
    "wide": dict(
        out="FilmField-Promo-1920x1080.png", W=1920, H=1080, mode="side", strip=44,
        win=(1120, 706), win_xy=(660, 176),
        kicker=(120, 292, 20), word=(120, 360, 126), tag=(124, 536, 44),
        rule=(124, 620, 124, 620), sub=(124, 662, 24), foot=(124, 972, 22),
        kicker_text="LOCAL VIDEO PLAYER  ·  WINDOWS",
        sub_text="海报墙  ·  全格式字幕  ·  观看统计",
    ),
    "landscape": dict(
        out="FilmField-Promo-1600x1200.png", W=1600, H=1200, mode="stack", strip=44,
        win=(1000, 630), win_xy=(300, 146),
        kicker=(800, 846, 20), word=(800, 916, 100), tag=(800, 1004, 38),
        rule=(800, 1058, 800, 1058), sub=(800, 1092, 24), foot=(800, 1140, 21),
        kicker_text="LOCAL VIDEO PLAYER  /  WINDOWS 10 · 11",
        sub_text="海报墙  ·  全格式字幕  ·  观看统计  ·  双全屏模式",
    ),
    "portrait": dict(
        out="FilmField-Promo-1200x1600.png", W=1200, H=1600, mode="stack", strip=44,
        win=(900, 567), win_xy=(150, 318),
        kicker=(600, 968, 20), word=(600, 1040, 104), tag=(600, 1136, 40),
        rule=(600, 1190, 600, 1190), sub=(600, 1226, 24), foot=(600, 1540, 21),
        kicker_text="LOCAL VIDEO PLAYER  /  WINDOWS 10 · 11",
        sub_text="海报墙  ·  全格式字幕  ·  观看统计  ·  双全屏模式",
    ),
    "social": dict(
        out="FilmField-Social-1280x640.png", W=1280, H=640, mode="side", strip=30,
        win=(780, 491), win_xy=(430, 74),
        kicker=(60, 186, 14), word=(60, 238, 76), tag=(62, 330, 30),
        rule=(62, 384, 62, 384), sub=(62, 412, 17), foot=(62, 588, 16),
        kicker_text="LOCAL VIDEO PLAYER  ·  WINDOWS",
        sub_text="海报墙  ·  字幕  ·  观看统计",
    ),
}


def s(v):
    return v * S


def load_font(candidates, size):
    for path in candidates:
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default(size)


def vgrad(size, top, bottom):
    m = Image.linear_gradient("L").resize(size)
    return Image.composite(Image.new("RGB", size, bottom), Image.new("RGB", size, top), m)


def draw_spaced(d, xy, content, fnt, color, spacing=4, anchor="lm"):
    widths = [d.textlength(c, font=fnt) for c in content]
    total = sum(widths) + spacing * (len(content) - 1)
    x, y = xy
    if anchor == "mm":
        x -= total / 2
    for c, w in zip(content, widths):
        d.text((x, y), c, font=fnt, fill=color, anchor="lm")
        x += w + spacing


def background(W, H, focus):
    CW, CH = W * S, H * S
    img = vgrad((CW, CH), (26, 22, 20), (9, 8, 8)).convert("RGBA")
    glow = Image.new("RGBA", (CW, CH), (0, 0, 0, 0))
    fx, fy = focus
    ImageDraw.Draw(glow).ellipse([CW * (fx - 0.34), CH * (fy - 0.42), CW * (fx + 0.34), CH * (fy + 0.42)],
                                 fill=(214, 177, 126, 74))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(s(120))))
    beam = Image.new("RGBA", (CW, CH), (0, 0, 0, 0))
    ImageDraw.Draw(beam).polygon([(CW * 0.02, 0), (CW * 0.32, 0), (CW * 0.72, CH), (CW * 0.42, CH)],
                                 fill=(233, 216, 188, 9))
    img.alpha_composite(beam.filter(ImageFilter.GaussianBlur(s(90))))
    noise = Image.effect_noise((CW, CH), 16)
    grain = Image.new("RGBA", (CW, CH), (255, 255, 255, 0))
    grain.putalpha(noise.point(lambda v: int(v * 0.055)))
    img.alpha_composite(grain)
    return img


def film_strip(img, H, strip_h):
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    CW = img.width
    y0 = s(H - strip_h)
    d.rectangle((0, y0, CW, img.height), fill=(233, 216, 188, 16))
    d.line((0, y0, CW, y0), fill=(214, 177, 126, 80), width=s(1))
    step = s(58)
    hole_w, hole_h = s(20), s(strip_h * 0.42)
    hy = y0 + (s(strip_h) - hole_h) / 2
    for x in range(s(28), CW - s(28), step):
        d.rounded_rectangle((x, hy, x + hole_w, hy + hole_h), radius=s(4), fill=(233, 216, 188, 72))
    img.alpha_composite(lay)


def hero_window(img, cfg):
    ww, wh = s(cfg["win"][0]), s(cfg["win"][1])
    wx, wy = s(cfg["win_xy"][0]), s(cfg["win_xy"][1])
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(lay).rounded_rectangle((wx + s(10), wy + s(22), wx + ww + s(10), wy + wh + s(22)),
                                          radius=s(18), fill=(0, 0, 0, 130))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(s(38))))
    win = Image.open(SHOT).convert("RGB").resize((ww, wh), Image.LANCZOS)
    mask = Image.new("L", (ww, wh), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, ww - 1, wh - 1), radius=s(16), fill=255)
    layer = Image.new("RGBA", (ww, wh), (0, 0, 0, 0))
    layer.paste(win, (0, 0), mask)
    img.alpha_composite(layer, (wx, wy))
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((wx, wy, wx + ww, wy + wh), radius=s(16), outline=(255, 246, 230, 120), width=s(2))
    off = s(20)
    ln = s(34)
    for cx, cy, sx, sy in ((wx, wy, 1, 1), (wx + ww, wy, -1, 1), (wx, wy + wh, 1, -1), (wx + ww, wy + wh, -1, -1)):
        bx = cx + sx * off
        by = cy + sy * off
        d.line((bx, by, bx + sx * ln, by), fill=(233, 216, 188, 105), width=s(2))
        d.line((bx, by, bx, by + sy * ln), fill=(233, 216, 188, 105), width=s(2))
    img.alpha_composite(lay)


def render(cfg):
    W, H = cfg["W"], cfg["H"]
    focus = (0.68, 0.42) if cfg["mode"] == "side" else (0.5, 0.34)
    img = background(W, H, focus)
    hero_window(img, cfg)
    ui = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ui)

    kicker_font = load_font(HARMONY, s(cfg["kicker"][2]))
    word_font = load_font(SEGOE_SB, s(cfg["word"][2]))
    tag_font = load_font(HARMONY, s(cfg["tag"][2]))
    sub_font = load_font(HARMONY, s(cfg["sub"][2]))
    foot_font = load_font(HARMONY, s(cfg["foot"][2]))

    centered = cfg["mode"] == "stack"
    kx, ky = s(cfg["kicker"][0]), s(cfg["kicker"][1])
    wx, wy = s(cfg["word"][0]), s(cfg["word"][1])
    tx, ty = s(cfg["tag"][0]), s(cfg["tag"][1])
    sx, sy = s(cfg["sub"][0]), s(cfg["sub"][1])
    fx, fy = s(cfg["foot"][0]), s(cfg["foot"][1])

    draw_spaced(d, (kx, ky), cfg["kicker_text"], kicker_font, AMBER + (235,), s(4), "mm" if centered else "lm")
    shadow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((wx, wy + s(4)), "FilmField", font=word_font, fill=(0, 0, 0, 120), anchor="mm" if centered else "la")
    img.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(s(5))))
    d.text((wx, wy), "FilmField", font=word_font, fill=WHITE + (255,), anchor="mm" if centered else "la")
    d.text((tx, ty), "你的私人影院。", font=tag_font, fill=CREAM + (235,), anchor="mm" if centered else "la")
    rx, ry = s(cfg["rule"][0]), s(cfg["rule"][1])
    d.line((rx, ry, rx + s(104), ry), fill=AMBER + (210,), width=s(3))
    d.text((sx, sy), cfg["sub_text"], font=sub_font, fill=MUTED + (225,), anchor="mm" if centered else "la")
    d.text((fx, fy), "github.com/DoYouNatureQ/FilmField", font=foot_font, fill=MUTED + (190,), anchor="mm" if centered else "la")
    img.alpha_composite(ui)

    film_strip(img, H, cfg["strip"])
    out = os.path.join(BASE, cfg["out"])
    img.convert("RGB").resize((W, H), Image.LANCZOS).save(out, "PNG")
    print("saved:", out)


for item in LAYOUTS.values():
    render(item)
