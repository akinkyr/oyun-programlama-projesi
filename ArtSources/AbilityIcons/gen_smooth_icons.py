"""Smooth (non-pixel) ability icons as SVG, rendered to 256x256 PNG with rsvg-convert.
usage: gen_smooth_icons.py <out_dir> <svg_dir>"""
import math, os, subprocess, sys

OUT, SVG_DIR = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
os.makedirs(SVG_DIR, exist_ok=True)
S = 256


def frame(defs, body, c_in, c_out, rim):
    """Common icon chrome: rounded tile, radial bg, vignette, gloss, bevel rim."""
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="{S}" height="{S}" viewBox="0 0 {S} {S}">
<defs>
  <radialGradient id="bg" cx="50%" cy="38%" r="75%">
    <stop offset="0" stop-color="{c_in}"/><stop offset="1" stop-color="{c_out}"/>
  </radialGradient>
  <radialGradient id="vig" cx="50%" cy="50%" r="72%">
    <stop offset="0.6" stop-color="#000" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity="0.55"/>
  </radialGradient>
  <linearGradient id="gloss" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="#fff" stop-opacity="0.22"/><stop offset="1" stop-color="#fff" stop-opacity="0"/>
  </linearGradient>
  <linearGradient id="rim" x1="0" y1="0" x2="0" y2="1">
    <stop offset="0" stop-color="{rim}"/><stop offset="1" stop-color="#000" stop-opacity="0.6"/>
  </linearGradient>
  <filter id="glow" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="7"/></filter>
  <filter id="soft" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="3"/></filter>
  <filter id="shadow" x="-30%" y="-30%" width="160%" height="160%">
    <feGaussianBlur in="SourceAlpha" stdDeviation="5"/><feOffset dx="0" dy="6" result="b"/>
    <feComponentTransfer><feFuncA type="linear" slope="0.55"/></feComponentTransfer>
    <feMerge><feMergeNode/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <clipPath id="tile"><rect x="6" y="6" width="244" height="244" rx="34"/></clipPath>
  {defs}
</defs>
<g clip-path="url(#tile)">
  <rect width="256" height="256" fill="url(#bg)"/>
  {body}
  <rect width="256" height="256" fill="url(#vig)"/>
  <path d="M6,40 Q6,6 40,6 L216,6 Q250,6 250,40 L250,92 Q128,128 6,92 Z" fill="url(#gloss)"/>
</g>
<rect x="6" y="6" width="244" height="244" rx="34" fill="none" stroke="#0b0914" stroke-width="8"/>
<rect x="12" y="12" width="232" height="232" rx="29" fill="none" stroke="url(#rim)" stroke-width="3" stroke-opacity="0.8"/>
</svg>"""


def ghost_path(x, y, s=1.0):
    """Cute ghost: dome head + wavy tail. (x, y) = top-left-ish anchor, width ~110*s."""
    def p(px, py):
        return f"{x + px * s:.1f},{y + py * s:.1f}"
    return (f"M{p(0, 150)} L{p(0, 55)} C{p(0, 0)} {p(110, 0)} {p(110, 55)} L{p(110, 150)} "
            f"Q{p(96, 172)} {p(82, 150)} Q{p(68, 128)} {p(55, 150)} Q{p(41, 172)} {p(27, 150)} "
            f"Q{p(14, 128)} {p(0, 150)} Z")


def ghost_face(x, y, s=1.0, angry=False):
    def q(v): return v * s
    eyes = ""
    for ex in (35, 75):
        eyes += (f'<ellipse cx="{x + q(ex):.1f}" cy="{y + q(62):.1f}" rx="{q(10):.1f}" ry="{q(14):.1f}" fill="#1a1230"/>'
                 f'<circle cx="{x + q(ex - 3):.1f}" cy="{y + q(56):.1f}" r="{q(4):.1f}" fill="#fff"/>')
    brows = ""
    if angry:
        brows = (f'<path d="M{x + q(22):.1f},{y + q(40):.1f} L{x + q(46):.1f},{y + q(50):.1f}" stroke="#1a1230" stroke-width="{q(6):.1f}" stroke-linecap="round"/>'
                 f'<path d="M{x + q(88):.1f},{y + q(40):.1f} L{x + q(64):.1f},{y + q(50):.1f}" stroke="#1a1230" stroke-width="{q(6):.1f}" stroke-linecap="round"/>')
        mouth = f'<path d="M{x + q(44):.1f},{y + q(94):.1f} L{x + q(66):.1f},{y + q(94):.1f}" stroke="#1a1230" stroke-width="{q(6):.1f}" stroke-linecap="round"/>'
    else:
        mouth = f'<path d="M{x + q(45):.1f},{y + q(90):.1f} Q{x + q(55):.1f},{y + q(100):.1f} {x + q(65):.1f},{y + q(90):.1f}" stroke="#1a1230" stroke-width="{q(5):.1f}" fill="none" stroke-linecap="round"/>'
    blush = (f'<ellipse cx="{x + q(20):.1f}" cy="{y + q(82):.1f}" rx="{q(9):.1f}" ry="{q(5):.1f}" fill="#ff8fb8" opacity="0.7"/>'
             f'<ellipse cx="{x + q(90):.1f}" cy="{y + q(82):.1f}" rx="{q(9):.1f}" ry="{q(5):.1f}" fill="#ff8fb8" opacity="0.7"/>')
    return eyes + brows + mouth + (blush if not angry else "")


GHOST_GRAD = """<linearGradient id="gh" x1="0" y1="0" x2="1" y2="1">
  <stop offset="0" stop-color="#ffffff"/><stop offset="0.6" stop-color="#d8f3ff"/><stop offset="1" stop-color="#8fcff2"/>
