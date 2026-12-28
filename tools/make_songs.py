"""Renders the bundled menu songs (original compositions) to songs/*.ogg. Needs numpy and ffmpeg."""
import pathlib, subprocess, sys
import numpy as np

SR = 44100
OUT = pathlib.Path(__file__).resolve().parent.parent / "songs"


def hz(note):
    return 440 * 2 ** ((note - 69) / 12)


def lowpass(x, cutoff):
    spectrum = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(spectrum / (1 + (f / cutoff) ** 4), len(x))


def env(n, attack, decay, sustain=0.0, release=0.02):
    t = np.arange(n) / SR
    e = np.minimum(t / attack, 1) * (sustain + (1 - sustain) * np.exp(-t / decay))
    return e * np.minimum((n / SR - t) / release, 1).clip(0)


def saw(f, n, detune=0.0):
    t = np.arange(n) / SR
    out = np.zeros(n)
    for d in ((-detune, detune) if detune else (0,)):
        k = int(min(24, 16000 / f))
        for h in range(1, k + 1):
            out += np.sin(2 * np.pi * f * (1 + d) * h * t + h * d * 90) / h
    return out * 0.5


def sine(f, n):
    return np.sin(2 * np.pi * f * np.arange(n) / SR)


class Song:
    def __init__(self, bpm, bars, seed):
        self.beat = 60 / bpm
        self.n = int(bars * 4 * self.beat * SR)
        self.left, self.right = np.zeros(self.n), np.zeros(self.n)
        self.rng = np.random.default_rng(seed)
        self.kicks = []

    def put(self, beat, x, gain=1.0, pan=0.0):
        # Wraps around the end so the loop has no gap.
        i = (int(beat * self.beat * SR) + np.arange(len(x))) % self.n
        np.add.at(self.left, i, x * gain * np.sqrt((1 - pan) / 2))
        np.add.at(self.right, i, x * gain * np.sqrt((1 + pan) / 2))

    def length(self, beats):
        return int(beats * self.beat * SR)

    def kick(self, beat, gain=0.9):
        n = int(0.32 * SR); t = np.arange(n) / SR
        self.put(beat, np.sin(2 * np.pi * (48 * t + 9 * (1 - np.exp(-t * 28)))) * np.exp(-t * 11), gain)
        self.kicks.append(beat)

    def snare(self, beat, gain=0.45):
        n = int(0.24 * SR); t = np.arange(n) / SR
        noise = self.rng.normal(0, 0.5, n)
        self.put(beat, (noise - lowpass(noise, 900)) * np.exp(-t * 19) + 0.6 * sine(190, n) * np.exp(-t * 30), gain)

    def hat(self, beat, gain=0.12, decay=60, pan=0.25):
        n = int(0.15 * SR); t = np.arange(n) / SR
        noise = self.rng.normal(0, 0.5, n)
        self.put(beat, (noise - lowpass(noise, 7000)) * np.exp(-t * decay), gain, pan)

    def pump(self, depth):
        t = np.arange(self.n) / SR
        duck = np.ones(self.n)
        for beat in self.kicks:
            s = int(beat * self.beat * SR); m = min(int(0.3 * SR), self.n - s)
            duck[s:s + m] = np.minimum(duck[s:s + m], 1 - depth * np.exp(-t[:m] * 11))
        self.left *= duck; self.right *= duck

    def echo(self, beats, feedback=0.35):
        shift = self.length(beats); l, r = self.left.copy(), self.right.copy()
        for k in range(1, 5):
            a, b = (r, l) if k % 2 else (l, r)
            self.left += np.roll(a, shift * k) * feedback ** k
            self.right += np.roll(b, shift * k) * feedback ** k

    def add(self, other):
        self.left += other.left; self.right += other.right

    def save(self, name):
        x = np.stack([self.left, self.right], 1)
        x = np.tanh(x / np.sqrt((x ** 2).mean()) * 0.2) * 0.9
        raw = (x * 32767).astype("<i2").tobytes()
        OUT.mkdir(exist_ok=True)
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "s16le", "-ar", str(SR), "-ac", "2", "-i", "-",
                        "-c:a", "libvorbis", "-q:a", "5", str(OUT / (name + ".ogg"))], input=raw, check=True)
        print(name, round(self.n / SR, 1), "s, peak", round(float(np.abs(x).max()), 2))


def layers(bpm, bars, seed):
    return Song(bpm, bars, seed), Song(bpm, bars, seed + 1), Song(bpm, bars, seed + 2)


def neon_drift():
    """Synthwave: rolling bass, wide pads, lead in the second half."""
    drums, music, lead = layers(104, 32, 1)
    chords = [(57, 60, 64, 67), (53, 57, 60, 64), (48, 55, 60, 64), (55, 59, 62, 67)]
    tune = [(0, 76, 1.5), (1.5, 74, .5), (2, 72, 1), (3, 71, 1), (4, 69, 2.5), (6.5, 72, .5), (7, 74, 1),
            (8, 76, 1.5), (9.5, 79, .5), (10, 76, 1), (11, 74, 1), (12, 71, 3), (15, 74, 1)]
    for bar in range(32):
        chord, b = chords[bar % 4], bar * 4
        for note in chord:
            n = music.length(4.1)
            music.put(b, lowpass(saw(hz(note), n, .004), 1300) * env(n, .25, 6, .7, .3), .10, (note % 5 - 2) / 4)
        for i in range(8):
            n = music.length(.45)
            music.put(b + i / 2, lowpass(saw(hz(chord[0] - 24 + (12 if i % 4 == 3 else 0)), n), 520) * env(n, .005, .25), .55)
        if bar >= 4:
            for i in range(16):
                n = lead.length(.24)
                lead.put(b + i / 4, lowpass(saw(hz(chord[i * 3 % 4] + 12), n), 2600) * env(n, .003, .09), .09, .5 if i % 2 else -.5)
        if bar >= 4:
            for i in range(4):
                drums.kick(b + i)
                drums.hat(b + i + .5, .16, 35)
            drums.snare(b + 1); drums.snare(b + 3)
            if bar % 8 == 7:
                for i in range(4): drums.snare(b + 3 + i / 4, .2 + i * .07)
    for start in (8, 12, 20, 24, 28):
        for at, note, beats in tune:
            n = lead.length(beats * .95)
            lead.put(start * 4 + at, lowpass(saw(hz(note), n, .003), 3000) * env(n, .015, 1.2, .5, .06), .2)
    music.kicks = drums.kicks
    music.pump(.6); lead.echo(.75); music.add(lead); music.add(drums); music.save("Neon Drift")


