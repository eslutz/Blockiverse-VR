"""Bake the incidental cast offline. No external recordings, models or runtime DSP.
Run with --bake to regenerate, --check to audit the committed bank and timings,
or --reel <path.wav> for a deterministic audition in manifest order.
"""
import argparse
import hashlib
import io
import json
import math
import random
import struct
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / "Assets/Blockiverse/Audio/Resources"
BANK = BASE / "VillageCalls"
CUES = BASE / "VillageCalls.json"
RATE = 24000
TAU = 2 * math.pi
# Distinct resonant cavities, register and pulse rates by species.
VOICES = {
    "tuftback": (227, 715, 1420, 2540, 9),
    "chimehorn": (156, 386, 914, 2110, 8),
    "ironcrest_ibex": (330, 809, 1570, 2980, 12),
    "brambleback": (92, 312, 687, 1480, 22),
    "sunpelt": (511, 937, 1830, 3185, 18),
    "frostpad": (302, 650, 1380, 2200, 10),
    "sailbill": (370, 1080, 1580, 2560, 28),
}
WHISTLES = {"windcrest": 1410, "reedwing": 2360, "lantern_swift": 2920,
            "snowkite": 1110, "siftfoot": 1460, "mossback_hare": 895}
WATER = {"gloam_snail": 1400, "ribbonfin": 1760, "glass_minnow": 2050,
         "siltback_terrapin": 680, "saltfan_shrimp": 3100, "duskfin": 470,
         "kelpback_ray": 383}
REACT = ("ponder", "query", "sigh", "cough", "sneeze", "laugh", "giggle",
         "greet", "snore", "hum", "grunt")
# Pitch, oral cavity, breath, pacing, nasal resonance, pitch movement and
# glottal opening length. Registers are separately performed, not resamples.
ACTORS = (
    (121, .94, .8, 1.04, (.95, .98, 1.), .93, .51),
    (195, 1.09, 1.15, 1., (1.01, 1., .99), 1., .59),
    (98, .89, .92, 1.17, (.9, 1.02, .93), .76, .46),
    (171, 1.03, 1.48, 1.13, (.90, .99, 1.03), .87, .65),
    (147, 1., .65, .92, (1.08, .95, .98), 1.21, .49),
    (226, 1.13, 1.08, .94, (1., 1.025, 1.), 1.21, .5),
)
NOTES = ((0, 4, 7, 4, 2), (7, 4, 5, 0), (2, 5, 7, 9, 7, 4))


def curve(keys, phase):
    pos = (len(keys) - 1) * phase
    i = int(pos)
    return keys[i] + (keys[i+1] - keys[i]) * (pos-i)


