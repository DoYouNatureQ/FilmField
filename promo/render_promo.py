from functools import lru_cache
from pathlib import Path
import subprocess

import imageio_ffmpeg
from PIL import Image, ImageDraw, ImageFont

BASE = Path(__file__).resolve().parent
SHOTS = BASE / "screenshots"
FONT_DIR = BASE.parent / "Resources" / "Fonts"
OUTPUT = BASE / "FilmField-Promo-20s.mp4"
PREVIEW = BASE / "FilmField-Promo-preview.jpg"

W, H = 1920, 1080
FPS = 60
DURATION = 20
TOTAL = FPS * DURATION
TRANSITION = 0.4

BG = (11, 11, 13)
ACCENT = (217, 59, 24)
LIP = (211, 199, 174)
WHITE = (243, 242, 239)
MUTED = (151, 151, 154)


@lru_cache(maxsize=None)
def face(size, bold=False):
    name = "HarmonyOS_Sans_SC_Bold.ttf" if bold else "HarmonyOS_Sans_SC_Medium.ttf"
    return ImageFont.truetype(str(FONT_DIR / name), size)


def load_shot(name):
    img = Image.open(SHOTS / name).convert("RGB")
    scale = max(W / img.width, H / img.height) * 1.04
    return img.resize((int(img.width * scale), int(img.height * scale)), Image.LANCZOS)


