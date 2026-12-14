"""Procedural ability sound effects (numpy only). Writes 44.1 kHz mono 16-bit WAVs.
usage: python3 gen_ability_sounds.py <out_dir>

Timings follow the ability tuning in Assets/Scripts/Sim/Content.cs:
  Ghost 1.25s phase, Haunt projectile ~0.56s + 3s blind, Lurch 0.42s dash, Wall projectile ~0.5s + 5s wall,
  Slow instant slam, Vortex (Quake) 2.5s pull aura.
"""
import math, os, sys, wave
import numpy as np

SR = 44100
OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(1234)


# ---------------- building blocks ----------------
def t_axis(dur):
    return np.arange(int(SR * dur)) / SR


def noise(dur):
    return rng.uniform(-1, 1, int(SR * dur))


def biquad(x, kind, freq, q=0.707):
    """RBJ biquad; freq may be a scalar or a per-sample array (time-varying filter)."""
    n = len(x)
    f = np.broadcast_to(np.asarray(freq, dtype=float), (n,))
    y = np.zeros(n)
    x1 = x2 = y1 = y2 = 0.0
    for i in range(n):
        w0 = 2 * math.pi * min(f[i], SR * 0.45) / SR
        cw, sw = math.cos(w0), math.sin(w0)
        alpha = sw / (2 * q)
        if kind == "lp":
            b0, b1, b2 = (1 - cw) / 2, 1 - cw, (1 - cw) / 2
        elif kind == "hp":
            b0, b1, b2 = (1 + cw) / 2, -(1 + cw), (1 + cw) / 2
        else:  # band-pass, constant peak gain
            b0, b1, b2 = alpha, 0.0, -alpha
        a0, a1, a2 = 1 + alpha, -2 * cw, 1 - alpha
        yi = (b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1 = x1, x[i]
        y2, y1 = y1, yi
        y[i] = yi
    return y


def osc(freq, dur, shape="sine", phase=0.0):
    """Oscillator with per-sample frequency (array or scalar)."""
    n = int(SR * dur)
    f = np.broadcast_to(np.asarray(freq, dtype=float), (n,))
    ph = phase + 2 * np.pi * np.cumsum(f) / SR
    if shape == "sine":
        return np.sin(ph)
    if shape == "tri":
        return 2 / np.pi * np.arcsin(np.sin(ph))
    if shape == "saw":
        return 2 * ((ph / (2 * np.pi)) % 1.0) - 1
    if shape == "square":
        return np.sign(np.sin(ph))
    raise ValueError(shape)


def env_ad(dur, attack, decay_pow=1.0, release=None):
    """Linear attack, then power-curve decay to 0 at the end."""
    t = t_axis(dur)
    e = np.minimum(1.0, t / max(attack, 1e-4))
    tail = np.clip((t - attack) / max(dur - attack, 1e-4), 0, 1)
    e *= (1 - tail) ** decay_pow
    return e


def env_exp(dur, attack, tau):
    t = t_axis(dur)
    return np.minimum(1.0, t / max(attack, 1e-4)) * np.exp(-t / tau)


def fade(x, fin=0.005, fout=0.02):
    x = x.copy()
    a, b = int(SR * fin), int(SR * fout)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x


def pad(x, dur):
    n = int(SR * dur)
    return np.pad(x, (0, max(0, n - len(x))))[:n]


def at(x, offset, dur):
    """Place x starting at `offset` seconds inside a buffer of `dur` seconds."""
    buf = np.zeros(int(SR * dur))
    s = int(SR * offset)
    e = min(len(buf), s + len(x))
    buf[s:e] += x[:e - s]
    return buf


def echo(x, delay, fb, taps=4):
    y = x.copy()
    d = int(SR * delay)
    for k in range(1, taps + 1):
        if d * k >= len(x): break
        y[d * k:] += x[:-d * k] * (fb ** k)
    return y


def norm(x, peak=0.89):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def soft(x, drive=1.5):
    return np.tanh(x * drive) / np.tanh(drive)


def save(name, x, peak=0.89):
    x = norm(fade(x), peak)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32000).astype("<i2").tobytes())
    print(f"{name:16s} {len(x) / SR:.2f}s")