class Reel:
    def __init__(self, name):
        self.rng = random.Random(name)
        self.opening = 0
        self.buf = [0.] * (RATE * 4)
        self.register = self.rng.uniform(.93, 1.07)

    def add(self, start, duration, pitch, tract, gain=1., breath=.03, wobble=5.,
            flutter=.07, whisper=False):
        """Periodic glottal bursts plus breath, through three moving vocal resonances."""
        n, offset = round(RATE * duration), round(start * RATE)
        state = [[0., 0.] for _ in range(3)]
        poles = [math.exp(-math.pi * bw/RATE) for bw in (86, 134, 211)]
        phase = noise = jitter = 0.
        for i in range(n):
            x = i/n
            tremolo = math.sin(TAU * (wobble * i / RATE + x*x*.28))
            jitter = jitter * .964 + self.rng.uniform(-.012, .012)
            phase = (phase + self.register * curve(pitch, x) *
                     (1 + .027*tremolo + (.24 + breath)*jitter) / RATE) % 1
            noise = .54*noise + self.rng.uniform(-1., 1.)
            # Short glottal closure with a quieter return, including variable aspiration.
            pulse = (max(0., 1-phase*(8+1.4*tremolo)) - .059) * (1 + 1.8*jitter)
            if self.opening:
                # Two halves of a glottal flow derivative with a quiet return.
                # The soft closure keeps vowels from taking on a buzzer tone.
                t = phase / self.opening
                pulse = (math.sin(math.pi*t/.66) if t < .66 else
                         -1.94*math.sin(math.pi*(t-.66)/.34) if t < 1 else 0.)
                pulse = (pulse + .34*(max(0., 1-phase*12)-.04)) * (.19+.16*jitter)
            src = noise*breath*(1+2.2*abs(jitter)) + (0. if whisper else pulse)
            value = 0.
            for j, (f, pole) in enumerate(zip(tract, poles)):
                hz = curve(f, x) if isinstance(f, tuple) else f
                theta = TAU*hz/RATE
                prev, older = state[j]
                out = src + 2*pole*math.cos(theta)*prev - pole*pole*older
                state[j][0], state[j][1] = out, prev
                value += out * math.sin(theta) * (1., .66, .39)[j]
            envelope = min(1., x/.11) * min(1., (1-x)/.38)
            self.buf[offset+i] += (value + src*.48) * envelope * gain * (1 + flutter*tremolo)

    def pip(self, at, length, freq, gain):
        phase = 0.
        for i in range(round(length * RATE)):
            x = i / (length * RATE)
            phase += TAU * self.register * curve(freq, x) / RATE
            self.buf[round(at*RATE)+i] += gain * math.sin(math.pi*x) * (
                math.sin(phase) + .19*math.sin(phase*2.01) + self.rng.uniform(-.06, .06))

    def pcm(self):
        end = max(i for i, f in enumerate(self.buf) if abs(f) > .00001) + 1
        # Diffuse early reflections only. No long trails in the positional mix.
        y = self.buf[:end + 2500]
        for delay, gain in ((403, .09), (769, -.055), (1219, .038), (1777, .021)):
            for i in range(delay, len(y)):
                y[i] += self.buf[i-delay] * gain
        mean = sum(y)/len(y)
        gain = .091/math.sqrt(sum((v-mean)**2 for v in y)/len(y))
        samples = [round(26500 * math.tanh((v-mean)*gain) *
                         min(1., i/120, (len(y)-i-1)/400)) for i,v in enumerate(y)]
        return struct.pack(f"<{len(y)}h", *samples)


def animal(key, take, r):
    if key == "breath":
        d = .47 + .045*take
        r.add(.015,d,(96,84),(269,632,1650),.13,.14,11,.22,True)
        r.add(.22+d,.81,(112,68),(212,552,2060),.095,.13,13,.25,True)
    elif key in VOICES:
        p, a, b, c, wobble = VOICES[key]
        d = (.61, .22, .38)[take]
        steps = [(1., 1.3, 1.15, .76), (1.2, 1.6, .81), (.83, 1.02, 1.28)][take]
        count = (1, 2, 1)[take]
        if key == "frostpad" and take == 0:
            d, steps = 1.24, (.7, 1.46, 1.79, 1.8, 1.73, 1.35, .82)
        if key == "sailbill":
            count, d = 1+take, .16
            steps = (1.5,1.28,.93,.79,.6)
        if key == "tuftback":
            steps = (.81, 1.41, 1.32, 1.39, 1.22, 1.04, .62)
        if key == "brambleback":
            steps = (1., .77, .64, .68, .58)
        if key == "frostpad" and take == 1:
            steps = (.85,1.64,.63,.47,.32)
            d = .19
        for j in range(count):
            r.add(.012 + j*(d+.07), d, [p*s*(1-.12*j) for s in steps],
                  ((a*.89, a, a*.9), b, c), 1-.14*j,
                  .23 if key in ("sailbill", "brambleback") or take == 1 else .071, wobble, .60)
            if key == "brambleback" or (key == "frostpad" and take != 0):
                r.add(.024+j*(d+.07),d*.93, (112,74,60,55),(321,657,1338),.55,.22,28,.62)
            if key == "tuftback":
                r.add(.026+j*(d+.07),d*1.04, (194,256,251,189,151),(585,1047,1697),.25,.075,13,.37)
    elif key in WHISTLES:
        base = WHISTLES[key]
        for i in range((2, 3, 1)[take]):
            p = base*r.rng.uniform(.89,1.14)
            d = (.11, .08, .29)[take]
            r.pip(.035 + (d+.06)*i, d, (p, 1.55*p, 1.23*p, p*.86), 1.)
    elif key == "quartzwing_moth":
        r.add(.02,.34+take*.09,(90,110),(370,1560,3670),1.,.23,14+take*4,.83,True)
    else:
        p = WATER[key]
        r.add(.02, .27+take*.085, (120,80), (220,520,1460), .28,.22,9,.45,True)
        for i in range(3+take):
            f = p*r.rng.uniform(.73,1.21)
            r.pip(.05+i*r.rng.uniform(.057,.094), .016+take*.008, (f,1.03*f,1.47*f), .29)


