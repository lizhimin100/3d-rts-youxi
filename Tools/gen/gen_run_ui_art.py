# -*- coding: utf-8 -*-
"""生成 BATON_15 长局地图 / 卷轴 / 事件的可换图占位纹理。

用法：python Tools/gen/gen_run_ui_art.py
纪律：只生成 Content/ui/textures 下的图片；制作人可直接覆盖同名文件换图，
      代码只认路径，不认这里的具体画法。所有随机都用固定 seed，重复生成结果一致。
"""
from __future__ import annotations

import math
import random
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageOps

ROOT = Path(__file__).resolve().parents[2]
TEX = ROOT / "Content" / "ui" / "textures"
MAP_DIR = TEX / "map"
SCROLL_DIR = TEX / "scrolls"
EVENT_DIR = TEX / "events"

INK = (42, 27, 18)
INK_SOFT = (58, 41, 28)
PARCHMENT = (214, 193, 154)
PARCHMENT_DARK = (176, 152, 112)
GOLD = (184, 137, 47)
BRICK = (142, 58, 46)


def ensure_dirs() -> None:
    for d in (MAP_DIR, SCROLL_DIR, EVENT_DIR):
        d.mkdir(parents=True, exist_ok=True)


def noise_layer(size: tuple[int, int], sigma: float, lo: tuple[int, int, int],
                hi: tuple[int, int, int], seed: int) -> Image.Image:
    random.seed(seed)
    noise = Image.effect_noise(size, sigma).convert("L")
    return ImageOps.colorize(noise, lo, hi).convert("RGB")


def radial_glow(size: tuple[int, int], color: tuple[int, int, int, int],
                radius: float = 0.6, power: float = 1.8) -> Image.Image:
    """小尺寸算径向渐变再放大，避免逐像素处理 1920×1080。"""
    w, h = 160, max(90, int(160 * size[1] / size[0]))
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    px = img.load()
    cx, cy = (w - 1) / 2.0, (h - 1) / 2.0
    max_d = math.hypot(cx, cy)
    for y in range(h):
        for x in range(w):
            d = math.hypot(x - cx, y - cy) / max_d
            a = max(0.0, 1.0 - d / max(radius, 1e-6))
            a = (a ** power) * color[3]
            px[x, y] = (color[0], color[1], color[2], int(max(0.0, min(255.0, a))))
    return img.resize(size, Image.Resampling.BICUBIC)