</linearGradient>"""

svgs = {}

# ---------------- GHOST (Ghast Q): phasing through a stone wall ----------------
bricks = ""
for row in range(7):
    y = 28 + row * 30
    off = 0 if row % 2 == 0 else -22
    for k in range(3):
        x = 168 + off + k * 44
        bricks += f'<rect x="{x}" y="{y}" width="40" height="26" rx="5" fill="url(#stone)"/>'
        bricks += f'<rect x="{x + 3}" y="{y + 3}" width="34" height="5" rx="2.5" fill="#fff" opacity="0.18"/>'
gx, gy = 84, 52
svgs["Ghost"] = frame(
    GHOST_GRAD + """
<linearGradient id="stone" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9a97b4"/><stop offset="1" stop-color="#5a5674"/></linearGradient>
<clipPath id="outside"><rect x="0" y="0" width="166" height="256"/></clipPath>
<clipPath id="inside"><rect x="166" y="0" width="90" height="256"/></clipPath>""",
    f"""
<rect x="166" y="0" width="90" height="256" fill="#2a2440"/>
{bricks}
<rect x="160" y="0" width="10" height="256" fill="#000" opacity="0.35" filter="url(#soft)"/>
<path d="{ghost_path(gx - 52, gy + 6)}" fill="#9fe4ff" opacity="0.12"/>
<path d="{ghost_path(gx - 28, gy + 3)}" fill="#9fe4ff" opacity="0.22"/>
<path d="{ghost_path(gx, gy)}" fill="#7fdcff" opacity="0.65" filter="url(#glow)"/>
<g clip-path="url(#outside)" filter="url(#shadow)"><path d="{ghost_path(gx, gy)}" fill="url(#gh)"/></g>
<g clip-path="url(#inside)"><path d="{ghost_path(gx, gy)}" fill="url(#gh)" opacity="0.38"/></g>
<ellipse cx="{gx + 30}" cy="{gy + 24}" rx="16" ry="9" fill="#fff" opacity="0.8" transform="rotate(-30 {gx + 30} {gy + 24})"/>
{ghost_face(gx, gy)}
""", "#8a6dff", "#160c36", "#c7b6ff")

# ---------------- HAUNT (Ghast E): blinded eye ----------------
wisps = ""
for (d, w, op) in [("M20,70 C60,40 70,100 110,70", 10, 0.55), ("M150,200 C190,170 200,230 240,195", 12, 0.55),
                   ("M30,210 C60,180 90,230 120,205", 8, 0.4), ("M140,50 C170,25 200,70 236,40", 8, 0.4)]:
    wisps += f'<path d="{d}" stroke="#c77dff" stroke-width="{w}" fill="none" stroke-linecap="round" opacity="{op}" filter="url(#soft)"/>'
svgs["Haunt"] = frame(
    """<linearGradient id="sclera" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset="1" stop-color="#cbbde6"/></linearGradient>
