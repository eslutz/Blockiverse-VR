"""One-controller scenarios for the isolated Blockiverse desktop replay."""
import math
import time
from collections import namedtuple


Sample = namedtuple("Sample", """frame seconds screen moveHand turnHand toolHand uiHand tracked
                    x y z yaw move sprint crouch grip editing flying slot drops item art hover covered selected named health""")


def sample(row):
    data = row["value"].split()
    return Sample(int(row["frame"]), float(row["seconds"]), *data[:5],
                  *map(float, data[5:18]), data[18], *map(int, data[19:]))


def aim_quaternion(start, target):
    # Rotate Unity's forward axis onto the ray, then convert to OpenXR.
    x, y, z = (b - a for a, b in zip(start, target))
    length = math.hypot(x, y, z)
    if not length or z <= 0:
        raise ValueError("Expected a point in front of the selected controller")
    q = (y, -x, 0, length + z)
    return [v / math.hypot(*q) for v in q]


def distance(a, b):
    return math.hypot(a.x - b.x, a.z - b.z)


def yaw(a, b):
    return (b.yaw - a.yaw + 180) % 360 - 180


class Controller:
    def __init__(self, replay, hand, checks):
        self.replay = replay
        self.hand = hand
        self.checks = checks
        self.label = hand.title()
        self.creative = replay.label == "HandsCreative"
        self.other = "right" if hand == "left" else "left"
        self.up, self.down = ("X", "Y") if hand == "left" else ("A", "B")
        self.origin = [-.24 if hand == "left" else .24, 1.13, .12]
        self.last = None

    def check(self, title, passed):
        ok = bool(passed)
        self.checks.append(ok)
        print(f"{'PASS' if ok else 'FAIL'} {self.label} {title} [frame {self.last.frame}]", flush=True)
        if not ok:
            print(self.last, flush=True)

    def read(self, delay=.5):
        # Use the observed frame range to include brief gestures and transients.
        time.sleep(delay)
        for _ in range(20):
            history = [sample(r) for r in self.replay.rows() if r["event"] == "hand" and
                       (self.last is None or int(r["frame"]) > self.last.frame)]
            if history:
                self.last = history[-1]
                return history
            time.sleep(.1)
        raise RuntimeError("Controller review stopped reporting frames")

    def point(self, position, target=None):
        rotation = [0, 0, 0, 1] if target is None else aim_quaternion(position, target)
        for pose_type in ("grip", "aim"):
            self.replay.operator("set_controller_pose", hand=self.hand, pose_type=pose_type,
                                 base_space="local_floor", orientation=rotation, duration_seconds=.19,
                                 position=[position[0], position[1], -position[2]])
        # Allow both tracked poses to settle before arming the next interaction.
        time.sleep(.37)

    def input(self, button, value=1, duration=0, hand=None):
        axis = button in ("horizontal", "vertical")
        extra = {"sub_component": "X" if button == "horizontal" else "Y"} if axis else {}
        self.replay.operator("set_controller_input", hand=hand or self.hand,
                             component="Thumbstick" if axis else button, value=value,
                             auto_release=duration > 0, hold_duration=duration or .2, **extra)

    def chord(self, button):
        self.input("Grip")
        time.sleep(.16)
        self.input(button)
        time.sleep(.15)
        # Release grip first. Consumed buttons must not leak into base actions.
        self.input("Grip", 0)
        time.sleep(.15)
        self.input(button, 0)
        return self.read(.63)

    def begin(self):
        self.point(self.origin)
        self.replay.action(self.label + "Hand", 750)
        self.read()
        state = self.last
        self.check("selected hand owns all inputs", state.screen == "HUD" and state.tracked and
                   state.moveHand == state.turnHand == state.toolHand == state.uiHand == self.label)
        self.input("vertical", hand=self.other)
        self.input("ThumbstickClick", hand=self.other, duration=.26)
        time.sleep(.43)
        self.input("vertical", 0, hand=self.other)
        frames = self.read()
        self.check("inactive controller cannot move, sprint or edit",
                   all(not (s.move or s.sprint) and s.editing == state.editing and
                       distance(s, state) < .04 for s in frames))

    def move(self):
        start = self.last
        self.input("vertical")
        self.read(.9)
        walk = self.last
        self.check("walk", walk.move > .8 and distance(walk, start) > .45 and not walk.sprint)
        self.input("ThumbstickClick")
        self.read(1.02)
        sprint = self.last
        self.check("sprint speeds up", sprint.sprint and sprint.editing == start.editing and
                   distance(sprint, walk) / (sprint.seconds - walk.seconds) >
                   distance(walk, start) / (walk.seconds - start.seconds))
        self.input("ThumbstickClick", 0)
        self.input("vertical", 0)
        self.read(.7)
        stopped = self.last
        self.read()
        self.check("release stops", not (self.last.move or self.last.sprint) and
                   distance(self.last, stopped) < .03)
        self.input(self.up, duration=.12)
        frames = self.read(1.56)
        self.check("jump lands", max(v.y for v in frames) > stopped.y + .4 and
                   abs(self.last.y - stopped.y) < .08 and not self.last.flying)
        self.input(self.down, duration=.35)
        frames = self.read(.88)
        self.check("crouch and stand", any(s.crouch for s in frames) and not self.last.crouch)

    def modify(self):
        start = self.last
        self.input("Grip")
        time.sleep(.2)
        self.input("horizontal")
        time.sleep(.19)
        self.input("Grip", 0)
        frames = self.read(.6)
        self.input("horizontal", 0)
        frames += self.read()
        self.check("turn and release cannot become a step", abs(yaw(start, self.last) - 45) < 1 and
                   all(not s.move for s in frames) and distance(start, self.last) < .06)
        self.input("Grip")
        time.sleep(.2)
        self.input("horizontal", -1, .18)
        self.read(.75)
        self.check("opposite snap restores heading", abs(yaw(start, self.last)) < 1)
        if not self.creative:
            self.input("vertical")
            self.read(1)
            self.check("one held gesture advances one slot", self.last.slot == (start.slot + 1) % 10)
            self.input("vertical", 0)
            time.sleep(.23)
            self.input("vertical", -1, .28)
            self.read(.76)
            self.check("center and return to original slot", self.last.slot == start.slot and
                       distance(start, self.last) < .06)
        self.input("Grip", 0)
        self.read()
        for expected in (0, 1):
            frames = self.chord(self.up)
            self.check(f"editing {expected} without jumping or flight", self.last.editing == expected and
                       all(abs(v.y - start.y) < .06 and not v.flying for v in frames))

    def flight(self):
        def double_tap():
            self.input(self.up, duration=.10)
            time.sleep(.205)
            self.input(self.up, duration=.10)
            self.read(1.21)
        double_tap()
        self.check("double tap enables flight", self.last.flying)
        if not self.last.flying:
            return
        start = self.last
        self.input(self.up, duration=.41)
        self.read(1.07)
        top = self.last
        self.check("ascend", top.flying and top.y > start.y + .6)
        self.input("vertical", duration=.49)
        self.read(1.04)
        self.check("fly forward", self.last.flying and distance(top, self.last) > .5)
        self.input(self.down, duration=.36)
        self.read(.94)
        self.check("descend", self.last.flying and self.last.y < top.y - .5)
        double_tap()
        self.check("double tap disables flight", not self.last.flying)

    def position(self, key):
        for row in reversed(self.replay.rows()):
            if row["event"] == key:
                return list(map(float, row["value"].split()))
            if row["event"] == "action":
                break
        raise RuntimeError(f"The private fixture has no {key} target")

    def bandage(self):
        self.replay.action("DropBandage", 720)
        self.read()
        self.check("Drop One leaves an empty hand", self.last.drops == 1 and self.last.item == "-")
        target = self.position("drop")
        direct = self.hand == "left"
        if direct:
            self.point(target)
        else:
            self.point(self.origin, target)
        time.sleep(.48)
        self.input("Grip")
        if not direct:
            self.read()
            self.check("grip alone cannot pick up at a distance", self.last.drops == 1)
            self.input("Trigger", duration=.2)
        self.read(1)
        self.check("pickup equips the bandage without using it",
                   self.last.drops == 0 and self.last.item == "field_bandage" and self.last.art and
                   self.last.health == 65)
        # Lift the selected hand into the composited eye view before use.
        self.point([-.16, 1.60, .42] if direct else [.08, 1.59, .49])
        frames = self.read(.58)
        self.check("wrist shortcuts do not cover the raised hand",
                   not any(s.covered for s in frames) and self.last.art)
        self.replay.capture(self.label + "Held")
        self.point(self.origin)
        time.sleep(.26)
        self.input("Trigger", duration=.23)
        self.read(.64)
        self.check("fresh trigger uses exactly one bandage", self.last.drops == 0 and
                   self.last.item == "-" and not self.last.art and self.last.health == 90)
        self.input("Grip", 0)
        self.read()

    def equip(self):
        self.point(self.origin, self.position("mallet"))
        self.read(.71)
        self.check("pointing at the mallet shows its name", self.last.hover and self.last.named)
        if not self.last.hover:
            return
        self.replay.capture(self.label + "Hover")
        self.input("Trigger", duration=.21)
        self.read(.92)
        self.check("selecting the mallet updates slot three", self.last.item == "reedwood_mallet" and
                   self.last.slot == 2 and self.last.selected)
        if not self.last.selected:
            return
        self.point(self.origin, self.position("hold"))
        self.read(.71)
        self.check("leaving the slot clears its name and keeps its selection",
                   self.last.hover and not self.last.named and self.last.selected)
        if not self.last.hover:
            return
        self.replay.capture(self.label + "Hold")
        self.input("Trigger", duration=.21)
        self.read(1.15)
        self.check("Hold returns to the world with the mallet",
                   self.last.screen == "HUD" and self.last.art and self.last.item == "reedwood_mallet")
        if self.last.screen == "HUD":
            self.point([-.17 if self.hand == "left" else .105, 1.43, .54])
            self.read(.62)
            self.replay.capture(self.label + "Mallet")

    def menu(self):
        for name in ("Pause", "HUD"):
            frames = self.chord("ThumbstickClick")
            self.check("pause chord to " + name, self.last.screen == name and
                       not any(s.sprint for s in frames))
        frames = self.chord(self.down)
        self.check("Screens without crouch", self.last.screen == "Screens" and
                   not any(s.crouch for s in frames))
        if self.last.screen != "Screens":
            return
        dest = "Blocks" if self.creative else "Inventory"
        self.point(self.origin, self.position("button"))
        self.read(.8)
        self.replay.capture(self.label + "Ray")
        self.check("ray over " + dest, self.last.hover)
        # Never click another action if the pointer misses the intended row.
        if self.last.hover:
            self.input("Trigger", duration=.21)
            self.read(1.1)
            self.replay.capture(self.label + dest)
            self.check("open " + dest, self.last.screen == dest)
            if self.last.screen == "Inventory":
                self.equip()
        self.point(self.origin)
        self.read()
        for _ in range(2):
            if self.last.screen == "HUD":
                break
            self.chord("ThumbstickClick")
        self.check("back to gameplay", self.last.screen == "HUD" and not self.last.sprint)


