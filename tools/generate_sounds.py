#!/usr/bin/env python3
"""
Genera los sonidos de notificación originales de NotyStream (síntesis aditiva, sin muestras de terceros).

Escribe ocho .wav "en bruto" (mono, 44,1 kHz, 16 bits) en la carpeta indicada:
    start, positive, option, back, remove, digital, elevator, magic

Después se igualan de volumen con normalize_sounds.py:
    pip install numpy scipy soundfile pyloudnorm
    python generate_sounds.py bruto
    python normalize_sounds.py bruto -o ../Resources/Sounds

Estos sonidos son obra del proyecto y se distribuyen bajo su misma licencia (MIT).
"""
import sys
import wave
from pathlib import Path

import numpy as np
from scipy.signal import butter, sosfilt

SR = 44100
rng = np.random.default_rng(7)          # semilla fija: el resultado es reproducible


def tvec(dur):
    return np.arange(int(SR * dur)) / SR


def bell(freq, dur, tau, partials=((1, 1.0), (2, 0.3), (3, 0.1)), attack=0.004):
    """Nota de campana: ataque corto y caída exponencial; los armónicos agudos se apagan antes."""
    t = tvec(dur)
    sig = np.zeros_like(t)
    for mult, amp in partials:
        sig += amp * np.sin(2 * np.pi * freq * mult * t) * np.exp(-t / (tau / (1 + 0.6 * (mult - 1))))
    return sig * np.minimum(1.0, t / attack)


def sweep(f0, f1, dur):
    """Seno con glissando exponencial de f0 a f1."""
    t = tvec(dur)
    k = (f1 / f0) ** (1.0 / dur)
    phase = 2 * np.pi * f0 * (k ** t - 1) / np.log(k)
    return np.sin(phase)


def soft_square(freq, dur):
    """Onda cuadrada suavizada (solo los primeros armónicos impares) con bordes redondeados."""
    t = tvec(dur)
    s = sum(np.sin(2 * np.pi * freq * k * t) / k for k in (1, 3, 5, 7))
    edge = np.minimum(1.0, t / 0.004) * np.minimum(1.0, (dur - t) / 0.012)
    return s * edge


def place(buf, sig, start):
    i = int(SR * start)
    n = min(len(sig), len(buf) - i)
    if n > 0:
        buf[i:i + n] += sig[:n]


def echo(buf, delay, gain, repeats):
    out = buf.copy()
    for r in range(1, repeats + 1):
        shift = int(SR * delay * r)
        if shift < len(buf):
            out[shift:] += buf[:len(buf) - shift] * (gain ** r)
    return out


