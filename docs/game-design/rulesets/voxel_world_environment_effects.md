# Voxel World Environment Effects Ruleset

Version: 1.0
**Proposed revision · Addendum L — Hybrid water.** Finite freshwater and
player-built springs use the shared simulation. The following changes describe
the target behavior and require validation on the intended Quest build.

Companion documents: `voxel_survival_ruleset.md`, `voxel_creative_ruleset.md`, `voxel_structure_generation_ruleset.md`, `voxel_biome_vegetation_ruleset.md`, `voxel_save_versioning_schema.md`, `voxel_multiplayer_networking_ruleset.md`, and `voxel_audio_vfx_ruleset.md`

This document defines the world environment systems: day/night cycle, lighting, cloud coverage, rain, thunderstorms and lightning, fog, and snow. Rules are written so they can be converted directly into game logic.

---

## 1. Environment system goals

The environment system should:

1. Make the world feel alive through changing light, sky, clouds, and weather.
2. Affect gameplay in simple, predictable ways.
3. Remain deterministic from world seed where possible.
4. Avoid expensive per-block updates by using chunk-level and column-level state.
5. Provide clear hooks for rendering, farming, survival effects, fluids, and block updates.

---

## 2. Core constants

The base game runs at `20 ticks/second`.

```ts
TICKS_PER_SECOND = 20;
TICKS_PER_MINUTE = 1200;
TICKS_PER_DAY = 38400;        // 32 real minutes in new worlds
DAYS_PER_SEASON = 12;         // Optional seasonal layer
WORLD_SEA_LEVEL = 64;        // 128-tall world; see WorldConstants.SeaLevel
MAX_LIGHT_LEVEL = 15;
MIN_LIGHT_LEVEL = 0;
```

New worlds start at dawn. All durations below use normal speed.

| Game Time | Real Time |
|---:|---:|
| 1 game tick | 1/20 second |
| 1 solar hour | 100 seconds in daylight, 60 seconds at night |
| Dawn to dusk | 20 minutes |
| Dusk to next dawn | 12 minutes |
| 1 game day | 32 minutes |
| 1 game season, if enabled | 6 hours 24 minutes |
| 1 game year, if enabled | 25 hours 36 minutes |

---

## 3. Environment state schema

```ts
type EnvironmentState = {
  worldTimeTicks: number;
  dayIndex: number;
  timeOfDayTicks: number;          // 0..38399 in new worlds
  normalizedTimeOfDay: number;     // 0.0..1.0

  dayPhase: DayPhase;
  moonPhase: MoonPhase;

  skyLightLevel: number;           // 0..15
  moonLightLevel: number;          // 0..4
  ambientLightLevel: number;       // final outdoor ambient light

  cloudCoverage: number;           // 0.0 clear, 1.0 overcast
  cloudAltitude: number;
  windDirectionDegrees: number;
  windSpeed: number;

  weatherState: WeatherState;
  precipitationType: PrecipitationType;
  precipitationIntensity: number;  // 0.0..1.0
  stormIntensity: number;          // 0.0..1.0
  fogDensity: number;              // 0.0..1.0

  baseTemperatureC: number;
  currentTemperatureC: number;
};

type DayPhase =
  | "PRE_DAWN"
  | "DAWN"
  | "DAY"
  | "DUSK"
  | "NIGHT";

type MoonPhase =
  | "NEW"
  | "WAXING_CRESCENT"
  | "FIRST_QUARTER"
  | "WAXING_GIBBOUS"
  | "FULL"
  | "WANING_GIBBOUS"
  | "LAST_QUARTER"
  | "WANING_CRESCENT";

type WeatherState =
  | "CLEAR"
  | "PARTLY_CLOUDY"
  | "OVERCAST"
  | "LIGHT_RAIN"
  | "HEAVY_RAIN"
  | "THUNDERSTORM"
  | "LIGHT_SNOW"
  | "HEAVY_SNOW"
  | "BLIZZARD"
  | "FOG";

type PrecipitationType = "NONE" | "RAIN" | "SNOW";
```

---

## 4. Time and day/night cycle

### 4.1 Time update

```ts
worldTimeTicks += deltaTicks;
dayIndex = floor(worldTimeTicks / TICKS_PER_DAY);
timeOfDayTicks = worldTimeTicks % TICKS_PER_DAY;
normalizedTimeOfDay = timeOfDayTicks < 24000
  ? 0.05 + timeOfDayTicks / 48000
  : (0.55 + (timeOfDayTicks - 24000) / 28800) % 1;
```

This is the unmodified Dawn calendar. The save and host snapshot keep
elapsed whole ticks, fractional progress, solar phase and scale together.
Manual time jumps use the inverse solar mapping to change the phase offset
while preserving elapsed simulation time. A zero scale freezes the clock.
Older schema-1 slots without a calendar use the original 24,000-tick linear
cycle starting at phase 0.22. Restoring one keeps that calendar on resave.

Sapling and crop checks use 20 intervals per game day. Berry recovery takes
two game days. Wild regrowth and alternate patrol days use the saved calendar.
Resident workshop and relationship quotas renew at dawn. Weather durations,
including 1,200-tick thunderstorm segments, remain measured in elapsed ticks.
The same applies to conversations, station processing, fluids and hazards.

### 4.2 Day phases

Gameplay daylight occupies solar phases `[0.05, 0.55)`. Night covers
the remaining phases, including the wrap at 1. In a fresh world noon is
tick 9,600, dusk is 24,000 and midnight is 29,760. The next dawn starts a
new day at 38,400. The light interpolation bands below operate in solar phase.

### 4.3 Outdoor sky light by time

Sky light uses the `0–15` light scale.

| Phase | Sky Light Rule |
|---|---|
| Dawn | Interpolate from `5` to `15` |
| Day | `15` |
| Dusk | Interpolate from `15` to `5` |
| Night | Moon-dependent, usually `1–4` |
| Pre-Dawn | Interpolate from night value to `5` through phase 1 |

```ts
function lerp(a, b, t) {
  return a + (b - a) * clamp01(t);
}

function getBaseSkyLight(phase, moonLight) {
  if (phase < 0.083) return round(lerp(5, 15, phase / 0.083));
  if (phase < 0.416) return 15;
  if (phase < 0.500) return round(lerp(15, 5, (phase - 0.416) / 0.084));
  if (phase < 0.916) return moonLight;
  return round(lerp(moonLight, 5, (phase - 0.916) / 0.084));
}
```

### 4.4 Moon phase

Moon phase cycles every 8 game days. The sky disc, directional light and
weather attenuation read the same phase from elapsed ticks. Waxing and
waning phases light opposite sides of the disc. Stars fade through dawn
and dusk. The menu's Light or Dark preference is independent of this cycle.

Keep the moon's angular diameter and outer edge consistent throughout the
cycle. The illuminated area can narrow as the phase changes. A cloud can
hide the disc while a bright moon still lights the cloud. Opaque structures
block the view of both the disc and its glow.

```ts
moonPhaseIndex = dayIndex % 8;
```

| Index | Phase | Night Sky Light |
|---:|---|---:|
| 0 | New | 1 |
| 1 | Waxing Crescent | 2 |
| 2 | First Quarter | 3 |
| 3 | Waxing Gibbous | 3 |
| 4 | Full | 4 |
| 5 | Waning Gibbous | 3 |
| 6 | Last Quarter | 3 |
| 7 | Waning Crescent | 2 |

---

## 5. Lighting rules

Lighting has two channels:

```ts
type LightState = {
  skyLight: number;    // sunlight/moonlight from open sky
  blockLight: number;  // light from blocks such as lamps and emberflow
};
```

Final visible light:

```ts
visibleLight = max(skyLight, blockLight);
```

### 5.1 Sky light propagation

Sky light enters a column from the top of the world.

```ts
for y = WORLD_MAX_Y down to WORLD_MIN_Y:
    block = getBlock(x, y, z)
    if block.blocksSkyLight:
        currentSkyLight = 0
    else:
        currentSkyLight = max(0, currentSkyLight - block.skyLightAttenuation)
    setSkyLight(x, y, z, currentSkyLight)
```

Block sky-light behavior:

| Block Type | Blocks Sky Light | Attenuation |
|---|---:|---:|
| Air | No | 0 |
| Freshwater | No | 1 per block depth |
| Brine | No | 1 per block depth |
| Frostglass | No | 1 |
| Clearpane Glass | No | 1 |
| Leafmoss | Partial | 2 |
| Snowpack | Partial | 1 |
| Solid terrain | Yes | Full block |
| Stone/crafted blocks | Yes | Full block |
| Doors/hatches | Depends on open state | 0 if open, full if closed |

### 5.2 Horizontal sky light spread

When sky light enters caves or overhangs, spread it sideways with attenuation.

```ts
for each sky-lit air block:
    floodFill neighbors where not opaque
    neighbor.skyLight = max(neighbor.skyLight, current - 1 - neighbor.skyLightAttenuation)
    stop when current <= 1
```

Limit propagation updates by chunk to avoid spikes.

```ts
MAX_LIGHT_UPDATES_PER_TICK = 4096;
```

### 5.3 Block light sources