def play_tools(replay):
    """Measure loaded prefabs while the tracked controller points forward."""
    model_order = ["reedwood_mallet", "flint_pickaxe", "reedwood_axe", "flint_spade",
                   "reedwood_tiller", "flint_sickle", "reedwood_knife"]
    passed = []
    for hand in ("left", "right"):
        controller = Controller(replay, hand, [])
        label = hand.title()
        # Same marked viewing position as the inventory Hold replay.
        controller.point([-.17 if hand == "left" else .105, 1.43, .54])
        for index, item in enumerate(model_order):
            replay.action(label + "Hand" if not index else "NextTool", 950)
            for _ in range(40):
                observed = []
                for row in reversed(replay.rows()):
                    if row["event"] == "action":
                        break
                    if row["event"] == "geometry":
                        values = row["value"].split()
                        if values[:2] == [item, label]:
                            observed.append(values)
                if len(observed) >= 3:
                    break
                time.sleep(.15)
            else:
                raise RuntimeError(f"Missing loaded tool at {label} {item}")
            replay.capture(label + item.split("_")[1].title())
            for values in observed[:3]:
                sample_values = list(map(float, values[2:]))
                if len(sample_values) != 18 or not all(map(math.isfinite, sample_values)):
                    raise ValueError("Invalid geometry record")
                forward = sample_values[11]
                x0, y0, z0, x1, y1, z1 = sample_values[12:]
                passed.append(forward > .99 and z0 > .18 and 0 < x1 - x0 < .7 and 0 < y1 - y0 < .85 and
                              x0 < .95 and x1 > .05 and y0 < .95 and y1 > .05 and z1 > z0)
            print("POSE", " ".join(observed[0]), flush=True)
        controller.point(controller.origin)
    replay.action("End", 550)
    print(f"Tool samples passed {sum(passed)}/{len(passed)}", flush=True)
    if replay.label == "AfterGrip" and not all(passed):
        raise RuntimeError("Review the measured tool poses")


