#!/usr/bin/env python3
"""
Prepara sonidos de notificación para NotyStream.

Para cada .wav de la carpeta de entrada:
  - lo pasa a mono, 44,1 kHz, WAV PCM de 16 bits (lo que necesita SoundPlayer);
  - recorta el silencio del principio y del final y añade un fundido corto;
  - ajusta el volumen percibido (LUFS) para que todos suenen parecido; si un sonido tiene picos muy
    altos, un limitador suave de 5 ms los contiene en vez de dejar el sonido más bajo que los demás.

Uso:
    pip install numpy scipy soundfile pyloudnorm
    python normalize_sounds.py <carpeta_entrada> -o <carpeta_salida>
    python normalize_sounds.py sonidos -o salida --lufs -17 --peak -2

No modifica los archivos originales. Los sonidos incluidos en la app están sobre -17 LUFS.
"""
import argparse
import sys
from math import gcd
from pathlib import Path

import numpy as np
import pyloudnorm as pyln
import soundfile as sf
from scipy.ndimage import minimum_filter1d, uniform_filter1d
from scipy.signal import resample_poly

SR = 44100
MIN_MEASURE = int(0.5 * SR)        # los sonidos más cortos se miden rellenando con silencio


def loudness(meter, x):
    """LUFS integrados; los sonidos muy cortos se miden dentro de una ventana de 0,5 s."""
    if len(x) < MIN_MEASURE:
        x = np.pad(x, (0, MIN_MEASURE - len(x)))
    return meter.integrated_loudness(x)


def limit(x, ceiling, window):
    """Limitador con anticipación: baja la ganancia un poco antes de cada pico y nunca lo deja pasar del tope."""
    gain = np.minimum(1.0, ceiling / np.maximum(np.abs(x), 1e-9))
    gain = minimum_filter1d(gain, size=window, mode="nearest")
    gain = uniform_filter1d(gain, size=window, mode="nearest")
    return x * gain, float(gain.min())


def process(path, out_dir, target_lufs, peak_ceiling_db, tail_db):
    data, sr = sf.read(str(path), always_2d=True)          # float -1..1
    original_seconds = len(data) / sr

    # Estéreo -> mono (se avisa si se anulan canales por fase)
    mono = data.mean(axis=1)
    if data.shape[1] == 2:
        louder_channel = max(np.sqrt(np.mean(data[:, 0] ** 2)), np.sqrt(np.mean(data[:, 1] ** 2)))
        if louder_channel > 0 and np.sqrt(np.mean(mono ** 2)) < 0.5 * louder_channel:
            print(f"  ! {path.name}: al pasar a mono se pierde mucho nivel (canales en contrafase)")

    # Frecuencia de muestreo
    if sr != SR:
        g = gcd(SR, sr)
        mono = resample_poly(mono, SR // g, sr // g)

    # Recortar silencio inicial y final (dejando un pequeño margen)
    threshold = 10 ** (tail_db / 20)
    above = np.where(np.abs(mono) > threshold)[0]
    if len(above) == 0:
        print(f"  ! {path.name}: parece vacío, se omite")
        return None
    start = max(0, above[0] - int(0.005 * SR))
    end = min(len(mono), above[-1] + int(0.060 * SR))
    mono = mono[start:end].copy()

    fade = min(len(mono), int(0.040 * SR))
    mono[-fade:] *= np.linspace(1.0, 0.0, fade)

    # Volumen percibido (LUFS), con un limitador que protege el tope de pico
    ceiling = 10 ** (peak_ceiling_db / 20)
    window = max(8, int(0.005 * SR))
    max_reduction = 10 ** (-6 / 20)          # el limitador no baja más de 6 dB
    meter = pyln.Meter(SR)

    before = loudness(meter, mono)
    gain_db = target_lufs - before
    best = None
    for _ in range(8):
        y, min_gain = limit(mono * 10 ** (gain_db / 20), ceiling, window)
        if min_gain < max_reduction and best is not None:
            break                             # demasiada compresión: se queda con el intento anterior
        best = (y, min_gain)
        err = target_lufs - loudness(meter, y)
        if abs(err) < 0.2:
            break
        gain_db += err
    mono, min_gain = best
    reduced = min_gain < 0.98

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / path.name
    sf.write(str(out_path), mono, SR, subtype="PCM_16")

    after = loudness(meter, mono)
    print(f"  {path.name:14s} {original_seconds:5.2f}s -> {len(mono) / SR:5.2f}s | "
          f"LUFS {before:6.1f} -> {after:6.1f} | "
          f"pico {20 * np.log10(np.max(np.abs(mono))):5.1f} dBFS"
          f"{' (limitador activo)' if reduced else ''} | {out_path.stat().st_size / 1024:4.0f} KB")
    return out_path


def main():
    ap = argparse.ArgumentParser(description="Normaliza sonidos de notificación para NotyStream.")
    ap.add_argument("input", type=Path, help="carpeta con los .wav originales")
    ap.add_argument("-o", "--output", type=Path, required=True, help="carpeta de salida")
    ap.add_argument("--lufs", type=float, default=-17.0, help="volumen objetivo (por defecto -17)")
    ap.add_argument("--peak", type=float, default=-2.0, help="pico máximo en dBFS (por defecto -2)")
    ap.add_argument("--tail-db", type=float, default=-50.0, help="umbral de silencio en dBFS (por defecto -50)")
    args = ap.parse_args()

    files = sorted(args.input.glob("*.wav"))
    if not files:
        sys.exit(f"No hay archivos .wav en {args.input}")

    print(f"Objetivo: {args.lufs} LUFS, pico máximo {args.peak} dBFS")
    total = 0
    for f in files:
        out = process(f, args.output, args.lufs, args.peak, args.tail_db)
        if out:
            total += out.stat().st_size
    print(f"Total: {total / 1024:.0f} KB")


if __name__ == "__main__":
    main()