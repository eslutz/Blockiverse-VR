"""Build a reviewable cast script from the English lines that Unity actually returns.

No-argument invocation is offline. Producing a provider audition requires an active
shared ledger, a confirmed script digest and the dedicated PC credential.
"""

import argparse
import hashlib
import json
import re
import wave
from collections import Counter
from dataclasses import asdict, dataclass
from io import BytesIO
from pathlib import Path

from conversation import ACCOUNTS, GESTURE_FOR, PEOPLE
from provider import VOICE_RATE, OpenAI, verify_voice, voice_request
from spending import COST, configured_ledger

ROOT = Path(__file__).resolve().parents[2]
SCRIPTS = ROOT / "Assets/Blockiverse/Scripts/Npc"
OUTPUT = ROOT / "Assets/Blockiverse/Audio/Resources/Speech"
CUES = ROOT / "Assets/Blockiverse/UI/Resources/People/performances.txt"
STORIES = CUES.with_name("stories.json")
APPROVALS = Path(__file__).with_name("recording_approvals.json")
WORK = ROOT / ".tmp/blockiverse-dialogue/auditions"
ROLES = {p["name"].split()[0]: p["id"] for p in PEOPLE.values()}
PAIR = ("Della", "Clara")
# Lines defined away from the code that speaks them. Each keeps the scene, and
# so the cue and tone rules, of its call site, and enters the script (and
# performances.txt) at that call site. Keys are a member, or member.QuestArm.
MOVED = {
    # The Speak rotation in NpcPeople.cs.
    "KateChallenge": ("Speak", r"NpcLines\.KateChallenge\b"),
    "QuestNews": ("Speak", r"NpcLines\.QuestNews\b"),
    "Tip": ("Speak", r"NpcLines\.Tip\b"),
    "Anecdote": ("Speak", r"NpcLines\.Anecdote\b"),
    "Musing": ("Speak", r"NpcLines\.Musing\b"),
    "Fondness": ("Speak", r"NpcLines\.Fondness\b"),
    # Kate accepting an expedition in NpcQuests.Talk.
    "ExpeditionStart": ("Talk", r"NpcLines\.ExpeditionStart\b"),
    # Clara and Della declining a three-way outing in NpcCourtship.
    "AllThreeReady": ("SpecialOuting", r"NpcLines\.AllThreeReady\b"),
    # The garden walk's thanks, said by the pair when the quest is handed in.
    "Thanks.Lanterns": ("Quest", r"NpcResult\.Yes\(Thanks\(quest\), true(?:\)|,)"),
}
# Members that only one resident ever says, whatever their switch arms read.
SPOKEN_BY = {"KateChallenge": ("Kate",), "ExpeditionStart": ("Kate",)}
TONE = {
    "warm": "Speak warmly to one familiar person standing nearby.",
    "thoughtful": "Take it a little slower, as though remembering a particular day.",
    "amused": "There is a small smile in your voice. Keep the joke understated.",
    "delighted": "Brighten naturally with delight, without raising your voice.",
    "concerned": "Measured and concerned. Leave room for an answer.",
    "hurt": "Quietly hurt, careful and reserved.",
    "firm": "Be direct and firm without shouting.",
}


@dataclass(frozen=True)
class Reading:
    resident: str
    text: str
    scene: str
    tone: str

    @property
    def file(self):
        return (
            self.resident
            + "/"
            + hashlib.sha256(self.text.encode()).hexdigest()[:24]
            + ".wav"
        )

    @property
    def actor(self):
        return PEOPLE[self.resident]

    @property
    def delivery(self):
        return self.actor["delivery"] + " " + TONE[self.tone]

    @property
    def direction(self):
        emotion = {
            "amused": "Playful",
            "thoughtful": "Reflective",
            "delighted": "Delighted",
            "warm": "Grateful",
            "concerned": "Uneasy",
            "firm": "Angry",
            "hurt": "Hurt",
        }[self.tone]
        return emotion, GESTURE_FOR[self.tone]

    @property
    def revision(self):
        return hashlib.sha256(
            voice_request(self.actor["voice"], self.delivery, self.text).encode()
        ).hexdigest()