def play_return(replay, wait_until):
    """Use real XR rays for the complete pause, save, title and continue flow."""
    checks = []
    hand = Controller(replay, "right", checks)

    def state():
        for row in reversed(replay.rows()):
            if row["event"] == "camp":
                return dict(part.split("=", 1) for part in row["value"].split())
        return {}

    def press(stage, screen, key):
        # Every key is reported only for its rendered, enabled action. Do not
        # continue through an unexpected dialog or activate a neighbouring row.
        hand.point(hand.origin, [1.2, .25, .35])
        replay.action(stage, 600)
        hand.read(.48)
        if hand.last.screen != screen:
            raise RuntimeError(f"Expected {screen} at {stage}, found {hand.last.screen}")
        hand.point(hand.origin, hand.position(key))
        hand.read(.86)
        hover = hand.last.screen == screen and hand.last.hover
        hand.check("ray reaches " + key, hover)
        if not hover:
            raise RuntimeError(f"Pointer missed {key}, no press sent")
        replay.capture(stage)
        hand.input("Trigger", duration=.21)
        time.sleep(.32)
        hand.input("Trigger", 0)
        hand.point(hand.origin, [1.2, .25, .35])

    hand.begin()
    hand.bandage()
    hand.menu()
    if hand.last.screen != "HUD" or hand.last.item != "reedwood_mallet":
        raise RuntimeError("The mallet has not been equipped through Hold")
    hand.point([.105, 1.43, .54])
    replay.action("CampRain", 3400)
    hand.read()
    before = state()
    hand.check("rain is audible in the marked world", before.get("rain") == "True" and
               before.get("weather") == "HeavyRain" and before.get("marked") == "True")
    hand.check("an inventory stack and its drop are distinct",
               before.get("logs") == "11" and before.get("drops") == "1")
    hand.check("active survival session", before.get("session") == "True" and before.get("live") == "True")
    replay.capture("CampBefore")
    hand.chord("ThumbstickClick")
    hand.check("rain stops in pause", hand.last.screen == "Pause" and state().get("rain") == "False")
    press("CampSave", "Pause", "save")
    wait_until(lambda: state().get("saved") == "True", 20, "No successful save message")
    hand.read()
    hand.check("save acknowledged on Pause", hand.last.screen == "Pause")
    replay.capture("CampSaved")
    press("CampLeave", "Pause", "leave")
    wait_until(lambda: state().get("screen") == "Confirm", 10, "No return confirmation")
    press("CampConfirm", "Confirm", "accept")
    wait_until(lambda: state().get("screen") == "Title", 60, "No title screen")
    hand.read(2)
    title = state()
    hand.check("title has no rain or environmental loops", title.get("rain") == "False" and title.get("loops") == "0")
    hand.check("title unloads terrain, equipped art and ground items",
               title.get("session") == "False" and title.get("marked") == "False" and
               title.get("held") == "False" and title.get("drops") == "0")
    press("CampContinue", "Title", "continue")
    wait_until(lambda: state().get("live") == "True", 150, "Continue did not restore gameplay")
    hand.point([.105, 1.43, .54])
    replay.action("CampRestored", 4300)
    hand.read()
    after = state()
    hand.check("same terrain and edit", after.get("seed") == before["seed"] and after.get("marked") == "True")
    hand.check("restored time and weather", 0 <= int(after["ticks"]) - int(before["ticks"]) < 600 and
               after.get("weather") == before["weather"])
    elapsed = int(after["ticks"]) - int(before["ticks"])
    expected_minutes = ((elapsed + 1) * 1440) // 24000
    observed = after["time"].split(":")
    hand.check("journal still reads dusk and follows restored ticks",
               before["time"] == "18:00" and len(observed) == 2 and
               abs(int(observed[0]) * 60 + int(observed[1]) - 1080 - expected_minutes) <= 1)
    hand.check("rain resumes", after.get("rain") == "True")
    hand.check("eleven logs plus one drop", after.get("logs") == "11" and after.get("drops") == "1")
    hand.check("selected mallet is held again", hand.last.screen == "HUD" and hand.last.art and
               hand.last.slot == 2 and hand.last.item == "reedwood_mallet")
    replay.capture("CampAfter")
    replay.action("End", 500)
    print(f"World return checks passed {sum(checks)}/{len(checks)}", flush=True)
    if not all(checks):
        raise RuntimeError(f"{checks.count(False)} checks failed. Review the recorded frames.")


