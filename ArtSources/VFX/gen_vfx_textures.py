"""Particle textures for the skill VFX (numpy + PIL). White RGB with shaped alpha, so particles tint them.
usage: python3 gen_vfx_textures.py <out_dir> [preview.png]"""
import math, os, sys
import numpy as np
from PIL import Image

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)
N = 256


def grid(n=N):
    y, x = np.mgrid[0:n, 0:n].astype(float)
    x = (x + 0.5) / n * 2 - 1
    y = (y + 0.5) / n * 2 - 1
    return x, y


def save_alpha(name, a, rgb=None):
    a = np.clip(a, 0, 1)
    h, w = a.shape
    img = np.zeros((h, w, 4), np.uint8)
    if rgb is None:
        img[..., :3] = 255
    else:
        img[..., :3] = np.clip(rgb * 255, 0, 255).astype(np.uint8)
    img[..., 3] = (a * 255).astype(np.uint8)
    Image.fromarray(img, "RGBA").save(os.path.join(OUT, name + ".png"))
    print(name)


def value_noise(n, cells, seed):
    r = np.random.default_rng(seed)
    g = r.random((cells + 1, cells + 1))
    g[-1, :] = g[0, :]; g[:, -1] = g[:, 0]
    xs = np.linspace(0, cells, n, endpoint=False)
    i = xs.astype(int); f = xs - i
    f = f * f * (3 - 2 * f)
    a = g[i][:, i]; b = g[i][:, i + 1]; c = g[i + 1][:, i]; d = g[i + 1][:, i + 1]
    fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fbm(n, seed, octaves=5, base=4):
    out = np.zeros((n, n)); amp = 1; tot = 0
    for o in range(octaves):
        out += value_noise(n, base * 2 ** o, seed + o) * amp
        tot += amp; amp *= 0.5
    return out / tot


x, y = grid()
r = np.sqrt(x * x + y * y)
ang = np.arctan2(y, x)

# glow: soft radial falloff with a hot core
save_alpha("glow", np.clip(1 - r, 0, 1) ** 2.2 + 0.6 * np.exp(-(r / 0.12) ** 2))

# spark: horizontal streak (stretched billboards orient it along velocity)
save_alpha("spark", np.exp(-(y / 0.10) ** 2) * np.clip(1 - np.abs(x), 0, 1) ** 1.5 + 0.5 * np.exp(-((x / 0.25) ** 2 + (y / 0.06) ** 2)))

# ring: soft annulus
save_alpha("ring", np.exp(-((r - 0.78) / 0.08) ** 2) + 0.25 * np.exp(-((r - 0.78) / 0.25) ** 2) * (r < 0.98))

# star: 4-point twinkle
save_alpha("star", np.clip(np.exp(-(np.abs(x) / 0.06)) * np.exp(-(np.abs(y) / 0.6)) + np.exp(-(np.abs(y) / 0.06)) * np.exp(-(np.abs(x) / 0.6)), 0, 1) * (r < 1) + 0.8 * np.exp(-(r / 0.15) ** 2))

# snowflake: 6 arms with side branches
flake = np.zeros_like(r)
for k in range(6):
    a = k * math.pi / 3
    u = x * math.cos(a) + y * math.sin(a)
    v = -x * math.sin(a) + y * math.cos(a)
    arm = np.exp(-(v / 0.035) ** 2) * (u > 0) * (u < 0.85)
    for bpos in (0.35, 0.6):
        du = u - bpos
        for s in (1, -1):
            bu = du * math.cos(0.9) - s * v * math.sin(0.9)
            bv = du * math.sin(0.9) * s + v * math.cos(0.9)
            arm += np.exp(-(bv / 0.03) ** 2) * (bu > 0) * (bu < 0.22)
    flake = np.maximum(flake, arm)
save_alpha("snowflake", np.clip(flake, 0, 1) * np.clip(1.2 - r, 0, 1) + 0.6 * np.exp(-(r / 0.12) ** 2))

# shard: sharp triangle (ice / rock chip), slightly beveled
tri = (y > -0.9) & (np.abs(x) < (y + 0.9) * 0.32) & (y < 0.9)
edge = np.clip(((y + 0.9) * 0.32 - np.abs(x)) / 0.05, 0, 1)
shade = 0.75 + 0.25 * (x > 0)
save_alpha("shard", tri * edge, np.stack([shade, shade, shade], -1))