def source(section):
    return (SCRIPTS / f"Npc{section}.cs").read_text(encoding="utf-8-sig")


def stock():
    """Original Unity dialogue, separate from externally supplied story takes."""
    # All names and quest ownership come from the same definitions the game
    # uses. Never infer the cast from numeric enum offsets.
    quest_cast = {
        task: (person,)
        for person, task in re.findall(
            r"NpcKind\.(\w+) => new\(NpcQuest\.(\w+),", source("Relationships")
        )
    }
    if {item[0] for item in quest_cast.values()} != set(ROLES):
        raise ValueError("The quest cast is out of date.")
    quest_cast["Lanterns"] = PAIR
    readings = {}
    pending = {moved: [] for moved in MOVED}

    def add(key):
        if key.file in readings and readings[key.file].text != key.text:
            raise ValueError("Recording key collision.")
        readings[key.file] = key

    def arrive(moved):
        waiting, pending[moved] = pending[moved], []
        if moved == "Musing":
            # The closing turn was one switch: each resident's close-friend
            # line, then their ordinary one.
            fond, pending["Fondness"] = pending["Fondness"], []
            for key in waiting:
                for close in fond:
                    if close.resident == key.resident:
                        add(close)
                add(key)
            waiting = [k for k in fond if k.resident not in {w.resident for w in waiting}]
        for key in waiting:
            add(key)

    for part, start in (
        ("Lines", "static partial class NpcLines"),
        ("Lines.Reactions", "static partial class NpcLines"),
        ("Lines.Daily", "static partial class NpcLines"),
        ("Lines.Visits", "static partial class NpcLines"),
        ("Lines.Gatherings", "static partial class NpcLines"),
        ("Lines.Partnership", "static partial class NpcLines"),
        ("Lines.Group", "static partial class NpcLines"),
        ("Lines.Errands", "static partial class NpcLines"),
        ("People", "NpcResult Speak("),
        ("Quests", "NpcResult Talk("),
        ("Social", "static NpcResult Trade("),
        ("Courtship", "public sealed partial class"),
    ):
        raw = source(part)
        raw = raw[raw.index(start) :]
        scene = member = part
        continuation = ()
        for row in raw.splitlines():
            if row.strip().startswith("//"):
                continue
            for moved, (_, site) in MOVED.items():
                if pending[moved] and re.search(site, row):
                    arrive(moved)
            method = re.search(
                r"(?:string|NpcResult)\s+(\w+)\(|const string (\w+)\s*=", row
            )
            if method:
                member = method[1] or method[2]
            branch = re.search(r"NpcKind\.(\w+)(?: when .+?)?\s*=>", row)
            quest = re.search(r"NpcQuest\.(\w+)\s*=>", row)
            moved = member + "." + quest[1] if quest else member
            moved = moved if moved in MOVED else None
            scene = MOVED[moved][0] if moved else member
            speakers = continuation
            if branch:
                speakers = (branch[1],)
            if quest:
                speakers = quest_cast[quest[1]]
            if re.search(r"^\s*_\s*=>", row):
                speakers = ("Kate",) if part == "People" else ("Ben",)
            if part == "People" and re.search(r"^\s*[01] =>", row):
                speakers = ("Kate",)
            speakers = SPOKEN_BY.get(member, speakers)
            continuation = speakers if row.rstrip().endswith(":") else ()
            # NpcResult keeps journal-only text in its `detail:` argument. It
            # is never voiced, so nothing after that label enters the script.
            for literal in re.findall(r'"(?:[^"\\]|\\.)*"', row.partition("detail:")[0]):
                words = json.loads(literal).partition("\n")[0]
                if len(words) < 3 or not words[0].isalpha():
                    continue
                if words[-1] not in ".!?…":
                    raise ValueError(f"Unclassified script fragment in {part}: {words}")
                cast, cue, tone = performance(part, scene, words, speakers)
                for name in cast:
                    key = Reading(ROLES[name], words, cue, tone)
                    if moved:
                        pending[moved].append(key)
                    else:
                        add(key)
    for moved in MOVED:
        if pending[moved]:
            raise ValueError(f"No call site speaks the moved line {moved}.")
    for resident, bonds in ACCOUNTS.items():
        for other, (words, tone) in bonds.items():
            scene = "About" + PEOPLE[other]["name"].split()[0]
            key = Reading(resident, words, scene, tone)
            if key.file in readings or key.tone not in TONE:
                raise ValueError(
                    "Missing unique connection performance for " + resident
                )
            readings[key.file] = key
    return list(readings.values())