See the [lighting matrix](voxel_survival_ruleset.md#121-light-levels) for
each artificial source's level, target brightness, radius and fuel rules.
Source levels run from 0 to 30. Levels above 20 are reserved. Gameplay
illumination remains between 0 and 15 after accounting for distance and
obstruction. Sunlight, moonlight, weather and the world clock keep their
existing ranges. Rendered brightness at one block is measured relative to
clear midday light on the same surface.

### 5.4 Weather light reduction

Weather reduces outdoor ambient light, not indoor block light.

```ts
weatherLightPenalty = round(cloudCoverage * 3 + precipitationIntensity * 2 + stormIntensity * 2);
ambientLightLevel = clamp(baseSkyLight - weatherLightPenalty, 0, 15);
```

Minimums:

| Condition | Minimum Outdoor Ambient Light |
|---|---:|
| Day, clear | 15 |
| Day, overcast | 12 |
| Day, heavy rain | 10 |
| Day, thunderstorm | 8 |
| Full-moon clear night | 4 |
| New-moon storm night | 0 |

### Moving receivers and garden lighting

Use the ambient probe, the outdoor floor and the directional light at
current world time. Sample sky exposure and the strongest visible local
lamp separately. A lamp can illuminate a receiver under a roof after sunset.
The clock-independent crop sunlight value and the encounter darkness thresholds
stay in the simulation. Preserve intentionally luminous plant and animal
details. Garden beds share one mesh with per-bed lighting, refreshed in
bounded groups. Held models sample each grip. A continuous Meta avatar mesh
uses the entity's supported material exposure, with an independent setting
per avatar. Precipitation scales the original particle tint at its own column.

### 5.5 Rendered shadow occlusion (presentation, not simulation)

The 0–15 sky/block light model above is the simulation's light level. Crop growth reads its sky part alone
(`SampleSkyExposure`, unchanged by anything below), and the whole of it is what
this section otherwise governs. The renderer bakes per-face RGBA data independently of the
simulation. Changes to that data never feed back into gameplay light levels.

**R** carries sky exposure. Sealed rooms are black and tunnels fade to zero by 12 blocks.
`_BakedLightFloor` controls the minimum value. **G** enables unshadowed direct lighting
only when all plausible front-facing emitters are visible. **B** carries self-emission.
**A** carries the strength and warm or cool
tint of the strongest visible placed source. The shader gates the sun, moon and ambient by R.

Nearby surfaces retain a small indirect light pool even if URP drops the source from a chunk's
light list. The pool takes over from the realtime lighting between 8 and 22 metres. Use a
component-wise maximum before tone mapping to prevent double illumination. Campfires have a
depth-tested flame core in the chunk mesh. Bright cores gain contrast with distance before
weather fog applies. Neither the pool nor the core uses a realtime light slot.

**Each punctual light (glowwick, campfire, lumen lamp, etc.) gets exactly one occlusion term, never
two:**

```ts
if light.ownsShadowSlice:     // GetAdditionalLightShadowParams(i).w >= 0
    occlusion = light.shadowMap;   // ~4 cm resolution
else:
    occlusion = G;                 // 1 sample per face, ~1 m resolution
```

Applying both was a real bug: multiplying a 1 m term by a 4 cm term let the coarser one zero the
finer one and stepped emitter shadows onto block boundaries. `shadowStrength` is `1.0` for lights
that own a slice — a lower value never governed anything while G was also hard-zeroing the term, so
raising it back to 1.0 changed nothing observable.

The 24 point lights share **one** shadow caster. A moving source takes one of
those 24 slots and the shadow map because its position is absent from the
terrain bake. Prefer the local hand, then the closest eligible peer in range.
Without a carried source the closest placed emitter owns that shadow map.
The unshadowed sources share G. When a wall hides the outside Lumen Lantern,
a visible Fireplace inside cannot open the gate for both. Test up to two front-facing
sources for direct visibility. Mixed visibility and busier faces rely on the
occlusion-tested pool and the existing single mapped shadow. This limits ray costs
during remeshing without adding a light slot or shadow pass. Foliage and small props
sample once per object in every direction. They retain direct light from a cluster
of visible sources and switch to the same fallback when any source is hidden.

A door occupies a thin panel within the block. Trace only the segment inside each cell
against the panel's actual axis, inset and thickness. This includes rays starting on a
sill and rays crossing either half of the door. Closed doors receive ambient fill from
the unobstructed side of their frame. A door edit refreshes the affected sky probes
and nearby emitter paths across chunk seams. A short indirect path may turn at an
unobstructed opening beside a fixture.

Use `ClosedDoorSeparatesExteriorLumenFromInteriorCampfireAtAChunkSeam` to compare
the two mount orientations with the door closed, open and closed again. In the
headset, confirm that the inside sill stays readable and the cool exterior tint
does not leak through the closed leaf. Keep the camera still when comparing states.

**Fails safe:** with the shadow keyword stripped from a build, every light reports no owned slice
and G gates everything — the same behavior every emitter had before this model existed.

Use the undisplaced surface in §19.4 for contact, including a shallow sheet.
A held Glowwick goes out when its tip enters fluid. The wet wrapping darkens
on each player's model independently, even when another player owns the
moving light. Lift the wick 6 cm clear to relight it. This margin keeps
small hand movements from flashing the light at the surface. The waterproof
Lantern keeps burning fuel underwater. The Everlight never needs fuel. Each local crossing of the
water or brine surface creates one short ring, subject to reduced particles.
Equipping in the water, tracking recovery and interpolated remote poses do
not create a splash.

Each placed fixture occupies one cell. A fluid cell directly over a
Glowwick puts it out until that cell clears. The wick darkens, its flame
and sound stop, and the room light samples lose its contribution.
The same rule applies when loading a world or joining a session. Water
beside the torch, rain and snow leave it lit. Lanterns, Lumen Lanterns and Everlights remain lit underwater while powered.

Sun and moon vary at runtime. The baked channels record visibility, so a
clock change needs no chunk rebuild. An edit updates the shaft down to
the lower of the previous and current opaque tops. Extend that range by
the upward and horizontal sky probes and the interior face search. Emitters
need a separate volume for diagonal shadows, including changes above the
edited block. Recheck water walls across a horizontal and vertical chunk
boundary when either fluid family or fill changes. Coalesce repeated edits
within a simulation step. A change from wet to dry must also clear waterline
data on neighboring solids and refresh affected lighting and fixture states.

---

## 6. Temperature rules

Temperature determines whether precipitation falls as rain or snow and whether snow or ice can accumulate.

### 6.1 Biome base temperatures

| Biome | Base Temperature C |
|---|---:|
| Dunes | 34 |
| Drybrush | 26 |
| Meadow | 18 |
| Wetland | 16 |
| Pinewild | 10 |
| Highlands | 8 |
| Tundra | -8 |

### 6.2 Temperature modifiers

```ts
altitudeModifier = -0.15 * max(0, y - WORLD_SEA_LEVEL);
nightModifier = isNight(timeOfDayTicks) ? -5 : 0;
preDawnModifier = dayPhase == "PRE_DAWN" ? -2 : 0;
rainModifier = precipitationType == "RAIN" ? -2 * precipitationIntensity : 0;
snowModifier = precipitationType == "SNOW" ? -4 * precipitationIntensity : 0;
seasonModifier = getSeasonModifier(dayIndex); // optional
```

The lapse rate is `0.15 C` per block above sea level. The playable altitude band is only 0–48 blocks (terrain peaks at `WORLD_SEA_LEVEL + 48`, ~y=112 in the 128-tall world), so `0.15` yields `-7.2 C` at the tallest natural peak — comparable to the night modifier, and enough to push Highlands under the cold-exposure threshold on high ground in clear daylight and below freezing there at night. The earlier `0.08` figure was written for the retired 256-tall world; across the current world it left elevation thermally irrelevant next to the 42 C biome spread.

Final temperature:

```ts
currentTemperatureC =
    biomeBaseTemperatureC
  + altitudeModifier
  + nightModifier
  + preDawnModifier
  + rainModifier
  + snowModifier
  + seasonModifier;
```

Optional season modifiers:

| Season | Modifier C |
|---|---:|
| Spring | 0 |
| Summer | +6 |
| Autumn | -2 |
| Winter | -8 |

Shipped model: `biomeBaseTemperatureC + altitudeModifier + nightModifier + rainModifier + snowModifier`. `preDawnModifier` and `seasonModifier` are not implemented — the world clock exposes normalized time and a day/night split only, with no `PRE_DAWN` day phase and no seasonal layer to key them off.

### 6.3 Precipitation type

```ts
if precipitationIntensity <= 0:
    precipitationType = "NONE"
else if currentTemperatureC <= 0:
    precipitationType = "SNOW"
else:
    precipitationType = "RAIN"
```

Mixed precipitation can be ignored for the first implementation. Use either rain or snow per chunk based on local temperature.

Precipitation type is a **per-location derivation, never a weather-state change**. It is recomputed on every environment query from the synced weather state plus the local temperature, so it never enters the weather state machine, the sync payload, or a save: two peers standing in the same place derive the same answer with zero extra network traffic, and one storm can fall as rain in the valley and snow on the peak above it. Two rules refine the table above:

- Inherently cold states (Light Snow, Heavy Snow, Blizzard) always fall as snow, whatever the local temperature.
- Rain states (Light Rain, Heavy Rain, Thunderstorm) fall as snow at or below freezing and as rain otherwise.

The rain/snow test runs against the temperature computed **without** the rain and snow modifiers, and only then is the chosen modifier applied. Feeding the modifier back into the test would let a location a fraction of a degree above freezing flip to snow, cool by `-4 C`, and flip back on the next query.

Falling is not settling: precipitation type only says what arrives at a location, while laying down a snowpack layer additionally requires the local temperature at or below freezing per §12's accumulation rule — so an inherently cold state over warm ground (a blizzard crossing the dunes) shows snowfall without leaving any snow cover.

---

## 7. Cloud coverage

Cloud coverage is a value from `0.0` to `1.0`.

| Coverage | Name | Visual Result | Gameplay Effect |
|---:|---|---|---|
| `0.00–0.20` | Clear | Few or no clouds | No light penalty |
| `0.21–0.45` | Scattered | Small cloud groups | Minor sky variation only |
| `0.46–0.70` | Partly Cloudy | Frequent clouds | Light penalty up to 2 |
| `0.71–0.90` | Overcast | Most sky covered | Light penalty 2–3 |
| `0.91–1.00` | Storm Cover | Dark heavy clouds | Light penalty 3–5; enables storms |

### 7.1 Cloud update

Update weather and cloud coverage every `6000 ticks` by default.

```ts
WEATHER_UPDATE_INTERVAL = 6000; // 5 real minutes
```

Cloud coverage moves gradually toward a target.

```ts
cloudCoverage = moveToward(cloudCoverage, targetCloudCoverage, 0.002 * deltaTicks);
```

Target cloud coverage comes from biome humidity, current weather state, and random variation.

```ts
targetCloudCoverage = clamp01(
    biomeHumidity
  + weatherCloudBonus
  + noise2D(seed + dayIndex, regionX * 0.02, regionZ * 0.02) * 0.25
);
```

Biome humidity values:

| Biome | Humidity |
|---|---:|
| Dunes | 0.10 |
| Drybrush | 0.25 |
| Meadow | 0.50 |
| Pinewild | 0.65 |
| Wetland | 0.85 |
| Highlands | 0.45 |
| Tundra | 0.45 |

Weather cloud bonuses:

| Weather State | Bonus |
|---|---:|
| Clear | -0.20 |
| Partly Cloudy | +0.05 |
| Overcast | +0.25 |
| Light Rain / Light Snow | +0.35 |
| Heavy Rain / Heavy Snow | +0.50 |
| Thunderstorm / Blizzard | +0.65 |
| Fog | +0.20 |

### 7.2 Cloud rendering

Clouds ship as **two layers with one coverage between them**: a geometry deck of blocky cells at
altitude, and a veil painted into the skybox itself. Neither alone was enough. A skybox-only sky has
no volume and no underside, so it reads as painted on; a geometry-only sky needs an absurd extent to
reach the horizon.

**The deck** is a grid of 10 m cells at `y = 160`, above `WorldMaxY` so nothing buildable can reach
it, drifting with the wind. Occupancy comes from two octaves of interpolated value noise thresholded
against a measured quantile table, so a requested fraction of cells is the fraction that appears.
Interpolated rather than box-filtered noise is what makes masses with ragged edges instead of
salt-and-pepper.

Three properties of the deck are load-bearing:

- **It is render-only.** Never a voxel, never saved, never collided with, and a pure function of
  `(seed, clock)` — so every peer computes the same sky with nothing on the wire, consistent with
  the lockstep world simulation.
- **The deck's coverage is not the weather's coverage.** A cell is 10 m across and 5 m deep, so at a
  grazing angle its silhouette is several times its footprint — roughly 2.9× at 15° of elevation,
  and most of the sky's solid angle is near the horizon. The same coverage also drives the veil. The
  deck therefore fills `cloudCoverage^1.75` of its cells: Clear 0.10 → 0.018, Partly Cloudy 0.45 →
  0.25, Overcast 0.80 → 0.68, Thunderstorm 1.00 → 1.00.

  The coverage-to-occupancy mapping is a **measured quantile table**, not a formula, and its stops
  are dense at both ends deliberately. A table that interpolates straight across the density field's
  tail is wrong exactly where it matters: an earlier one ran a line from "empty" to the 5% quantile
  and rendered **0.07% of cells for a requested 1.78%** — a 25× miss, i.e. a completely cloudless
  sky at Clear. Measured over 43,200 cells across three seeds, the shipped table is within 0.46
  percentage points at its worst across all ten weather states.
- **The deck is a circle, and it dissolves rather than ending.** A filled square's boundary is 41%
  further away at the corners than at the edge midpoints, so at a fixed altitude the rim rises and
  falls around the compass — an unmistakably man-made signature. Inside a radius of 450 m, coverage
  ramps to zero over the outer half, cell thickness tapers, and every face crossfades to the aerial
  colour (§7.4), so the far cells are still drawn and simply stop being distinguishable from the sky.

  In angles, from a player at sea level with the deck ~90 m overhead — and these are what to check
  a change against, since the metres mean nothing on their own:

  | Zone | Radius | Elevation | Share of the sky's solid angle |
  |---|---|---|---|
  | Deck at full strength | 0–207 m | above 23.5° | 60% |
  | Dissolving | 207–450 m | 23.5° down to 11.3° | 20% |
  | Veil only | beyond 450 m | below 11.3° | 20% |

  (The share of a hemisphere's solid angle above elevation θ is `1 − sin θ`, which is why so much
  of the sky sits near the horizon and why the deck's thickness matters more than its footprint.)

  Note the square it replaced reached only 17.8°, so the deck now extends FURTHER while its
  full-strength core is smaller — which is the shape "enlarge it and blend the edges" asks for.

- **The deck is only used for Clear, Partly Cloudy, and Overcast.** All seven precipitation and fog
  states render the veil alone, at full coverage share (see below). This is not a simplification for
  those states, it is a correction: at the near-total coverage those states request, the deck's
  circular rim projects, under ordinary perspective, as a conic that pinches toward a point in
  whatever direction the player happens to be looking near the ring's own elevation — the "two
  edges meeting at a corner" a solid overcast sheet reads as on screen. That compression is a
  property of viewing a bounded disc edge-on; no width of world-space fade band removes it, because
  the fade dissolves the boundary in world space and the compression happens in the PROJECTION of
  that already-dissolved boundary. The deck's geometric depth is also invisible once coverage is
  that high — a solid flat-bottomed sheet looks the same with or without geometry under it — so
  those states lose nothing real by dropping it. The veil has no rim to compress, being painted at
  infinity.

  For the three states that keep the deck, the rim's COLOUR fade (not its occupancy — which cells
  exist stays a linear function of `RimFade`) is eased with `smoothstep` rather than blended
  linearly. This is a mitigation for the same projection effect at lower coverage, where it is
  present but less severe: spending more of the fade band already close to the sky colour softens
  how much of the compressed edge survives on screen. A true fix would compute the fade per camera
  per frame, which the flat, unlit, baked-per-vertex contract the deck renders under does not
  support.

**The veil** keeps the rest of the hemisphere, including the band below the deck's rim, so the two
layers hand off to each other. Coverage drives a **threshold** there, not an opacity:

```ts
// Two octaves of value noise, generated in the shader -- no cloud texture ships.
density   = cloudNoise(viewDirection projected onto a plane overhead);
threshold = 1.0 - cloudCoverage * skyVeilShare;
amount    = smoothstep(threshold, threshold + softness, density);
```

Threshold rather than opacity matters: at low coverage a few small clouds appear and grow and join
up as it rises, whereas fading a full-sky sheet in and out reads as haze rather than as weather.
Coverage is **split** between the layers and never applied twice while the deck is in play —
driving both at once stacks an opaque deck under an opaque veil and reads as soup rather than as
overcast. `skyVeilShare` is the deck's usual thin share (0.35) for Clear, Partly Cloudy, and
Overcast, and jumps to 1.0 for every other state, where the veil is the only layer carrying the
weather and has to be able to close the sky on its own.

Both layers grey toward storm and darken at night along with the rest of the sky, but never to
black — an overcast night must not become a flat void.

Gameplay effect (unchanged, and the *only* thing coverage did before any of this):

```ts
if cloudCoverage > 0.75:
    outdoorSolarLightPenalty = 2 or 3
```

### 7.3 Sky rendering

The sky is a generated material owned by the lighting cycle, written in the same pass that already
owns the sun, ambient and fog.

**Elevation comes from the CLOCK, never from the directional light's rotation.** This is the
load-bearing rule. One shared directional light serves as both sun and moon (§5), and at night it is
rotated to come from overhead so the ground stays lit — so its rotation says "day" at midnight. The
project previously used Unity's stock procedural skybox, which derives the sky from exactly that
rotation, and consequently rendered a full noon sky behind a correctly dark world.

```ts
sunElevation = sin(normalizedTime * 2 * PI);   // +1 midday, -1 midnight, 0 at dawn/dusk
dayAmount    = smoothstep over the twilight band around elevation 0
```

| Term | Rule |
|---|---|
| Zenith / horizon / ground | Crossfade night → day on `dayAmount`, with a warm horizon peaking through the twilight band |
| Night floor | Dark blue-black, never pure black — a black sky reads as a rendering failure |
| Moon phase | A moonless night's sky is darker than a full-moon one, matching the directional term |
| Overcast | Scales the whole gradient down; heavier coverage, darker sky |
| Sun disk | Hidden once `sunElevation` is below the horizon, so no disk appears at the zenith at midnight |

---

---

### 7.4 The aerial colour, and the edge of the world

Survival worlds stream ([ADR 0013](../../architecture/decisions/0013-streamed-worlds.md)): real land loads about ten chunks
(160 m) around each player and continues to 8,192 blocks from the core's centre, so they have no
horizon skirt. A subtitle tells the player when they come within 48 blocks of that edge. What
follows describes the skirt that still rings any world that does not stream.

Before streaming, the world was a fixed rectangle with nothing behind its outer columns, so from any
elevation the map ended in a square cliff standing in an empty band of sky.

A **horizon skirt** covers it: a flat plane at sea level filling a rectangular annulus from the
world's own boundary out to 360 m. It extends nothing. It is not a voxel, is not saved, is not
collidable, and is not simulated; the island it leaves behind reads as an island in an open sea,
which is a coherent thing to be rather than a truncation. Its outer extent is bounded by the
camera's 500 m far clip, not by taste: a triangle crossing the far plane is clipped, and a hard arc
sweeping around the player at exactly 500 m would be worse than the edge it replaces.

The plane is finite too, so it has the same problem one ring out, and it is solved by colour rather
than by size. Define the **aerial colour** as what anything infinitely far away looks like — the
sky's own horizon colour for the current time of day and weather. Four things are driven from it and
must not hold separate opinions:

| Surface | Why it has to match |
|---|---|
| `RenderSettings.fogColor` | Distant terrain melts into the sky; that is what aerial perspective is |
| The skybox's below-horizon band | Below the horizon is, by definition, infinitely distant ground |
| The cloud deck's rim | Its last cells must be indistinguishable from the sky behind them |
| The horizon skirt's rim | Same, one ring further out |

The skybox is deliberately never fogged (Background queue, no `MixFog`), so every surface that has
to disappear against it disappears against a colour computed elsewhere. With four of them meeting,
any deviation at all draws a seam somewhere, and the sky's horizon colour is the only choice that
makes all four agree. It already carries time of day and the overcast darkening, so nothing is lost
by not tinting it separately.

## 8. Weather state machine

Weather runs per climate region, not per block. A climate region can be `8 × 8 chunks`.

```ts
CLIMATE_REGION_SIZE_CHUNKS = 8;
```

Each region stores:

```ts
type ClimateRegionState = {
  regionX: number;
  regionZ: number;
  weatherState: WeatherState;
  targetWeatherState: WeatherState;
  weatherAgeTicks: number;
  nextWeatherRollTick: number;
  precipitationIntensity: number;
  stormIntensity: number;
  fogDensity: number;
};
```

### 8.1 Weather transitions

Roll a transition every `6000 ticks`.

```ts
if worldTimeTicks >= region.nextWeatherRollTick:
    region.targetWeatherState = rollNextWeather(region)
    region.nextWeatherRollTick += WEATHER_UPDATE_INTERVAL
```

Base transition table:

| Current State | Possible Next States |
|---|---|
| Clear | Clear, Partly Cloudy, Fog |
| Partly Cloudy | Clear, Partly Cloudy, Overcast, Light Rain/Snow |
| Overcast | Partly Cloudy, Overcast, Light Rain/Snow, Heavy Rain/Snow |
| Light Rain/Snow | Overcast, Light Rain/Snow, Heavy Rain/Snow |
| Heavy Rain/Snow | Light Rain/Snow, Heavy Rain/Snow, Thunderstorm/Blizzard |
| Thunderstorm | Heavy Rain, Light Rain, Overcast |
| Light Snow | Overcast, Light Snow, Heavy Snow |
| Heavy Snow | Light Snow, Heavy Snow, Blizzard |
| Blizzard | Heavy Snow, Light Snow, Overcast |
| Fog | Clear, Partly Cloudy, Overcast |

### 8.2 Transition weights

Start with biome climate weights:

| Biome | Clear | Cloudy | Rain/Snow | Storm/Fog |
|---|---:|---:|---:|---:|
| Dunes | 65 | 25 | 3 | 7 fog/sand-haze equivalent |
| Drybrush | 50 | 30 | 10 | 10 |
| Meadow | 35 | 35 | 20 | 10 |
| Pinewild | 25 | 35 | 28 | 12 |
| Wetland | 18 | 32 | 35 | 15 |
| Highlands | 30 | 35 | 22 | 13 |
| Tundra | 25 | 35 | 30 | 10 |

Then apply current-state inertia:

```ts
weight[currentWeatherState] *= 2.0;
```

Apply time-of-day fog bonus:

```ts
if dayPhase == "PRE_DAWN" or dayPhase == "DAWN":
    fogWeight *= 1.6
```

Apply temperature precipitation conversion:

```ts
if rolled precipitation and currentTemperatureC <= 0:
    use snow state
else:
    use rain state
```

### 8.3 Weather intensity smoothing

Weather should not change instantly.

```ts
precipitationIntensity = moveToward(precipitationIntensity, targetPrecipitationIntensity, 0.0015 * deltaTicks);
stormIntensity = moveToward(stormIntensity, targetStormIntensity, 0.0010 * deltaTicks);
fogDensity = moveToward(fogDensity, targetFogDensity, 0.0015 * deltaTicks);
```

Target values:

| Weather State | Target Cloud | Target Precipitation | Target Storm | Target Fog |
|---|---:|---:|---:|---:|
| Clear | 0.10 | 0.00 | 0.00 | 0.00 |
| Partly Cloudy | 0.45 | 0.00 | 0.00 | 0.00 |
| Overcast | 0.80 | 0.00 | 0.00 | 0.05 |
| Light Rain | 0.85 | 0.35 | 0.00 | 0.10 |
| Heavy Rain | 0.95 | 0.75 | 0.05 | 0.15 |
| Thunderstorm | 1.00 | 0.90 | 1.00 | 0.20 |
| Light Snow | 0.85 | 0.30 | 0.00 | 0.12 |
| Heavy Snow | 0.95 | 0.70 | 0.00 | 0.25 |
| Blizzard | 1.00 | 0.85 | 0.70 | 0.55 |
| Fog | 0.65 | 0.00 | 0.00 | 0.65 |

---

## 9. Rain rules

Rain occurs when:

```ts
weatherState in ["LIGHT_RAIN", "HEAVY_RAIN", "THUNDERSTORM"]
and currentTemperatureC > 0
```

Rain only reaches blocks with sky exposure.

```ts
isRainedOn(pos) = hasOpenSky(pos) && precipitationType == "RAIN" && precipitationIntensity > 0
```

### 9.1 Rain intensity

| Weather State | Intensity | Visual | Gameplay |
|---|---:|---|---|
| Light Rain | `0.20–0.45` | Thin rainfall | Moistens soil slowly |
| Heavy Rain | `0.60–0.85` | Dense rainfall | Extinguishes exposed weak flames |
| Thunderstorm | `0.75–1.00` | Dense rainfall, dark sky | Enables lightning strikes |

### 9.2 Precipitation rendering

Rain and snow use a continuous emitter that follows head position. Live particles stay in world space.

```ts
simulationSpace = World;          // NOT Local -- see below
shape           = box overhead, following the head in POSITION only
emissionRate    = maxRate * precipitationIntensity;   // ramped, not switched
```

Two rules here exist because breaking either makes precipitation invisible or wrong, and both were
broken before:

- **World simulation space.** In Local space every particle is welded to the XR origin — the same
  transform teleport, continuous move and snap turn all drive — so precipitation travels with the
  player, never falls past them, and swings 45° with every snap turn.
- **Position without rotation.** The volume follows the head so it stays populated wherever the
  player walks, but must not inherit head rotation, or the whole weather system rotates with the
  view.

The 30 × 30 m emitter starts 12 m overhead. Full rain emits up to 304 streaks
per second at 9 m/s, with storm drift up to 2.5 m/s. Snow emits up to 116 flakes
per second, falling at 2–3.6 m/s with stronger lateral gusts in a blizzard. Offset
the emitter upwind so drifting particles still cross the play area. Limit the
world volume to 1,536 particles and rain splashes to 30 visible particles.
Sample up to 24 falling drops per second over the central 8 × 8 m.
A solid impact produces two small upward flecks. Water and brine absorb
the drop and produce a short surface ring if the sky is open. Cover and
molten fluid absorb it without a ring. These limits include
particles outside the view. See the [visible budget](voxel_audio_vfx_ruleset.md#16-quest-performance-budgets)
for the separate Quest target. Reduced Particles uses 32% emission.

Ramp at 304 particles/s over 2.5 s. Lower target rates settle sooner. Shelter and blocking menus clear the
precipitation volume immediately. Fog uses real distance fog (§11) with sparse
wisps in exposed foggy conditions. Reduced Particles removes the wisps.

> **Build note.** Fog shader variants are stripped under Automatic stripping unless a scene in the
> build has fog enabled at build time. Every scene here ships with fog off because the lighting
> controller enables it at runtime, so fog stripping must stay **Custom** with the ExpSq mode kept,
> or fog works in the editor and silently does nothing in the player.

### 9.3 Rain effects

| Target | Effect |
|---|---|
| `tended_soil` | Sets `moisture = max(moisture, 0.75)` if sky-exposed |
| Crops | Growth chance `×1.15` if soil is moist and not flooded |
| Campfire | 10% chance every 5 seconds to extinguish if exposed and intensity > 0.5 |
| Glowwick | No effect unless block becomes waterlogged |
| Emberflow | Rain over an exposed surface produces steam. Only the fluid reaction with adjacent freshwater can convert a source to black basalt. |
| Rain on open water or a vessel | Presentation only. No stored freshwater enters the simulation. |
| Loose snow | Rain increases melt rate if temperature > 0 |
| Player | Optional wetness status if survival temperature system is enabled |

Rain, splash particles and melting snow add no units to basins, bores or
buckets under Addendum L. Soil moisture remains a separate growing condition.
It neither drains the pool nor replenishes a spring. Test for actual liquid
when checking nearby water. A dry bore or a cosmetic ripple cannot irrigate.

### 9.4 Soil moisture

```ts
type SoilMoistureState = {
  moisture: number; // 0.0 dry, 1.0 saturated
};
```

Moisture update every 60 seconds:

```ts
if isRainedOn(pos):
    moisture = min(1.0, moisture + 0.25 * precipitationIntensity)
else if freshwaterWithin4Blocks(pos):
    moisture = min(1.0, moisture + 0.10)
else:
    moisture = max(0.0, moisture - 0.05)
```

Crop growth uses:

```ts
soilIsMoist = moisture >= 0.35;
```

### 9.5 Rain sound zones

Sound should be based on whether the listener is exposed.

| Listener Condition | Sound Rule |
|---|---|
| Under open sky | Full rain volume, unfiltered |
| Under leaves or glass | 52% gain, 3,200 Hz low-pass |
| Under one or two opaque layers | 30% gain, 1,450 Hz low-pass |
| Cave mouth with a nearby opening | 15% gain, 850 Hz low-pass and optional cave tone |
| Underground, or head below fluid | No surface loop. Use the cave or fluid context. |

Sample the listener's head cell. Under at least three layers, check for open
sky within four unobstructed cells along the cardinal axes. A small roof
keeps surface music. Cloud and temperature gusts follow the Ambience slider.
Snow uses its own weather wind without doubling the optional gust.

---

## 10. Thunderstorm and lightning rules

Thunderstorms occur when:

```ts
weatherState == "THUNDERSTORM"
```

Lightning is **atmospheric only**. It scorches two block types and does no damage to players or
entities. It exists to make a storm feel like a storm.

This section describes what ships. The earlier draft specified a weighted target table, three
impact zones with damage values, and two new blocks; none of that was ever implemented, and it has
been removed rather than left as an aspiration that reads like a contract. Where a decision was
taken deliberately against the obvious answer, the reason is recorded here so it is not "fixed"
later.

### 10.1 Lightning attempt rate

Every `200 ticks` (10 seconds) of thunderstorm, one strike is rolled. The odds of that roll are not
constant: they come from the storm's own character and from how far through the storm it is.

```ts
LIGHTNING_CHECK_INTERVAL_TICKS = 200;

// Per-storm violence, derived from the world seed and the storm's start tick, so every peer
// computes the same value with nothing extra sent over the wire.
character = deterministicUnitRoll(worldSeed, stormStartTick);   // 0..1
peakChance = lerp(12, 70, character);                           // percent

// A build-peak-taper arc across the storm's life. Never reaches zero: a storm that stops
// striking entirely at its edges reads as broken weather rather than as a storm tapering.
progress = clamp01(ticksInState / minimumStateDurationTicks(THUNDERSTORM));
arc = lerp(0.35, 1.0, 4 * progress * (1 - progress));

strikeChancePercent = round(peakChance * arc);
```

A thunderstorm segment is `1200 ticks`. The weather machine re-rolls its transition at the end of
each segment and may choose Thunderstorm again, which resets `ticksInState` — so a long storm is a
sequence of segments, each with its own character and arc. That is intended: a ten-minute storm
surges and lulls rather than holding one intensity.

### 10.2 Strike target selection

Strikes are biased into a **ring around a player**, not drawn from the whole world. A strike nobody
witnesses is worth nothing, and the previous whole-world draw meant essentially every strike
happened somewhere unobserved.

```ts
MIN_RING_RADIUS = 10;
MAX_RING_RADIUS = 96;
MAX_SELECTION_ATTEMPTS = 8;

anchor = randomKnownPlayerHead();          // local camera plus every connected player
angle  = uniform(0, 2 * PI);
radius = uniform(MIN_RING_RADIUS, MAX_RING_RADIUS);   // uniform in RADIUS, not in area
```

Radius is uniform across the band on purpose. Distance is the point — consecutive strikes should
differ, some close enough to fill the view and some distant silhouettes — and the flash and thunder
are both scaled from it. Area-uniform sampling (`radius = sqrt(u)`) was rejected: it concentrates
strikes against the outer edge where storm fog washes them out, which is close to the problem being
fixed.

`MIN_RING_RADIUS` sits just outside the player exclusion radius below, so the comfort exclusion is
an invariant of the selection rather than a filter applied after it.

All eight candidates are drawn up front and then walked until one is accepted, so a rejection no
longer wastes the whole 10-second interval, and the RNG stream advances by a fixed amount however
the rejections fall. Lightning uses its own stream, separate from snowpack sampling, for that
reason.

Rejection rules:

```ts
if !hasOpenSky(targetPos)                              reject   // implicit: the column's top block
if withinRadius(target, spawn, 8)                      reject
if withinRadius(target, anyPlayerHead, 8)              reject
```

Material weighting is **not implemented**. Every valid column is equally likely.

**Determinism, stated plainly.** The cadence, the intensity roll and the RNG stream are
deterministic. The struck column is not, because the anchor is a live head position. Placement
already depended on head proximity as a rejection input; ring bias makes that dependence total. An
invisible deterministic strike is worth less than a visible one.

### 10.3 Lightning impact

**Lightning deals no damage** — not to players, not to entities, in any game mode. There are no
impact zones and no knockback. It scorches the block it hits (§10.4) and produces the bolt, the sky
flash and the thunder.

### 10.4 Block effects

| Block | Lightning Effect |
|---|---|
| Meadow Turf | Becomes `dry_turf` |
| Leafmoss | Burns away to air |
| Anything else | Unaffected; the strike still flashes and thunders |

No new blocks are introduced. `charred_log` and `stormglass` were proposed by the earlier draft and
are deliberately not shipped: a new `BlockId` changes the registry hash recorded in the save format,
so they are not the cosmetic addition they look like.

### 10.5 Bolt, flash and thunder

**The bolt** is a procedural ribbon mesh, not a sprite. A stretched point-filtered tile visibly
stair-steps over tens of blocks, and any single tall billboard reads as a flat card in stereo,
swimming as the head translates — fatal for the one effect the player is meant to look at.

```ts
lateralWander   = 0.11 * boltHeight;   // random walk, not an oscillation
forks           = 3;
ribbonHalfWidth = 0.38 blocks;         // widened with distance to hold >= 1.5 px on screen
colour          = white-hot core -> blue edge, via a generated 64x1 alpha ramp across the width
```

Soft edges come from that ramp rather than from stacked layers, so the whole bolt — main channel,
forks and impact glow — is one mesh and one draw. Billboarding is **yaw only**; a full look-at
rotation tilts the bolt when the player looks up and gives away the flat card.

**The sky flash** modulates `RenderSettings.ambientLight` and **never the sun**. At night the sun
sits below the shadow-casting intensity floor, so raising it for a flash would flip the entire
shadow pass on and off for two frames — a full shadow-caster sweep over every loaded chunk, with
every shadow in the scene snapping in and out. Ambient is flat, so an additive term is free and
lifts everything uniformly, which is what a flash looks like anyway. No point light is created: the
runtime point-light budget is fully spent on emitters with distance eviction, so a lightning light
would evict a torch the player is standing next to.

```ts
flashDurationSeconds = 0.30;    // the old flashDurationTicks = 6, at 20 ticks/second
attackSeconds        = 0.04;    // not a single-frame pop at 72 Hz

// Quadratic, because real brightness falls with distance squared and a linear ramp reads far too
// bright out in the middle of the ring. Exactly zero at the ring's outer edge: the term is
// re-added every frame, so a residual would bleed into ambient permanently.
distanceStrength(d) = 1.0                                   if d <= 20
                    = (1 - (d - 20) / (96 - 20))^2          if 20 < d < 96
                    = 0.0                                   if d >= 96
```

One flash at a time, with a minimum re-trigger gap, so two close strikes cannot compound into a
strobe.

**Thunder** plays **2D (global), not positionally**, matching the audio ruleset's "global with
distance-based delay". Positional playback would route through a shared round-robin source pool that
moves whichever source it picks — cutting off a clip still ringing — and would apply Unity's own
distance rolloff on top of the curve below, attenuating twice.

```ts
thunderDelaySeconds = distanceBlocks / 34.0;
thunderVolume       = clamp01(1.0 - distanceBlocks / 128.0);
thunderClip         = distanceBlocks <= 40 ? THUNDER_NEAR : THUNDER_FAR;
```

`34` is **deliberately about ten times slower than the real speed of sound**. Physically honest
propagation over a 96-block ring peaks at 0.28 s, which no player perceives as a delay at all; at 34
the same strike arrives 2.8 s after the flash, and that gap is the single strongest distance cue the
game has. Do not "correct" this constant. (An earlier `/343.0` appears in
[voxel_audio_vfx_ruleset.md](voxel_audio_vfx_ruleset.md) history and has been removed there.)

The `128` divisor replaces an earlier `256`, which was written for a world where strikes could be
that far away; against the 96-block ring it left the most distant thunder playing at 62% volume,
flattening the exact distinction this is built on.

Ambient storm rumble — thunder with no strike behind it — always uses the far clip. It has no
distance, and a near crack from nowhere fights the real strikes.

### 10.6 Comfort

| Setting | Effect on lightning |
|---|---|
| Reduced Flash | Suppresses **both** the bolt and the sky flash. Thunder still plays: the setting suppresses the visuals, not the storm. |
| Reduced Particles | Fewer bolt segments and a smaller impact glow. |
| Weather volume / Mute All | Gate thunder like any other weather cue. The per-strike distance volume folds in beneath them and cannot scale past them. |

Two accommodations are **specified but not implemented**: a reduced-thunder audio option and a
thunder haptic. Both are recorded in
[voxel_audio_vfx_ruleset.md](voxel_audio_vfx_ruleset.md) and remain open.

---

## 11. Fog rules

Fog is both a weather state and a local visual effect. It can occur during clear weather in valleys, wetlands, caves, and cold mornings.

### 11.1 Fog density

Fog density ranges from `0.0` to `1.0`.

| Density | Name | Visibility Distance |
|---:|---|---:|
| `0.00–0.10` | None | Normal render distance |
| `0.11–0.30` | Haze | 80% render distance |
| `0.31–0.55` | Light Fog | 60% render distance |
| `0.56–0.75` | Dense Fog | 40% render distance |
| `0.76–1.00` | Heavy Fog | 20% render distance |

```ts
visibilityMultiplier = lerp(1.0, 0.2, fogDensity);
visibleDistance = baseRenderDistance * visibilityMultiplier;
```

### 11.2 Fog generation conditions

Fog chance increases with moisture and low temperature difference.

```ts
fogChance = 0.02;
fogChance += biomeHumidity * 0.08;
if dayPhase == "PRE_DAWN" or dayPhase == "DAWN": fogChance += 0.10;
if biome == "Wetland": fogChance += 0.12;
if precipitationIntensity > 0.5: fogChance += 0.04;
if windSpeed > 0.9: fogChance -= 0.08;
```

Fog cannot become heavy in Dunes unless using a sand-haze variant.

```ts
if biome == "Dunes":
    maxFogDensity = 0.35
else:
    maxFogDensity = 1.0
```

### 11.3 Height-based fog

Valley fog forms below nearby terrain height.

```ts
localValleyDepth = averageNeighborHeight(radius=12) - currentY;
valleyFogBonus = clamp01(localValleyDepth / 32) * 0.25;
```

Cave fog forms underground near water or brine.

```ts
if !hasOpenSky(pos) and fluidWithinRadius(pos, 8):
    localFogDensity += 0.15
```

### 11.4 Fog gameplay effects

| System | Effect |
|---|---|
| Visibility | Reduces render/far-clip distance |
| Navigation | Map remains available; distant wayflags may be hidden visually |
| Lighting | Does not reduce block light; scatters visible light for rendering |
| Sound | Optional muffling above density `0.6` |
| AI, if added | Detection range `× (1.0 - fogDensity * 0.5)` |
| Crops | No direct effect |
| Snow/rain | Heavy precipitation adds local haze/fog |

---

## 12. Snow rules

Snow occurs when precipitation is active and local temperature is at or below freezing.

```ts
if precipitationIntensity > 0 and currentTemperatureC <= 0:
    precipitationType = "SNOW"
```

Snow only accumulates on blocks with sky exposure.

```ts
canAccumulateSnow(pos) =
    hasOpenSky(pos.above)
    and blockAt(pos).hasSolidTopFace
    and !blockAt(pos.above).isFluid
    and currentTemperatureC <= 0
```

### 12.1 Snow intensity

| Weather State | Intensity | Visual | Gameplay |
|---|---:|---|---|
| Light Snow | `0.20–0.45` | Gentle snowfall | Slow accumulation |
| Heavy Snow | `0.60–0.85` | Dense snowfall | Faster accumulation, reduced visibility |
| Blizzard | `0.75–1.00` | Wind-driven snow | Fast accumulation, heavy fog, reduced movement if enabled |

### 12.2 Snow layers

Weather uses three non-solid surface states in the same cell. It lays
`snow_dust` (1/16 of a block), then `snow_cover` (2/16), then `snow_drift` (3/16).
The host revisits new deposits at five-second intervals while precipitation continues.
Each visit rechecks exposure and freezing. Leaves support a layer. A lost support
queues removal on the next authority tick. Existing `snowpack` terrain and placed
`snow_block` retain full height. Existing full blocks have no weather provenance.

The following eight-step metadata scheme is a longer-term design.

```ts
type SnowLayerBlock = {
  id: "snowpack";
  depth: number; // 1..8
};
```

Accumulation update every 60 seconds:

```ts
if canAccumulateSnow(pos):
    chance = precipitationIntensity * biomeSnowModifier
    if random() < chance:
        increaseSnowDepth(pos.above, 1)
```

Depth behavior:

| Current State | Accumulation Result |
|---|---|
| No snow | Place `snowpack` depth 1 |
| Snow depth 1–7 | Increase depth by 1 |
| Snow depth 8 | Optional: convert to full `snow_block` if added, or stay depth 8 |

Biome snow modifiers:

| Biome | Snow Modifier |
|---|---:|
| Tundra | 1.5 |
| Highlands | 1.3 |
| Pinewild | 1.0 |
| Meadow | 0.8 |
| Wetland | 0.7 |
| Drybrush | 0.2 |
| Dunes | 0.0 unless extreme cold event enabled |

### 12.3 Snow melting

Snow melts when temperature rises above freezing or strong light reaches it.

Update every 60 seconds:

```ts
meltChance = 0;
if currentTemperatureC > 0:
    meltChance += clamp01(currentTemperatureC / 12) * 0.4;
if visibleLight >= 12:
    meltChance += 0.2;
if isRainedOn(pos):
    meltChance += 0.3;

if random() < meltChance:
    decreaseSnowDepth(pos, 1);
```

If depth reaches `0`, remove the `snowpack` block.

The simulation samples exposed columns in Clear weather. Each successful melt removes a single depth step. Legacy snowpack retains the prior clear-weather removal behavior. The full temperature and rain model above remains a design target.

### 12.4 Snow effects

| Target | Effect |
|---|---|
| Exposed terrain | Accumulates snow layers |
| Crops | Growth paused if covered by snow |
| Tended soil | Moisture preserved under snow |
| Leaves | Snow can rest on top but not inside leaf blocks |
| Glass | Snow can accumulate on top unless heat/light source prevents it |
| Campfire | Snow within radius 2 melts if campfire is lit |
| Lumen Lantern | Snow within radius 1 uses the existing environmental heat threshold |
| Player movement | Optional 5–15% slowdown for snow depth 6+ |
| Sound | Footstep sound changes on snowpack |

### 12.5 Blizzard effects

Blizzard is heavy snow plus high wind and fog.

```ts
if weatherState == "BLIZZARD":
    precipitationType = "SNOW"
    precipitationIntensity >= 0.75
    fogDensity = max(fogDensity, 0.55)
    windSpeed = max(windSpeed, 1.2)
```

Optional survival effects:

| System | Rule |
|---|---|
| Cold exposure | Increases if player is sky-exposed during blizzard |
| Movement | Horizontal movement speed `×0.90` outdoors |
| Visibility | Render distance `×0.35` outdoors |
| Torch-like items | Spark Flare duration reduced by 25% if exposed |

---

## 13. Ice and freezing rules

For finite freshwater, only a full, settled exposed cell can freeze. A partial
sheet cannot turn into a solid block and thaw into more water. Keep the tagged
legacy ocean outside this finite conversion. Preserve the brine rule and the
separate Emberflow reaction. Neither may produce a freshwater reserve.

```ts
canFreezeWater(pos) =
    isFiniteFreshwater(pos)
    and fillUnits(pos) == Q
    and isSettled(pos)
    and hasOpenSky(pos)
    and currentTemperatureC <= -4
```

Brine rule:

```ts
canFreezeBrine(pos) =
    blockAt(pos).id == "brine"
    and hasOpenSky(pos)
    and currentTemperatureC <= -14
    and fluidIsStillSource(pos)
```

Evaluate every 120 seconds on the synchronized simulation clock. Use the
world's deterministic weather rolls. Test settled state after committed
transfers. A cell awaiting hydraulic work is ineligible.

```ts
if canFreezeWater(pos) and freezeRoll(pos, tick) < 0.25:
    freezeFiniteCell(pos, Q)

if hasFrozenFreshwaterReserve(pos) and currentTemperatureC > 4 and visibleLight >= 12:
    if thawRoll(pos, tick) < 0.15:
        thawFiniteCell(pos, Q)
```

Freeze replaces exactly `Q` liquid units with frostglass holding that reserve
at the same position. Thaw releases exactly `Q` there and clears the reserve.
Commit each change atomically, wake affected flow work and preserve bore and
cap metadata independently. An obstructed bore pauses without accruing output.

Mining this ice consumes the reserve once as an explicit conversion to the
ordinary harvest result, even if the drop roll yields nothing. Never issue
both a drop and a thaw refund. Ordinary generated or player-placed frostglass
carries no reserve and cannot create freshwater. Reject a stale thaw or harvest
after a competing edit. Persist the tagged reserve through unload, reload and
resynchronization. Rendering or replaying the visual change has no effect.

---

## 14. Weather interaction with existing blocks and items

| Block or Item | Rain | Thunderstorm | Fog | Snow |
|---|---|---|---|---|
| `meadow_turf` | Darkens visually; no drop change | No special effect | Partially obscured | Can receive snow layer |
| `dry_turf` | Temporarily darkens; may grow small grass if system added | Can ignite less easily while wet | No special effect | Rare snow only if below freezing |
| `loose_loam` | Increases moisture | No special effect | No special effect | Can receive snow layer |
| `rootsoil` | Holds moisture longer | No special effect | Common in misty forests | Can receive snow layer |
| `river_silt` | Becomes saturated quickly | Conducts lightning shock if flooded | Increases local fog | Can receive snow layer if frozen biome |
| `pale_sand` | Rain drains quickly | Direct lightning may create `stormglass` | Dune haze possible | No snow by default |
| `shingle_gravel` | No special effect | No special effect | No special effect | Can receive snow layer |
| `branchwood_log` | Wet visual state | Can become `charred_log` | No special effect | Can receive snow layer on top |
| `leafmoss` | Drips water particles | Can ignite if dry | Adds forest mist | Catches snow on top |
| `thornbrush` | Reduced fire chance while wet | High ignition chance | No special effect | Snow can cover top |
| `reedgrass` | Grows faster near rain-fed soil | Can be destroyed by nearby strike | Wetland fog bonus | Dies back if covered too long |
| `freshwater` | Rain ripple particles | Conducts shock | Adds local fog | Can freeze into `frostglass` |
| `brine` | Rain ripple particles | Conducts shock | Adds low coastal fog | Freezes only in extreme cold |
| `emberflow` | Steam particles if rain-exposed | No special effect | Heat haze | Melts nearby snow |
| `glowwick` | No effect unless waterlogged | No special effect | Visible through fog at shorter distance | Snow does not extinguish |
| `campfire` | May extinguish if exposed | Can relight without fuel | Smoke blends with fog | Melts nearby snow |
| `lumen_lamp` | No effect | Small overload chance | Light scatters in fog | Melts nearby snow radius 1 |
| `spark_flare` | Shorter visibility in heavy rain | Strong visibility during flashes | Reduced range | Reduced duration in blizzard |

---

## 15. Environment-driven gameplay hooks

### 15.1 Crop growth hook

Existing crop growth rule can include environment modifiers.

```ts
cropGrowthChance = crop.baseGrowthChance;

if soilIsMoist:
    cropGrowthChance *= 1.10;
if precipitationType == "RAIN" and isRainedOn(cropPos):
    cropGrowthChance *= 1.15;
if precipitationType == "SNOW" and snowCovers(cropPos):
    cropGrowthChance = 0;
if sunlight < crop.minLight:
    cropGrowthChance *= 0.25;
```

### 15.2 Light-sensitive block hook

```ts
if block.requiresLight and visibleLight < block.minLight:
    block.growthPaused = true
```

### 15.3 Fire and wetness hook

```ts
if block.isWet:
    ignitionChance *= 0.25
else:
    ignitionChance *= 1.0
```

Rain wetness decay:

```ts
if isRainedOn(pos):
    wetness = min(1.0, wetness + 0.25)
else:
    wetness = max(0.0, wetness - 0.05)
```

### 15.4 Player exposure hook

```ts
playerIsExposedToWeather = hasOpenSky(player.blockPos) && precipitationIntensity > 0;
```

Optional status effects:

| Condition | Status |
|---|---|
| Exposed to heavy rain for 60 seconds | Wet |
| Exposed to blizzard for 30 seconds | Chilled |
| Near emberflow | Warmed |
| Under roof | Weather exposure removed |

---

## 16. Environment update schedule

Use staggered updates to avoid per-tick cost.

| System | Update Rate | Scope |
|---|---:|---|
| World time | Every tick | Global |
| Sky light level | Every tick or when time bucket changes | Global/chunk |
| Block light propagation | On block change | Local chunk area |
| Weather transition roll | Every 6000 ticks | Climate region |
| Cloud smoothing | Every tick | Climate region/rendering |
| Precipitation particles | Every render frame | Client-side |
| Soil moisture | Every 1200 ticks | Loaded chunks only |
| Snow accumulation | Every 1200 ticks | Loaded exposed columns only |
| Snow melt | Every 1200 ticks | Loaded exposed columns only |
| Ice freeze/thaw | Every 2400 ticks | Loaded exposed liquid and tagged frozen columns under §13 |
| Lightning check | Every 100 ticks during thunderstorm | Climate region |
| Fog smoothing | Every tick | Climate region/rendering |

---

## 17. Chunk and column caches

To keep environment effects efficient, store column-level cached values.

```ts
type ColumnEnvironmentCache = {
  x: number;
  z: number;
  highestSolidY: number;
  highestMotionBlockingY: number;
  skyVisibleFromY: number;
  biomeId: string;
  baseTemperatureC: number;
  humidity: number;
  snowDepthTop: number;
  moistureTop: number;
};
```

Update cache when:

```txt
A block is placed or removed in the column
A fluid fill, family, frozen reserve, spring outlet or cap changes in the column
A tree grows or is removed
Terrain generation completes
A world edit operation modifies the column
```

Exposure check:

```ts
function hasOpenSky(pos) {
  return pos.y >= columnCache.skyVisibleFromY;
}
```

---

## 18. Weather state flow diagram

```mermaid
flowchart TD
    Clear[Clear] --> Partly[Partly Cloudy]
    Clear --> Fog[Fog]
    Partly --> Clear
    Partly --> Overcast[Overcast]
    Partly --> LightPrecip[Light Rain / Light Snow]
    Overcast --> Partly
    Overcast --> LightPrecip
    Overcast --> HeavyPrecip[Heavy Rain / Heavy Snow]
    LightPrecip --> Overcast
    LightPrecip --> HeavyPrecip
    HeavyPrecip --> LightPrecip
    HeavyPrecip --> Storm[Thunderstorm / Blizzard]
    Storm --> HeavyPrecip
    Storm --> Overcast
    Fog --> Clear
    Fog --> Partly
```

---

## 19. Rendering notes

These rules are not required for simulation but help keep visuals consistent.

### 19.1 Sky color by phase

| Phase | Visual Direction |
|---|---|
| Dawn | Blue-purple horizon shifting to warm gold |
| Day | Bright blue sky |
| Dusk | Orange-pink horizon, darker zenith |
| Night | Dark blue-black, stars visible when cloud coverage < 0.55 |
| Pre-Dawn | Cold blue, low fog more common |

### 19.2 Weather visual intensity

| Variable | Visual Use |
|---|---|
| `cloudCoverage` | Cloud density and sky dimming |
| `precipitationIntensity` | Rain/snow particle count and sound volume |
| `stormIntensity` | Lightning frequency, thunder volume, sky flashes |
| `fogDensity` | Visibility distance and atmospheric blending |
| `windSpeed` | Cloud movement, rain angle, snow angle |

### 19.3 Indoor/outdoor transitions

Clear rain, splash and snow particles under cover. Blend sound and distance
fog as the player crosses shelter boundaries. The weather contribution to fog
scales to 65% under leaves or glass, 42% under roofs, 24% at cave mouths and
4% underground. Fluid fog belongs to the water view and has its own blend.

### 19.4 Water surface rendering

**One physical waterline.** Let `Q` be the ruleset’s integer units per full
cell. Sixteen is a trial resolution. For an exposed finite cell with bottom
elevation `y` and committed fill `f` in `1..Q`, use `y + f / Q` in block units.
Zero is dry. A full cell below a continuous stack contributes its full depth
without an interior top face. A bore supplies units only when it discharges.
Its existence never implies a full water cell.

Use that same surface for the two undisplaced top triangles, immersion at
feet, torso and eyes, breath, held-item contact, teleport validation,
underwater lighting, fog, splash positions and the waterline on adjacent
solids. Preserve the Survival eye transition band. A downward wave never
moves the player, changes breath or turns a dry tile into a valid landing.

At a shared edge, cull the overlapping interval and emit only the exposed
difference. Equal-height surfaces meet continuously, including at a chunk
boundary or a freshwater/brine contact. Do not raise a low cell to the
strongest neighboring feed, smooth away a real step, or draw water through
a solid. Preserve the legacy ocean, brine and Emberflow surface rules and
hydraulic boundaries. Geometric contact grants no transfer permission.
Tagged legacy ocean cells remain fixed with no passive exchange across a
finite boundary. Keep brine distinct and preserve Emberflow reactions.

Invalidate both sides of an affected edge on a committed fill change, even
if the block ID stays the same. Keep local queries independent of whether
a neighboring mesh has finished rebuilding. A shallow layer can lose
decorative highlights or fade visually. Keep its units, wet footprint,
target feedback and gameplay effects until the simulation moves it.

The material scrolls the current within the padded atlas tile. Freshwater uses
broken blue highlights, brine uses longer teal strokes and Emberflow moves a
slower pattern of dark crust and glowing seams. Each family still uses one
base tile and one colour sample. The existing pack term “source tile” identifies
the artwork. Stored, poured and spring-fed freshwater all use the same tile.
No new flow texture or per-fill material is required.

Water is transparent and wave-animated. Folded from the retired water-surface-rendering ADR
(2026-08-20, PR #328); where a decision went against the obvious answer, the reason is recorded so
it is not "fixed" later.

- **One voxel shader, one keyword.** `BlockiverseVoxelLit.shader` carries a `_BLOCKIVERSE_WATER`
  `multi_compile_local` variant with material-driven `Blend`/`ZWrite`/`Cull`; `BlockVisualAtlas`
  clones the authored atlas material transparent at runtime. **A second `.shader` file is
  forbidden**: nothing references the runtime-cloned materials as assets, so a shader reached only
  through `Shader.Find` is stripped from the Android player — invisible in editor and CI, magenta
  water on device. `shader_feature_local` is forbidden for the same stripping reason.
- **Water data rides UV1** `(surfaceMask, familyIndex)`, never vertex COLOR — R/G/B are sky
  exposure, emitter reach, and self emission (§5), all of which water needs as much as stone does.
  `COLOR.a` stays 1.0: it is the blend's opacity multiplier.
- **The wave is strictly downward** (`dy = A·(s − 1)`), so a crest can never open a shoreline
  crack. The surface mask marks emitted `+Y` faces, plus the foot of a side wall standing on a
  lower same-family surface — without that exception the wave opens a ~5 cm see-through slit under
  every flowing-water step. Wave normal and highlight are gated on the baked normal facing up.
  Limit visual displacement to the available local thickness. Reuse the same
  offset at touching edges and the foot of each step so shallow cells cannot
  expose the bottom or open a seam between families or chunks.
- **Depth-primed transparency: exactly one blended layer per pixel.** A `ColorMask 0`
  `WaterDepthPrime` pass at queue `Transparent − 1` (with `Offset 1, 1`) claims each pixel for the
  nearest water fragment; the shading pass blends at `Transparent` with `ZTest LEqual`. Both passes
  displace through the same wave helper. Accepted consequence: water occludes transparent objects
  behind it (particles), never opaque geometry — the seabed stays visible.
- **Night readability** uses an outdoor diffuse floor weighted by baked sky exposure and the
  face normal. It leaves enclosed rooms, local emitters, sky colours and gameplay light alone.
- **Water visibility** uses one `WorldMediumSample` for the URP fog, camera clear and voxel
  shader. Solid faces beside water store its surface height and family in UV1. The shader
  estimates the air and water distances from that local plane to each eye. The same-family
  surface scan is bounded at 16 cells. Overhangs and crossings of multiple separate pools
  remain approximations. Distance in the water controls fog, while the vertical water column
  attenuates skylight reaching each face independently of the viewer. Dry geometry viewed
  from below uses the eye-side exit plane to separate the air and water portions. Grazing
  rays in the top 1.25 m ease into full water extinction so a path above the waterline
  remains legible when dipping just below it. Molten rock retains
  its dense fog. `BlockiverseLightingCycleController` owns the fog write. World-space menus
  stay legible without a camera-attached tint quad.
- **No depth texture, no opaque texture, no renderer features** — either forfeits fixed foveated
  rendering across the whole frame. Accepted: no depth-fade shorelines, no refraction.
- The wave is presentation-only: colliders cook from the undisplaced mesh, gameplay reads voxels.
  Fluid mesh bounds pad downward by `VoxelWorldRenderer.MaxWaveDipMeters`; an EditMode test pins
  shader amplitudes to that padding.
- **Open gate:** staged `ovrgpuprofiler` captures (baseline / queue-move-only / full / prime-off)
  on one seed and pose — procedure in `docs/validation/performance.md`. The queue-move-only
  number decides whether transparent water is affordable at all. Fill-rate levers, in order:
  raise alpha, MSAA 4x → 2x, opaque queue as last resort.

---

## 20. Save data

Global environment state should be saved with the world.

```ts
type SavedEnvironmentData = {
  worldTimeTicks: number;
  weatherSeed: number;
  climateRegions: ClimateRegionState[];
  seasonIndex?: number;
};
```

Snow depth, soil moisture, and wetness are block or chunk data. The shared
save schema owns finite fill, frozen reserves, spring and cap state and
pending simulation work. Never reconstruct volume from wetness, fog,
surface animation or neighboring blocks.

```ts
type SavedChunkEnvironmentData = {
  chunkX: number;
  chunkZ: number;
  snowLayers: SerializedSnowLayer[];
  soilMoisture: SerializedMoistureCell[];
  wetnessCells?: SerializedWetnessCell[];
};
```

Do not save transient render-only values such as current raindrop particles, thunder audio delay queues, or cloud mesh offsets unless needed for visual continuity.

---

## 21. Example environment config

```json
{
  "time": {
    "ticksPerDay": 38400,
    "startTimeOfDayTicks": 1000,
    "enableMoonPhases": true,
    "enableSeasons": false
  },
  "lighting": {
    "maxLightLevel": 15,
    "weatherLightReduction": true,
    "maxLightUpdatesPerTick": 4096
  },
  "clouds": {
    "enabled": true,
    "altitude": 176,
    "coverageSmoothingRate": 0.002
  },
  "weather": {
    "enabled": true,
    "climateRegionSizeChunks": 8,
    "weatherUpdateIntervalTicks": 6000,
    "precipitationSmoothingRate": 0.0015,
    "stormSmoothingRate": 0.001,
    "fogSmoothingRate": 0.0015
  },
  "rain": {
    "moistensSoil": true,
    "canExtinguishCampfires": true,
    "campfireExtinguishChancePerCheck": 0.10
  },
  "lightning": {
    "enabled": true,
    "checkIntervalTicks": 100,
    "baseStrikeChance": 0.015,
    "allowBlockTransformations": true
  },
  "fog": {
    "enabled": true,
    "maxDuneFogDensity": 0.35,
    "affectsVisibility": true,
    "affectsAiDetection": true
  },
  "snow": {
    "enabled": true,
    "accumulationIntervalTicks": 1200,
    "meltIntervalTicks": 1200,
    "maxSnowDepth": 8,
    "canFreezeWater": true
  }
}
```

---


## 22. Audio and VFX presentation hooks

Share one spatial fire loop between Campfires and lit Fireplaces. Select the
nearest eligible fire within 10 m, one Glowwick or Spark Flare within 4 m
and one molten surface within 8 m. Keep the spatial anchors in world space
as the player turns and moves.

Smoke is a local visual effect. Each viewer tracks up to eight nearby fires
within 20 m independently of the audio and shadow slots. At 5 Hz, trace
connected air with a shared budget of 512 cells. A continuous vertical
Chimney vents above the roof and seals off adjoining floors. One open
stack over a joined hearth can carry smoke across unlit sections.
A complete rectangular course of Chimney blocks over Fireplaces
forms a hood. Only its throat vents, even if the sides of the hood are
exposed. A capped stack spills back through an open edge of the firebox.
A nearby campfire stays
independent of a fireplace. The local grouping search visits up to 64
matching blocks. Larger groups use local vents per fire. Each burning section contributes to the plume and the
rate at which smoke fills a sealed room. A blocked outlet backs smoke
into the room if there is no other exit. An open door can vent it, while a closed
door, glass or water blocks its path. Smoke fills a sealed room from the
ceiling down and dissipates when the fire goes out or a vent opens.
Smoke has no health effects and is neither saved nor replicated.
Reduced Particles keeps small flames and lighter, sparser smoke while
suppressing sparks and steam.

Within seven metres of the viewer, use committed downward transfers for
finite freshwater and the existing fed columns for other liquids. A spring
with no outlet and a stationary wet wall are silent. Each exposed landing
edge emits freshwater or brine spray, or hot Emberflow flecks. Skip shared
edges, walls, unsupported film and open drops. Use foam and ripples only
where the stream strikes a wet surface. Limit each burst to eight edges
per liquid group and rotate the start to cover wider curtains. Suppress
new spray and sparks within half a metre of the eyes.

Use one spatial waterfall loop for the nearest freshwater or brine landing
and a separate hot wash for the nearest Emberflow landing. The hot wash
replaces the quiet molten shore while a fall is present. Each falling
Emberflow pop and its short spark burst share a position and frame. Still
molten surfaces pop more quietly and less often. Use the Weather volume
for both loops and the pops. Reduced Particles leaves their audio intact.
Pause, submersion and leaving the world stop the local impact effects.
After a cap or breach repair, continue fall effects only while the remaining
water reaches the landing. Retire them when transfer stops. Rain and player
contacts can still make rings on a settled pool.

Rain rings inherit the actual surface height, fluid tint and local sky exposure.
Skip dry, roofed or molten impacts. Keep at most two overlapping rain rings
within 60 cm at one level. The 24-ring pool also serves swim contact.
Ambient bubbles rise from seeded bed vents in loaded fluid, including
the middle distance. Pairs of small clusters leave 5–8 seconds of quiet between
emissions. Discard bubbles when they reach the surface or enter
the 1.3 m clearance around the centre of the eyes. Turning the head leaves
their world positions intact. Reduced effects quarters the ambient rate.
Stroke bubbles rise from each swim gesture. A carried wick follows the grip
in local space with a vertical flame. Clear it within 25 cm of the eyes.
A nearby source cooling to basalt produces one short hiss and a puff, limited
to one reaction every 0.75 s. Entering Emberflow replaces the shore loop.

At 30 °C or above, a clear, dry day with cloud cover below 0.55 can show
sparse rising dust. At or below 2 °C, emit a brief cool exhalation every
2.9–3.8 s. Both cues need open air and stop with Reduced Particles, shelter,
submersion or menus. Neither introduces camera movement. Habitat, temperature
and time scale the optional outdoor wildlife mix. Freezing nights silence
insects. Wind remains audible if Ambience is enabled.

Environment simulation should raise state changes and impact events; presentation systems should subscribe without changing world simulation. See `voxel_audio_vfx_ruleset.md` for cue budgets, pooling, accessibility settings, and multiplayer playback rules.

| Environment Feature | Audio Hook | VFX Hook | Accessibility Rule |
|---|---|---|---|
| Day/night | Blend wildlife, night insects, gusts and scheduled day/night music. | Sky color, sun/moon intensity, light color transition. | Keep transitions gradual; no sudden brightness jumps. |
| Cloud coverage | Optional wind layer and muffled ambience at high coverage. | Cloud layer density, movement speed, sky-light dimming. | Do not use fast cloud motion near the player. |
| Rain | Rain loop with exposed/sheltered/underground volume zones. | Camera-relative rain streaks, ground splashes, water ripples. | Allow weather volume reduction and lower particle density. |
| Thunderstorm | Thunder delay by strike distance. | Procedural bolt, ambient pulse, impact particles. | Reduced Flash suppresses the bolt and flash and keeps the sound. |
| Fog | Ambience muffling and low wind layer. | Distance fog, valley fog, cave wisps, wetland haze. | Maintain readable near-field contrast for VR interaction. |
| Snow | Soft wind/snow loop with sheltered volume reduction. | Snowflakes, accumulation sparkle, reduced particles under cover. | Lower snow density option for visual comfort. |
| Lightning impact | One distance-scaled delayed clap. | Brief impact chips. | Reduced Flash suppresses the impact burst. |

Multiplayer rule: the host owns environment state and lightning/block transformation results. Clients may render local precipitation particles from synced environment state, but block changes caused by weather must arrive as authoritative world deltas.

---

### 22.1 Hybrid water checks

- Breach the village pool across a chunk edge. Compare the falling surface,
  exposed walls, dry bank, submerged view and splash heights after each step.
- Repeat with one and two open bores, a narrow outlet and then a wider one.
  Cap each bore separately. Inspect the final still surface with waves on and
  off. Quality settings must preserve all fill and immersion decisions.
- Compare a one-unit sheet, a full cell, a layered stack and an equal-height
  brine boundary from above and below. Check that settled thin water survives
  reload and that an edited bank cannot reveal an internal water curtain.
- Freeze, reload and thaw a full cell. Repeat with mining before thaw. Check
  total liquid plus reserved volume, accounting for explicit conversion only.
  Attempt the same freeze on a partial cell and verify that its fill survives.

## 23. Minimal implementation checklist

Required for a first environment pass:

```txt
World time counter
Day phase calculation
Moon phase calculation
Outdoor sky light value
Block light source registry
Simple block light propagation
Cloud coverage value
Weather state per climate region
Rain and snow precipitation type
Rain soil moisture hook
Snow layer accumulation and melting
Fog density and visibility multiplier
Thunderstorm state
Lightning strike selection and effects
Chunk column open-sky cache
Environment save/load data
```

Recommended second pass:

```txt
Weather transitions by biome humidity
Cloud movement by wind vector
Indoor/outdoor weather audio blending
Valley fog
Cave fog near fluids
Ice freeze/thaw
Stormglass and charred log transformations
Crop growth weather modifiers
Player wet/chilled exposure hooks
Region-based weather smoothing
Client-side particle optimization
```

## Electricity and automation — Addendum M

A lit Campfire consumes no fuel and may still extinguish under existing weather rules. A boiler alone does not shelter its fire. Powered switched-on fixtures contribute to authoritative light; update affected cells when state changes. They do not grow crops, which need sunlight. Local rendering limits never alter creature light. Preserve ordinary lamps and early quests. Steam is a visual effect, not rainfall or returned freshwater.

## Weather and light in authored buildings · Addendum N

During [site validation](voxel_structure_generation_ruleset.md#7-candidate-validation), test the finished walls, doors, panes, roof, vents and floor above the fitted terrain. Test dry rooms in the closed-door state. A roof over a porch can intercept rain while leaving the porch open on three sides. That is inadequate for indoor lodging.

Use current block state for precipitation, exposure, sky and local light, sound occlusion and heat. A template classification never grants permanent shelter. Keep an outdoor Campfire exposed to the ordinary weather test even under its boiler. Preserve the continuous chimney above an indoor Fireplace through the roof to the sky. Check every involved vertical slice after rotation. Keep snow and decorative growth from obstructing protected flues, door operations, exits and stair landings.

Invalidate the affected columns, rooms and adjacent chunk lighting after relevant live edits. Keep simulation independent of rendering distance. In a rain test, open the door, remove a roof block, replace it and reload. Check the changed exposure, restored protection, chimney outlet and light across a seam. Do not regenerate the room to repair a weather or rendering defect.