def play_hands(replay):
    checks = []
    for hand in ("left", "right"):
        controller = Controller(replay, hand, checks)
        controller.begin()
        controller.move()
        controller.modify()
        if controller.creative:
            controller.flight()
        else:
            controller.bandage()
        controller.menu()
        if controller.last.screen != "HUD":
            raise RuntimeError("Cannot continue outside gameplay")
    replay.action("End", 550)
    print(f"Controller checks passed {sum(checks)}/{len(checks)}", flush=True)
    if not all(checks):
        raise RuntimeError(f"{checks.count(False)} checks failed. Review the recorded frames.")

Focus = namedtuple("Focus", """suspended hidden pointer arc selected landings x y z ticks paused world ring offset swim occupied""")


def arrival_audio(folder, rows, labels=("Left", "Right", "Pool")):
    """Match listener takes to the submitted attacks at their DSP boundaries."""
    import array
    import re
    import sys
    import wave
    from environment_gait import match_attack

    buffer = re.search(r"\bsamples=(\d+)\b", rows[0]["value"])
    if not buffer:
        raise ValueError("No mixer buffer size in the recording")
    marks = [r for r in rows if r["event"] == "arrivalSound"]
    files = sorted([*folder.glob("*-FocusReady.wav"), *folder.glob("*-FocusWater.wav")])
    for label, mark, path in zip(labels, marks, files, strict=True):
        clip, stamp = mark["value"].split()
        if path.is_symlink() or path.stem.partition("-")[2] != mark["stage"]:
            raise ValueError("Expected one private recording for each arrival")
        with wave.open(str(path)) as wav:
            if wav.getsampwidth() != 2 or wav.getnchannels() != 1:
                raise ValueError("Expected a 16-bit mono recording")
            rate = wav.getframerate()
            pcm = array.array("h", wav.readframes(wav.getnframes()))
            if sys.byteorder != "little":
                pcm.byteswap()
        yield label, clip, int(mark["frame"]), match_attack(clip, rate, pcm, int(stamp), int(buffer[1]))