def make_parchment() -> Image.Image:
    w, h = 1920, 1080
    base = Image.new("RGB", (w, h), PARCHMENT)
    grain = noise_layer((w, h), 26.0, (150, 128, 92), (240, 224, 188), 1501)
    base = Image.blend(base, grain, 0.42)
    cloud = noise_layer((w, h), 60.0, (120, 96, 64), (232, 212, 170), 1502)
    cloud = cloud.filter(ImageFilter.GaussianBlur(7))
    base = Image.blend(base, cloud, 0.22)

    # 纤维 + 做旧斑点
    layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    rng = random.Random(1510)
    for _ in range(380):
        x = rng.randint(0, w)
        y = rng.randint(0, h)
        ln = rng.randint(10, 48)
        ang = rng.uniform(-0.22, 0.22)
        dx, dy = math.cos(ang) * ln, math.sin(ang) * ln
        shade = rng.choice([(96, 76, 48), (238, 224, 192)])
        d.line([(x, y), (x + dx, y + dy)], fill=shade + (rng.randint(10, 26),), width=1)
    layer = layer.filter(ImageFilter.GaussianBlur(0.6))
    base = Image.alpha_composite(base.convert("RGBA"), layer).convert("RGB")

    # 大块茶渍
    stain = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    sd = ImageDraw.Draw(stain)
    rng = random.Random(1511)
    for _ in range(26):
        cx = rng.randint(-80, w + 80)
        cy = rng.randint(-60, h + 60)
        rx = rng.randint(80, 340)
        ry = rng.randint(50, 210)
        tone = rng.choice([(122, 88, 46), (156, 122, 70), (92, 64, 36)])
        sd.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=tone + (rng.randint(10, 26),))
    stain = stain.filter(ImageFilter.GaussianBlur(70))
    base = Image.alpha_composite(base.convert("RGBA"), stain).convert("RGB")

    # 极淡水墨暗纹：林地 / 山脉 / 道路
    ink = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    idraw = ImageDraw.Draw(ink)
    rng = random.Random(1520)
    # 山脉轮廓（只压边缘，不挡棋盘中心）
    for band_y, direction in ((58, 1), (h - 42, -1)):
        x = -80
        while x < w + 80:
            span = rng.randint(80, 160)
            peak = rng.randint(24, 60)
            idraw.line([(x, band_y), (x + span * 0.5, band_y - peak * direction),
                        (x + span, band_y)], fill=INK_SOFT + (22,), width=3)
            x += span - 12
    # 林地剪影
    for _ in range(150):
        x = rng.randint(0, w)
        y = rng.randint(80, h - 80)
        if 520 < x < w - 420 and 180 < y < h - 160:
            continue
        s = rng.randint(10, 26)
        idraw.polygon([(x, y - s), (x - s * 0.6, y + s * 0.4), (x + s * 0.6, y + s * 0.4)],
                      fill=(58, 52, 36, 18))
    # 道路：低弧线
    for _ in range(7):
        y0 = rng.randint(int(h * 0.2), int(h * 0.8))
        pts = []
        for i in range(0, 31):
            t = i / 30.0
            x = -40 + (w + 80) * t
            y = y0 + math.sin(t * math.pi * rng.uniform(1.2, 2.4) + rng.random()) * rng.randint(18, 54)
            pts.append((x, y))
        idraw.line(pts, fill=(74, 54, 32, 20), width=5)
    ink = ink.filter(ImageFilter.GaussianBlur(2.0))
    base = Image.alpha_composite(base.convert("RGBA"), ink).convert("RGB")

    # 四周轻微烘黄
    glow = radial_glow((w, h), (92, 54, 24, 34), radius=1.12, power=2.6)
    base = Image.alpha_composite(base.convert("RGBA"), glow).convert("RGB")
    return base


def make_vignette() -> Image.Image:
    w, h = 1920, 1080
    sw, sh = 96, 54
    img = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    px = img.load()
    cx, cy = (sw - 1) / 2.0, (sh - 1) / 2.0
    max_d = math.hypot(cx, cy)
    for y in range(sh):
        for x in range(sw):
            d = math.hypot(x - cx, y - cy) / max_d
            a = 0.0
            if d > 0.52:
                a = ((d - 0.52) / 0.48) ** 1.7 * 205.0
            px[x, y] = (24, 14, 9, int(max(0.0, min(255.0, a))))
    return img.resize((w, h), Image.Resampling.BICUBIC)


