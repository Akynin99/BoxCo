"""
Synthesised cat voices for the choir scene.

Run from the repository root:

    python Tools/meow_synth.py

Writes 16-bit mono WAV files into Assets/BoxCo/Content/Audio/Choir/. Pure standard library on
purpose: no numpy, no external services, nothing that could be missing on another machine.

Every voice is a "meow" built the same way - a pitch contour that rises into the vowel and falls out
of it, a formant filter that glides from "ee" to "ow", a vibrato that arrives late, and a breath of
noise at the onset - with the numbers changed per voice. A steady tone with an envelope is not a
meow; the glide and the formant shift are what the ear recognises.

The melody voices are all recorded at the same base note (C5, MIDI 72), and the game pitch-shifts
them per note. That keeps the runtime free to swap any of these for a real recording: give it the
clip and the MIDI note it was sung at, and the same melody plays.
"""

import math
import os
import random
import struct
import wave

SAMPLE_RATE = 22050
OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                       "Assets", "BoxCo", "Content", "Audio", "Choir")


def midi_hz(midi):
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


def semis(cents_or_semis):
    return 2.0 ** (cents_or_semis / 12.0)


def smoothstep(a, b, x):
    if x <= a:
        return 0.0
    if x >= b:
        return 1.0
    t = (x - a) / (b - a)
    return t * t * (3.0 - 2.0 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def resonance(freq, centre, width):
    """A single formant peak, unit height at its centre."""
    d = (freq - centre) / width
    return 1.0 / (1.0 + d * d)


class Voice:
    """One meow recipe. Everything is a fraction of the clip's own length so voices of any duration share it."""

    def __init__(self, name, midi, seconds,
                 rise_semis=2.0, start_semis=-2.0, end_semis=-6.0, peak_at=0.32,
                 ee=(360.0, 2300.0), ow=(650.0, 1050.0), vowel_from=0.25, vowel_to=0.72,
                 rolloff=0.75, brightness=1.0, nasal=0.0,
                 vibrato_hz=5.5, vibrato_cents=18.0, vibrato_from=0.4,
                 breath=0.06, breath_seconds=0.07,
                 attack=0.025, release=0.14, swell=0.15, seed=1, peak=0.85):
        self.name = name
        self.midi = midi
        self.seconds = seconds
        self.rise_semis = rise_semis
        self.start_semis = start_semis
        self.end_semis = end_semis
        self.peak_at = peak_at
        self.ee = ee
        self.ow = ow
        self.vowel_from = vowel_from
        self.vowel_to = vowel_to
        self.rolloff = rolloff
        self.brightness = brightness
        self.nasal = nasal
        self.vibrato_hz = vibrato_hz
        self.vibrato_cents = vibrato_cents
        self.vibrato_from = vibrato_from
        self.breath = breath
        self.breath_seconds = breath_seconds
        self.attack = attack
        self.release = release
        self.swell = swell
        self.seed = seed
        self.peak = peak

    def pitch_at(self, u):
        """Fundamental in Hz at fraction u of the clip: rises into the vowel, then falls away."""
        base = midi_hz(self.midi)
        if u < self.peak_at:
            s = lerp(self.start_semis, self.rise_semis, smoothstep(0.0, 1.0, u / self.peak_at))
        else:
            s = lerp(self.rise_semis, self.end_semis,
                     smoothstep(0.0, 1.0, (u - self.peak_at) / (1.0 - self.peak_at)))
        return base * semis(s)

    def formants_at(self, u):
        t = smoothstep(self.vowel_from, self.vowel_to, u)
        return (lerp(self.ee[0], self.ow[0], t), lerp(self.ee[1], self.ow[1], t))

    def envelope_at(self, seconds):
        total = self.seconds
        a = smoothstep(0.0, self.attack, seconds)
        r = 1.0 - smoothstep(total - self.release, total, seconds)
        # A gentle swell into the vowel, so the loudest moment is the open "ow" rather than the onset.
        swell = 1.0 + self.swell * math.sin(math.pi * min(1.0, seconds / total))
        return a * r * swell

    def render(self):
        n = int(self.seconds * SAMPLE_RATE)
        rng = random.Random(self.seed)
        out = [0.0] * n
        phase = 0.0
        lowpass = 0.0
        nyquist = SAMPLE_RATE * 0.45

        for i in range(n):
            seconds = i / SAMPLE_RATE
            u = i / n
            f0 = self.pitch_at(u)

            # Vibrato that arrives late: a cat's note wavers as it runs out of breath, not from the start.
            if u > self.vibrato_from:
                depth = self.vibrato_cents * smoothstep(self.vibrato_from, self.vibrato_from + 0.2, u)
                f0 *= 2.0 ** (depth / 1200.0 * math.sin(2.0 * math.pi * self.vibrato_hz * seconds))

            phase += 2.0 * math.pi * f0 / SAMPLE_RATE
            f1, f2 = self.formants_at(u)

            sample = 0.0
            k = 1
            while k * f0 < nyquist and k <= 24:
                fk = k * f0
                amp = (resonance(fk, f1, 190.0) * 1.0
                       + resonance(fk, f2, 320.0) * 0.75 * self.brightness
                       + resonance(fk, 3100.0, 500.0) * 0.18 * self.brightness)
                amp *= 1.0 / (k ** self.rolloff)
                if k == 3 and self.nasal > 0.0:
                    amp *= 1.0 + self.nasal
                sample += amp * math.sin(k * phase)
                k += 1

            # Breath at the onset: white noise through a one-pole low-pass, faded out over a few dozen ms.
            if self.breath > 0.0 and seconds < self.breath_seconds * 2.5:
                lowpass += 0.18 * (rng.uniform(-1.0, 1.0) - lowpass)
                sample += lowpass * self.breath * (1.0 - smoothstep(0.0, self.breath_seconds * 2.5, seconds)) * 6.0

            out[i] = sample * self.envelope_at(seconds)

        return normalise(out, self.peak)


def render_purr(name, seconds=1.4, seed=7, peak=0.5):
    """
    A purr is not a tone: it is a train of soft pulses at about twenty-five a second, each one a short
    ring of the chest, with the whole thing wobbling slowly in level. Built as exactly that.
    """
    n = int(seconds * SAMPLE_RATE)
    rng = random.Random(seed)
    out = [0.0] * n
    pulse_hz = 26.0
    next_pulse = 0.0
    ring_phase = 0.0
    ring_amp = 0.0
    ring_hz = 95.0
    lowpass = 0.0

    for i in range(n):
        t = i / SAMPLE_RATE
        if t >= next_pulse:
            ring_amp = 1.0 * rng.uniform(0.8, 1.0)
            ring_phase = 0.0
            # Slightly irregular spacing, or it reads as a machine rather than an animal.
            next_pulse += (1.0 / pulse_hz) * rng.uniform(0.92, 1.08)

        ring_phase += 2.0 * math.pi * ring_hz / SAMPLE_RATE
        ring_amp *= 0.9975
        body = math.sin(ring_phase) * ring_amp + 0.35 * math.sin(2.0 * ring_phase) * ring_amp

        lowpass += 0.08 * (rng.uniform(-1.0, 1.0) - lowpass)
        breath = lowpass * 0.5

        wobble = 0.75 + 0.25 * math.sin(2.0 * math.pi * 1.1 * t)
        env = smoothstep(0.0, 0.12, t) * (1.0 - smoothstep(seconds - 0.25, seconds, t))
        out[i] = (body + breath) * wobble * env

    return normalise(out, peak)


def normalise(samples, peak):
    biggest = max(1e-6, max(abs(s) for s in samples))
    scale = peak / biggest
    return [s * scale for s in samples]


def write_wav(path, samples):
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SAMPLE_RATE)
        frames = bytearray()
        for s in samples:
            v = max(-1.0, min(1.0, s))
            frames += struct.pack("<h", int(v * 32767.0))
        w.writeframes(bytes(frames))