Tread = namedtuple("Tread", """base eye velocity locked torso head submerged blend loop bubbles passive""")


def play_pool(controller, state, dive):
    replay = controller.replay
    check = controller.check
    replay.action("FocusWater", 950)
    controller.point(controller.origin, [controller.origin[0], .15, 4.2])
    rim, _ = state(.6)
    takeoff = controller.last
    controller.input("vertical")
    lake, _ = state(.8)
    check("water supports a valid arc above the deep pool", not rim.swim and lake.selected
          and lake.ring and 2 < distance(lake, takeoff) < 7 and abs(lake.y - takeoff.y) < .3)
    replay.capture("PoolAim")
    controller.input("vertical", 0)
    wet, _ = state(2.65)
    replay.capture("PoolArrival")
    check("water landing hands control to swimming", wet.landings == rim.landings + 1
          and wet.swim and not wet.ring and distance(lake, controller.last) < .16)

    def observations(after):
        return [r for r in replay.rows() if after < int(r["frame"]) <= controller.last.frame]

    def tread(rows):
        return [Tread(*map(float, r["value"].split())) for r in rows if r["event"] == "tread"]

    rows = observations(takeoff.frame)
    clips = [r["value"] for r in rows if r["event"] == "audio"
             and r["value"].startswith(("WaterSplash ", "Footstep ", "Landing "))]
    check("exactly one entry splash without dust or footfalls",
          clips == ["WaterSplash water_splash"] and not any(r["event"] in ("puff", "step") for r in rows))
    land = next(r for r in rows if r["event"] == "arrival")
    still = observations(int(land["frame"]))
    samples = tread(still)
    check("two seconds at treading depth with passive sink off",
          len(samples) > 30 and float(still[-1]["seconds"]) - float(land["seconds"]) >= 2
          and all(s.locked and s.torso and not s.passive and abs(s.velocity) < .02 and
                  abs(s.base - samples[0].base) < .05 for s in samples[2:]))
    check("neutral arrival keeps eyes dry and underwater effects silent",
          samples and all(s.eye > lake.y + .1 and not (s.head or s.submerged or s.loop or s.blend or
                          s.bubbles) for s in samples) and
          not any(r["event"] == "audio" and r["value"].startswith(("SubmergedLoop ", "SwimStroke "))
                  for r in rows))
    if not samples or not wet.swim or not dive:
        return
    print(f"Pool top {lake.y:.3f} m, eye clearance {min(s.eye for s in samples) - lake.y:.3f} m, "
          f"neutral vertical travel {max(s.base for s in samples) - min(s.base for s in samples):.4f} m",
          flush=True)
    start = controller.last
    controller.input(controller.down, duration=1.32)
    controller.read(1.93)
    replay.capture("PoolDive")
    deep = tread(observations(start.frame))
    check("held descend submerges the head and starts bubbles, tint and underwater audio",
          deep and any(s.velocity < -.8 for s in deep) and deep[-1].eye < lake.y - .3 and
          all(s.head and s.submerged and s.loop and s.blend == 1 and s.bubbles for s in deep[-6:]))
    check("releasing descend arrests sinking", deep and abs(deep[-1].velocity) < .02)
    low = controller.last
    controller.input(controller.up, duration=2.55)
    controller.read(3.22)
    replay.capture("PoolReturn")
    back = tread(observations(low.frame))
    check("held rise returns to the waterline", back and any(s.velocity > .8 for s in back) and
          abs(controller.last.y - start.y) < .12 and distance(controller.last, start) < .03)
    check("resurfacing clears the underwater loop, tint and bubble emission",
          back and all(s.locked and s.torso and not (s.head or s.loop or s.submerged or s.bubbles
                       or s.blend) and abs(s.velocity) < .02 for s in back[-8:]))
    sounds = [r["value"].split()[0] for r in observations(takeoff.frame) if r["event"] == "audio"]
    check("one submerged loop start and no double splash or walking step",
          sounds.count("SubmergedLoop") == sounds.count("WaterSplash") == 1 and
          not set(sounds).intersection(("Footstep", "Landing", "SwimStroke")))


