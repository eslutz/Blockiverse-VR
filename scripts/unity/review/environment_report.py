"""Local desktop XR evidence. Export only the named game frames and short game mixes."""

from html import escape
from itertools import groupby
import math
from pathlib import Path
import shutil
from statistics import median
import sys
import wave


# Each entry refers to a stable stage in the recorded command plan. The last
# field chooses the beginning, settled end or a contact in the game mix.
PAIRS = [
    ("weather", "Weather and exposure", (
        ("Drizzle", "Drizzle", "14-Drizzle", "tail"),
        ("Steady rain", "Rain", "15-Rain", "tail"),
        ("Under a roof", "Roof", "16-Roof", "start"),
        ("Glass canopy", "Glass", "17-Glass", "tail"),
        ("Thunderstorm", "Storm", "19-Storm", "tail"),
        ("Lightning and delayed thunder", "Strike", "20-Strike", "start"),
        ("Fog", "Fog", "13-Fog", "tail"),
        ("Light snow", "Snow", "24-Snow", "tail"),
        ("Blizzard", "Blizzard", "25-Blizzard", "tail"),
        ("Reduced snow", "ReducedSnow", "26-Reduced", "tail"),
        ("Pause during snow", "PauseSnow", "29-Pause", "start"),
    )),
    ("biomes", "Time, wind and shelter", (
        ("Wetlands at noon", "Noon", "04-Noon", "tail"),
        ("Wetlands at night", "Night", "06-Night", "tail"),
        ("Night ambience with music", "Ambience", "08-Ambience", "tail"),
        ("Day ambience alone", "QuietMusic", "10-QuietMusic", "tail"),
        ("Desert heat", "DunesHeat", "02-Noon", "tail"),
        ("Desert sunset", "DunesSunset", "05-RampDusk", "tail"),
        ("Desert midnight", "DunesMidnight", "06-Night", "tail"),
        ("Desert sunrise", "DunesSunrise", "07-RampDawn", "tail"),
        ("Rain heard inside a cave", "DunesRainCave", "11-Cave", "start"),
        ("Cold front", "Cold", "41-Cold", "tail"),
    )),
    ("fire", "Fire and water", (
        ("Campfire", "Fire", "34-Fire", "tail"),
        ("Rain over the campfire", "WetFire", "35-Rain", "tail"),
        ("Torch", "Torch", "37-Torch", "tail"),
        ("Wading", "Wade", "45-Wade", "step"),
        ("Diving and swimming", "Swim", "46-Swim", "start"),
        ("Surfacing", "Surface", "49-Surface", "start"),
        ("Submerged during rain", "RainSwim", "52-Swim", "start"),
        ("Emberflow during rain", "RainEmber", "56-Emberflow", "start"),
        ("Return to title", "Menu", "112-Menu", "start"),
    )),
]

EXTRAS = (
    ("Wet campfire and torch", "DuoRain", "66-Rain"),
    ("Steam in rain", "RainingShore", "74-Rain"),
    ("Quench", "79-Quench.png", "79-Quench"),
    ("Cold breath", "85-QuietCold.png", "85-QuietCold"),
    ("Wind on a freezing night", "ColdWind", "86-Ambience"),
    ("Storm with Reduced Flash", "ReducedStrike", "22-Strike"),
    ("Return to clear weather", "AfterSnow", "32-Clear"),
    ("Wind", "DunesHotWind", "09-Ambience"),
    ("Diving in brine", "Brine", "96-Brine"),
    ("Freshwater rain rings", "Extra16-Rain.png", "16-Rain"),
    ("Brine rain rings", "Extra17-BrinePond.png", "17-BrinePond"),
    ("Reduced particles", "ExtraReducedPond", "18-Reduced"),
    ("Dry spell", "ExtraStillPond", "20-Clear"),
    ("Low health", "Low", "102-LowHealth"),
    ("Respawn", "Respawn", "107-Respawn"),
    ("Material-aware edits", "ExtraModern", "05-Modern"),
    ("Classic block sounds", "ExtraClassic", "04-Classic"),
)