<radialGradient id="iris" cx="45%" cy="40%" r="60%"><stop offset="0" stop-color="#e3a6ff"/><stop offset="0.55" stop-color="#9b3fe0"/><stop offset="1" stop-color="#4a1580"/></radialGradient>
<linearGradient id="slash" x1="0" y1="1" x2="1" y2="0"><stop offset="0" stop-color="#ff3d8b"/><stop offset="1" stop-color="#ffb3d1"/></linearGradient>
<clipPath id="eyeclip"><path d="M26,128 Q128,38 230,128 Q128,218 26,128 Z"/></clipPath>
<radialGradient id="fog" cx="50%" cy="80%" r="60%"><stop offset="0" stop-color="#7a2bbf" stop-opacity="0.75"/><stop offset="1" stop-color="#7a2bbf" stop-opacity="0"/></radialGradient>""",
    f"""
{wisps}
<path d="M26,128 Q128,38 230,128 Q128,218 26,128 Z" fill="#000" opacity="0.4" filter="url(#glow)"/>
<path d="M26,128 Q128,38 230,128 Q128,218 26,128 Z" fill="url(#sclera)"/>
<g clip-path="url(#eyeclip)">
  <circle cx="128" cy="128" r="46" fill="url(#iris)"/>
  <circle cx="128" cy="128" r="20" fill="#12061f"/>
  <circle cx="112" cy="110" r="11" fill="#fff" opacity="0.9"/>
  <circle cx="142" cy="144" r="5" fill="#fff" opacity="0.6"/>
  <rect x="0" y="120" width="256" height="136" fill="url(#fog)"/>
</g>
<path d="M26,128 Q128,38 230,128 Q128,218 26,128 Z" fill="none" stroke="#1a0b2e" stroke-width="7"/>
<path d="M60,90 L44,70 M100,72 L94,48 M156,72 L162,48 M196,90 L212,70" stroke="#1a0b2e" stroke-width="7" stroke-linecap="round"/>
<path d="M50,214 L206,42" stroke="#ff3d8b" stroke-width="30" stroke-linecap="round" opacity="0.5" filter="url(#glow)"/>
<path d="M50,214 L206,42" stroke="#1a0b2e" stroke-width="30" stroke-linecap="round"/>
<path d="M50,214 L206,42" stroke="url(#slash)" stroke-width="18" stroke-linecap="round"/>
<path d="M58,200 L196,48" stroke="#fff" stroke-width="4" stroke-linecap="round" opacity="0.55"/>
""", "#9a3fd0", "#1d0830", "#e0a8ff")

# ---------------- LURCH (Ghast R): dash ----------------
lines = ""
for (y, x0, x1, w) in [(80, 14, 92, 10), (118, 6, 80, 12), (156, 18, 88, 10), (190, 34, 96, 8)]:
    lines += f'<path d="M{x0},{y} L{x1},{y}" stroke="url(#speed)" stroke-width="{w}" stroke-linecap="round"/>'
gx, gy, sc = 92, 48, 0.95
gpath = ghost_path(0, 0, sc)
svgs["Lurch"] = frame(
    GHOST_GRAD + """
<linearGradient id="speed" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#bff6ff" stop-opacity="0"/><stop offset="1" stop-color="#e8fdff"/></linearGradient>
<linearGradient id="chev" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#ffd23d"/><stop offset="1" stop-color="#fff3a0"/></linearGradient>""",
    f"""
{lines}
<g transform="translate({gx - 40},{gy + 14}) rotate(20 52 80)" opacity="0.18"><path d="{gpath}" fill="#bff6ff"/></g>
<g transform="translate({gx - 20},{gy + 7}) rotate(20 52 80)" opacity="0.3"><path d="{gpath}" fill="#bff6ff"/></g>
<g transform="translate({gx},{gy}) rotate(20 52 80)">
  <path d="{gpath}" fill="#7fe8ff" opacity="0.6" filter="url(#glow)"/>
  <path d="{gpath}" fill="url(#gh)" filter="url(#shadow)"/>
  <ellipse cx="28" cy="22" rx="14" ry="8" fill="#fff" opacity="0.85" transform="rotate(-30 28 22)"/>
  {ghost_face(0, 0, sc, angry=True)}
</g>
<g stroke-linecap="round" stroke-linejoin="round" fill="none">
  <path d="M196,170 L222,194 L196,218" stroke="#0b2a3a" stroke-width="20"/>
  <path d="M168,170 L194,194 L168,218" stroke="#0b2a3a" stroke-width="20"/>
  <path d="M196,170 L222,194 L196,218" stroke="url(#chev)" stroke-width="11"/>
  <path d="M168,170 L194,194 L168,218" stroke="url(#chev)" stroke-width="11"/>
</g>
""", "#2fb5d6", "#08263f", "#a8f0ff")

