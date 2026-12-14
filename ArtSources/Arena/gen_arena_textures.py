"""Arcade training-arena textures (numpy + PIL): court floor with painted markings, padded wall panels,
hazard stripes, outer concrete, top-down crowd rows, banners. Normal maps are derived from height maps.
usage: python3 gen_arena_textures.py <out_dir> [preview.png]"""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(11)
FONT = "/System/Library/Fonts/Supplemental/Arial Black.ttf"
saved = []


def save_rgb(name, rgb, alpha=None):
    rgb = np.clip(rgb, 0, 1)
    if alpha is None:
        img = Image.fromarray((rgb * 255).astype(np.uint8), "RGB")
    else:
        a = (np.clip(alpha, 0, 1) * 255).astype(np.uint8)
        img = Image.fromarray(np.dstack([(rgb * 255).astype(np.uint8), a]), "RGBA")
    img.save(os.path.join(OUT, name + ".png"))
    saved.append(name)
    print(name, img.size)


def save_normal(name, h, strength):
    """Tangent-space normal map from a height map (image row 0 = top = +v)."""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.5      # +v is up in the image
    n = np.dstack([-dx * strength, -dy * strength, np.ones_like(h)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    save_rgb(name, n * 0.5 + 0.5)


def value_noise(h, w, cells_y, cells_x, seed, tile=True):
    r = np.random.default_rng(seed)
    g = r.random((cells_y + 1, cells_x + 1))
    if tile:
        g[-1, :] = g[0, :]; g[:, -1] = g[:, 0]
    ys = np.linspace(0, cells_y, h, endpoint=False); xs = np.linspace(0, cells_x, w, endpoint=False)
    iy = ys.astype(int); fy = ys - iy; ix = xs.astype(int); fx = xs - ix
    fy = (fy * fy * (3 - 2 * fy))[:, None]; fx = (fx * fx * (3 - 2 * fx))[None, :]
    a = g[iy][:, ix]; b = g[iy][:, ix + 1]; c = g[iy + 1][:, ix]; d = g[iy + 1][:, ix + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fbm(h, w, base, octaves, seed):
    out = np.zeros((h, w)); amp = 1.0; tot = 0.0
    for o in range(octaves):
        out += amp * value_noise(h, w, base * 2 ** o, base * 2 ** o * w // h, seed + o)
        tot += amp; amp *= 0.5
    return out / tot


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    t = t[..., None] if np.ndim(t) == 2 else t
    return a * (1 - t) + b * t


# ----------------------------------------------------------------------------- floor (whole 20 x 20 m court)
def floor():
    N = 2048; M = 20.0
    px = M / N
    j, i = np.mgrid[0:N, 0:N].astype(float)
    x = (i + 0.5) * px - 10.0
    z = 10.0 - (j + 0.5) * px                       # image top = +z (far side from the camera)
    r = np.hypot(x, z)

    base = np.array([0.135, 0.185, 0.255])
    # 1 m rubber sport tiles: per-tile tone jitter + beveled seams
    tx = np.floor(x + 10).astype(int); tz = np.floor(z + 10).astype(int)
    jitter = np.random.default_rng(3).normal(0, 0.035, (21, 21))[tz.clip(0, 20), tx.clip(0, 20)]
    fx = (x + 10) % 1.0; fz = (z + 10) % 1.0
    edge = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fz, 1 - fz))
    seam = 1 - smooth(0.006, 0.022, edge)
    bevel = smooth(0.0, 0.06, edge)
    grain = fbm(N, N, 64, 3, 5) - 0.5
    speck = (np.random.default_rng(9).random((N, N)) > 0.985) * 0.06

    col = np.ones((N, N, 3)) * base
    # zones: lighter centre court, darker border band tinted by team side (orange left, cyan right)
    centre = 1 - smooth(4.3, 4.45, r)
    col = mix(col, np.array([0.16, 0.24, 0.31]), centre * 0.85)
    band = np.maximum(smooth(-9.25, -9.15, -np.maximum(np.abs(x), np.abs(z))), 0)  # 1 inside the inset line
    outer = 1 - band
    side = smooth(-1.0, 1.0, x)
    team = mix(np.array([0.42, 0.20, 0.10]), np.array([0.08, 0.30, 0.40]), side)
    col = mix(col, team, outer * 0.55)
    # corner zones
    for cx in (-10, 10):
        for cz in (-10, 10):
            d = np.hypot(x - cx, z - cz)
            col = mix(col, np.array([0.11, 0.15, 0.22]), (1 - smooth(2.55, 2.65, d)) * band * 0.9)

    col *= (1 + jitter)[..., None]
    col *= (1 + grain * 0.12)[..., None]
    col += speck[..., None]
    col *= (1 - seam * 0.45)[..., None]

    # painted markings (cream, worn)
    paint = np.zeros((N, N))
    def line(dist, w):
        return 1 - smooth(w * 0.5 - px, w * 0.5 + px, dist)
    inset = 9.2
    paint = np.maximum(paint, line(np.abs(np.maximum(np.abs(x), np.abs(z)) - inset), 0.09))
    paint = np.maximum(paint, line(np.abs(r - 1.75), 0.10))
    ang = np.arctan2(z, x)
    dashes = (np.sin(ang * 36) > -0.2).astype(float)
    paint = np.maximum(paint, line(np.abs(r - 4.4), 0.08) * dashes)
    mid = (r > 4.4) & (np.maximum(np.abs(x), np.abs(z)) < inset)
    paint = np.maximum(paint, line(np.abs(x), 0.07) * mid)
    paint = np.maximum(paint, line(np.abs(z), 0.07) * mid)
    for cx in (-inset, inset):
        for cz in (-inset, inset):
            d = np.hypot(x - cx, z - cz)
            inside = (np.abs(x) < inset) & (np.abs(z) < inset)
            paint = np.maximum(paint, line(np.abs(d - 1.8), 0.09) * inside)
    # chevrons pointing to the centre on the mid lines
    for k in range(4):
        a = k * math.pi / 2
        ux, uz = math.cos(a), math.sin(a)
        for dist in (6.0, 6.7):
            lx = x * ux + z * uz - dist        # along the line (towards the wall = +)
            ly = -x * uz + z * ux
            chev = line(np.abs(lx - np.abs(ly) * 0.8), 0.12) * (np.abs(ly) < 0.45)
            paint = np.maximum(paint, chev)
    wear = smooth(0.25, 0.55, fbm(N, N, 24, 4, 21))
    paint *= 0.55 + 0.45 * wear
    paint_col = np.array([0.93, 0.91, 0.84])
    col = mix(col, paint_col, paint * 0.9)

    # centre emblem: stylized bomb
    bomb_d = np.hypot(x, z + 0.12)
    body = 1 - smooth(0.78, 0.81, bomb_d)
    shade = np.clip(0.45 + 0.55 * (1 - np.hypot(x + 0.28, z - 0.18) / 1.1), 0.25, 1)
    col = mix(col, np.array([0.10, 0.10, 0.14]) * shade[..., None] * 1.5, body * 0.92)
    hl = 1 - smooth(0.12, 0.16, np.hypot(x + 0.3, z - 0.2))
    col = mix(col, np.array([0.85, 0.88, 0.95]), hl * 0.8)
    cap = (np.abs(x - 0.42) < 0.17) & (np.abs(z - 0.62) < 0.13)
    col = mix(col, np.array([0.35, 0.36, 0.42]), cap.astype(float) * 0.95)
    fuse_t = np.clip((x - 0.5) / 0.5, 0, 1)
    fuse_z = 0.72 + 0.25 * np.sin(fuse_t * math.pi)
    fuse = (1 - smooth(0.035, 0.05, np.abs(z - fuse_z))) * ((x > 0.5) & (x < 1.0))
    col = mix(col, np.array([0.80, 0.62, 0.40]), fuse * 0.9)
    sx, sz = x - 1.05, z - 0.74
    star = np.hypot(sx, sz) * (0.55 + 0.45 * np.abs(np.cos(2 * np.arctan2(sz, sx))))
    col = mix(col, np.array([1.0, 0.78, 0.25]), (1 - smooth(0.13, 0.17, star)) * 0.95)

    save_rgb("arena_floor", col)
    height = bevel * 0.6 + grain * 0.25 + paint * 0.15 + body * 0.1
    save_normal("arena_floor_n", height, 6.0)


# ----------------------------------------------------------------------------- padded wall panels (2 m x 1 m tile)
def wall_pad():
    W, H = 512, 256
    j, i = np.mgrid[0:H, 0:W].astype(float)
    u = (i + 0.5) / W * 2.0; v = (j + 0.5) / H
    fu = u % 1.0
    e = np.minimum(np.minimum(fu, 1 - fu), np.minimum(v, 1 - v))
    pillow = smooth(0.0, 0.16, e) ** 0.7
    gap = 1 - smooth(0.008, 0.02, e)
    stitch_line = (1 - smooth(0.0, 0.004, np.abs(e - 0.05))) * ((i % 10) < 5)
    cloth = fbm(H, W, 32, 3, 4) - 0.5
    shade = 0.62 + 0.38 * pillow
    col = np.ones((H, W, 3)) * 0.86 * shade[..., None]
    col *= (1 + cloth * 0.1)[..., None]
    col *= (1 - gap * 0.75)[..., None]
    col *= (1 - stitch_line * 0.3)[..., None]
    save_rgb("wall_pad", col)
    save_normal("wall_pad_n", pillow * 1.0 - gap * 0.4 + cloth * 0.05, 9.0)


# ----------------------------------------------------------------------------- hazard stripes (1 m x 0.25 m)
def hazard():
    W, H = 256, 64
    j, i = np.mgrid[0:H, 0:W].astype(float)
    t = ((i + j) / 64.0) % 1.0
    stripe = smooth(0.48, 0.52, t) * (1 - smooth(0.98, 1.0, t)) + (1 - smooth(0.0, 0.02, t)) * 0
    yellow = np.array([0.98, 0.76, 0.10]); black = np.array([0.08, 0.08, 0.10])
    col = mix(np.ones((H, W, 3)) * yellow, black, stripe)
    wear = fbm(H, W, 8, 3, 31)
    col *= (0.85 + 0.15 * wear)[..., None]
    save_rgb("hazard", col)


# ----------------------------------------------------------------------------- outer concrete (4 m tile)
def concrete():
    N = 512
    j, i = np.mgrid[0:N, 0:N].astype(float)
    n1 = fbm(N, N, 6, 5, 41); n2 = fbm(N, N, 32, 3, 51)
    col = np.ones((N, N, 3)) * np.array([0.26, 0.27, 0.31])
    col *= (0.85 + 0.25 * n1 + 0.1 * (n2 - 0.5))[..., None]
    e = np.minimum(np.minimum(i, N - 1 - i), np.minimum(j, N - 1 - j))
    joint = 1 - smooth(1.0, 3.5, e)
    col *= (1 - joint * 0.55)[..., None]
    stains = smooth(0.62, 0.8, fbm(N, N, 4, 4, 61))
    col *= (1 - stains * 0.18)[..., None]
    save_rgb("concrete", col)
    save_normal("concrete_n", (1 - joint) * 0.8 + n2 * 0.2, 4.0)


# ----------------------------------------------------------------------------- crowd rows, top-down (4 m x 1.2 m)
def crowd():
    W, H = 512, 154
    img = Image.new("RGB", (W, H), (34, 40, 62))
    d = ImageDraw.Draw(img)
    r = np.random.default_rng(71)
    # seat back strip (far edge) and step edge
    d.rectangle([0, 0, W, 18], fill=(22, 27, 44))
    d.rectangle([0, H - 10, W, H], fill=(60, 70, 96))
    shirts = [(235, 120, 40), (40, 200, 230), (240, 220, 80), (230, 70, 110), (120, 220, 110),
              (245, 245, 245), (90, 110, 240), (250, 150, 60), (60, 230, 200)]
    skins = [(240, 200, 170), (205, 150, 110), (150, 100, 70), (95, 65, 45), (230, 180, 140)]
    hairs = [(30, 25, 20), (80, 50, 30), (200, 160, 90), (20, 20, 25), (140, 60, 30)]
    seat_w = W / 8
    for s in range(8):
        cx = seat_w * (s + 0.5)
        seat_col = (235, 120, 40) if s % 2 == 0 else (40, 190, 220)
        d.rounded_rectangle([cx - 24, 22, cx + 24, 80], 8, fill=tuple(int(c * 0.55) for c in seat_col))
        if r.random() < 0.82:
            ox = r.uniform(-6, 6); oy = r.uniform(-6, 8)
            shirt = shirts[r.integers(len(shirts))]
            d.ellipse([cx - 27 + ox, 52 + oy, cx + 27 + ox, 104 + oy], fill=shirt)
            # raised arms sometimes
            if r.random() < 0.35:
                d.ellipse([cx - 34 + ox, 70 + oy, cx - 20 + ox, 124 + oy], fill=shirt)
                d.ellipse([cx + 20 + ox, 70 + oy, cx + 34 + ox, 124 + oy], fill=shirt)
            hx, hy = cx + ox, 66 + oy
            d.ellipse([hx - 15, hy - 15, hx + 15, hy + 15], fill=skins[r.integers(len(skins))])
            hair = hairs[r.integers(len(hairs))]
            d.chord([hx - 16, hy - 17, hx + 16, hy + 13], 180, 360, fill=hair)
    img = img.filter(ImageFilter.GaussianBlur(0.8))
    arr = np.asarray(img).astype(float) / 255
    save_rgb("crowd", arr)


# ----------------------------------------------------------------------------- banners
def banner(name, text, c0, c1):
    W, H = 1024, 256
    j, i = np.mgrid[0:H, 0:W].astype(float)
    t = i / W
    bg = mix(np.ones((H, W, 3)) * np.array(c0), np.array(c1), t)
    stripes = ((i + j * 0.6) % 64 < 32) * 0.06
    bg = bg * (1 + stripes)[..., None]
    edge = np.minimum(j, H - 1 - j)
    bg = mix(bg, np.array([0.06, 0.07, 0.12]), (1 - smooth(10, 14, edge)))
    img = Image.fromarray((np.clip(bg, 0, 1) * 255).astype(np.uint8), "RGB")
    d = ImageDraw.Draw(img)
    size = 132
    while True:
        font = ImageFont.truetype(FONT, size)
        bbox = d.textbbox((0, 0), text, font=font, stroke_width=6)
        if bbox[2] - bbox[0] <= W - 280 or size <= 40: break
        size -= 4
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    x0 = (W - tw) // 2 - bbox[0]; y0 = (H - th) // 2 - bbox[1] - 4
    d.text((x0 + 6, y0 + 8), text, font=font, fill=(10, 12, 25))
    d.text((x0, y0), text, font=font, fill=(255, 255, 255), stroke_width=6, stroke_fill=(20, 22, 40))
    for bx in (80, W - 80):
        d.ellipse([bx - 46, 92, bx + 46, 184], fill=(25, 25, 35), outline=(255, 255, 255), width=5)
        d.ellipse([bx - 26, 110, bx - 8, 128], fill=(200, 210, 230))
        d.rectangle([bx + 12, 78, bx + 34, 98], fill=(110, 110, 125))
        d.line([bx + 24, 78, bx + 38, 56], fill=(220, 180, 120), width=6)
        d.regular_polygon((bx + 42, 50, 14), 4, rotation=45, fill=(255, 210, 60))
    save_rgb(name, np.asarray(img).astype(float) / 255)


def confetti():
    N = 32
    a = np.zeros((N, N)); a[6:26, 10:22] = 1
    soft = Image.fromarray((a * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))
    save_rgb("confetti", np.ones((N, N, 3)), np.asarray(soft) / 255.0)


floor()
wall_pad()
hazard()
concrete()
crowd()
banner("banner_orange", "BOMB TAG", (0.98, 0.45, 0.10), (0.92, 0.15, 0.40))
banner("banner_cyan", "TAG  RUN  BOOM", (0.05, 0.55, 0.85), (0.20, 0.85, 0.75))
confetti()

if len(sys.argv) > 2:
    tiles = []
    for n in saved:
        im = Image.open(os.path.join(OUT, n + ".png")).convert("RGB")
        im.thumbnail((512, 512))
        tiles.append(im)
    W = 512 * 3; rows = (len(tiles) + 2) // 3
    sheet = Image.new("RGB", (W, rows * 512), (255, 0, 255))
    for k, im in enumerate(tiles):
        sheet.paste(im, ((k % 3) * 512, (k // 3) * 512))
    sheet.save(sys.argv[2])