MOON = ("NewMoon", "WaxingCrescent", "FirstQuarter", "WaxingGibbous",
        "FullMoon", "WaningGibbous", "LastQuarter", "WaningCrescent")


MOON_NAMES = ("New moon", "Waxing crescent", "First quarter", "Waxing gibbous",
              "Full moon", "Waning gibbous", "Last quarter", "Waning crescent")


def export_audio(stage, out, key, segment, samples=None):
    hz, pcm = samples or stage.recording()
    marks = stage.values("marker")
    start = 0
    length = 5 * hz
    if isinstance(segment, int):
        start = max(0, segment - hz // 5)
        length = round(1.6 * hz)
    if segment == "tail":
        start = max(0, len(pcm) - length)
    if segment == "step" and marks:
        start = max(0, int(marks[0].split()[0]) - hz // 3)
        length = 6 * hz
    if segment == "switch" and marks:
        start = max(0, int(marks[len(marks) // 2].split()[0]) - hz * 3)
        length = 7 * hz
    portion = pcm[start:start + length]
    peak = max(map(abs, portion))
    if sys.byteorder != "little":
        portion.byteswap()
    filename = "audio/" + key + ".wav"
    with wave.open(str(out / filename), "wb") as stream:
        stream.setparams((1, 2, hz, 0, "NONE", "not compressed"))
        stream.writeframes(portion.tobytes())
    return filename, peak


def stage_at(stages, label):
    if not stages:
        return None
    stage = stages[int(label.split("-")[0])]
    if stage.label != label:
        raise ValueError(f"Expected {label}, found {stage.label}")
    return stage


def audio_tag(stage, out, key, segment, description):
    if not stage:
        return ""
    src, peak = export_audio(stage, out, key, segment)
    if not peak:
        return f'<small>{stage.label} · <a href="{src}">Digital silence</a> in this excerpt</small>'
    return (f'<audio controls preload="none" aria-label="{escape(description)}" src="{src}"></audio>'
            f'<small>{stage.label} · <a href="{src}">Game mix</a></small>')


def comparison_row(out, datasets, title, frame, label, segment, pair=True):
    items = []
    for index, (version, run) in enumerate(datasets):
        if not pair and index == 0:
            continue
        suffix, name = "", frame
        for group in ("Dunes", "Extra"):
            if frame.startswith(group):
                suffix, name = group, frame[len(group):]
                break
        stage = stage_at(run.get(suffix), "67-Menu" if index == 0 and frame == "Menu" else label)
        if not stage:
            continue
        key = version + frame.split(".")[0]
        if index == 0:
            path = stage.path / (name + ".jpg")
        elif frame == "Strike" or name.endswith(".png"):
            path = stage.path / (label + ".png")
        else:
            path = stage.path / (name + ".jpg")
        src = "frames/" + key + path.suffix
        if path.is_file():
            shutil.copyfile(path, out / src)
        caption = f"{version} · {title}"
        image = ""
        if path.is_file():
            image = (f'<a href="{src}"><img alt="{escape(caption)}" decoding="async" '
                     f'loading="lazy" src="{src}"></a>')
        elif index:
            raise FileNotFoundError(path)
        audio = audio_tag(stage, out, key, segment, caption)
        items.append(f'<figure><figcaption>{escape(caption)}</figcaption>{image}{audio}</figure>')
    return '<article>' + "".join(items) + '</article>'


def material_samples(datasets, out, contacts):
    """Extract from the actual mixer, including room tone and neighbouring steps."""
    routes = (("", "60-Walk"), ("Dunes", "15-Gravel"), ("", "45-Wade"))
    banks = (("meadow_turf", "Turf"), ("loose_loam", "Bare earth"), ("graystone", "Stone"),
             ("shingle_gravel", "Gravel"), ("pale_sand", "Sand"), ("work_plank", "Planks"),
             ("fallen_leaves", "Leaf litter"), ("snowpack", "Packed snow"),
             ("clearpane_glass", "Glass"), ("rustcore_ore", "Metal ore"), ("freshwater", "Wading"))
    recordings = {}
    for version, run in datasets:
        for suffix, label in routes:
            stage = stage_at(run.get(suffix), label)
            if not stage:
                continue
            steps, _ = contacts(stage)
            # Some early baselines ended the audio take before recording the
            # last few steps. Only present contacts actually captured.
            by_frame = {f: value for _, f, event, value in stage.events if event == "marker"}
            marks = [by_frame.get(f) for _, f, event, _ in stage.events if event == "step"]
            if version == "After" and any(mark is None for mark in marks):
                raise ValueError(f"{version} {label}: missing footfall markers")
            samples = stage.recording()
            for block, name in banks:
                if (version, block) in recordings:
                    continue
                matches = [(step, mark) for step, mark in zip(steps, marks) if mark is not None and step.material == block]
                if not matches:
                    continue
                step, mark = matches[0]
                cut, _ = export_audio(stage, out, version + "-" + block, int(mark.split()[0]), samples)
                legend = escape(f"{version} · {name}")
                recordings[version, block] = (
                    f'<div><b>{version}</b> · {escape(step.clip)}'
                    f'<audio controls preload="none" aria-label="{legend}" src="{cut}"></audio></div>')
    cards = []
    for block, name in banks:
        if ("After", block) not in recordings:
            raise ValueError(f"No game recording for {block}")
        rows = "".join(recordings.get((version, block), "") for version, _ in datasets)
        cards.append(f'<figure><figcaption>{name}</figcaption>{rows}</figure>')
    return ('<h2 id="surfaces">Listen by surface</h2>'
            '<p>Each clip begins just before a contact on the named surface. The sound label comes from the '
            'game. Adjacent steps and background sounds remain in the mix.</p>'
            '<div class="banks">' + "".join(cards) + '</div>')


def gait_panel(datasets, out, contacts, alignment):
    columns = []
    for label, suffix, description in (("60-Walk", "", "Trail · pace changes"),
                                       ("15-Gravel", "Dunes", "Sand, glass, ore, logs and leaves"),
                                       ("62-Smooth", "", "Smooth movement · bob off"),
                                       ("63-Bob", "", "Bob enabled in motion")):
        items = []
        for version, run in datasets:
            stage = stage_at(run.get(suffix), label)
            if stage is None:
                continue
            steps, gait = contacts(stage)
            audible = list(alignment(steps, gait))
            peak = max((abs(y) for _, _, y, _ in gait), default=0) * 1000
            correct = sum(s.correct for s in steps)
            match = f"{correct}/{len(steps)}"
            summary = f"<b>{match}</b> surface matches · <b>{peak:.1f} mm</b> peak vertical offset"
            by_speed = []
            for group, lo, hi in (("Slow", 0, 1), ("Walk", 1, 3), ("Run", 3, 20)):
                samples = [error for step, _, error in audible if lo <= step.speed < hi]
                if samples:
                    by_speed.append(f"{group} {median(samples):.0f} ms ({len(samples)})")
            if by_speed:
                summary += "<br>Median separation · " + " · ".join(by_speed)
            trace = []
            if gait:
                t0 = gait[0][0]
                span = max(.1, gait[-1][0] - t0)
                def sx(t):
                    return (t - t0) * 780 / span + 10
                path = " ".join(f"{sx(t):.1f},{56 - y * 720:.1f}" for t, _, y, _ in gait)
                trace.append('<svg viewBox="0 0 800 118" role="img" aria-label="Camera height and audible footfalls">'
                             '<path d="M10 56 H790" stroke="#aac2be" fill="none"/>'
                             f'<polyline points="{path}" fill="none" stroke="#174c46" stroke-width="2"/>')
                for step in steps:
                    at = sx(step.time + (step.onset_ms or 0) / 1000)
                    color = "#1f7852" if step.correct else "#b34821"
                    trace.append(f'<path d="M{at:.1f} 8v104" stroke="{color}" stroke-width="2" opacity=".64">'
                                 f'<title>{escape(step.material)} · {escape(step.clip)}</title></path>')
                trace.append('</svg>')
            details = []
            for block, group in groupby(steps, lambda step: step.material):
                clips = sorted({s.clip for s in group})
                details.append(f"<tr><th>{escape(block)}</th><td>{escape(', '.join(clips))}</td></tr>")
            audio = audio_tag(stage, out, version + label, "switch", description + " " + version)
            items.append(f'<figure><figcaption>{version} · {description}</figcaption><p>{summary}</p>'
                         f'{"".join(trace)}{audio}<details><summary>Surface and clip order</summary>'
                         f'<table>{"".join(details)}</table></details></figure>')
        columns.append('<article>' + "".join(items) + '</article>')
    return "".join(columns)


STYLE = """
:root { color-scheme: light; --ink:#1d3937; --muted:#42605c; --line:#ccd3c7; --green:#123f37; }
* { box-sizing:border-box }
body { margin:0; background:#f5f3e9; color:var(--ink); font: 17px/1.55 "Segoe UI", sans-serif }
main, .wrap { max-width:1210px; padding:0 clamp(15px,4vw,54px); margin:auto }
header { background:var(--green); color:#f8f5df; padding:46px 0 36px }
header p { max-width:68ch; margin-bottom:0 }
h1,h2 { font:600 clamp(28px,4vw,56px)/1.12 Georgia,serif; margin:.25em 0 }
h2 {font-size:clamp(24px,3vw,39px);margin-top:1.4em}
strong {letter-spacing:.13em; color:#ffcf80; font-size:.83rem}
a { color:inherit; text-underline-offset:.24em }
nav { display:flex; gap:12px 20px;flex-wrap:wrap; padding:16px 0;border-bottom:1px solid var(--line) }
article, .more { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,398px),1fr));gap:18px;margin:18px 0 }
.banks {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,295px),1fr));gap:12px}
.banks div{font-size:.87rem; overflow-wrap:anywhere}
.banks div + div{margin-top:9px}
.more article {margin:0;display:block}
figure {margin:0; min-width:0; border-radius:16px; background:#fffdf7; padding:15px; border:1px solid var(--line)}
figcaption{font-weight:650;margin-bottom:12px}
img {display:block;width:100%; aspect-ratio:21/22; border-radius:9px;object-fit:contain;background:#14201e}
svg {display:block;width:100%;background:#edf2e9;border-radius:6px}
audio {width:100%;height:40px;margin-top:10px}
small,summary, td,p.muted { color:var(--muted) }
details {margin-top:9px} summary {cursor:pointer}
table {font-size:.82rem;width:100%;text-align:left;border-collapse:collapse}
td, th {padding:5px;border-top:1px solid var(--line);overflow-wrap:anywhere}
.moon {display:grid;grid-template-columns:repeat(4,1fr);gap:10px}
.moon img{width:100%}.moon figure{padding:8px; font-size:.9rem}
@media(max-width:790px){.moon{grid-template-columns:repeat(2,1fr)}}
footer {margin:42px 0 64px}
"""


def pace_panel(stages, out, contacts, alignment):
    cards = []
    labels = ("Long slow walk", "Varying stick pressure", "Two sprints",
              "Walking", "Smooth", "Bob restored", "Smooth again")
    for title, stage in zip(labels, stages[2:9]):
        steps, gait = contacts(stage)
        groups = [key for key, _ in groupby(steps, lambda s: s.material)]
        starts = sum(int(key) for key, _ in groupby(gait, key=lambda sample: sample[3]))
        timing = [offset for _, _, offset in alignment(steps, gait)]
        summary = (f"{sum(s.correct for s in steps)}/{len(steps)} matching steps · "
                   f"{len(groups) - 1} surface changes · {starts} movement segments")
        height = max(abs(y) for _, _, y, _ in gait) * 1000
        stats = f"{height:.1f} mm peak bob"
        if timing:
            stats += f" · {len(timing)} pairs · {median(timing):.0f} ms median · {max(timing):.0f} ms max"
        clip = audio_tag(stage, out, "Pace" + stage.label, "switch", title)
        cards.append(f'<figure><figcaption>{title}</figcaption>{summary}<br>{stats}{clip}</figure>')
    return ('<h2 id="pace">Pace changes on two-block strips</h2><p>The first three runs return to the start '
            'between trials. The last four cards follow a single stick hold with three changes to the '
            'motion setting. The measured peak includes the frame of each switch.</p><div class="banks">'
            + "".join(cards) + '</div>')


def survival_panel(stages, out):
    cards = []
    for label, title in (("102-LowHealth", "Hurt and low health"), ("103-Eat", "Bite"),
                         ("104-Drink", "Drink"), ("105-Bandage", "Bandage"), ("106-Death", "Death")):
        clip = audio_tag(stage_at(stages, label), out, "Use" + label, "start", title)
        cards.append(f'<figure><figcaption>{title}</figcaption>{clip}</figure>')
    return '<h2 id="survival">Survival cues</h2><div class="banks">' + "".join(cards) + '</div>'


def mix_panel(stages, out, ranges):
    quiet = stage_at(stages, "09-MusicGap")
    first_pause = next(t for t, _, event, _ in quiet.events if event == "gap")
    restart = next(t for t, _, event, _ in quiet.events if event == "track")
    gap = restart - first_pause
    cards = []
    for title, label, part in (("Title", "00-Boot", "tail"), ("Daylight", "02-Music", "tail"),
                               ("Nightfall", "03-Night", "tail"), ("Cave", "04-Cave", "tail"),
                               ("First notes after the gap", "09-MusicGap", "tail"),
                               ("Back above ground", "10-Meadow", "tail")):
        stage = stage_at(stages, label)
        clip = audio_tag(stage, out, "Music" + label, part, title)
        cards.append(f"<figure><figcaption>{escape(title)}</figcaption>{clip}</figure>")
    rows = []
    spatial = stage_at(stages, "12-Ranges")
    samples = spatial.recording()
    names = {"BlockBreak": "Break a block", "ContainerOpen": "Open a container", "Footstep": "Footstep",
             "CampfireLoop": "Campfire", "TorchLoop": "Torch"}
    for name, group in groupby(ranges(spatial), key=lambda row: row[0]):
        clips = []
        for _, distance, offset, rms in group:
            db = f"{20 * math.log10(rms / 32768):.1f} dBFS" if rms else "Digital silence"
            key = f"{name}-{distance:g}m"
            path, _ = export_audio(spatial, out, key, offset, samples)
            desc = f"{names[name]} at {distance:g} metres"
            clips.append(f'<div><b>{distance:g} m</b> · {db}'
                         f'<audio controls preload="none" aria-label="{desc}" src="{path}"></audio></div>')
        rows.append(f'<figure><figcaption>{names[name]}</figcaption>{"".join(clips)}</figure>')
    return (f'<h2 id="music">Music and distance</h2><p>The cave track finished and the next one began '
            f'after {gap:.1f} seconds. Separate checks cover the shorter pause '
            'when the surroundings change.</p><div class="banks">' + "".join(cards) + '</div>'
            '<p>Each sound plays near the listener, then at 80% of its range, then 25 cm beyond. '
            'Levels are the RMS of the first 1.5 seconds in the mono game mix. The last clip '
            'in each group should be silent.</p><div class="banks">' + "".join(rows) + '</div>')


def thunder_panel(out, before, after):
    rows = []
    for label, stages in (("Before", before), ("After", after)):
        if not stages:
            continue
        take = stages[3]
        picture = take.path / (take.label + ".png")
        src = "frames/" + label + "DoubleStrike.png"
        shutil.copyfile(picture, out / src)
        title = label + " · two simultaneous strikes"
        clip = audio_tag(take, out, label + "DoubleStrike", "start", title)
        rows.append(f'<figure><figcaption>{title}</figcaption><a href="{src}">'
                    f'<img loading="lazy" alt="{title}" src="{src}"></a>{clip}</figure>')
    return ('<h3>Two strikes, one flash</h3>'
            '<p>The near clap starts first. Listen at about 1.25 seconds, when the distant sound arrives. '
            'The first recording cuts off the near clap. The updated mix lets both tails decay. '
            'The second strike shares the first visual flash.</p>'
            '<article>' + ''.join(rows) + '</article>')


def export(out, first, dunes, creative, mix, pace, storm, read_stages, contacts, alignment, ranges, passed):
    out = Path(out)
    (out / "frames").mkdir(parents=True, exist_ok=True)
    (out / "audio").mkdir(exist_ok=True)
    root = first[0].path.parent
    before = {}
    for suffix in ("", "Dunes", "Storm"):
        folder = root / ("EnvironmentBefore" + suffix)
        if (folder / "events.tsv").is_file():
            before[suffix] = read_stages(folder)
    lanes = [first[i] for i in (45, 60, 61, 62, 63)] + [dunes[15]] + pace[2:9]
    footfalls = [step for lane in lanes for step in contacts(lane)[0]]
    variants = len({s.clip for s in footfalls})
    lowest = min(s.similarity for s in footfalls)
    typical = median(s.similarity for s in footfalls)
    datasets = [("Before", before), ("After", {"": first, "Dunes": dunes, "Extra": creative})]
    blocks = [f"""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Blockiverse · Environment review</title><style>{STYLE}</style>
<header><div class="wrap"><strong>BLOCKIVERSE / DESKTOP XR SIMULATOR</strong>
<h1>Weather, water &amp; footsteps</h1>
<p>Six runs through New World · {passed} checks passed. Open a frame for the full view.
Audio comes directly from the game listener, mixed to mono with no loudness adjustment.
The first sky and heat comparisons isolate the picture with music and ambience muted.
Listen to those layers separately in the music and ambience examples.</p>
</div></header><main>
<nav><a href="#gait">Footfalls</a><a href="#pace">Pace changes</a><a href="#surfaces">Listen by surface</a><a href="#music">Music and distance</a><a href="#weather">Storms</a><a href="#biomes">Sky and shelter</a>
<a href="#fire">Fire and water</a><a href="#survival">Survival</a><a href="#details">Other effects</a><a href="#phase">Moon phases</a></nav>
<h2 id="gait">Footfalls and motion</h2>
<p><b>{len(footfalls)} listener checks · {variants} different clips</b><br>
Every contact on the updated walking and wading routes matches the terrain and the source recording.
The waveform comparison scored {typical:.3f} at the median and {lowest:.3f} at the lowest.
A score of 1 is a perfect match after adjusting for volume.</p>
<p>Lines mark footstep events with the measured sound delay. Green indicates a surface match and rust a mismatch.
The height trace shows the actual vertical offset over the entire route. Each audio excerpt covers a few seconds.</p>
<p class="muted">Timing compares the game mix with the nearest moving low point. Parentheses give the number of paired strides.
Smooth movement has no vertical motion to pair. These measurements exclude speaker latency.</p>"""]
    blocks.append(gait_panel(datasets, out, contacts, alignment))
    blocks.append(pace_panel(pace, out, contacts, alignment))
    blocks.append(material_samples(datasets, out, contacts))
    blocks.append(mix_panel(mix, out, ranges))
    for key, section, rows in PAIRS:
        blocks.append(f'<h2 id="{key}">{section}</h2>')
        if key == "weather":
            blocks.append('<p class="muted">The terrain and weather are controlled. Particle locations, '
                          'simulation timing and exposure can vary between captures. '
                          'Brief effects use frames saved by Unity during the effect.</p>')
            blocks.append(thunder_panel(out, before.get('Storm'), storm))
        for row in rows:
            blocks.append(comparison_row(out, datasets, *row))
    blocks.append(survival_panel(first, out))
    blocks.append('<h2 id="details">More from the updated game</h2><div class="more">')
    for title, frame, label in EXTRAS:
        blocks.append(comparison_row(out, datasets, title, frame, label, "start", pair=False))
    blocks.append('</div><h2 id="phase">Eight clear nights</h2><div class="moon">')
    for i, phase in enumerate(MOON):
        src = "frames/AfterExtra" + phase + ".jpg"
        shutil.copyfile(creative[0].path / (phase + ".jpg"), out / src)
        blocks.append(f'<figure><figcaption>Day {i + 1} · {MOON_NAMES[i]}</figcaption><a href="{src}">'
                      f'<img src="{src}" loading="lazy" alt="{phase}"></a></figure>')
    blocks.append('</div><footer><a href="#gait">Back to footfalls</a></footer></main></html>')
    (out / "index.html").write_text("\n".join(blocks), encoding="utf-8")
