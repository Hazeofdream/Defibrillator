"""Cuts seamless loops out of rub.wav and charged.wav. Usage: python make_loops.py <sounds folder>"""
import os
import sys
import wave

import numpy as np

RATE = 48000
RUB_GAIN = 6  # The strokes are some 25 dB quieter than the hum, too quiet to hear on their own.


def load(path):
    with wave.open(path) as w:
        assert (w.getframerate(), w.getnchannels(), w.getsampwidth()) == (RATE, 1, 2), path
        return np.frombuffer(w.readframes(w.getnframes()), "<i2") / 32768


def save(path, x):
    assert abs(x).max() <= 1, path
    with wave.open(path, "w") as w:
        w.setparams((1, 2, RATE, len(x), "NONE", ""))
        w.writeframes((x * 32767).round().clip(-32768, 32767).astype("<i2").tobytes())
    print(f"{os.path.basename(path)}: {len(x) / RATE:.4f} s")


def loop(x, start, end, search, fade):
    """Blends the end of a section into the sound just before its start, where the two match best."""
    a, reach, n = round(start * RATE), round(search * RATE), round(fade * RATE)
    head = x[a - n:a]
    tails = np.lib.stride_tricks.sliding_window_view(x[int(end * RATE) - reach - n:int(end * RATE)], n)
    match = tails @ head / (np.linalg.norm(tails, axis=1) * np.linalg.norm(head))
    b = int(end * RATE) - reach + int(match.argmax())
    t = np.linspace(0, 1, n)
    r = max(match.max(), 0)
    gain = 1 / np.sqrt(t ** 2 + (1 - t) ** 2 + 2 * r * t * (1 - t))  # keeps the loudness level through the blend
    out = x[a:b].copy()
    out[-n:] = (x[b - n:b] * (1 - t) + head * t) * gain
    print(f"  {a / RATE:.4f} to {b / RATE:.4f} s, match {match.max():.2f}")
    return out


def remove_tone(x, hz):
    n = len(x) + RATE // 4
    offset = np.abs(np.fft.fftfreq(n, 1 / RATE)) - hz
    return np.fft.ifft(np.fft.fft(x, n) * (1 - np.exp(-(offset / 25) ** 2 / 2))).real[:len(x)]


def main():
    folder = sys.argv[1]
    rub, charged = load(os.path.join(folder, "rub.wav")), load(os.path.join(folder, "charged.wav"))
    # Three strokes, cut in the quiet between strokes: without the click before them and the silence after.
    save(os.path.join(folder, "rub_loop.wav"), loop(rub, 0.17, 0.78, 0.02, 0.02) * RUB_GAIN)
    # Two beeps and a rising tone, then a steady hum from 0.55 s. The hum is what loops.
    save(os.path.join(folder, "charged_loop.wav"), loop(charged, 0.694, 1.045, 0.15, 0.04))
    # The rest ends before the rising tone drops to the hum's pitch, which sounds like a restart. It fades while the hum
    # fades in (ChargedFade in DefibSounds.cs), without the hum's own tones, as two copies could cancel each other.
    start = remove_tone(remove_tone(charged, 3750), 6250)[:round(0.54 * RATE)]
    fade = round(0.08 * RATE)
    start[-fade:] *= np.cos(np.linspace(0, np.pi / 2, fade))
    save(os.path.join(folder, "charged_start.wav"), start / max(1, abs(start).max()))


if __name__ == "__main__":
    main()