def story_reading(line):
    return Reading(line["resident"], line["text"], line["scene"], line["tone"])


def dialogue():
    # All story takes are imported together. Development previews never enter
    # the recorded index. recordings.py compares this set with the entire script.
    readings = stock()
    if APPROVALS.exists():
        for line in json.loads(STORIES.read_bytes())["lines"]:
            readings.append(story_reading(line))
    return readings


def performance(part, scene, words, speakers):
    # Restrict shared service branches to the actual speakers. Quest objectives
    # and inventory counters remain visual text after the spoken first line.
    if part == "Quests" and not speakers:
        for names, prefixes in (
            (
                PAIR,
                ("Help us both", "Light the garden", "Meet us in", "We met on this"),
            ),
            (("Mara",), ("Quiet night", "Check the route")),
            (
                ("Owen",),
                (
                    "Help me light",
                    "I’ve got your key",
                    "I’ll hang your key",
                    "The room by the back window",
                    "Check the bed",
                    "Meet me at the lit",
                ),
            ),
            (("Clara",), ("Bring two glass",)),
            (("Tess",), ("Find a natural", "Bring a clipping")),
            (("Bram",), ("Good as a", "Select worn")),
            (("Kate",), ("I go out", "Three minutes", "See you back")),
        ):
            if words.startswith(prefixes):
                speakers = names
                break
    if words.startswith(
        ("We make that choice", "Let’s finish our garden", "Only if all three")
    ):
        speakers = PAIR
    cue = scene
    speaker = speakers[0] if len(speakers) == 1 else None
    tone = {
        "DoneAlready": "warm",
        "RewardSpace": "warm",
        "TradeCost": "warm",
        "InnCost": "warm",
        "InnServed": "delighted" if speaker == "Mara" else "warm",
        "PackFull": "warm",
        "Enough": "thoughtful",
        "AlreadyHelped": "warm",
        "MissingItem": "warm",
        "TalkFirst": "warm",
        "TakeSpace": "thoughtful",
        "AskWork": "warm",
        "AcceptClarification": "thoughtful",
        "OnePromise": "firm",
        "NothingDue": "warm",
        "TooSoon": "thoughtful",
        "SetAside": "thoughtful",
        "DeclineGroup": "concerned",
        "AskEveryone": "warm",
        "ChoosePartners": "warm",
        "PriorAgreement": "firm",
        "RespectChoice": "concerned",
        "AgreeToGroup": "warm",
        "WelcomeGroup": "delighted",
        "Unavailable": "thoughtful",
        "OpenToMore": "warm",
        "AtEase": "warm",
        "PreferFriends": "thoughtful",
        "DeclineArrangement": "concerned",
        "PromiseLater": "concerned",
        "HonorPromises": "firm",
        "OpenPartners": "delighted",
        "ExclusivePartners": "delighted",
        "TakeTime": "warm",
        "NoGroup": "thoughtful",
        "GroupTomorrow": "concerned",
        "BringBread": "warm",
        "Gather": "warm",
        "AnotherDay": "warm",
        "FinishFirst": "warm",
        "WaitForVisit": "warm",
        "Gift": "delighted",
        "Thanks": "delighted",
        "Initiative": "amused" if "Kate" in speakers or "Mara" in speakers else "warm",
        "Space": "hurt",
        "Wary": "firm",
        "Uneasy": "hurt",
        "Refuse": "firm",
        "Hurt": "hurt",
        "Appreciation": "delighted",
        "Friends": "warm",
        "Attraction": "delighted",
        "Date": "delighted",
        "Flirt": "amused",
        "Confidence": "thoughtful",
        "Apology": "thoughtful",
        "SpecialOuting": "amused",
        "MeetFor": "amused" if "Kate" in speakers or "Iri" in speakers else "warm",
        "Remember": "amused" if speaker in {"Owen", "Mara", "Iri"} else "thoughtful",
        "Help": "delighted" if speaker in {"Clara", "Mara", "Nell", "Iri"} else "warm",
        "Amends": "thoughtful",
        "Promise": "firm" if speaker in {"Kate", "Bram", "Tess"} else "warm",
        "KeptPromise": "amused" if speaker in {"Iri", "Kate", "Mara"} else "delighted",
        "Favor": "amused" if speaker in {"Mara", "Iri", "Kate", "Bram"} else "warm",
        "Reassure": "thoughtful",
        "Disclose": "thoughtful",
        "SharedMeal": "amused"
        if speaker in {"Iri", "Kate", "Mara", "Bram", "Ben", "Tess"}
        else "warm",
        "SharedWalk": "amused" if speaker in {"Iri", "Kate", "Bram"} else "warm",
        "SharedGarden": "amused"
        if speaker in {"Kate", "Bram", "Mara", "Ben"}
        else "warm",
        "Celebration": "delighted",
        "SharedExcursion": "amused"
        if speaker in {"Kate", "Mara", "Iri"}
        else "thoughtful",
    }.get(cue, "warm")
    if scene == "Speak":
        if words.startswith(
            (
                "Kate came in",
                "Iri wants",
                "I drew a perfect",
                "Clara says",
                "I made Della",
                "Iri sketched",
                "Mara could",
                "Della calls",
                "I built that pier",
                "Nell thinks",
                "Did you notice",
                "I’ve put your initials",
            )
        ):
            tone = "amused"
        if words.startswith(
            (
                "Bram still",
                "My wife could",
                "Kate says",
                "Clara made",
                "Della knows",
                "The crew came home",
            )
        ):
            tone = "thoughtful"
    if words.startswith(("That hurt", "I need some space", "I’ve been feeling")):
        tone = "hurt"
    elif words.startswith(
        (
            "No favors",
            "Let’s keep this brief",
            "Decide who",
            "Talk about your",
            "One commitment",
        )
    ):
        tone = "firm"
    elif words.startswith(
        (
            "I’m not ready",
            "Everyone must",
            "That arrangement",
            "I need some time",
            "Only if",
        )
    ):
        tone = "concerned"
    elif words.startswith(
        (
            "I needed to",
            "I hear you",
            "We make",
            "Let’s stay friends",
            "Thank you for explaining",
            "Thank you. Let’s talk again tomorrow",
        )
    ):
        tone = "thoughtful"
    elif words.startswith(("We’ve all", "Yes.", "We met on", "Just as you")):
        tone = "delighted"
    elif words.startswith(("I usually get", "I was going to", "First one to")):
        tone = "amused"
    return speakers or ROLES, cue, tone


