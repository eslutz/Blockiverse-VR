#!/usr/bin/env python3
"""Validate the audio actually committed under Assets/Blockiverse/Audio.

    python3 scripts/audio/validate-audio-assets.py

This checks the FILES, not the generator. That distinction matters: the older
`validate-generated-audio.py` inspects `generate-audio.py`'s in-memory output, so
it would happily pass while the shipped audio was something else entirely. This check covers
both project originals and edited recordings, without requiring the source packs
or the offline synthesizer.

Enforces, per `docs/game-design/rulesets/voxel_audio_vfx_ruleset.md` §7:
  - every manifest cue exists on disk, and every committed cue is accounted for
  - 44.1 kHz effects or 24 kHz village calls, 16-bit PCM
  - mono one-shots (so they spatialize), stereo beds where declared
  - one-shot peaks near the project target; nothing clipped or near-silent
  - loop beds are continuous across the wrap point
  - every cue traces to a source file and a license
  - `.meta` import settings match the cue's kind
"""
import hashlib
import json
import math
import os
import struct
import subprocess
import sys
import unittest
import wave
from itertools import pairwise

from audio_asset_common import stable_guid
from journal_mix import JOURNAL

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
AUDIO_DIR = os.path.join(ROOT, "Assets/Blockiverse/Audio")
MANIFEST = os.path.join(HERE, "audio-manifest.json")

SAMPLE_RATE = 44100
TARGET_PEAK = 0.82
# One-shots are peak-normalized to TARGET_PEAK then offset by the cue's gain, so
# the band has to be wide enough for a deliberately quiet cue (footsteps sit a
# few dB down) while still catching a clipped or near-silent build.
PEAK_MIN, PEAK_MAX = 0.30, 0.999
BED_PEAK_MAX = 0.999
# Beds are levelled by loudness, not peak. Checking RMS spread rather than an
# absolute floor is what catches the real failure — one bed inaudible next to
# another — which a peak check misses entirely, since a single bird chirp can
# set a quiet bed's peak.
BED_RMS_SPREAD_DB = 14.0

CASCADE_BEDS = ("waterfall_loop", "emberfall_loop")
CASCADE_POPS = ("ember_pop_01", "ember_pop_02", "ember_pop_03")

# Files that are generated originals rather than processed third-party source.
GENERATED = {
    **dict.fromkeys(JOURNAL, "oneshot"),
    **dict.fromkeys(CASCADE_BEDS, "streaming"),
    "quench": "oneshot",
    "snow_wind_loop": "streaming",
    "bandage": "oneshot",
    "music_menu": "streaming",
    "music_day": "streaming",
    "music_night": "streaming",
    "music_cave": "streaming",
    "classic_block_break": "oneshot",
    "classic_block_place": "oneshot",
}


def read_wav(path):
    with wave.open(path, "rb") as handle:
        channels = handle.getnchannels()
        width = handle.getsampwidth()
        rate = handle.getframerate()
        frames = handle.getnframes()
        raw = handle.readframes(frames)
    samples = struct.unpack(f"<{len(raw) // 2}h", raw)
    return channels, width, rate, frames, samples


def peak_of(samples):
    return max((abs(s) for s in samples), default=0) / 32767.0


def load_manifest():
    with open(MANIFEST, encoding="utf-8") as handle:
        return json.load(handle)


class AudioAssetTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.manifest = load_manifest()
        cls.licensed = {c["cue"]: c for c in cls.manifest["cues"]}
        # Give synthesized environmental cues the same PCM, level,
        # loop and importer checks as the licensed environmental recordings.
        cls.cues = {**cls.licensed, "snow_wind_loop": {"kind": "bed"}, "quench": {"kind": "oneshot"}}
        cls.cues.update({name: {"kind": "bed", "channels": 1} for name in CASCADE_BEDS})
        cls.cues.update({name: {"kind": "oneshot"} for name in CASCADE_POPS})
        cls.cues["campfire_loop"] = {"kind": "bed", "channels": 2}
        cls.cues["torch_loop"] = {"kind": "bed", "channels": 1}
        cls.wavs = sorted(
            os.path.splitext(f)[0] for f in os.listdir(AUDIO_DIR) if f.endswith(".wav")
        )
        cls.cache = {}
        for name in cls.wavs:
            cls.cache[name] = read_wav(os.path.join(AUDIO_DIR, f"{name}.wav"))

    def test_every_committed_wav_is_accounted_for(self):
        """No orphans: a cue with no manifest row has no traceable license."""
        known = set(self.cues) | set(GENERATED)
        orphans = sorted(set(self.wavs) - known)
        self.assertEqual([], orphans,
                         f"committed audio with no manifest row or generator entry: {orphans}")

    def test_journal_cues_preserve_their_mix_and_stable_identity(self):
        self.assertFalse(set(GENERATED).intersection(self.licensed), "Two builders own the same cue")
        self.assertEqual(36, len(JOURNAL))
        hashes = set()
        for name, (variant, _, _) in JOURNAL.items():
            with self.subTest(cue=name):
                self.assertIn(variant, ("A", "B", "World"))
                channels, _, rate, count, samples = self.cache[name]
                self.assertEqual(channels, 1)
                self.assertLessEqual(count, rate, "Interaction should have a short tail")
                self.assertEqual((samples[0], samples[-1]), (0, 0))
                self.assertGreaterEqual(peak_of(samples), PEAK_MIN)
                self.assertLessEqual(peak_of(samples), 0.94)
                digest = hashlib.sha256(struct.pack(f"<{count}h", *samples)).digest()
                self.assertNotIn(digest, hashes, f"{name} repeats another cue")
                hashes.add(digest)
                with open(os.path.join(AUDIO_DIR, name + ".wav.meta"), encoding="utf-8") as file:
                    meta = file.read()
                self.assertIn("normalize: 0", meta)
                self.assertIn("forceToMono: 1", meta)
                guid = stable_guid(f"Assets/Blockiverse/Audio/{name}.wav")
                self.assertIn(f"guid: {guid}", meta)

    def test_journal_clips_are_referenced_by_the_player_rig(self):
        rig = os.path.join(ROOT, "Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab")
        with open(rig, encoding="utf-8") as file:
            prefab = file.read()
        for name in JOURNAL:
            with self.subTest(cue=name):
                guid = stable_guid(f"Assets/Blockiverse/Audio/{name}.wav")
                self.assertIn(f"fileID: 8300000, guid: {guid}, type: 3", prefab, name)

    def test_village_call_files_and_envelopes(self):
        """Validate the shipped 24 kHz actor clips against their motion and provenance."""
        subprocess.run([sys.executable, "-B", os.path.join(HERE, "ambient_calls.py"), "--check"],
                       check=True)

    def test_every_manifest_cue_exists(self):
        missing = sorted(set(self.cues) - set(self.wavs))
        self.assertEqual([], missing, f"manifest cues with no committed file: {missing}")

    def test_environment_mix_has_distinct_takes_and_stable_rig_bindings(self):
        names = {name for name, entry in self.licensed.items() if "mix" in entry}
        names.update(("torch_loop", "snow_wind_loop", "quench", *CASCADE_BEDS, *CASCADE_POPS))
        self.assertEqual(43, len(names))
        with open(os.path.join(ROOT, "Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab"),
                  encoding="utf-8") as file:
            prefab = file.read()
        hashes = set()
        for name in names:
            with self.subTest(cue=name):
                guid = stable_guid(f"Assets/Blockiverse/Audio/{name}.wav")
                self.assertIn(f"fileID: 8300000, guid: {guid}, type: 3", prefab)
                with open(os.path.join(AUDIO_DIR, name + ".wav.meta"), encoding="utf-8") as file:
                    self.assertIn(f"guid: {guid}", file.read())
                with open(os.path.join(AUDIO_DIR, name + ".wav"), "rb") as file:
                    digest = hashlib.sha256(file.read()).digest()
                self.assertNotIn(digest, hashes, f"{name} duplicates another environmental clip")
                hashes.add(digest)
                if self.cues[name]["kind"] == "bed":
                    self.assertGreaterEqual(self.cache[name][3], 18 * SAMPLE_RATE)
        for name in ("wind_loop", "swim_stroke", "swim_stroke_02", "swim_stroke_03"):
            self.assertIn(name, names)

    def test_ember_transients_follow_the_spark_without_overlapping_the_next_burst(self):
        for name in CASCADE_POPS:
            channels, _, rate, frames, samples = self.cache[name]
            self.assertEqual(1, channels)
            self.assertLess(frames / rate, .34)
            self.assertGreater(peak_of(samples[:rate // 100]), .3)
            self.assertGreater(peak_of(samples[rate // 40:]), .04)
            with open(os.path.join(AUDIO_DIR, name + ".wav.meta")) as file:
                self.assertIn("normalize: 0", file.read())

    def test_drinking_and_material_impacts_have_no_long_lead_in(self):
        for name in ("water_scoop", "block_break_glass", "block_break_oremetal"):
            with self.subTest(cue=name):
                samples = self.cache[name][4]
                step = SAMPLE_RATE // 1000
                power = [sum(x*x for x in samples[i:i+step]) for i in range(0, len(samples), step)]
                self.assertGreater(max(power[:20]), .02 * max(power))

    def test_every_generated_clip_exists(self):
        missing = sorted(set(GENERATED) - set(self.wavs))
        self.assertEqual([], missing, f"generated clips missing: {missing}")

    def test_format_is_uniform(self):
        for name in self.wavs:
            channels, width, rate, frames, _ = self.cache[name]
            with self.subTest(clip=name):
                self.assertEqual(SAMPLE_RATE, rate, f"{name}: sample rate {rate}")
                self.assertEqual(2, width, f"{name}: {width * 8}-bit, expected 16")
                self.assertGreater(frames, 0, f"{name}: empty")
                self.assertIn(channels, (1, 2), f"{name}: {channels} channels")

    def test_channel_layout_matches_cue_kind(self):
        """One-shots must be mono or they will not pan on a spatial source."""
        for name, entry in self.cues.items():
            channels = self.cache[name][0]
            expected = entry.get("channels", 1 if entry["kind"] == "oneshot" else 2)
            with self.subTest(clip=name):
                self.assertEqual(expected, channels,
                                 f"{name}: {channels}ch, manifest declares {expected}ch")

    def test_oneshot_levels(self):
        for name, entry in self.cues.items():
            if entry["kind"] != "oneshot":
                continue
            peak = peak_of(self.cache[name][4])
            with self.subTest(clip=name):
                self.assertGreaterEqual(peak, PEAK_MIN, f"{name}: peak {peak:.3f} too quiet")
                self.assertLessEqual(peak, PEAK_MAX, f"{name}: peak {peak:.3f} clipping")

    def test_beds_share_a_consistent_level(self):
        """Beds must sit within a few dB of each other.

        Before the build levelled them by integrated loudness, these sources
        spanned 29 dB peak-to-peak: the day ambience was effectively inaudible
        while the night bed dominated. RMS is the stdlib-only stand-in for the
        loudness measurement the build does with ffmpeg.
        """
        levels = {}
        for name, entry in self.cues.items():
            if entry["kind"] != "bed":
                continue
            samples = self.cache[name][4]
            peak = peak_of(samples)
            self.assertLessEqual(peak, BED_PEAK_MAX, f"{name}: peak {peak:.3f} clipping")
            rms = (sum((s / 32767.0) ** 2 for s in samples) / len(samples)) ** 0.5
            self.assertGreater(rms, 0.0, f"{name}: silent")
            if name == "torch_loop":
                # The close, handheld flame has deliberate gaps between crackles.
                self.assertTrue(-56 < 20 * math.log10(rms) < -49)
                continue
            levels[name] = 20.0 * math.log10(rms)

        self.assertTrue(levels, "no beds found")
        loudest = max(levels, key=levels.get)
        quietest = min(levels, key=levels.get)
        spread = levels[loudest] - levels[quietest]
        self.assertLessEqual(
            spread, BED_RMS_SPREAD_DB,
            f"bed levels span {spread:.1f} dB — {loudest} at {levels[loudest]:.1f} dB vs "
            f"{quietest} at {levels[quietest]:.1f} dB",
        )

    def test_weather_loops_have_no_dc_or_dominant_sub_bass(self):
        # Two cascaded 40 Hz low-pass stages give a repeatable rumble indicator
        # without requiring a signal processing package on the build machine.
        decay = math.exp(-2 * math.pi * 40 / SAMPLE_RATE)
        for name in ("rain_light_loop", "rain_heavy_loop", "snow_wind_loop", "wind_loop",
                     "day_ambience_loop", "night_ambience_loop", "cave_ambience_loop",
                     "submerged_loop", "emberflow_loop", *CASCADE_BEDS):
            channels, _, _, frames, data = self.cache[name]
            for channel in range(channels):
                with self.subTest(cue=name, channel=channel):
                    samples = data[channel::channels]
                    self.assertLess(abs(sum(samples)) / frames / 32768, 0.001)
                    first = second = low_energy = total = 0.0
                    for sample in samples:
                        first = decay * first + (1 - decay) * sample
                        second = decay * second + (1 - decay) * first
                        low_energy += second * second
                        total += sample * sample
                    self.assertLess(low_energy, total * 0.05)

    def test_beds_are_continuous_across_the_loop_point(self):
        """A bed wraps end-to-start every cycle; a step there ticks audibly.

        The builder crossfades the tail over the head, so the two ends should sit
        at a similar level rather than at zero.
        """
        for name, entry in self.cues.items():
            if entry["kind"] != "bed":
                continue
            _, _, _, _, samples = self.cache[name]
            window = min(len(samples) // 20, SAMPLE_RATE // 4) or 1
            head = sum(abs(s) for s in samples[:window]) / window / 32767.0
            tail = sum(abs(s) for s in samples[-window:]) / window / 32767.0
            with self.subTest(clip=name):
                louder = max(head, tail, 1e-6)
                self.assertLess(abs(head - tail) / louder, 0.75,
                                f"{name}: loop ends mismatch (head {head:.4f} vs tail {tail:.4f})")

    def test_water_and_outdoor_rain_have_distinct_timbres(self):
        # Measure the fraction of energy retained by two 1.6 kHz low-pass
        # stages. The old submerged stream retained only 31% and resembled rain.
        k = 1 - math.exp(-2 * math.pi * 1600 / SAMPLE_RATE)

        def midrange(cue):
            channels, _, _, _, data = self.cache[cue]
            a = b = retained = total = 0.
            for x in data[::channels]:
                a += k * (x - a)
                b += k * (a - b)
                retained += b * b
                total += x * x
            return retained / total

        self.assertGreater(midrange("submerged_loop"), .78)
        self.assertGreater(midrange("submerged_loop") - midrange("rain_heavy_loop"), .16)

    def test_eat_has_a_bite_followed_by_softer_chews(self):
        samples = self.cache["eat"][4]
        energy = [sum(s * s for s in samples[round(a*SAMPLE_RATE):round(b*SAMPLE_RATE)])
                  for a, b in ((0, .195), (.195, .415), (.415, .635))]
        self.assertGreater(energy[0], energy[1])
        self.assertGreater(energy[1], energy[2])
        self.assertGreater(energy[2], energy[0] * .01)

    def test_footsteps_are_prompt_distinct_and_level_matched(self):
        """The player schedules contacts on the stride. Silence inside a take shifts them."""
        families = ("soil", "earth", "sand", "stone", "wood", "glass", "metal",
                    "leaf", "snow", "gravelsand", "water")
        takes = set()
        for family in families:
            levels = []
            for variant in range(1, 5):
                name = f"footstep_{family}_{variant:02d}"
                with self.subTest(clip=name):
                    samples = self.cache[name][4]
                    self.assertFalse(samples in takes, f"{name} duplicates another step")
                    takes.add(samples)
                    ms = SAMPLE_RATE // 1000
                    power = [sum(v * v for v in samples[i:i + ms])
                             for i in range(0, len(samples), ms)]
                    peak = max(power)
                    self.assertGreater(peak, 0)
                    onset = next(i for i, v in enumerate(power) if v >= .02 * peak)
                    self.assertLessEqual(onset, 10, f"{name}: late onset {onset} ms")
                    self.assertLessEqual(power.index(peak), 60, f"{name}: late impact")
                    self.assertGreater(sum(power[45:]) / sum(power), .03,
                                       f"{name}: no tread release after the first impact")
                    if family in ("gravelsand", "sand"):
                        # Same source takes, different terrain. A first difference
                        # measures rapid changes regardless of playback gain.
                        edge = sum((b - a) ** 2 for a, b in pairwise(samples)) / sum(power)
                        if family == "gravelsand":
                            self.assertGreater(edge, .18, f"{name}: missing gravel crunch")
                        else:
                            self.assertLess(edge, .10, f"{name}: too much grit for soft sand")
                    db = 10 * math.log10(sum(power) / (SAMPLE_RATE * .3 * 32768 ** 2))
                    self.assertTrue(-31 <= db <= -23, f"{name}: {db:.1f} dB over one contact")
                    levels.append(db)
            if levels:
                self.assertLess(max(levels) - min(levels), 3.0, f"{family}: uneven step levels")

    def test_oneshots_start_and_end_quietly(self):
        """Edge fades keep a trimmed one-shot from clicking."""
        for name, entry in self.cues.items():
            if entry["kind"] != "oneshot":
                continue
            samples = self.cache[name][4]
            with self.subTest(clip=name):
                self.assertLess(abs(samples[0]) / 32767.0, 0.02, f"{name}: starts on a click")
                self.assertLess(abs(samples[-1]) / 32767.0, 0.02, f"{name}: ends on a click")

    def test_every_cue_has_a_source_and_license(self):
        licenses = self.manifest["licenses"]
        packs = self.manifest["packs"]
        for name, entry in self.licensed.items():
            sources = entry.get("mix", [name])
            self.assertTrue(sources, f"{name}: no sources")
            for source in sources:
                with self.subTest(clip=name, layer=source):
                    layer = self.licensed[source]
                    self.assertTrue(layer.get("source"), f"{name}: no source file recorded")
                    self.assertIn(layer.get("pack"), packs, f"{name}: unknown pack")
                    self.assertIn(layer.get("license"), licenses, f"{name}: unknown license")
                    self.assertEqual(packs[layer["pack"]]["license"], layer["license"])

    def test_approved_fire_edits_survive_rebuilds(self):
        recordings = self.manifest["fire_recordings"]
        self.assertEqual(set(recordings), {"campfire_loop", "torch_loop", *CASCADE_POPS})
        self.assertFalse(set(recordings).intersection(self.licensed))
        self.assertFalse(set(recordings).intersection(GENERATED))
        for cue, entry in recordings.items():
            with self.subTest(cue=cue):
                self.assertTrue(entry["sources"])
                with open(os.path.join(AUDIO_DIR, cue + ".wav"), "rb") as wav:
                    self.assertEqual(hashlib.sha256(wav.read()).hexdigest(), entry["sha256"])
        samples = self.cache["torch_loop"][4]
        step = SAMPLE_RATE // 10
        bursts = [peak_of(samples[i:i+step]) > .03 for i in range(0, len(samples), step)]
        self.assertLess(sum(bursts), len(bursts) * .15)
        self.assertGreaterEqual(sum(on and not prev for prev, on in zip(bursts, bursts[1:])), 6)

    def test_licenses_permit_shipping(self):
        for key, terms in self.manifest["licenses"].items():
            with self.subTest(license=key):
                self.assertTrue(terms["commercial_use"], f"{key}: commercial use not permitted")
                self.assertTrue(terms["modification"], f"{key}: modification not permitted")

    def test_meta_files_match_cue_kind(self):
        for name in self.wavs:
            meta_path = os.path.join(AUDIO_DIR, f"{name}.wav.meta")
            with self.subTest(clip=name):
                self.assertTrue(os.path.exists(meta_path), f"{name}: no .meta")
                with open(meta_path) as handle:
                    meta = handle.read()
                entry = self.cues.get(name)
                streaming = (entry or {}).get("kind") == "bed" or GENERATED.get(name) == "streaming"
                self.assertIn(f"loadType: {2 if streaming else 0}", meta,
                              f"{name}: wrong loadType for a {'bed' if streaming else 'one-shot'}")
                if name.startswith("footstep_"):
                    self.assertIn("normalize: 0", meta, f"{name}: preserve the level of each contact")
                if entry and entry["kind"] == "bed":
                    # Beds keep source mastering and stereo width; Unity's import
                    # normalize and mono fold would undo both.
                    self.assertIn("normalize: 0", meta, f"{name}: bed must not be re-normalized")
                    self.assertIn("forceToMono: 0", meta, f"{name}: bed must not be folded to mono")


if __name__ == "__main__":
    if not os.path.isdir(AUDIO_DIR):
        print(f"missing {AUDIO_DIR}", file=sys.stderr)
        sys.exit(1)
    unittest.main(verbosity=2)