def play_focus(replay):
    """Drive real XRI input. The private recorder supplies only OS availability and initial pose."""
    checks = []
    pool_only = replay.label == "WaterArrival"
    for hand in (("right",) if pool_only else ("left", "right")):
        controller = Controller(replay, hand, checks)
        controller.begin()
        label = controller.label

        def state(delay=.46):
            frames = controller.read(delay)
            row = next(row for row in reversed(replay.rows()) if row["event"] == "focus"
                       and int(row["frame"]) == controller.last.frame)
            return Focus(*map(float, row["value"].split())), frames

        def check(title, passed, focus):
            controller.check(title, passed)
            if not passed:
                print(focus, flush=True)

        replay.action("FocusTeleport", 500)
        if pool_only:
            play_pool(controller, state, dive=True)
            continue
        height = .15 if hand == "left" else 1.
        controller.point(controller.origin, [controller.origin[0], height, 4.2])
        initial, _ = state()
        start = controller.last
        check("world ready with a held tool", start.screen == "HUD" and start.art and initial.world
              and initial.pointer and not (initial.paused or initial.hidden or initial.arc), initial)

        check("selected hotbar slot shows the held mallet before pause", initial.occupied, initial)
        controller.input("vertical")
        aimed, frames = state(.78)
        check("thumbstick holds a selected arc over terrain", aimed.arc and aimed.selected
              and not aimed.pointer and .5 < distance(aimed, start) < 15
              and all(distance(f, start) < .03 for f in frames), aimed)
        check("landing ring matches the selected point", aimed.ring and 0 <= aimed.offset < .04, aimed)
        replay.capture(label + "Aim")
        replay.action("FocusLost", 390)
        lost, _ = state()
        check("overlay cancels selection and hides hands, item and both rays",
              controller.last.screen == "Pause" and lost.paused and lost.suspended and lost.hidden
              and not (lost.pointer or lost.arc or lost.ring or lost.world or controller.last.art), lost)
        replay.capture(label + "Suspended")
        controller.input("Trigger")
        controller.input("vertical", 0)
        replay.action("FocusAbsent", 320)
        absent, frames = state()
        check("removal and release keep the world still", absent.suspended and absent.paused
              and absent.ticks == lost.ticks and absent.landings == initial.landings and
              all(distance(s, start) < .03 and not s.move for s in frames), absent)

        replay.action("FocusReady", 390)
        waiting, _ = state()
        check("held trigger cannot rearm controls", waiting.suspended and waiting.hidden
              and not (waiting.pointer or waiting.arc) and waiting.ticks == lost.ticks, waiting)
        controller.input("Trigger", 0)
        ready, _ = state(.62)
        check("neutral input restores only the pause controls", not ready.suspended and ready.pointer
              and not ready.hidden and ready.paused and ready.ticks == lost.ticks and
              controller.last.screen == "Pause" and distance(controller.last, start) < .03, ready)
        replay.capture(label + "Ready")
        controller.chord("ThumbstickClick")
        resumed, _ = state()
        check("deliberate resume restores item and clock", controller.last.screen == "HUD"
              and controller.last.art and resumed.world and resumed.ticks > ready.ticks and
              not resumed.paused and resumed.landings == initial.landings, resumed)
        if controller.last.screen != "HUD":
            raise RuntimeError("Pause did not close. No fresh teleport requested.")

        controller.input("vertical")
        fresh, _ = state(.8)
        check("fresh aim has a new selection", fresh.selected and fresh.arc and
              fresh.landings == initial.landings and distance(start, controller.last) < .03, fresh)
        controller.input("vertical", 0)
        landed, _ = state(1.2)
        replay.capture(label + "Landed")
        gap = distance(fresh, controller.last)
        check("release lands once at the indicated spot", fresh.selected and gap < .16
              and landed.landings == initial.landings + 1 and not landed.arc
              and landed.pointer and controller.last.screen == "HUD", landed)
        def events(kind, first, last):
            return [r for r in replay.rows() if r["event"] == kind and first < int(r["frame"]) <= last]

        def contacts(first, last):
            return [r for r in events("audio", first, last)
                    if r["value"].startswith(("Footstep ", "Landing ", "WaterSplash "))]

        material, bank, count = (("meadow_turf", "soil", "10") if hand == "left"
                                 else ("graystone", "stone", "5"))
        end = controller.last.frame
        arrivals = events("arrival", start.frame, end)
        audio = contacts(start.frame, end)
        puffs = events("puff", start.frame, end)
        check(f"one {bank} contact on {material} without a walking step",
              len(arrivals) == len(audio) == 1 and not events("step", start.frame, end)
              and audio[0]["frame"] == arrivals[0]["frame"]
              and audio[0]["value"].startswith(f"Footstep footstep_{bank}_")
              and material in arrivals[0]["value"].split() and not landed.ring, landed)
        check(f"one ground puff with {count} particles", len(arrivals) == len(puffs) == 1
              and puffs[0]["frame"] == arrivals[0]["frame"]
              and puffs[0]["value"].split()[0] == count, landed)
        print(f"{label} displacement {distance(controller.last, start):.3f} m, "
              f"target gap {gap:.3f} m, paused tick {lost.ticks:.0f}", flush=True)

        if hand == "right":
            play_pool(controller, state, dive=False)

    replay.action("End", 400)
    from environment_gait import MIN_SIMILARITY
    labels = ("Pool",) if pool_only else ("Left", "Right", "Pool")
    for label, clip, frame, score in arrival_audio(replay.folder, replay.rows(), labels):
        passed = score >= MIN_SIMILARITY
        checks.append(passed)
        print(f"{'PASS' if passed else 'FAIL'} {label} {clip} listener match {score:.4f} [frame {frame}]", flush=True)
    print(f"Focus checks passed {sum(checks)}/{len(checks)}", flush=True)
    if not all(checks):
        raise RuntimeError(f"{checks.count(False)} focus checks failed. Review the recorded frames.")