# ======================= GHAST =======================
# Q  Ghost: 1.25s phase. Airy "ooOOoo" swell with a shimmering detuned chord gliding up, then fading out.
d = 1.35
t = t_axis(d)
glide = 1 + 0.25 * np.clip(t / 0.5, 0, 1)
vib = 1 + 0.012 * np.sin(2 * np.pi * 5.5 * t)
chord = sum(osc(f * glide * vib * (1 + det), d, "sine") * g
            for f, det, g in [(392, 0, 1), (392, 0.008, 0.7), (587, -0.004, 0.5), (784, 0.006, 0.3), (1175, 0, 0.15)])
air = biquad(noise(d), "bp", 900 + 1400 * np.clip(t / 0.4, 0, 1), q=1.4) * 1.6
swell = np.minimum(1, t / 0.18) * np.clip((d - t) / (d - 0.35), 0, 1) ** 1.6
ghost = (chord * 0.5 + air) * swell
ghost = echo(ghost, 0.11, 0.35, 5)
save("Ghost_cast", ghost)

# E  Haunt cast: spooky "whooo" — a wobbling whistle that dips as the orb flies (~0.56s).
d = 0.6
t = t_axis(d)
f = 1100 * np.exp(-t * 1.2) * (1 + 0.05 * np.sin(2 * np.pi * 11 * t))
whistle = osc(f, d, "sine") + 0.35 * osc(f * 1.5, d, "tri")
breath = biquad(noise(d), "bp", f * 1.1, q=3) * 1.2
haunt_cast = (whistle * 0.6 + breath) * env_ad(d, 0.03, 1.4)
save("Haunt_cast", echo(haunt_cast, 0.08, 0.3, 3))

# E  Haunt impact: blinding curse — dissonant bell cluster (tritone) + reversed swell + soft thud, ringing tail.
d = 1.4
t = t_axis(d)
bells = sum(np.sin(2 * np.pi * fr * t) * np.exp(-t / tau) * g
            for fr, tau, g in [(523, 0.6, 1), (740, 0.5, 0.8), (1046, 0.35, 0.5), (1480, 0.25, 0.4), (2093, 0.15, 0.25)])
bells *= 1 + 0.3 * np.sin(2 * np.pi * 7 * t)      # tremolo wobble
rev = biquad(noise(0.25), "bp", np.linspace(400, 3000, int(SR * 0.25)), q=2) * np.linspace(0, 1, int(SR * 0.25)) ** 2
thud = osc(110 * np.exp(-t * 4), d, "sine") * env_exp(d, 0.002, 0.08)
haunt_hit = at(rev * 0.8, 0, d) + at(bells * 0.6 + thud * 0.9, 0.22, d)
save("Haunt_impact", echo(haunt_hit, 0.13, 0.35, 5))

# R  Lurch: 0.42s unstoppable dash — whoosh with a fast rising band-pass and a zippy sine, then a scuff stop.
d = 0.62
t = t_axis(d)
sweep = 500 + 4500 * np.clip(t / 0.42, 0, 1) ** 1.5
whoosh = biquad(noise(d), "bp", sweep, q=1.8) * 2.2
zip_ = osc(300 + 1800 * np.clip(t / 0.42, 0, 1), d, "tri") * 0.18
body = (whoosh + zip_) * np.minimum(1, t / 0.04) * np.clip((0.46 - t) / 0.1, 0, 1)
scuff = biquad(noise(0.16), "lp", 1200) * env_exp(0.16, 0.002, 0.04) * 1.6
lurch = body + at(scuff, 0.42, d)
save("Lurch_cast", lurch)

# ======================= WHELM =======================
# Q  Wall cast: heavy overhand throw — a low, chunky swoosh (~0.3s).
d = 0.34
t = t_axis(d)
swoosh = biquad(noise(d), "bp", 250 + 900 * np.sin(np.pi * np.clip(t / d, 0, 1)), q=1.2) * 2.4
grunt = osc(140 * (1 - 0.3 * t / d), d, "saw") * 0.12
wall_cast = (swoosh + biquad(grunt, "lp", 600)) * np.sin(np.pi * np.clip(t / d, 0, 1)) ** 1.2
save("Wall_cast", wall_cast)