@lru_cache(maxsize=1)
def left_scrim():
    layer = Image.new("RGBA", (1180, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    for x in range(layer.width):
        a = int(226 * max(0.0, 1 - x / layer.width) ** 1.5)
        d.line([(x, 0), (x, H)], fill=(7, 7, 9, a))
    return layer


def ease(p):
    p = max(0.0, min(1.0, p))
    return p * p * (3 - 2 * p)


def cover(img, progress, zoom_from, zoom_to, pan_from, pan_to):
    p = ease(progress)
    z = zoom_from + (zoom_to - zoom_from) * p
    px = pan_from[0] + (pan_to[0] - pan_from[0]) * p
    py = pan_from[1] + (pan_to[1] - pan_from[1]) * p
    left = img.width / 2 + px * img.width - (W / z) / 2
    top = img.height / 2 - img.height * 0.03 + py * img.height - (H / z) / 2
    return img.resize((W, H), Image.LANCZOS, box=(left, top, left + W / z, top + H / z))


def alpha_color(color, alpha):
    return tuple(int(c * alpha) for c in color)


def draw_centered(d, y, text, font, color, alpha=1.0):
    d.text((W / 2, y), text, font=font, fill=alpha_color(color, alpha), anchor="mm")


def title_card(local, duration, end=False):
    frame = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(frame)
    fade = ease(local / (0.6 if end else 0.35))
    icon_size = 150 if end else 250
    icon = Image.open(BASE.parent / "Resources" / "icon_1024.png").convert("RGBA")
    icon = icon.resize((icon_size, icon_size), Image.LANCZOS)
    iy = 205 if end else 300
    frame.paste(icon, ((W - icon_size) // 2, iy), icon)

    if end:
        draw_centered(d, 430, "FilmField", face(84, True), WHITE, fade)
        draw_centered(d, 522, "你的私人影院。", face(34), LIP, fade)
        d.line([(900, 590), (1020, 590)], fill=alpha_color(ACCENT, fade), width=3)
        draw_centered(d, 646, "纯本地播放 · 不内置片源 · 开源免费", face(26), MUTED, fade)
        draw_centered(d, 710, "github.com/DoYouNatureQ/FilmField", face(28), ACCENT, fade)
    else:
        draw_centered(d, 620, "FilmField", face(104, True), WHITE, fade)
        draw_centered(d, 752, "你的私人影院。", face(42), LIP, fade)
        d.line([(900, 830), (1020, 830)], fill=alpha_color(ACCENT, fade), width=3)
        draw_centered(d, 880, "纯本地视频播放器 · Windows 10 / 11", face(24), MUTED, fade)
    return frame


def shot_scene(local, duration, shot, title, lines, zoom, pan, reveal=False):
    frame = cover(shot, min(1.0, local / duration), zoom[0], zoom[1], pan[0], pan[1])
    if reveal:
        frame = Image.blend(Image.new("RGB", (W, H), BG), frame, min(1.0, local / 0.85))
    frame = frame.convert("RGBA")
    frame.alpha_composite(left_scrim())
    frame = frame.convert("RGB")
    d = ImageDraw.Draw(frame)
    fade = ease((local - (0.5 if reveal else 0)) / 0.45)
    x = 112
    d.rounded_rectangle((x, 390, x + 5, 458), radius=2, fill=alpha_color(ACCENT, fade))
    d.text((x + 26, 388), title, font=face(76, True), fill=alpha_color(WHITE, fade))
    y = 508
    for i, line in enumerate(lines):
        d.text((x + 4, y), line, font=face(34 if i == 0 else 27), fill=alpha_color(LIP if i == 0 else MUTED, fade))
        y += 62 if i == 0 else 52
    return frame


SHOTS_DATA = [
    (0.0, 1.6, "title", None),
    (1.6, 7.2, "movies.jpg", ("海报墙", ["你的收藏，值得一面墙", "点开海报，就像推开影院的门", "海报自动匹配 · 收藏一目了然"], (1.0, 1.055), ((0, 0), (0.012, 0)), True)),
    (7.2, 10.5, "library.png", ("本地媒体库", ["文件夹扫描 · 多库分类", "片单留在本地 · 不上传任何收藏"], (1.03, 1.0), ((0.01, 0), (0, 0)), False)),
    (10.5, 15.0, "player.png", ("沉浸播放", ["把注意力交还给画面", "系统硬解 · 内容感知填充 · SRT / PGS 字幕", "纯本地播放 · 进度条缩略图预览"], (1.0, 1.035), ((-0.01, 0), (0.01, 0)), False)),
    (15.0, 17.0, "history.png", ("观看历史", ["GitHub 式热力图与统计", "看过多少，一目了然"], (1.0, 1.03), ((0.01, 0), (0, 0)), False)),
    (17.0, 20.0, "title_end", None),
]

LOADED = {}
for start, end, key, data in SHOTS_DATA:
    if data and key not in ("title", "title_end"):
        LOADED[key] = load_shot(key)


def render_scene(index, local):
    start, end, key, data = SHOTS_DATA[index]
    duration = end - start
    local = max(0.0, min(duration - 1 / FPS, local))
    if key in ("title", "title_end"):
        return title_card(local, duration, end=(key == "title_end"))
    title, lines, zoom, pan, reveal = data
    return shot_scene(local, duration, LOADED[key], title, lines, zoom, pan, reveal)


def render_frame(t):
    index = 0
    for i, (start, end, _, _) in enumerate(SHOTS_DATA):
        if start <= t < end:
            index = i
            break
    start, end, _, _ = SHOTS_DATA[index]
    local = t - start
    current = render_scene(index, local)
    if index > 0 and local < TRANSITION:
        prev_start, prev_end, _, _ = SHOTS_DATA[index - 1]
        previous = render_scene(index - 1, prev_end - prev_start - 1 / FPS + local)
        current = Image.blend(previous, current, ease(local / TRANSITION))
    d = ImageDraw.Draw(current)
    d.rectangle((0, H - 4, int(W * t / DURATION), H), fill=(int(ACCENT[0] * 0.85), int(ACCENT[1] * 0.85), int(ACCENT[2] * 0.85)))
    return current


def main():
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    cmd = [
        ffmpeg, "-y", "-loglevel", "error",
        "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-",
        "-an", "-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p",
        "-movflags", "+faststart", str(OUTPUT),
    ]
    proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stderr=subprocess.PIPE)
    sheet = Image.new("RGB", (1920, 720), BG)
    marks = [0.9, 4.5, 8.8, 12.5, 16.0, 18.5]
    sheet_index = 0
    for i in range(TOTAL):
        t = i / FPS
        frame = render_frame(t)
        proc.stdin.write(frame.tobytes())
        if i % 150 == 0:
            print(f"rendered {i}/{TOTAL}", flush=True)
        if marks and t >= marks[0]:
            thumb = frame.resize((640, 360), Image.LANCZOS)
            sheet.paste(thumb, ((sheet_index % 3) * 640, (sheet_index // 3) * 360))
            sheet_index += 1
            marks.pop(0)
    proc.stdin.close()
    stderr = proc.stderr.read().decode("utf-8", "ignore")
    code = proc.wait()
    if code != 0:
        raise RuntimeError(f"ffmpeg failed: {stderr}")
    sheet.save(PREVIEW, quality=88)
    print(f"done: {OUTPUT}")


if __name__ == "__main__":
    main()