def make_wood_frame() -> Image.Image:
    w, h = 1920, 84
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # 卷轴木杆：圆角横条
    rod = [24, 20, w - 24, 64]
    for y in range(rod[1], rod[3] + 1):
        t = (y - rod[1]) / max(rod[3] - rod[1], 1)
        c = (
            int(58 + 28 * math.sin(t * math.pi)),
            int(37 + 20 * math.sin(t * math.pi)),
            int(22 + 12 * math.sin(t * math.pi)),
            255,
        )
        d.line([(rod[0], y), (rod[2], y)], fill=c, width=1)
    d.rounded_rectangle(rod, radius=18, outline=(24, 16, 10, 255), width=3)
    d.rounded_rectangle([rod[0] + 2, rod[1] + 2, rod[2] - 2, rod[3] - 2],
                        radius=16, outline=(122, 86, 40, 150), width=1)
    # 木纹
    rng = random.Random(1530)
    for _ in range(110):
        y = rng.randint(rod[1] + 8, rod[3] - 8)
        x = rng.randint(60, w - 60)
        ln = rng.randint(30, 180)
        d.line([(x, y), (x + ln, y + rng.choice([-1, 0, 1]))],
               fill=(30, 18, 10, rng.randint(18, 42)), width=1)
    # 暗金包边
    for x in (rod[0] + 46, w // 2, rod[2] - 46):
        d.rounded_rectangle([x - 26, rod[1] - 4, x + 26, rod[3] + 4],
                            radius=8, fill=(46, 30, 16, 255), outline=(184, 137, 47, 240), width=2)
        d.polygon([(x, rod[1] + 8), (x + 10, 42), (x, rod[3] - 8), (x - 10, 42)],
                  fill=(184, 137, 47, 220), outline=(52, 34, 18, 255))
        d.polygon([(x, 32), (x + 4, 42), (x, 52), (x - 4, 42)], fill=(242, 216, 154, 220))
    # 端头金箍
    for x in (rod[0] + 10, rod[2] - 10):
        d.ellipse([x - 12, 28, x + 12, 56], fill=(64, 42, 22, 255),
                  outline=(184, 137, 47, 255), width=2)
        d.ellipse([x - 4, 36, x + 4, 48], fill=(184, 137, 47, 230))
    # 顶部一条极细金线
    d.line([(40, 18), (w - 40, 18)], fill=(184, 137, 47, 110), width=1)
    return img


def make_seal() -> Image.Image:
    s = 96
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rng = random.Random(1540)
    pts = []
    for i in range(28):
        ang = i / 28.0 * math.tau
        r = 38 + rng.uniform(-4.5, 4.5)
        pts.append((48 + math.cos(ang) * r, 48 + math.sin(ang) * r))
    d.polygon(pts, fill=(112, 30, 26, 235), outline=(58, 14, 12, 255))
    d.ellipse([16, 16, 80, 80], outline=(184, 137, 47, 220), width=3)
    d.ellipse([22, 22, 74, 74], outline=(226, 190, 112, 110), width=1)
    # 压印星徽
    star = []
    for i in range(10):
        ang = -math.pi / 2 + i * math.pi / 5
        r = 19 if i % 2 == 0 else 8
        star.append((48 + math.cos(ang) * r, 48 + math.sin(ang) * r))
    d.polygon(star, fill=(204, 160, 84, 210), outline=(72, 26, 18, 255))
    d.ellipse([43, 43, 53, 53], fill=(112, 30, 26, 255))
    # 高光
    d.arc([20, 20, 76, 76], 200, 265, fill=(246, 214, 150, 120), width=2)
    return img


def make_scroll_icon(name: str, accent: tuple[int, int, int], symbol: str) -> Image.Image:
    s = 96
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # 卷轴纸面
    body = [20, 18, 76, 78]
    for y in range(body[1], body[3]):
        t = (y - body[1]) / max(body[3] - body[1], 1)
        c = (int(232 - 44 * t), int(211 - 40 * t), int(172 - 42 * t), 255)
        d.line([(body[0], y), (body[2], y)], fill=c, width=1)
    d.rounded_rectangle(body, radius=8, outline=(32, 21, 13, 255), width=3)
    # 上下卷边
    d.rounded_rectangle([14, 12, 82, 26], radius=7, fill=(202, 176, 128, 255),
                        outline=(32, 21, 13, 255), width=2)
    d.rounded_rectangle([14, 70, 82, 84], radius=7, fill=(189, 162, 116, 255),
                        outline=(32, 21, 13, 255), width=2)
    d.line([(20, 16), (76, 16)], fill=(250, 238, 208, 170), width=2)
    # 彩色缎带
    d.rectangle([40, 26, 56, 70], fill=accent + (235,), outline=(28, 18, 12, 255), width=2)
    d.polygon([(40, 70), (48, 82), (56, 70)], fill=accent + (235,),
              outline=(28, 18, 12, 255))
    # 符号
    cx, cy = 48, 50
    if symbol == "sword":
        d.line([(cx - 12, cy + 14), (cx + 12, cy - 14)], fill=(246, 226, 176, 255), width=5)
        d.line([(cx - 14, cy + 6), (cx - 6, cy + 14)], fill=GOLD + (255,), width=4)
    elif symbol == "shield":
        d.polygon([(cx, cy - 14), (cx + 13, cy - 8), (cx + 10, cy + 8),
                   (cx, cy + 16), (cx - 10, cy + 8), (cx - 13, cy - 8)],
                  fill=(190, 216, 230, 255), outline=(28, 18, 12, 255))
        d.line([(cx, cy - 10), (cx, cy + 10)], fill=(64, 100, 122, 220), width=2)
    elif symbol == "bolt":
        d.polygon([(cx + 2, cy - 16), (cx - 9, cy + 2), (cx - 1, cy + 2),
                   (cx - 5, cy + 16), (cx + 10, cy - 4), (cx + 1, cy - 4)],
                  fill=(246, 214, 120, 255), outline=(40, 26, 12, 255))
    elif symbol == "cards":
        d.rounded_rectangle([cx - 13, cy - 12, cx + 1, cy + 12], radius=2,
                            fill=(226, 212, 240, 255), outline=(30, 20, 14, 255))
        d.rounded_rectangle([cx - 1, cy - 14, cx + 13, cy + 10], radius=2,
                            fill=(246, 232, 196, 255), outline=(30, 20, 14, 255))
        d.line([(cx + 3, cy - 8), (cx + 9, cy - 8)], fill=accent + (255,), width=2)
        d.line([(cx + 3, cy - 3), (cx + 10, cy - 3)], fill=accent + (255,), width=2)
    elif symbol == "crack":
        d.polygon([(cx, cy - 15), (cx + 13, cy - 8), (cx + 10, cy + 8),
                   (cx, cy + 15), (cx - 10, cy + 8), (cx - 13, cy - 8)],
                  fill=(206, 148, 130, 255), outline=(30, 18, 12, 255))
        d.line([(cx - 6, cy - 12), (cx + 1, cy - 2), (cx - 3, cy + 3), (cx + 7, cy + 12)],
               fill=(78, 18, 14, 255), width=3)
    # 纸面淡字线
    d.line([(25, 34), (36, 34)], fill=(96, 72, 40, 120), width=2)
    d.line([(60, 62), (72, 62)], fill=(96, 72, 40, 120), width=2)
    return img


def _scene_base(size: tuple[int, int], seed: int) -> Image.Image:
    w, h = size
    top = (38, 27, 18)
    bottom = (12, 9, 7)
    img = Image.new("RGB", (w, h), top)
    d = ImageDraw.Draw(img)
    for y in range(h):
        t = y / max(h - 1, 1)
        d.line([(0, y), (w, y)],
               fill=(int(top[0] * (1 - t) + bottom[0] * t),
                     int(top[1] * (1 - t) + bottom[1] * t),
                     int(top[2] * (1 - t) + bottom[2] * t)))
    grain = noise_layer((w, h), 34.0, (18, 12, 8), (86, 64, 42), seed)
    img = Image.blend(img, grain, 0.30)
    return img


def _finish_event(img: Image.Image, glow_color: tuple[int, int, int, int],
                  glow_pos: tuple[float, float], seed: int) -> Image.Image:
    w, h = img.size
    glow = radial_glow((w, h), glow_color, radius=0.42, power=2.2)
    img = Image.alpha_composite(img.convert("RGBA"), glow).convert("RGB")
    vig = make_vignette().resize((w, h), Image.Resampling.BICUBIC)
    vig.putalpha(vig.getchannel("A").point(lambda a: int(a * 0.95)))
    img = Image.alpha_composite(img.convert("RGBA"), vig).convert("RGB")
    # 纸面颗粒
    grain = noise_layer((w, h), 22.0, (30, 20, 12), (108, 82, 54), seed + 9)
    return Image.blend(img, grain, 0.10)


def make_event_blacksmith() -> Image.Image:
    w, h = 960, 600
    img = _scene_base((w, h), 1601)
    d = ImageDraw.Draw(img)
    # 炉口暖光
    d.ellipse([120, 250, 470, 540], fill=(86, 36, 18))
    d.ellipse([175, 305, 415, 505], fill=(172, 74, 28))
    d.ellipse([230, 350, 360, 470], fill=(238, 156, 64))
    # 铁匠铺梁柱与铁砧
    d.rectangle([70, 120, 520, 170], fill=(28, 18, 12))
    d.rectangle([110, 170, 150, 540], fill=(34, 22, 14))
    d.rectangle([440, 170, 480, 540], fill=(34, 22, 14))
    d.polygon([(520, 470), (700, 470), (660, 430), (560, 430)], fill=(22, 16, 12))
    d.rectangle([580, 470, 640, 545], fill=(22, 16, 12))
    d.polygon([(560, 402), (688, 402), (670, 438), (578, 438)], fill=(16, 12, 10))
    # 悬挂铁器
    for x, ln in ((300, 90), (350, 130), (400, 70)):
        d.line([(x, 170), (x, 170 + ln)], fill=(24, 16, 12), width=4)
        d.ellipse([x - 14, 170 + ln - 12, x + 14, 170 + ln + 12], fill=(20, 14, 10))
    # 火星
    rng = random.Random(1602)
    for _ in range(90):
        x = rng.randint(180, 460)
        y = rng.randint(250, 480)
        r = rng.randint(1, 4)
        d.ellipse([x - r, y - r, x + r, y + r],
                  fill=(255, rng.randint(120, 210), 60))
    return _finish_event(img, (255, 140, 52, 120), (0.3, 0.6), 1603)


def make_event_caravan() -> Image.Image:
    w, h = 960, 600
    img = _scene_base((w, h), 1611)
    d = ImageDraw.Draw(img)
    # 远处篝火
    d.ellipse([690, 330, 800, 440], fill=(92, 52, 22))
    d.ellipse([720, 360, 770, 410], fill=(214, 138, 58))
    # 篷车
    d.rectangle([260, 260, 620, 430], fill=(30, 20, 14))
    d.rectangle([285, 285, 595, 405], fill=(44, 30, 20))
    d.pieslice([270, 210, 610, 430], 180, 360, fill=(78, 58, 40))
    d.pieslice([300, 230, 580, 410], 180, 360, fill=(96, 74, 52))
    for x in (300, 380, 460, 540):
        d.line([(x, 300), (x, 405)], fill=(54, 40, 28), width=4)
    # 车轮
    for cx in (330, 550):
        d.ellipse([cx - 46, 396, cx + 46, 488], outline=(22, 15, 10), width=8)
        for i in range(8):
            ang = i / 8 * math.tau
            d.line([(cx, 442), (cx + math.cos(ang) * 38, 442 + math.sin(ang) * 38)],
                   fill=(26, 18, 12), width=3)
    # 牲畜剪影
    d.ellipse([660, 400, 790, 470], fill=(20, 14, 10))
    d.ellipse([770, 382, 836, 448], fill=(20, 14, 10))
    d.polygon([(790, 390), (808, 350), (816, 356), (802, 398)], fill=(20, 14, 10))
    for x in (690, 740, 790):
        d.line([(x, 458), (x, 505)], fill=(20, 14, 10), width=8)
    # 树影
    for x, base in ((70, 540), (150, 520), (890, 545)):
        d.rectangle([x - 9, base - 130, x + 9, base], fill=(18, 13, 9))
        d.polygon([(x, base - 280), (x - 70, base - 110), (x + 70, base - 110)],
                  fill=(20, 15, 10))
    return _finish_event(img, (255, 170, 90, 90), (0.76, 0.58), 1612)


def make_event_altar() -> Image.Image:
    w, h = 960, 600
    img = _scene_base((w, h), 1621)
    d = ImageDraw.Draw(img)
    # 月
    d.ellipse([700, 60, 820, 180], fill=(196, 204, 198))
    d.ellipse([730, 58, 852, 176], fill=(38, 27, 18))
    # 石阵
    for x, hh in ((140, 260), (230, 330), (760, 300), (850, 240)):
        d.polygon([(x, 540), (x + 44, 540), (x + 34, 540 - hh), (x + 6, 540 - hh)],
                  fill=(32, 26, 22), outline=(18, 14, 11))
        d.line([(x + 14, 540 - hh + 20), (x + 20, 520)], fill=(16, 12, 9), width=2)
    # 中央祭坛
    d.polygon([(360, 540), (600, 540), (560, 440), (400, 440)], fill=(40, 32, 26))
    d.rectangle([390, 390, 570, 445], fill=(48, 38, 30))
    d.rectangle([412, 365, 548, 395], fill=(36, 28, 22))
    # 祭坛上的剑
    d.line([(480, 170), (480, 365)], fill=(178, 180, 174), width=8)
    d.line([(452, 238), (508, 238)], fill=(112, 92, 58), width=7)
    d.polygon([(480, 170), (470, 200), (490, 200)], fill=(210, 212, 206))
    # 符文
    rng = random.Random(1622)
    for _ in range(16):
        x = rng.randint(410, 550)
        y = rng.randint(450, 525)
        d.line([(x, y), (x + rng.randint(-10, 10), y + rng.randint(6, 18))],
               fill=(142, 58, 46), width=3)
    return _finish_event(img, (150, 190, 210, 80), (0.76, 0.14), 1623)


def make_event_scout() -> Image.Image:
    w, h = 960, 600
    img = _scene_base((w, h), 1631)
    d = ImageDraw.Draw(img)
    # 林间光柱
    d.polygon([(420, 0), (560, 0), (620, 540), (330, 540)], fill=(58, 46, 28))
    d.polygon([(450, 0), (520, 0), (560, 540), (410, 540)], fill=(78, 62, 38))
    # 树
    rng = random.Random(1632)
    for x in range(-20, w + 40, 92):
        base = 560
        hh = rng.randint(220, 380)
        d.rectangle([x - 12, base - hh, x + 12, base], fill=(20, 15, 10))
        for k in range(3):
            y = base - hh + k * 60
            d.polygon([(x, y - 90), (x - 86 + k * 8, y + 40), (x + 86 - k * 8, y + 40)],
                      fill=(18, 13, 9))
    # 地面
    d.rectangle([0, 500, w, h], fill=(24, 18, 13))
    # 斥候：单膝跪地 + 兽夹
    d.ellipse([430, 360, 500, 430], fill=(30, 22, 16))
    d.rounded_rectangle([440, 390, 505, 505], radius=18, fill=(34, 26, 18))
    d.line([(470, 480), (540, 520)], fill=(26, 19, 13), width=14)
    d.line([(470, 480), (410, 522)], fill=(26, 19, 13), width=14)
    d.arc([392, 494, 462, 548], 180, 340, fill=(116, 106, 92), width=7)
    d.line([(462, 520), (492, 506)], fill=(126, 116, 100), width=5)
    # 短刀反光
    d.line([(510, 430), (566, 392)], fill=(206, 210, 204), width=5)
    return _finish_event(img, (220, 220, 170, 80), (0.5, 0.18), 1633)


def make_event_moonwell() -> Image.Image:
    w, h = 960, 600
    img = _scene_base((w, h), 1641)
    d = ImageDraw.Draw(img)
    # 月
    d.ellipse([660, 54, 790, 184], fill=(206, 216, 210))
    # 林冠
    rng = random.Random(1642)
    for _ in range(70):
        x = rng.randint(0, w)
        y = rng.randint(0, 220)
        r = rng.randint(24, 70)
        d.ellipse([x - r, y - r, x + r, y + r], fill=(16, 13, 10))
    # 泉水
    d.ellipse([180, 360, 780, 560], fill=(18, 30, 34))
    d.ellipse([230, 390, 730, 530], fill=(28, 52, 58))
    d.ellipse([300, 420, 660, 510], fill=(42, 78, 84))
    # 月影
    d.ellipse([440, 430, 560, 500], fill=(136, 166, 164))
    d.ellipse([462, 440, 538, 490], fill=(196, 214, 206))
    # 岸边石
    for x, y, r in ((160, 500, 46), (760, 520, 56), (690, 360, 30), (250, 350, 34)):
        d.ellipse([x - r, y - r, x + r, y + r], fill=(32, 28, 24))
    # 萤光
    for _ in range(50):
        x = rng.randint(180, 780)
        y = rng.randint(300, 540)
        d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=(170, 220, 170))
    return _finish_event(img, (120, 180, 190, 90), (0.5, 0.78), 1643)