def save(path, buf):
    buf = buf / max(1e-9, np.max(np.abs(buf))) * 0.5
    pcm = (np.clip(buf, -1, 1) * 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


# ---------------------------------------------------------------------------
def make_start():
    """Inicio: glissando ascendente que desemboca en un acorde de campana."""
    b = np.zeros(int(SR * 1.5))
    t = tvec(0.30)
    place(b, sweep(330, 990, 0.30) * np.sin(np.pi * t / 0.30) ** 1.5 * 0.7, 0.0)
    place(b, bell(880.0, 1.0, 0.35, [(1, 1.0), (2, 0.25), (3, 0.08)]), 0.26)
    place(b, bell(1318.5, 1.0, 0.30, [(1, 0.8), (2, 0.2)]), 0.26)
    return echo(b, 0.16, 0.18, 2)


def make_positive():
    """Positivo: «ta-ta-taaa» con acorde mayor."""
    b = np.zeros(int(SR * 1.6))
    for st in (0.0, 0.11):
        place(b, bell(1174.7, 0.4, 0.09, [(1, 1.0), (2, 0.35), (4, 0.1)]), st)
    for f in (1174.7, 1480.0, 1760.0):
        place(b, bell(f, 1.1, 0.30, [(1, 1.0), (2, 0.25), (3, 0.08)]), 0.24)
    return echo(b, 0.14, 0.15, 2)


def make_option():
    """Opción: «pop» breve de interfaz con una cola suave."""
    b = np.zeros(int(SR * 0.7))
    place(b, sweep(1000, 640, 0.09) * np.exp(-tvec(0.09) / 0.03), 0.0)
    place(b, bell(1568.0, 0.3, 0.05, [(1, 0.4), (3, 0.08)]), 0.0)
    return echo(b, 0.12, 0.32, 3)


def make_back():
    """Atrás: dos notas descendentes y redondeadas."""
    b = np.zeros(int(SR * 1.2))
    place(b, bell(880.0, 0.7, 0.20, [(1, 1.0), (2, 0.2)]), 0.0)
    place(b, bell(659.3, 0.8, 0.26, [(1, 1.0), (2, 0.2), (3, 0.06)]), 0.13)
    return echo(b, 0.17, 0.20, 2)


def make_remove():
    """Quitar: descenso rápido con un soplido de ruido filtrado y un golpe grave."""
    b = np.zeros(int(SR * 1.0))
    place(b, sweep(900, 260, 0.28) * np.exp(-tvec(0.28) / 0.14), 0.0)
    noise = sosfilt(butter(2, [1200, 5000], btype="band", fs=SR, output="sos"),
                    rng.standard_normal(int(SR * 0.3)))
    noise = noise / np.max(np.abs(noise)) * 0.35
    place(b, noise * np.sin(np.pi * np.minimum(1, tvec(0.3) / 0.3)) ** 2, 0.0)
    place(b, bell(196.0, 0.5, 0.12, [(1, 1.0), (2, 0.4)]), 0.20)
    return b


def make_digital():
    """Digital: tres pitidos retro de onda cuadrada suavizada."""
    b = np.zeros(int(SR * 0.9))
    for st, f, d in ((0.00, 1319.0, 0.07), (0.10, 1760.0, 0.07), (0.20, 2093.0, 0.14)):
        place(b, soft_square(f, d) * 0.5, st)
    return echo(b, 0.09, 0.22, 2)


def make_elevator():
    """Ascensor: un «ding» cálido con caída larga, como el aviso de llegada."""
    b = np.zeros(int(SR * 2.0))
    place(b, bell(784.0, 1.7, 0.55, [(1, 1.0), (2, 0.35), (3, 0.15), (4.2, 0.06)]), 0.0)
    place(b, bell(1568.0, 1.2, 0.25, [(1, 0.15)]), 0.0)
    return echo(b, 0.28, 0.16, 2)


def make_magic():
    """Magia: escala pentatónica brillante con destellos y un velo agudo."""
    b = np.zeros(int(SR * 2.4))
    notes = [1046.5, 1174.7, 1318.5, 1568.0, 1760.0, 2093.0, 2349.3, 2637.0]
    for i, f in enumerate(notes):
        place(b, bell(f, 0.9, 0.18, [(1, 0.7), (2, 0.2), (3, 0.08)]), i * 0.06)
    place(b, bell(3135.9, 1.5, 0.45, [(1, 0.5), (2, 0.15)]), len(notes) * 0.06)
    t = tvec(1.8)
    shimmer = (np.sin(2 * np.pi * 2093 * t) + np.sin(2 * np.pi * 2099 * t)) * 0.12
    shimmer *= np.sin(np.pi * t / 1.8) ** 2 * (0.6 + 0.4 * np.sin(2 * np.pi * 7 * t))
    place(b, shimmer, 0.1)
    return echo(b, 0.21, 0.28, 3)


SOUNDS = {
    "start": make_start, "positive": make_positive, "option": make_option, "back": make_back,
    "remove": make_remove, "digital": make_digital, "elevator": make_elevator, "magic": make_magic,
}


if __name__ == "__main__":
    out = Path(sys.argv[1] if len(sys.argv) > 1 else "bruto")
    out.mkdir(parents=True, exist_ok=True)
    for name, fn in SOUNDS.items():
        save(out / f"{name}.wav", fn())
        print(f"  {name}.wav")
    print(f"Listo: {len(SOUNDS)} sonidos en {out}")