# Q  Wall impact: barrier slams up — stone thump + gravelly grind rising, then a solid "thunk".
d = 0.85
t = t_axis(d)
thump = osc(70 * np.exp(-t * 3) + 35, d, "sine") * env_exp(d, 0.002, 0.18) * 1.2
grains = np.zeros(int(SR * d))
for _ in range(90):                                   # crunchy gravel clicks over the first 0.45s
    s = int(rng.uniform(0, 0.45) * SR)
    ln = int(rng.uniform(0.004, 0.02) * SR)
    grains[s:s + ln] += rng.uniform(-1, 1, len(grains[s:s + ln])) * np.exp(-np.arange(len(grains[s:s + ln])) / (ln * 0.3)) * rng.uniform(0.3, 1)
grains = biquad(grains, "bp", 1400, q=0.8) * 1.4
grind = biquad(noise(d), "bp", 300 + 500 * np.clip(t / 0.4, 0, 1), q=2) * env_ad(d, 0.05, 2.5) * 1.3
thunk = at(osc(95, 0.25, "sine") * env_exp(0.25, 0.001, 0.05), 0.42, d)
wall_hit = soft(thump + grains + grind + thunk * 0.8, 1.6)
save("Wall_impact", wall_hit)

# Q  Wall expire (after 5s): the barrier crumbles — scattered pebbles + a soft collapse.
d = 0.7
grains = np.zeros(int(SR * d))
for _ in range(60):
    s = int((rng.uniform(0, 1) ** 1.8) * 0.55 * SR)
    ln = int(rng.uniform(0.003, 0.015) * SR)
    g = grains[s:s + ln]
    grains[s:s + ln] += rng.uniform(-1, 1, len(g)) * np.exp(-np.arange(len(g)) / (ln * 0.3)) * rng.uniform(0.2, 1)
crumble = biquad(grains, "bp", 2200, q=0.7) + biquad(noise(d), "lp", 500) * env_exp(d, 0.01, 0.15) * 0.8
save("Wall_expire", crumble, peak=0.7)

# E  Slow: ground slam that freezes — deep impact + crack + shimmering ice shatter (instant, 1.5s slow).
d = 1.2
t = t_axis(d)
boom = osc(55 * np.exp(-t * 5) + 40, d, "sine") * env_exp(d, 0.002, 0.2) * 1.4
crack = biquad(noise(0.12), "hp", 2000) * env_exp(0.12, 0.0005, 0.02) * 1.5
shatter = np.zeros(int(SR * d))
for _ in range(40):                                   # glassy ice tinkles
    s = int(rng.uniform(0.02, 0.6) * SR)
    fr = rng.uniform(2500, 7000)
    ln = int(rng.uniform(0.05, 0.25) * SR)
    tt = np.arange(min(ln, len(shatter) - s)) / SR
    shatter[s:s + len(tt)] += np.sin(2 * np.pi * fr * tt) * np.exp(-tt / rng.uniform(0.02, 0.08)) * rng.uniform(0.2, 0.7)
frost = biquad(noise(d), "hp", 6000) * env_exp(d, 0.02, 0.35) * 0.6
slow = soft(boom + at(crack, 0.005, d) + shatter * 0.5 + frost, 1.3)
save("Slow_cast", echo(slow, 0.07, 0.25, 3))

# R  Vortex (Quake): 2.5s pull aura — a swirling wind whose filter whirls faster and faster, over a rising hum.
d = 2.6
t = t_axis(d)
whirl_rate = 2.0 + 5.0 * (t / d)                      # Hz, accelerating
whirl_phase = 2 * np.pi * np.cumsum(whirl_rate) / SR
center = 700 + 450 * np.sin(whirl_phase)
wind = biquad(noise(d), "bp", center, q=2.5) * 2.6
wind2 = biquad(noise(d), "bp", 1600 + 600 * np.sin(whirl_phase + 2.1), q=4) * 1.2
hum = osc(70 + 35 * (t / d), d, "saw")
hum = biquad(hum, "lp", 300) * 0.5 * (1 + 0.4 * np.sin(whirl_phase))
shape = np.minimum(1, t / 0.25) * np.clip((d - t) / 0.4, 0, 1)
vortex = (wind + wind2 + hum) * shape
save("Quake_cast", vortex)

# UI: pressed an ability that is still on cooldown — a soft, low double "bonk".
d = 0.16
t = t_axis(d)
bonk = osc(220 * np.exp(-t * 3), d, "tri") * (np.exp(-t / 0.03) + at(np.exp(-t_axis(0.08) / 0.03), 0.07, d))
save("Ability_denied", biquad(bonk, "lp", 1800), peak=0.5)