# swirl: 3-arm spiral, soft edges, fades out at the rim and in the eye
sw = np.zeros_like(r)
for k in range(3):
    phase = ang - (r * 7.0) + k * 2 * math.pi / 3
    sw += (0.5 + 0.5 * np.cos(phase)) ** 6
sw = sw * np.clip(1 - r, 0, 1) ** 0.6 * np.clip((r - 0.08) / 0.2, 0, 1)
sw += 0.35 * np.exp(-((r - 0.9) / 0.05) ** 2)
save_alpha("swirl", np.clip(sw, 0, 1) * (r < 1))

# wisp: curly ghostly tendril (soft, noisy)
n = fbm(N, 11, 4, 3)
t = (x + 1) / 2
curve = 0.35 * np.sin(t * 5.5) * (1 - t)
w = np.exp(-((y - curve) / (0.08 + 0.22 * (1 - t))) ** 2) * np.clip(1 - np.abs(x), 0, 1) ** 0.7
save_alpha("wisp", np.clip(w * (0.6 + 0.8 * n), 0, 1))

# smoke: 2x2 flipbook of noisy puffs (512x512), slight self-shadow in RGB
S = 512; H = S // 2
alpha = np.zeros((S, S)); shade = np.zeros((S, S))
xx, yy = grid(H)
rr = np.sqrt(xx * xx + yy * yy)
for i in range(4):
    nz = fbm(H, 100 + i * 7, 5, 3)
    puff = np.clip(1 - rr * (0.55 + 0.55 * nz), 0, 1) ** 0.9
    puff = np.clip(puff * (0.7 + 1.1 * nz), 0, 1) * np.clip((0.95 - rr) / 0.35, 0, 1) ** 1.5
    lit = np.clip(0.75 + 0.35 * (-xx * 0.5 - yy * 0.7) + 0.2 * (nz - 0.5), 0.45, 1.0)
    oy, ox = (i // 2) * H, (i % 2) * H
    alpha[oy:oy + H, ox:ox + H] = puff
    shade[oy:oy + H, ox:ox + H] = lit
save_alpha("smoke", alpha, np.stack([shade, shade, shade], -1))

# brick_wall: stone-brick tile, 512x256 (4 bricks x 4 rows), opaque, RGB colour baked
W2, H2 = 512, 256
yy2, xx2 = np.mgrid[0:H2, 0:W2].astype(float)
row = (yy2 // 64).astype(int)
off = np.where(row % 2 == 0, 0, 64)
bx = ((xx2 + off) % 128)
by = yy2 % 64
mortar = (bx < 6) | (by < 6)
bevel = np.clip(np.minimum(np.minimum(bx - 6, 128 - bx), np.minimum(by - 6, 64 - by)) / 8, 0, 1)
brick_id = ((xx2 + off) // 128 + row * 7).astype(int)
tint = (np.sin(brick_id * 12.9898) * 43758.5453) % 1.0
nz = fbm(512, 77, 5, 8)[:H2, :W2]
base = np.stack([0.70 + 0.12 * tint, 0.33 + 0.06 * tint, 0.22 + 0.04 * tint], -1)
base *= (0.82 + 0.3 * nz)[..., None]
light = 0.75 + 0.25 * bevel
top_hi = np.clip(1 - by / 14, 0, 1) * 0.2
col = base * light[..., None] + top_hi[..., None]
mort = np.stack([0.80, 0.74, 0.62], -1) * (0.85 + 0.2 * nz)[..., None]
col = np.where(mortar[..., None], mort, col)
img = np.zeros((H2, W2, 4), np.uint8)
img[..., :3] = np.clip(col * 255, 0, 255).astype(np.uint8)
img[..., 3] = 255
Image.fromarray(img, "RGBA").save(os.path.join(OUT, "brick_wall.png"))
print("brick_wall")

# preview sheet
names = ["glow", "spark", "ring", "star", "snowflake", "shard", "swirl", "wisp", "smoke"]
sheet = Image.new("RGBA", (len(names) * 140 + 10, 150), (30, 30, 40, 255))
for i, nm in enumerate(names):
    im = Image.open(os.path.join(OUT, nm + ".png")).resize((128, 128))
    sheet.alpha_composite(im, (10 + i * 140, 11))
if len(sys.argv) > 2:
    sheet.save(sys.argv[2])