def human(gesture, register, take, r):
    p, size, airiness, pace, cavity, range_, r.opening = ACTORS[register]
    def say(at,d,steps,tract,gain=1.,breath=.018,**kw):
        formants = tuple(tuple(x*size*scale for x in f) if isinstance(f,tuple) else f*size*scale
                         for f,scale in zip(tract,cavity))
        r.add(at*pace,d*pace,[p*(1+(x-1)*range_) for x in steps],formants,
              gain,breath*airiness,**kw)

    ah, mm, air = (748,1250,2670), (267,1180,2220), (560,2160,4100)
    if gesture == "greet":
        # English /haɪ/, /heɪ/ and /hɛloʊ/. Synthesize the aspiration separately.
        start = ((740,1180,2580),(560,1910,2490),(585,1700,2480))[take]
        say(.008,.148,[1.,1.],start,.68,.215,whisper=True)
        if take == 2:
            say(.103,.147,[.85,1.,.91],start)
            say(.224,.09,[.9,1.03],(377,1020,2800),.63)
            say(.28,.355,[1.,1.36,1.14,.91],((565,512,374),(1130,912,775),2400))
        else:
            say(.112,.35+take*.056,[.94,1.26,1.17,1.05,.89],
                ((start[0], start[0], 415, 300),(start[1], start[1],1960,2320),2650))
    elif gesture in ("laugh","giggle"):
        giggle = gesture == "giggle"
        for j in range(3+take):
            factor = (1.45 if giggle else 1.12)*(1-j*.042)
            at = .012+j*(.151 if giggle else .221)
            say(at,.075,[1.,.93],air,.44,.21,whisper=True)
            say(at+.045, .108 if giggle else .16,
                [factor,1.19*factor,.79*factor],(476,2100,2760) if giggle else ah,
                1-j*.14,.066)
    elif gesture == "snore":
        say(.03,.72+.093*take,[.65,.61,.72,.83],mm,.9,.089,wobble=23,flutter=.79)
        say(1.12,.56,[.7,.6],(340,850,1870),.29,.17,whisper=True)
    elif gesture == "hum":
        for j,note in enumerate(NOTES[take]):
            f = 1.12*2**(note/12)
            say(.02+j*.325, .34 if j < len(NOTES[take])-1 else .56,
                [.98*f,f,f,f*.986],mm,.76,.006)
    elif gesture == "cough":
        for j in range(1+take%2):
            say(.012+j*.35,.16,[1.42,1.05,.78],(1079,2110,3220),.97,.32,wobble=23,whisper=True)
            say(.077+j*.35,.18,[.92,.81,.73],ah,.71,.15,wobble=28,flutter=.5)
    elif gesture == "sneeze":
        say(.01,.34,[1.,1.6],ah,.48,.138)
        say(.43,.207,[1.,1.],(1920,3100,4600),.79,.26,whisper=True)
        say(.514,.32,[1.39,.99,.84],(375,865,2170),1.,.08)
    elif gesture == "sigh":
        say(.018,.63+.09*take,[1.19,.94,.66,.57],ah,.51,.18)
        say(.28,.59,[1.,1.],(626,1540,3290),.53,.145,whisper=True)
    elif gesture == "ponder":
        say(.022,.43+.1*take,[1.,.89,1.28,1.09],mm,.75,.032)
    elif gesture == "query":
        say(.014,.075,[1.,1.],ah,.39,.19,whisper=True)
        say(.055,.23+.07*take,[.87,.97,1.42],(628,1390,2500),1.,.043)
    elif gesture == "grunt":
        say(.012,.21+take*.055,[.98,.85,.6],(549,1190,2120),.94,.044,flutter=.47)
    else:
        raise KeyError(gesture)