VOICES = [
    # The lead: clean, bright, sung at C5. Every melody note is this clip shifted.
    Voice("meow_lead", midi=72, seconds=0.58, brightness=1.15, seed=11),

    # Support voices at the same base note, so the runtime shifts them all by the same rule.
    # Alto: rounder vowel, a nasal third harmonic, slower vibrato.
    Voice("meow_alto", midi=72, seconds=0.62, ee=(420.0, 2000.0), ow=(600.0, 950.0),
          nasal=0.6, vibrato_hz=4.6, vibrato_cents=24.0, rolloff=0.85, seed=12, peak=0.8),

    # Tenor: darker, breathier, later peak.
    Voice("meow_tenor", midi=72, seconds=0.66, ee=(330.0, 1900.0), ow=(560.0, 900.0),
          rolloff=1.05, brightness=0.8, breath=0.1, peak_at=0.4, vibrato_hz=5.0, seed=13, peak=0.8),

    # Soft: thin and airy, a quick fade - the one at the back that is not quite sure of the words.
    Voice("meow_soft", midi=72, seconds=0.5, ee=(380.0, 2500.0), ow=(620.0, 1150.0),
          rolloff=1.2, breath=0.16, breath_seconds=0.1, release=0.22, swell=0.05,
          vibrato_cents=30.0, seed=14, peak=0.7),

    # The call: "meow?" - the same shape but the tail rises instead of falling.
    Voice("meow_call", midi=70, seconds=0.72, start_semis=-3.0, rise_semis=0.0, end_semis=5.0,
          peak_at=0.45, vowel_from=0.3, vowel_to=0.8, vibrato_cents=10.0, seed=15, peak=0.85),

    # The late bass: an octave and a half down, slow, and mostly chest.
    Voice("meow_bass", midi=53, seconds=1.05, ee=(300.0, 1500.0), ow=(450.0, 800.0),
          rise_semis=1.5, start_semis=-1.5, end_semis=-7.0, peak_at=0.3,
          rolloff=0.9, brightness=0.7, vibrato_hz=4.2, vibrato_cents=22.0,
          breath=0.08, attack=0.05, release=0.3, seed=16, peak=0.9),
]


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    for voice in VOICES:
        path = os.path.join(OUT_DIR, voice.name + ".wav")
        write_wav(path, voice.render())
        print("wrote", os.path.relpath(path), "midi", voice.midi, "%.2fs" % voice.seconds)

    path = os.path.join(OUT_DIR, "purr.wav")
    write_wav(path, render_purr("purr"))
    print("wrote", os.path.relpath(path))


if __name__ == "__main__":
    main()