def make_event_black_iron_peddler() -> Image.Image:
    """黑铁商人的暗匣：桥头 + 灰斗篷商贩 + 瘦骡 + 掀开的木箱里泛暗红冷光的黑铁符印。

    BATON_F 的 6 个联盟事件里，其余 5 张插图是当次直接落盘的（不在本脚本里），
    只有这张早先是通用媒体占位（播放键图标），这里补一张同风格场景图。
    """
    w, h = 960, 600
    img = _scene_base((w, h), 1651)
    d = ImageDraw.Draw(img)
    # 远处雾带：把人物与骡子的剪影从背景里拉出来
    d.rectangle([0, 300, w, 452], fill=(46, 33, 22))
    d.rectangle([0, 380, w, 452], fill=(54, 38, 25))
    # 桥面：桥板 + 近侧栏杆 + 桥头立柱
    d.rectangle([0, 452, w, 530], fill=(28, 20, 14))
    for x in range(-20, w + 40, 52):
        d.line([(x, 452), (x - 26, 530)], fill=(19, 14, 9), width=3)
    d.rectangle([0, 444, w, 456], fill=(40, 29, 19))
    for x in (56, 300, 548, 790):
        d.rectangle([x - 8, 376, x + 8, 452], fill=(25, 18, 12))
        d.ellipse([x - 11, 366, x + 11, 384], fill=(31, 22, 15))
    d.rectangle([0, 368, w, 380], fill=(33, 24, 16))
    # 箱内暗红冷光泼在桥板上（光源在箱子里）
    d.ellipse([404, 434, 664, 512], fill=(74, 20, 17))
    d.ellipse([438, 444, 630, 500], fill=(108, 30, 24))
    # 瘦骡：躯干 / 脖子 / 头 / 耳 / 四条细腿 / 尾巴（背脊带一条冷边光）
    d.ellipse([690, 366, 862, 444], fill=(17, 12, 9))
    d.polygon([(700, 402), (664, 330), (686, 322), (722, 394)], fill=(17, 12, 9))
    d.ellipse([648, 292, 700, 344], fill=(16, 11, 8))
    d.polygon([(658, 300), (650, 278), (664, 294)], fill=(16, 11, 8))
    d.polygon([(686, 296), (692, 272), (698, 294)], fill=(16, 11, 8))
    d.line([(700, 372), (846, 372)], fill=(58, 43, 28), width=3)
    for x in (706, 748, 812, 848):
        d.line([(x, 434), (x + 5, 504)], fill=(17, 12, 9), width=7)
    d.line([(850, 378), (876, 424)], fill=(17, 12, 9), width=5)
    # 缰绳：从骡嘴牵到商贩手里
    d.line([(654, 330), (438, 352)], fill=(44, 34, 24), width=2)
    # 灰斗篷商贩：肩线 + 长袍 + 尖兜帽（脸只剩一团暗），右缘一道边光
    d.polygon([(408, 452), (300, 452), (286, 356), (318, 300), (390, 300), (416, 356)],
              fill=(46, 42, 40))
    d.polygon([(330, 314), (344, 240), (368, 216), (386, 240), (392, 314)], fill=(56, 51, 48))
    d.ellipse([334, 268, 378, 320], fill=(14, 11, 10))
    d.polygon([(344, 240), (368, 216), (386, 240), (378, 300), (336, 300)], fill=(50, 46, 43))
    d.ellipse([340, 276, 372, 316], fill=(13, 10, 9))
    d.line([(384, 232), (392, 306)], fill=(88, 82, 76), width=3)
    d.line([(414, 356), (410, 450)], fill=(78, 72, 66), width=3)
    # 商人伸出的一只手：袖子 + 手腕 + 搭在箱盖边缘的拳
    d.polygon([(386, 342), (452, 334), (456, 362), (390, 370)], fill=(46, 42, 40))
    d.line([(448, 348), (464, 346)], fill=(60, 54, 48), width=9)
    d.ellipse([458, 334, 480, 358], fill=(64, 57, 50))
    # 掀开的木箱：箱体 + 竖起的箱盖（带厚度）+ 箱内两层暗红
    d.rectangle([452, 384, 626, 470], fill=(33, 23, 15))
    d.rectangle([452, 384, 626, 470], outline=(18, 13, 9))
    for x in range(466, 620, 26):
        d.line([(x, 386), (x, 468)], fill=(45, 32, 20), width=2)
    d.rectangle([462, 392, 616, 446], fill=(78, 17, 14))
    d.rectangle([474, 398, 604, 440], fill=(124, 31, 24))
    d.polygon([(486, 384), (626, 384), (678, 306), (540, 306)], fill=(42, 30, 20))
    d.polygon([(494, 380), (614, 380), (662, 312), (546, 312)], fill=(28, 20, 13))
    d.line([(494, 380), (614, 380)], fill=(96, 70, 40), width=2)
    # 黑铁符印：箱口浮着的三枚冷光符 + 火星
    for cx, cy, s in ((512, 428, 19), (552, 412, 15), (588, 434, 12)):
        d.polygon([(cx, cy - s), (cx + s, cy), (cx, cy + s), (cx - s, cy)],
                  fill=(56, 14, 12), outline=(232, 104, 84), width=2)
        d.line([(cx - s // 2, cy), (cx + s // 2, cy)], fill=(214, 86, 68), width=2)
        d.line([(cx, cy - s // 2), (cx, cy + s // 2)], fill=(214, 86, 68), width=2)
    rng = random.Random(1652)
    for _ in range(60):
        x = rng.randint(470, 610)
        y = rng.randint(396, 452)
        r = rng.randint(1, 3)
        d.ellipse([x - r, y - r, x + r, y + r], fill=(230, rng.randint(72, 132), 72))
    return _finish_event(img, (172, 46, 38, 132), (0.55, 0.66), 1653)


def main() -> int:
    ensure_dirs()
    make_parchment().save(MAP_DIR / "map_parchment_bg.png")
    make_vignette().save(MAP_DIR / "map_vignette.png")
    top = make_wood_frame()
    top.save(MAP_DIR / "map_scroll_frame_top.png")
    top.transpose(Image.Transpose.FLIP_TOP_BOTTOM).save(MAP_DIR / "map_scroll_frame_bottom.png")
    make_seal().save(MAP_DIR / "seal_completed.png")

    make_scroll_icon("scroll_strength", (142, 58, 46), "sword").save(
        SCROLL_DIR / "scroll_strength.png")
    make_scroll_icon("scroll_iron_wall", (58, 92, 112), "shield").save(
        SCROLL_DIR / "scroll_iron_wall.png")
    make_scroll_icon("scroll_haste", (176, 142, 48), "bolt").save(
        SCROLL_DIR / "scroll_haste.png")
    make_scroll_icon("scroll_draw", (96, 72, 118), "cards").save(
        SCROLL_DIR / "scroll_draw.png")
    make_scroll_icon("scroll_vulnerable", (128, 42, 38), "crack").save(
        SCROLL_DIR / "scroll_vulnerable.png")

    make_event_blacksmith().save(EVENT_DIR / "event_blacksmith.png")
    make_event_caravan().save(EVENT_DIR / "event_caravan.png")
    make_event_altar().save(EVENT_DIR / "event_altar.png")
    make_event_scout().save(EVENT_DIR / "event_scout.png")
    make_event_moonwell().save(EVENT_DIR / "event_moonwell.png")
    make_event_black_iron_peddler().save(EVENT_DIR / "event_black_iron_peddler.png")

    print("BATON_15 UI 纹理已生成：")
    for p in sorted(TEX.rglob("*.png")):
        print("  " + p.relative_to(ROOT).as_posix())
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