# ---------------- WALL (Whelm Q): brick wall ----------------
bricks = ""
for row in range(5):
    y = 50 + row * 34
    off = 0 if row % 2 == 0 else -28
    for k in range(5):
        x = 30 + off + k * 56
        w = 52
        x0, x1 = max(x, 30), min(x + w, 226)
        if x1 - x0 < 12:
            continue
        bricks += f'<rect x="{x0}" y="{y}" width="{x1 - x0}" height="30" rx="5" fill="url(#brick)"/>'
        bricks += f'<rect x="{x0 + 4}" y="{y + 3}" width="{x1 - x0 - 8}" height="6" rx="3" fill="#ffd2a8" opacity="0.35"/>'
dust = ""
for (cx, cy, r, op) in [(30, 226, 20, 0.5), (60, 236, 16, 0.4), (200, 230, 22, 0.5), (230, 222, 14, 0.4), (128, 240, 18, 0.3)]:
    dust += f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="#e9d6b4" opacity="{op}" filter="url(#soft)"/>'
svgs["Wall"] = frame(
    """<linearGradient id="brick" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ef7a47"/><stop offset="1" stop-color="#9a3520"/></linearGradient>
<linearGradient id="mortar" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#efe0c2"/><stop offset="1" stop-color="#b69c78"/></linearGradient>""",
    f"""
<rect x="30" y="54" width="196" height="170" rx="8" fill="#000" opacity="0.5" filter="url(#glow)"/>
<rect x="26" y="46" width="204" height="178" rx="10" fill="url(#mortar)"/>
{bricks}
<path d="M150,118 L160,134 L152,146 L164,160" stroke="#5a1d10" stroke-width="3" fill="none" stroke-linecap="round" opacity="0.7"/>
<rect x="26" y="46" width="204" height="178" rx="10" fill="none" stroke="#2a1208" stroke-width="6"/>
{dust}
""", "#5c84b0", "#131f33", "#b6d2f0")

# ---------------- SLOW (Whelm E): ice fist slamming the ground ----------------
shards = ""
for (bx, h, w, lean) in [(28, 70, 22, -14), (58, 46, 16, -8), (198, 50, 16, 8), (226, 74, 22, 14)]:
    shards += (f'<path d="M{bx - w / 2},212 L{bx + lean},{212 - h} L{bx + w / 2},212 Z" fill="url(#ice)" stroke="#0b2440" stroke-width="4" stroke-linejoin="round"/>'
               f'<path d="M{bx - w / 2 + 4},210 L{bx + lean},{216 - h}" stroke="#fff" stroke-width="3" opacity="0.7"/>')
spark = ""
for (cx, cy, r) in [(44, 60, 9), (214, 52, 11), (30, 128, 6), (226, 124, 7)]:
    spark += f'<path d="M{cx},{cy - r} L{cx + r * 0.25},{cy - r * 0.25} L{cx + r},{cy} L{cx + r * 0.25},{cy + r * 0.25} L{cx},{cy + r} L{cx - r * 0.25},{cy + r * 0.25} L{cx - r},{cy} L{cx - r * 0.25},{cy - r * 0.25} Z" fill="#fff" opacity="0.9"/>'
fist = """
<rect x="98" y="-10" width="60" height="66" rx="10" fill="url(#ice)"/>
<rect x="92" y="48" width="72" height="16" rx="8" fill="#5fb6e8"/>
<rect x="74" y="60" width="108" height="92" rx="26" fill="url(#ice)"/>
<rect x="74" y="128" width="28" height="56" rx="14" fill="url(#ice)"/>
<rect x="101" y="132" width="28" height="58" rx="14" fill="url(#ice)"/>
<rect x="128" y="132" width="28" height="58" rx="14" fill="url(#ice)"/>
<rect x="155" y="128" width="27" height="54" rx="13.5" fill="url(#ice)"/>
<rect x="80" y="98" width="70" height="26" rx="13" fill="#e9fbff"/>
"""
fist_outline = """
<g fill="none" stroke="#0b2440" stroke-width="8">
<rect x="98" y="-10" width="60" height="66" rx="10"/>
<rect x="74" y="60" width="108" height="92" rx="26"/>
<rect x="74" y="128" width="28" height="56" rx="14"/>
<rect x="101" y="132" width="28" height="58" rx="14"/>
<rect x="128" y="132" width="28" height="58" rx="14"/>
<rect x="155" y="128" width="27" height="54" rx="13.5"/>
</g>"""
svgs["Slow"] = frame(
    """<linearGradient id="ice" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#f2fdff"/><stop offset="0.5" stop-color="#9edcf7"/><stop offset="1" stop-color="#3f97d6"/></linearGradient>
<linearGradient id="ground" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#7d6a5c"/><stop offset="1" stop-color="#3a2e28"/></linearGradient>""",
    f"""
{spark}
<rect x="0" y="208" width="256" height="48" fill="url(#ground)"/>
<rect x="0" y="206" width="256" height="6" fill="#b5d9ea" opacity="0.6"/>
<ellipse cx="128" cy="210" rx="96" ry="18" fill="none" stroke="#bff3ff" stroke-width="6" opacity="0.8" filter="url(#soft)"/>
<path d="M128,212 L100,228 L82,222 L52,240 M128,212 L156,230 L176,224 L208,242 M128,212 L124,250" stroke="#dffaff" stroke-width="5" fill="none" stroke-linecap="round" stroke-linejoin="round"/>
<path d="M128,212 L100,228 L82,222 L52,240 M128,212 L156,230 L176,224 L208,242" stroke="#7fe0ff" stroke-width="12" fill="none" opacity="0.5" filter="url(#soft)"/>
{shards}
<g filter="url(#shadow)">{fist_outline}{fist}</g>
<path d="M110,6 L110,44 M90,82 L104,70 L120,78" stroke="#fff" stroke-width="5" fill="none" stroke-linecap="round" opacity="0.8"/>
<path d="M88,150 L88,170 M115,154 L115,176 M142,154 L142,176 M168,150 L168,168" stroke="#fff" stroke-width="4" stroke-linecap="round" opacity="0.6"/>
""", "#47a8e0", "#0a2140", "#c6ecff")

