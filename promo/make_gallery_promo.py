from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageEnhance
import os

S = 2
BASE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(BASE)
FONT_DIR = os.path.join(ROOT, "Resources", "Fonts")
SHOT = os.path.join(BASE, "screenshots", "player.png")

SEGOE_SB = [r"C:\Windows\Fonts\seguisb.ttf", r"C:\Windows\Fonts\seguib.ttf", r"C:\Windows\Fonts\arialbd.ttf"]
HARMONY = [os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Bold.ttf"), os.path.join(FONT_DIR, "HarmonyOS_Sans_SC_Medium.ttf")]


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


def rounded_shadow(img, box, radius, blur, alpha, offset=(0, 0)):
    lay = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    x0, y0, x1, y1 = box
    d.rounded_rectangle([x0 + offset[0], y0 + offset[1], x1 + offset[0], y1 + offset[1]],
                        radius=radius, fill=(8, 7, 6, alpha))
    img.alpha_composite(lay.filter(ImageFilter.GaussianBlur(blur)))


def letterspaced(d, xy, content, fnt, color, spacing, anchor="lm"):
    widths = [d.textlength(c, font=fnt) for c in content]
    total = sum(widths) + spacing * (len(content) - 1)
    x, y = xy
    if anchor == "mm":
        x -= total / 2
    elif anchor == "rm":
        x -= total
    for c, w in zip(content, widths):
        d.text((x, y), c, font=fnt, fill=color, anchor="lm")
        x += w + spacing


LAYOUTS = {
    "landscape": dict(out="FilmField-Promo-1600x1200.png", W=1600, H=1200,
                      frame=(80, 70, 1520, 1130), mold=16, mat=92,
                      win=(940, 592), win_y=64, word_y=730, tag_y=798,
                      caption="FILMFIELD  —  FLUENT DESIGN · LIBVLC · PRIVATE CINEMA"),
    "portrait": dict(out="FilmField-Promo-1200x1600.png", W=1200, H=1600,
                     frame=(70, 70, 1130, 1530), mold=16, mat=88,
                     win=(780, 491), win_y=280, word_y=860, tag_y=930,
                     caption="FILMFIELD  —  FLUENT DESIGN · LIBVLC · PRIVATE CINEMA"),
    "wide": dict(out="FilmField-Promo-1920x1080.png", W=1920, H=1080,
                 frame=(80, 50, 1840, 1030), mold=14, mat=(180, 90),
                 win=(940, 592), win_y=12, word_y=665, tag_y=733,
                 caption="FILMFIELD  —  FLUENT DESIGN · LIBVLC · PRIVATE CINEMA"),
    "social": dict(out="FilmField-Social-1280x640.png", W=1280, H=640,
                   frame=(40, 20, 1240, 620), mold=10, mat=(120, 18),
                   win=(640, 403), win_y=2, word_y=455, tag_y=510,
                   word_size=56, tag_size=24, cap_size=11,
                   caption="FILMFIELD  —  FLUENT DESIGN · LIBVLC · PRIVATE CINEMA"),
}

MOLD_TOP = (58, 58, 64)
MOLD_BOT = (34, 34, 38)
MOLD_LIGHT = (120, 120, 128)
MOLD_DARK = (14, 14, 16)
MAT_COLOR = (248, 247, 244)
CAPTION_COLOR = (150, 150, 155)
CREAM = (233, 216, 188)


def render(cfg):
    W, H = cfg["W"], cfg["H"]
    CW, CH = W * S, H * S
    fx0, fy0, fx1, fy1 = cfg["frame"]
    FRAME = (s(fx0), s(fy0), s(fx1), s(fy1))
    MOLD = s(cfg["mold"])
    mat = cfg["mat"]
    MX, MY = (s(mat[0]), s(mat[1])) if isinstance(mat, (tuple, list)) else (s(mat), s(mat))
    ART = (FRAME[0] + MOLD + MX, FRAME[1] + MOLD + MY,
           FRAME[2] - MOLD - MX, FRAME[3] - MOLD - MY)
    aw, ah = ART[2] - ART[0], ART[3] - ART[1]

    wall = vgrad((CW, CH), (240, 239, 236), (221, 220, 216)).convert("RGBA")
    glow = Image.radial_gradient("L").resize((CW, CH))
    spot = Image.new("RGBA", (CW, CH), (255, 255, 252, 255))
    spot.putalpha(glow.point(lambda v: max(0, 100 - int(v * 0.85))))
    wall.alpha_composite(spot)

    rounded_shadow(wall, FRAME, radius=s(3), blur=s(30), alpha=70, offset=(0, s(16)))
    rounded_shadow(wall, FRAME, radius=s(3), blur=s(80), alpha=50, offset=(0, s(30)))
    mask_f = Image.new("L", (CW, CH), 0)
    ImageDraw.Draw(mask_f).rounded_rectangle(FRAME, radius=s(3), fill=255)
    wall.paste(vgrad((CW, CH), MOLD_TOP, MOLD_BOT).convert("RGBA"), (0, 0), mask_f)
    d = ImageDraw.Draw(wall)
    d.rounded_rectangle([FRAME[0] + s(1), FRAME[1] + s(1), FRAME[2] - s(1), FRAME[3] - s(1)],
                        radius=s(2), outline=MOLD_LIGHT + (200,), width=s(1))
    inner = (FRAME[0] + MOLD, FRAME[1] + MOLD, FRAME[2] - MOLD, FRAME[3] - MOLD)

    d.rounded_rectangle([inner[0] - s(1), inner[1] - s(1), inner[2] + s(1), inner[3] + s(1)],
                        radius=0, outline=MOLD_DARK + (255,), width=s(1))
    d.rectangle(inner, fill=MAT_COLOR + (255,))
    d.rectangle(inner, outline=(228, 227, 223, 255), width=s(1))
    rounded_shadow(wall, (ART[0] - s(2), ART[1] - s(2), ART[2] + s(2), ART[3] + s(2)),
                   radius=0, blur=s(8), alpha=60, offset=(0, s(3)))
    d.rectangle((ART[0] - s(3), ART[1] - s(3), ART[2] + s(3), ART[3] + s(3)),
                outline=(255, 255, 255, 220), width=s(2))

    art = Image.new("RGBA", (aw, ah))
    rad = Image.radial_gradient("L").resize(art.size)
    art.paste(Image.composite(Image.new("RGB", art.size, (16, 14, 13)),
                              Image.new("RGB", art.size, (104, 86, 66)),
                              rad.point(lambda v: min(255, int(v * 1.35)))), (0, 0))
    rib = Image.new("RGBA", art.size, (0, 0, 0, 0))
    dr = ImageDraw.Draw(rib)
    dr.arc([aw * 0.52 - aw * 0.85, ah * 0.30 - ah * 0.70, aw * 0.52 + aw * 0.85, ah * 0.30 + ah * 0.70],
           start=205, end=335, fill=(214, 177, 126, 115), width=int(ah * 0.26))
    dr.arc([aw * 0.48 - aw * 0.60, ah * 0.38 - ah * 0.55, aw * 0.48 + aw * 0.60, ah * 0.38 + ah * 0.55],
           start=215, end=325, fill=(233, 216, 188, 85), width=int(ah * 0.17))
    art.alpha_composite(rib.filter(ImageFilter.GaussianBlur(s(48))))
    halo = Image.new("RGBA", art.size, (0, 0, 0, 0))
    ImageDraw.Draw(halo).ellipse([aw * 0.20, -ah * 0.10, aw * 0.80, ah * 0.74], fill=(233, 216, 188, 140))
    art.alpha_composite(halo.filter(ImageFilter.GaussianBlur(s(90))))
    vin = Image.new("RGBA", art.size, (8, 7, 7, 255))
    vin.putalpha(rad.point(lambda v: int(v * 0.30)))
    art.alpha_composite(vin)

    ww, wh = s(cfg["win"][0]), s(cfg["win"][1])
    wx = (aw - ww) // 2
    wy = s(cfg["win_y"])
    rounded_shadow(art, (wx, wy, wx + ww, wy + wh), radius=s(18), blur=s(28), alpha=135, offset=(0, s(14)))
    rounded_shadow(art, (wx, wy, wx + ww, wy + wh), radius=s(18), blur=s(66), alpha=75, offset=(0, s(30)))
    win = Image.open(SHOT).convert("RGB").resize((ww, wh), Image.LANCZOS)
    win_mask = Image.new("L", (ww, wh), 0)
    ImageDraw.Draw(win_mask).rounded_rectangle((0, 0, ww - 1, wh - 1), radius=s(18), fill=255)
    win_layer = Image.new("RGBA", (ww, wh), (0, 0, 0, 0))
    win_layer.paste(win, (0, 0), win_mask)
    art.alpha_composite(win_layer, (wx, wy))
    dw = ImageDraw.Draw(art)
    dw.rounded_rectangle((wx, wy, wx + ww, wy + wh), radius=s(18), outline=(255, 246, 230, 155), width=s(2))
    dw.rounded_rectangle((wx + s(3), wy + s(3), wx + ww - s(3), wy + wh - s(3)),
                         radius=s(15), outline=(20, 18, 16, 60), width=s(2))

    word_font = load_font(SEGOE_SB, s(cfg.get("word_size", 72)))
    tag_font = load_font(HARMONY, s(cfg.get("tag_size", 32)))
    cap_font = load_font(HARMONY, s(cfg.get("cap_size", 15)))
    wxc = aw / 2
    wy_text = s(cfg["word_y"])
    ty_text = s(cfg["tag_y"])
    shadow = Image.new("RGBA", art.size, (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((wxc, wy_text + s(4)), "FilmField", font=word_font,
                                fill=(0, 0, 0, 110), anchor="mm")
    art.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(s(5))))
    dw.text((wxc, wy_text), "FilmField", font=word_font, fill=(255, 255, 255, 255), anchor="mm")
    dw.text((wxc, ty_text), "你的私人影院", font=tag_font, fill=CREAM + (225,), anchor="mm")

    wall.paste(art.convert("RGB"), (int(ART[0]), int(ART[1])))
    dd = ImageDraw.Draw(wall)
    tyc = (ART[3] + FRAME[3] - MOLD) // 2
    letterspaced(dd, (CW / 2, tyc), cfg["caption"], cap_font, CAPTION_COLOR + (255,), s(3), "mm")

    out = os.path.join(BASE, cfg["out"])
    wall.convert("RGB").resize((W, H), Image.LANCZOS).save(out, "PNG")
    print("saved:", out)


for item in LAYOUTS.values():
    render(item)
