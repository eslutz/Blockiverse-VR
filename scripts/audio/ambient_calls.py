"""Build animation timing from mastered WAVs and check every recording's provenance.
The WAVs are the source assets. Never overwrite them when rebuilding the timing index.
Use --check to audit the committed bank, or --reel <path.wav> to audition the wildlife.
"""
import argparse
import hashlib
import io
import json
import math
import struct
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / "Assets/Blockiverse/Audio/Resources"
BANK = BASE / "VillageCalls"
CUES = BASE / "VillageCalls.json"
RATE = 24000
SOURCES = Path(__file__).with_name("village-calls-sources.json")
HOSTILES = ("veilpaw", "reedcaller", "dunewheel", "hollowbell", "vaultback", "shadehorn",
            "rootlurker", "slate_rattler", "siltmaw", "rime_prowler", "rift_skimmer", "saltclaw")
ANIMALS = ("tuftback", "chimehorn", "ironcrest_ibex", "brambleback", "sunpelt",
           "frostpad", "sailbill", "windcrest", "reedwing", "lantern_swift", "snowkite",
           "siftfoot", "mossback_hare", "quartzwing_moth", "gloam_snail", "ribbonfin",
           "glass_minnow", "siltback_terrapin", "saltfan_shrimp", "duskfin", "kelpback_ray",
           "flap", "terrapin_huff") + HOSTILES
REACT = ("ponder", "query", "sigh", "cough", "sneeze", "laugh", "giggle",
         "greet", "snore", "hum", "grunt")


def listing():
    for cue in ANIMALS:
        for take in range({"frostpad":7, "terrapin_huff":3}.get(cue,5)):
            yield f"{cue}_{take}"
    for voice in range(6):
        for gesture in REACT:
            for take in range(3):
                yield f"{gesture}_{voice}_{take}"


def check_source(path, source, digest):
    assert source["sha256"] == digest, f"{path.name}: master differs from source record"
    assert all(source.get(k) for k in ("title", "author", "edits", "url", "license_url")), path
    if source["license"] == "CC0-1.0":
        assert source["license_url"].rstrip("/") == "https://creativecommons.org/publicdomain/zero/1.0", path
        assert source["url"].startswith("https://freesound.org/people/"), path
        assert source["audio_url"].startswith("https://cdn.freesound.org/"), path
    else:
        assert source["license"] == "Original" and source["author"] == "Blockiverse", path
        assert source["license_url"] == "../../LICENSE.md", path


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
    sources = json.loads(SOURCES.read_bytes())
    assert set(sources) == {name + ".wav" for name in listing()}
    for cue in ANIMALS:
        if cue in HOSTILES or cue == "terrapin_huff":
            count = 3 if cue == "terrapin_huff" else 5
            group = [sources[f"{cue}_{i}.wav"] for i in range(count)]
            assert len({v["url"] for v in group}) >= 2, cue
            assert all(v["license"] == "CC0-1.0" for v in group), cue
            continue
        # Both additional variations must have credited, independent recordings.
        additions = [sources[f"{cue}_{take}.wav"] for take in (3, 4)]
        assert all(s["license"] == "CC0-1.0" for s in additions), cue
        assert len({s["url"] for s in additions}) == 2, cue
        reviewed = {sources[f"{cue}_{take}.wav"]["url"] for take in range(3)}
        assert all(s["url"] not in reviewed for s in additions), cue
    for name in listing():
        path = BANK/(name+".wav")
        if mode.bake:
            save(path.with_suffix(".wav.meta"),metadata(name,"Audio"))
        wav = path.read_bytes()
        output.append(describe(name,wav))
        source = sources[path.name]
        check_source(path, source, output[-1]["sha256"])
        for layer in source.get("layers", []):
            assert layer["license"] == "CC0-1.0" and layer["url"].startswith("https://freesound.org/people/")
            assert layer["title"] and layer["author"]
        if source.get("performance"):
            assert source["performance"] in ("bark", "growl", "howl")
            output[-1]["performance"] = source["performance"]
        if name.startswith("terrapin_huff"):
            assert output[-1]["samples"] <= RATE*.36, name
        assert metadata(name,"Audio").splitlines()[1] in path.with_suffix(".wav.meta").read_bytes()
        if mode.reel and name.rsplit("_", 1)[0] in ANIMALS:
            with wave.open(io.BytesIO(wav)) as reader:
                takes.append(reader.readframes(reader.getnframes()))
    doc = dict(source="scripts/audio/village-calls-sources.json",
               rights="CC0 recordings and original game assets, see docs/content/audio/ambient-calls.md", rate=RATE, rows=output)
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