# ---------------- QUAKE / VORTEX (Whelm R): pulling spiral ----------------
def spiral(phase, arms_r=100, turns=1.35, steps=160):
    pts = []
    for i in range(steps + 1):
        t = i / steps
        a = phase + t * turns * 2 * math.pi
        r = 8 + t * arms_r
        pts.append((128 + math.cos(a) * r, 128 + math.sin(a) * r))
    return "M" + " L".join(f"{x:.1f},{y:.1f}" for x, y in pts)

arms = ""
for k in range(3):
    d = spiral(k * 2 * math.pi / 3)
    arms += f'<path d="{d}" stroke="#ff8a2a" stroke-width="18" fill="none" stroke-linecap="round" opacity="0.5" filter="url(#glow)"/>'
for k in range(3):
    d = spiral(k * 2 * math.pi / 3)
    arms += f'<path d="{d}" stroke="#2a0c06" stroke-width="15" fill="none" stroke-linecap="round"/>'
    arms += f'<path d="{d}" stroke="url(#swirl)" stroke-width="8" fill="none" stroke-linecap="round"/>'
arrows = ""
for ang in (0, 90, 180, 270):
    arrows += (f'<g transform="rotate({ang} 128 128)">'
               f'<path d="M128,46 L108,14 L148,14 Z" fill="url(#arrow)" stroke="#2a0c06" stroke-width="6" stroke-linejoin="round"/></g>')
debris = ""
for (a, r, s_) in [(20, 70, 5), (110, 88, 4), (200, 60, 6), (300, 95, 4), (250, 40, 3), (160, 100, 5)]:
    x = 128 + math.cos(math.radians(a)) * r
    y = 128 + math.sin(math.radians(a)) * r
    debris += f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{s_}" fill="#ffe2a8" opacity="0.85"/>'
svgs["Quake"] = frame(
    """<radialGradient id="swirl" cx="128" cy="128" r="115" gradientUnits="userSpaceOnUse">
  <stop offset="0" stop-color="#7a1d08"/><stop offset="0.45" stop-color="#ff7a1f"/><stop offset="1" stop-color="#ffe08a"/></radialGradient>
<radialGradient id="core" cx="50%" cy="50%" r="50%"><stop offset="0" stop-color="#000"/><stop offset="0.7" stop-color="#2a0a04"/><stop offset="1" stop-color="#ff6a1a"/></radialGradient>
<linearGradient id="arrow" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff6b0"/><stop offset="1" stop-color="#ffc21f"/></linearGradient>""",
    f"""
{arms}
<circle cx="128" cy="128" r="24" fill="url(#core)"/>
{debris}
{arrows}
""", "#a2452a", "#200a12", "#ffbf8a")

for name, svg in svgs.items():
    svg_path = os.path.join(SVG_DIR, name + ".svg")
    open(svg_path, "w").write(svg)
    subprocess.run(["rsvg-convert", "-w", str(S), "-h", str(S), "-o", os.path.join(OUT, name + ".png"), svg_path], check=True)
print("ok")