def cues(readings):
    return "".join(
        f"{r.file[:-4]} {r.direction[0]} {r.direction[1]}\n" for r in readings
    )


def review_list(readings):
    return [
        {
            **asdict(r),
            "voice": r.actor["voice"],
            "delivery": r.delivery,
            "file": r.file,
            "revision": r.revision,
        }
        for r in readings
    ]


def digest(entries):
    return hashlib.sha256(json.dumps(entries, sort_keys=True).encode()).hexdigest()


def encode_wav(pcm):
    binary = BytesIO()
    with wave.open(binary, "wb") as output:
        output.setnchannels(1)
        output.setsampwidth(2)
        output.setframerate(VOICE_RATE)
        output.writeframes(pcm)
    return binary.getvalue()


def audition(reading, work, ledger, provider):
    # One attempt, including on transcript mismatch, consumes one reservation.
    folder = work / reading.revision
    file = folder / reading.file
    receipt = file.with_suffix(".sha256")
    if file.exists() or receipt.exists():
        if (
            receipt.is_file()
            and file.is_file()
            and hashlib.sha256(file.read_bytes()).hexdigest() == receipt.read_text()
        ):
            return False
        raise ValueError("Incomplete audition. Review that take separately.")
    folder.mkdir(parents=True, exist_ok=True)
    file.parent.mkdir(parents=True, exist_ok=True)
    deadline = ledger.reserve("authored")
    transcript, audio = provider.speak(
        reading.actor["voice"], reading.delivery, reading.text, deadline
    )
    wav = encode_wav(verify_voice(reading.text, transcript, audio))
    with file.open("xb") as out:
        out.write(wav)
    receipt.write_text(hashlib.sha256(wav).hexdigest())
    return True