def listing():
    for species in ("breath", *VOICES, *WHISTLES, "quartzwing_moth", *WATER):
        for take in range(3):
            yield f"{species}_{take}", animal, (species, take)
    for voice in range(len(ACTORS)):
        for gesture in REACT:
            for take in range(3):
                yield f"{gesture}_{voice}_{take}", human, (gesture, voice, take)


def encode(data):
    with io.BytesIO() as dst:
        with wave.open(dst,"wb") as w:
            w.setparams((1,2,RATE,0,"NONE",""))
            w.writeframes(data)
        return dst.getvalue()


def save(path, content):
    if not path.exists() or path.read_bytes() != content:
        path.write_bytes(content)


def metadata(name, kind):
    guid = hashlib.sha256(("village-calls/"+name).encode()).hexdigest()[:32]
    head = f"fileFormatVersion: 2\nguid: {guid}\n"
    if kind == "Folder":
        return (head + "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n").encode()
    if kind == "Text":
        return (head + "TextScriptImporter:\n  externalObjects: {}\n").encode()
    return (head + """AudioImporter:
  externalObjects: {}
  serializedVersion: 6
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 24000
    compressionFormat: 0
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 1
  normalize: 0
  preloadAudioData: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
""").encode()


def describe(name, wav):
    with wave.open(io.BytesIO(wav)) as f:
        assert f.getparams()[:3] == (1,2,RATE), name
        samples = f.getnframes()
        raw = f.readframes(samples)
    a = struct.unpack(f"<{samples}h",raw)
    peak = max(abs(s) for s in a)
    rms = math.sqrt(sum(s*s for s in a)/samples)/32768
    assert .17*RATE < samples < RATE*3 and 0 < peak < 32700 and .034 < rms < .16,name
    assert a[0] == a[-1] == 0,name
    # One letter per 20 ms of the actual clip, zero padded on release.
    levels = []
    for i in range(0,samples,480):
        levels.append(math.sqrt(sum(s*s for s in a[i:i+480])/480))
    env = "".join(chr(65 + round(25*(v/max(levels))**.72)) for v in levels)+"A"
    return dict(key=name, envelope=env, samples=samples, sha256=hashlib.sha256(wav).hexdigest())


def main():
    p = argparse.ArgumentParser(description=__doc__)
    group = p.add_mutually_exclusive_group(required=True)
    group.add_argument("--bake",action="store_true")
    group.add_argument("--check",action="store_true")
    group.add_argument("--reel",type=Path)
    mode = p.parse_args()
    output, takes = [], []
    if mode.bake:
        BANK.mkdir(parents=True,exist_ok=True)
        save(BANK.with_suffix(".meta"),metadata("VillageCalls","Folder"))
        save(CUES.with_suffix(".json.meta"),metadata(CUES.name,"Text"))
    for name, render, args in listing():
        path = BANK/(name+".wav")
        if mode.bake:
            r = Reel(name)
            render(*args,r)
            save(path,encode(r.pcm()))
            save(path.with_suffix(".wav.meta"),metadata(name,"Audio"))
        wav = path.read_bytes()
        output.append(describe(name,wav))
        assert metadata(name,"Audio").splitlines()[1] in path.with_suffix(".wav.meta").read_bytes()
        if mode.reel:
            takes.append(wav[44:])
    doc = dict(source="Original in-project synthesis, scripts/audio/ambient_calls.py",
               rights="Blockiverse game assets, LICENSE.md", rate=RATE, rows=output)
    if mode.bake:
        save(CUES,(json.dumps(doc,indent=2)+"\n").encode())
    assert doc == json.loads(CUES.read_bytes())
    assert sorted(x["key"] for x in output) == sorted(x.stem for x in BANK.glob("*.wav"))
    assert len(set(x["sha256"] for x in output)) == len(output)
    if mode.reel:
        mode.reel.parent.mkdir(parents=True, exist_ok=True)
        save(mode.reel,encode(bytes(9600).join(takes)))
    print(len(output),"mono calls verified,",round(sum(x["samples"] for x in output)/RATE,1),"seconds")


if __name__ == "__main__":
    main()
