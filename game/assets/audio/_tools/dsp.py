"""Small offline DSP toolbox for build_audio.py (numpy + scipy + soundfile)."""
import math, os
from fractions import Fraction
import numpy as np
import soundfile as sf
from scipy import signal

SR = 44100
LOG = []      # processing notes of the recipe being evaluated
SOURCES = []  # third-party files read by the recipe being evaluated
ROOT = None   # third_party root, set by the build script

def note(s):
    if s not in LOG: LOG.append(s)

def db2lin(db): return 10.0 ** (db / 20.0)
def lin2db(x): return 20.0 * math.log10(max(float(x), 1e-9))

def read(path, mono=True):
    d, sr = sf.read(path, dtype='float32', always_2d=True)
    d = d.astype(np.float64)
    if sr != SR:
        g = math.gcd(SR, sr)
        d = signal.resample_poly(d, SR // g, sr // g, axis=0)
    if mono: d = d.mean(axis=1)
    elif d.shape[1] == 1: d = np.repeat(d, 2, axis=1)
    return d

def peak(x): return float(np.max(np.abs(x))) if len(x) else 0.0
def mono(x): return x if x.ndim == 1 else x.mean(axis=1)
def stereo(x): return x if x.ndim == 2 else np.stack([x, x], axis=1)

def fade(x, fin=0.002, fout=0.02):
    x = x.copy(); n = len(x)
    a = min(int(fin * SR), n // 2); b = min(int(fout * SR), n // 2)
    if a > 0:
        r = np.linspace(0, 1, a)
        x[:a] = x[:a] * (r if x.ndim == 1 else r[:, None])
    if b > 0:
        r = np.linspace(1, 0, b)
        x[-b:] = x[-b:] * (r if x.ndim == 1 else r[:, None])
    return x

def trim(x, db=-46.0, pad=0.004, tail=0.03):
    """Cut leading/trailing audio below `db` relative to the peak."""
    e = np.abs(mono(x)); p = e.max() if len(e) else 0
    if p <= 0: return x
    idx = np.nonzero(e > p * db2lin(db))[0]
    a = max(0, idx[0] - int(pad * SR)); b = min(len(x), idx[-1] + int(tail * SR))
    if a > 0 or b < len(x): note('trim silence')
    return fade(x[a:b], 0.0015, min(0.02, (b - a) / SR / 4))

def pitch(x, r):
    if abs(r - 1) < 1e-3: return x
    note('pitch x%.2f' % r)
    f = Fraction(r).limit_denominator(64)
    return signal.resample_poly(x, f.denominator, f.numerator, axis=0)

def bend(x, r0, r1):
    """Time-varying playback rate from r0 to r1 (pitch glide)."""
    note('pitch glide %.2f->%.2f' % (r0, r1))
    n_out = int(len(x) / ((r0 + r1) / 2))
    pos = np.cumsum(np.linspace(r0, r1, n_out)); pos = pos[pos < len(x) - 1]
    return np.interp(pos, np.arange(len(x)), x)

def lp(x, fc, order=2):
    note('low-pass %d Hz' % fc)
    return signal.sosfilt(signal.butter(order, min(fc, SR * 0.45), 'low', fs=SR, output='sos'), x, axis=0)
def hp(x, fc, order=2):
    note('high-pass %d Hz' % fc)
    return signal.sosfilt(signal.butter(order, fc, 'high', fs=SR, output='sos'), x, axis=0)
def bp(x, lo, hi, order=2):
    return signal.sosfilt(signal.butter(order, [lo, min(hi, SR * 0.45)], 'band', fs=SR, output='sos'), x, axis=0)
def _q(x, fc, kind, order=2):   # filters without notes, for synth internals
    return signal.sosfilt(signal.butter(order, fc, kind, fs=SR, output='sos'), x, axis=0)

def rev(x):
    note('reverse'); return x[::-1].copy()
def gain(x, db): return x * db2lin(db)
def cut(x, t0=0.0, t1=None, fout=0.05):
    b = len(x) if t1 is None else min(len(x), int(t1 * SR))
    return fade(x[int(t0 * SR):b], 0.003, fout)

def mix(*parts):
    """parts: array or (array, delay_s[, gain_db]). Mono and stereo may be mixed.
    Every part is first levelled to the same loudest-window RMS, so gain_db is a true relative level."""
    ps = []
    for p in parts:
        if isinstance(p, tuple):
            x = p[0]; d = p[1] if len(p) > 1 else 0.0; g = p[2] if len(p) > 2 else 0.0
        else: x, d, g = p, 0.0, 0.0
        l = wrms_db(x, 0.1)
        if l > -100: g += -18.0 - l
        ps.append((x, int(d * SR), db2lin(g)))
    st = any(x.ndim == 2 for x, _, _ in ps)
    n = max(d + len(x) for x, d, _ in ps)
    out = np.zeros((n, 2)) if st else np.zeros(n)
    for x, d, g in ps:
        out[d:d + len(x)] += (stereo(x) if st else x) * g
    if len(ps) > 1: note('layered')
    return out

def cat(*xs, gap=0.0):
    out = []
    for i, x in enumerate(xs):
        out.append(x)
        if gap > 0 and i < len(xs) - 1: out.append(np.zeros(int(gap * SR)))
    note('sequenced'); return np.concatenate(out)

def reverb(x, t60=1.5, wet=0.3, pre=0.012, seed=1, bright=5000, tail=True):
    note('reverb %.1fs' % t60)
    rng = np.random.default_rng(seed)
    n = int(t60 * SR)
    t = np.arange(n) / SR
    xs = stereo(x); out = np.zeros((len(xs) + n + int(pre * SR), 2))
    for c in range(2):
        ir = rng.standard_normal(n) * np.exp(-6.9 * t / t60)
        ir = _q(ir, bright, 'low'); ir /= math.sqrt(np.sum(ir ** 2))
        w = signal.fftconvolve(xs[:, c], ir)
        out[int(pre * SR):int(pre * SR) + len(w), c] = w[:len(out) - int(pre * SR)]
    out *= wet; out[:len(xs)] += xs * (1 - wet * 0.5)
    if not tail: out = out[:len(xs)]
    return out if x.ndim == 2 else out.mean(axis=1)

def limiter(x, ceiling_db=-1.0, win=0.005):
    """Look-ahead peak limiter (gain riding, no clipping)."""
    from scipy.ndimage import minimum_filter1d, uniform_filter1d
    c = db2lin(ceiling_db); e = np.abs(x) if x.ndim == 1 else np.abs(x).max(axis=1)
    if e.max() <= c: return x
    note('peak limiter')
    g = np.minimum(1.0, c / np.maximum(e, 1e-9))
    w = max(3, int(win * SR)) | 1
    g = uniform_filter1d(minimum_filter1d(g, w), w)
    return x * (g if x.ndim == 1 else g[:, None])

def wrms_db(x, win=0.2):
    """RMS of the loudest `win` seconds (whole clip if shorter)."""
    m2 = mono(x) ** 2; w = int(win * SR)
    if len(m2) <= w: return lin2db(math.sqrt(m2.mean())) if len(m2) else -120.0
    c = np.concatenate([[0.0], np.cumsum(m2)])
    return lin2db(math.sqrt(np.max(c[w:] - c[:-w]) / w))

def rms_db(x): return lin2db(math.sqrt(np.mean(mono(x) ** 2))) if len(x) else -120.0

def lufs(x):
    """Integrated loudness, ITU-R BS.1770-4 (K-weighting, 400 ms blocks, absolute and relative gates)."""
    xs = stereo(x)
    if len(xs) < int(0.4 * SR): return None
    def biquad(b, a): return np.array([[b[0] / a[0], b[1] / a[0], b[2] / a[0], 1.0, a[1] / a[0], a[2] / a[0]]])
    G, fc, Q = 4.0, 1500.0, 1 / math.sqrt(2)
    A = 10 ** (G / 40); w0 = 2 * math.pi * fc / SR; al = math.sin(w0) / (2 * Q); cs = math.cos(w0); sA = math.sqrt(A)
    shelf = biquad([A * ((A + 1) + (A - 1) * cs + 2 * sA * al), -2 * A * ((A - 1) + (A + 1) * cs), A * ((A + 1) + (A - 1) * cs - 2 * sA * al)],
                   [(A + 1) - (A - 1) * cs + 2 * sA * al, 2 * ((A - 1) - (A + 1) * cs), (A + 1) - (A - 1) * cs - 2 * sA * al])
    fc, Q = 38.0, 0.5; w0 = 2 * math.pi * fc / SR; al = math.sin(w0) / (2 * Q); cs = math.cos(w0)
    hpf = biquad([(1 + cs) / 2, -(1 + cs), (1 + cs) / 2], [1 + al, -2 * cs, 1 - al])
    y = signal.sosfilt(hpf, signal.sosfilt(shelf, xs, axis=0), axis=0)
    blk = int(0.4 * SR); hop = blk // 4
    c = np.concatenate([np.zeros((1, 2)), np.cumsum(y ** 2, axis=0)])
    starts = np.arange(0, len(y) - blk + 1, hop)
    z = ((c[starts + blk] - c[starts]) / blk).sum(axis=1)
    l = -0.691 + 10 * np.log10(np.maximum(z, 1e-12))
    keep = l > -70
    if not keep.any(): return -70.0
    rel = -0.691 + 10 * math.log10(z[keep].mean()) - 10
    keep &= l > rel
    return float(-0.691 + 10 * math.log10(z[keep].mean()))

def loopify(x, xf=1.5):
    """Make a seamless loop: equal-power crossfade of the tail into the head."""
    n = int(min(xf, len(x) / SR / 4) * SR)
    note('loop crossfade %.1fs' % (n / SR))
    t = np.linspace(0, 1, n); a = np.sin(t * math.pi / 2); b = np.cos(t * math.pi / 2)
    if x.ndim == 2: a = a[:, None]; b = b[:, None]
    body = x[n:len(x)].copy()
    body[-n:] = x[-n:] * b + x[:n] * a      # end of loop blends into the material that preceded the loop start
    return body

# ---------------------------------------------------------------- synthesis
def rng(seed): return np.random.default_rng(seed)
def tgrid(dur): return np.arange(int(dur * SR)) / SR
def noise(dur, seed=0): return rng(seed).standard_normal(int(dur * SR))
def tone(freq, dur, phase=0.0):
    n = int(dur * SR)
    f = np.full(n, float(freq)) if np.isscalar(freq) else np.asarray(freq)[:n]
    return np.sin(2 * math.pi * np.cumsum(f) / SR + phase)
def sweep(f0, f1, dur): return np.geomspace(f0, f1, int(dur * SR))
def decay(dur, tau): return np.exp(-tgrid(dur) / tau)
def env(dur, a, r, curve=1.0):
    n = int(dur * SR); e = np.ones(n); na = min(int(a * SR), n); nr = min(int(r * SR), n - na)
    if na: e[:na] = np.linspace(0, 1, na) ** curve
    if nr: e[-nr:] = np.linspace(1, 0, nr) ** curve
    return e

def thump(f0=90, f1=40, dur=0.3, tau=0.08, click=0.0, seed=0):
    x = tone(sweep(f0, f1, dur), dur) * decay(dur, tau)
    if click > 0: x[:int(0.004 * SR)] += click * rng(seed).standard_normal(int(0.004 * SR)) * np.linspace(1, 0, int(0.004 * SR))
    return fade(x, 0.001, 0.02)

def pluck(freq, dur=1.5, bright=1.0, nh=12):
    t = tgrid(dur); x = np.zeros(len(t))
    for h in range(1, nh + 1):
        if freq * h > SR * 0.45: break
        x += np.sin(2 * math.pi * freq * h * t * (1 + 0.0004 * h * h)) * (1.0 / h ** (1.6 - 0.5 * bright)) * np.exp(-t * (1.2 + 0.9 * h))
    return fade(x, 0.001, 0.03)

def bell(freq, dur=3.0, soft=1.0):
    t = tgrid(dur); x = np.zeros(len(t))
    for r, a, d in [(0.56, .5, 1.0), (0.92, .4, .9), (1.19, .9, .8), (1.71, .35, .5), (2.0, .6, .45), (2.74, .3, .3), (3.0, .25, .25), (3.76, .15, .2), (4.07, .12, .15)]:
        if freq * r > SR * 0.45: continue
        x += a * np.sin(2 * math.pi * freq * r * t + r) * np.exp(-t / (d * dur * 0.35)) / (r ** (0.4 * soft))
    return fade(x, 0.002, 0.05)

def pad(freqs, dur, nh=8, roll=1.4, detune=6.0, a=2.0, r=3.0, seed=0, trem=0.15):
    """Stereo detuned additive pad. freqs: list of Hz."""
    g = rng(seed); t = tgrid(dur); out = np.zeros((len(t), 2))
    for f in freqs:
        for c in range(2):
            for k in range(3):
                df = f * (2 ** ((g.uniform(-detune, detune)) / 1200.0))
                ph = g.uniform(0, 6.28, nh + 1)
                v = np.zeros(len(t))
                for h in range(1, nh + 1):
                    if df * h > 7000: break
                    v += np.sin(2 * math.pi * df * h * t + ph[h]) / h ** roll
                lfo = 1 - trem * (0.5 + 0.5 * np.sin(2 * math.pi * g.uniform(0.07, 0.23) * t + g.uniform(0, 6.28)))
                out[:, c] += v * lfo
    out *= env(dur, a, r, 1.5)[:, None] / (3.0 * max(1, len(freqs)))
    return out

def brass(freq, dur, a=0.06, r=0.4, cutoff=1400):
    t = tgrid(dur); x = np.zeros(len(t))
    for h in range(1, 20):
        if freq * h > cutoff * 3: break
        x += np.sin(2 * math.pi * freq * h * t + h) / h / (1 + (freq * h / cutoff) ** 2)
    return x * env(dur, a, r)

def shimmer(freqs, dur, rise=True, seed=0):
    g = rng(seed); t = tgrid(dur); x = np.zeros(len(t))
    for i, f in enumerate(freqs):
        st = (i / max(1, len(freqs))) * dur * 0.5 if rise else 0.0
        e = np.clip((t - st) / 0.08, 0, 1) * np.exp(-np.maximum(t - st, 0) / (dur * 0.45))
        x += e * np.sin(2 * math.pi * f * t + g.uniform(0, 6.28)) * (0.6 + 0.4 * np.sin(2 * math.pi * g.uniform(5, 11) * t))
    return fade(x / max(1, len(freqs)) ** 0.5, 0.005, 0.1)

def noise_band(dur, lo, hi, seed=0, a=0.01, r=0.1):
    return bp(noise(dur, seed), lo, hi) * env(dur, a, r)

def note_hz(name):
    """'D4', 'F#3', 'Bb2' -> Hz."""
    names = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}
    s = names[name[0]]; i = 1
    if name[i] == '#': s += 1; i += 1
    elif name[i] == 'b': s -= 1; i += 1
    return 440.0 * 2 ** ((s - 9 + (int(name[i:]) - 4) * 12) / 12.0)

def write_ogg(path, x, quality=0.5):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    x = np.asarray(x, dtype=np.float32)
    ch = 1 if x.ndim == 1 else x.shape[1]
    with sf.SoundFile(path, 'w', SR, ch, format='OGG', subtype='VORBIS', compression_level=1.0 - quality) as f:
        for i in range(0, len(x), SR * 4): f.write(x[i:i + SR * 4])