def unity_settings(path):
    # Keep Unity's GUID stable across retakes. The presenter reads the loaded
    # clip's PCM for mouth movement and releases it on the last frame.
    meta = path.with_suffix(".wav.meta")
    if meta.exists():
        return
    guid = hashlib.sha256(
        ("speech/" + path.parent.name + "/" + path.name).encode()
    ).hexdigest()[:32]
    meta.write_bytes(
        f"""fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 6
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 24000
    compressionFormat: 1
    quality: 0.65
    conversionMode: 0
    preloadAudioData: 0
  platformSettingOverrides: {{}}
  forceToMono: 1
  normalize: 0
  preloadAudioData: 0
  loadInBackground: 1
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
""".encode()
    )


def import_reviewed(reading, work, dest, verified_digest):
    file = work / reading.revision / reading.file
    wav = file.read_bytes()
    if (
        verified_digest != hashlib.sha256(wav).hexdigest()
        or file.with_suffix(".sha256").read_text() != verified_digest
    ):
        raise ValueError("Reviewed audio or script changed.")
    with wave.open(BytesIO(wav), "rb") as clip:
        if (clip.getnchannels(), clip.getframerate(), clip.getsampwidth()) != (
            1,
            VOICE_RATE,
            2,
        ):
            raise ValueError("Expected 24 kHz mono WAV.")
    target = dest / reading.file
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(wav)
    unity_settings(target)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--review",
        action="store_true",
        help="Write the offline script to the ignored review directory.",
    )
    parser.add_argument(
        "--sync",
        action="store_true",
        help="Refresh the Unity performance index, offline.",
    )
    parser.add_argument("--resident", choices=sorted(PEOPLE))
    actions = parser.add_mutually_exclusive_group()
    actions.add_argument("--produce", metavar="SCRIPT_SHA256")
    actions.add_argument(
        "--import-reviewed",
        type=Path,
        help="JSON map from recording path to reviewed WAV SHA256.",
    )
    parser.add_argument(
        "--count", type=int, default=1, help="Maximum new attempts, default one."
    )
    args = parser.parse_args()
    # Never send externally directed lines through the audition pipeline.
    readings = stock() if args.produce or args.import_reviewed else dialogue()
    entries = review_list(readings)
    signature = digest(entries)
    print("Script SHA256", signature)
    print(len(entries), "readings", dict(Counter(r.resident for r in readings)))
    print(
        f"One pass reserves at most USD {len(entries) * COST['authored'] / 1_000_000:.3f}."
    )
    if args.sync:
        CUES.write_bytes(cues(dialogue()).encode())
    if args.review:
        WORK.mkdir(parents=True, exist_ok=True)
        (WORK / "script.json").write_text(
            json.dumps(entries, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
        )
    if args.produce:
        if signature != args.produce or args.count < 1:
            parser.error(
                "Review the current lines first and pass their exact SHA256 and a positive maximum."
            )
        ledger = configured_ledger()
        provider = OpenAI(ledger.project)
        made = 0
        for reading in readings:
            if args.resident and reading.resident != args.resident:
                continue
            if audition(reading, WORK, ledger, provider):
                made += 1
                print("Awaiting review", reading.file)
                if made == args.count:
                    break
    if args.import_reviewed:
        approved = json.loads(args.import_reviewed.read_bytes())
        if not isinstance(approved, dict) or set(approved) - {r.file for r in readings}:
            parser.error("The review list contains unknown recordings.")
        for reading in readings:
            if reading.file in approved:
                import_reviewed(reading, WORK, OUTPUT, approved[reading.file])


if __name__ == "__main__":
    main()
