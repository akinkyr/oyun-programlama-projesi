"""Procedural menu sounds (numpy only): confirm, cancel, browse swoosh, countdown tick, FIGHT impact, click.
Writes 44.1 kHz mono 16-bit WAVs. usage: python3 gen_menu_sounds.py <out_dir>"""
import math, os, sys, wave
import numpy as np

SR = 44100
OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(4321)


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




# ======================= MENU =======================
# Confirm: bright metallic "shing" (inharmonic partials) on top of a punchy low thump.
d = 0.9
t = t_axis(d)
shing = sum(osc(f, d) * a for f, a in [(1870, 1.0), (2630, 0.7), (3410, 0.5), (5120, 0.3), (1245, 0.5)])
shing *= env_exp(d, 0.002, 0.28)
scrape = biquad(noise(d), "hp", 4500) * env_exp(d, 0.001, 0.05) * 0.6
thump = osc(np.linspace(180, 55, len(t)), d) * env_exp(d, 0.002, 0.09) * 1.6
save("ui_confirm", soft(shing * 0.5 + scrape + thump, 1.4))

# Cancel: short descending two-tone blip with a soft whoosh down.
d = 0.42
t = t_axis(d)
tone = osc(np.where(t < 0.1, 660, 440), d, "tri") * env_ad(d, 0.004, 1.6)
whoosh = biquad(noise(d), "bp", np.linspace(2500, 500, len(t)), 1.2) * env_ad(d, 0.03, 1.5) * 1.4
save("ui_cancel", tone * 0.7 + whoosh, 0.75)

# Swoosh: quick band-passed noise sweep for browsing.
d = 0.32
t = t_axis(d)
sw = biquad(noise(d), "bp", np.linspace(700, 4200, len(t)) ** 1.0, 1.6) * np.sin(np.pi * np.clip(t / d, 0, 1)) ** 1.5
save("ui_swoosh", sw, 0.7)

# Countdown tick: woody click + short pitched ping.
d = 0.22
t = t_axis(d)
click = biquad(noise(d), "bp", 2200, 3.0) * env_exp(d, 0.0005, 0.012) * 2.5
ping = (osc(1320, d) + 0.4 * osc(2640, d)) * env_exp(d, 0.001, 0.06)
save("ui_tick", click + ping * 0.6, 0.8)

# FIGHT: huge impact — sub drop, noise crack, metallic ring and a rumbling tail.
d = 2.2
t = t_axis(d)
sub = osc(np.linspace(110, 32, len(t)) , d) * env_exp(d, 0.003, 0.5) * 1.6
crack = biquad(noise(d), "lp", np.linspace(9000, 600, len(t))) * env_exp(d, 0.001, 0.12) * 1.3
ring = sum(osc(f, d) * a for f, a in [(392, 1.0), (587, 0.6), (784, 0.5), (1175, 0.3)]) * env_exp(d, 0.002, 0.7) * 0.35
rumble = biquad(noise(d), "lp", 160) * env_ad(d, 0.05, 2.0) * 2.5
save("ui_fight", echo(soft(sub + crack + ring + rumble, 2.0), 0.11, 0.3, 3))

# Click: tiny soft UI click for title buttons.
d = 0.09
click = biquad(noise(d), "bp", 3000, 2.5) * env_exp(d, 0.0003, 0.008) * 2 + osc(900, d) * env_exp(d, 0.001, 0.02) * 0.5
save("ui_click", click, 0.6)