def low_gravity():
    """Slow lo-fi: electric piano, swung drums, soft bass."""
    drums, music, lead = layers(78, 24, 5)
    chords = [(50, 57, 60, 65, 69), (55, 59, 62, 65, 69), (48, 55, 59, 64, 67), (45, 55, 60, 64, 67)]
    scale = [69, 72, 74, 76, 79, 81]
    rng = np.random.default_rng(12)
    for bar in range(24):
        chord, b = chords[bar % 4], bar * 4
        for hit, gain in ((0, .2), (2.66, .12)):
            for k, note in enumerate(chord):
                n = music.length(2.6 if hit == 0 else 1.3); f = hz(note); t = np.arange(n) / SR
                tone = np.sin(2 * np.pi * f * t + 1.3 * np.exp(-t * 5) * np.sin(2 * np.pi * f * 2 * t))
                music.put(b + hit + k * .02, tone * env(n, .006, 1.3, 0, .2) * (1 + .15 * np.sin(2 * np.pi * 4.5 * t)), gain, (k - 2) / 5)
        for at, beats in ((0, 1.4), (1.66, .3), (2.5, 1.2)):
            n = music.length(beats)
            music.put(b + at, sine(hz(chord[0] - 12), n) * env(n, .01, 1, .3, .05), .42)
        if bar >= 2:
            drums.kick(b, .75); drums.kick(b + 1.66, .5); drums.kick(b + 2.5, .65)
            drums.snare(b + 1, .28); drums.snare(b + 3, .3)
            for i in range(4):
                drums.hat(b + i, .09); drums.hat(b + i + .62, .06)
        if bar >= 6 and bar % 4 != 3:
            at = 0
            while at < 3.5:
                note, beats = scale[rng.integers(6)], [.62, 1, 1.38][rng.integers(3)]
                n = lead.length(beats * 1.4); t = np.arange(n) / SR
                lead.put(b + at, np.sin(2 * np.pi * hz(note) * t + .25 * np.sin(2 * np.pi * 5 * t)) * env(n, .02, .6, 0, .1), .15, .2)
                at += beats
    lead.echo(1.0, .4); music.add(lead); music.kicks = drums.kicks; music.pump(.25); music.add(drums); music.save("Low Gravity")


def full_send():
    """Drum and bass: fast breakbeat, reese bass, arpeggio hook."""
    drums, music, lead = layers(172, 48, 9)
    roots = [40, 40, 36, 38]
    arp = [0, 7, 12, 15, 19, 15, 12, 7]
    for bar in range(48):
        root, b = roots[bar // 2 % 4], bar * 4
        drop = 8 <= bar < 24 or bar >= 32
        third = 15 if root == 40 else 16
        for i in range(8):
            step = third if arp[i] == 15 else arp[i]
            n = lead.length(.48)
            lead.put(b + i / 2, lowpass(saw(hz(root + 24 + step), n, .002), 3400 if drop else 1600) * env(n, .004, .16), .17, .45 if i % 2 else -.45)
        if bar % 2 == 0:
            for step in (0, 7, third):
                n = music.length(8.1)
                music.put(b, lowpass(saw(hz(root + 12 + step), n, .005), 900) * env(n, .4, 9, .8, .4), .10)
        if drop:
            for at, beats in ((0, 1.4), (1.5, .9), (2.5, .45), (3, .9)):
                n = music.length(beats); t = np.arange(n) / SR
                bass = lowpass(saw(hz(root), n, .008), 700) + .8 * sine(hz(root), n)
                music.put(b + at, bass * env(n, .006, 2, .7, .03) * (.8 + .2 * np.sin(2 * np.pi * 5.7 * t)), .5)
            drums.kick(b); drums.kick(b + 2.5)
            drums.snare(b + 1, .5); drums.snare(b + 3, .5)
            drums.snare(b + 1.75, .12); drums.snare(b + 2.25, .14)
            for i in range(8): drums.hat(b + i / 2, .16 if i % 2 else .1)
        elif bar % 8 >= 4:
            drums.kick(b); drums.kick(b + 2)
            if bar % 8 == 7:
                for i in range(16): drums.snare(b + i / 4, .06 + i * .02)
    lead.echo(.75, .3); music.add(lead); music.kicks = drums.kicks; music.pump(.45); music.add(drums); music.save("Full Send")


if __name__ == "__main__":
    songs = {"drift": neon_drift, "gravity": low_gravity, "send": full_send}
    for key in sys.argv[1:] or songs:
        songs[key]()
