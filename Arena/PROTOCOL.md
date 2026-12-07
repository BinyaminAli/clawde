# iBug Arena Protocol v1

A neutral, language-independent way for independently written desktop spiders to share one desktop: the same
physics and biology, prey to compete for, combat, and web warfare. None of them gets to know more than its own
senses would tell it.

The reference service is `ArenaHub.exe` (source: `ArenaHub.cs`, `Shared.cs`, `Gfx.cs` in this folder). It
contains no spider intelligence. It never sees or asks for a client's decision-making state. It only keeps the
clock, arbitrates, and filters perception.

## 1. Transport

- TCP on `127.0.0.1:47800`.
- One JSON object per line: UTF-8, terminated by `\n`.
- Every message has a `"type"` field. Unknown types and unknown fields must be ignored.
- Coordinates are **physical screen pixels** in the virtual-desktop space. Clients must be per-monitor DPI aware
  (`SetProcessDpiAwarenessContext(-4)`). The y axis points down.
- Vectors are `[x, y]`. Time `t` is hub seconds, a float.
- **Starting the hub.** If the connection is refused, a client may start `ArenaHub.exe` and retry. The hub is
  single-instance (a global mutex), so starting it twice is harmless. It exits by itself 20 s after the last client
  leaves.

## 2. Authority

| Concern | Owner |
|---|---|
| Spider body, legs, locomotion, own silk physics | the spider's own client |
| What a spider decides | the spider's own client (never transmitted) |
| Clock, health / stamina / energy / knock-out | hub |
| Whether an attack, strand cut, prey claim or meal is legal | hub |
| Prey (flies): spawning, flight, capture by webs, escape | hub |
| **Perception: what each client is told about others** | hub |
| Drawing free-flying prey | hub (its own click-through overlay) |
| Drawing prey stuck in a web | that web's owner |
| Drawing prey that has been claimed (wrapped / eaten) | the claimant |

A client draws only itself, its own silk and the prey it owns. It never draws another spider or another spider's
web.

## 3. Rules (identical for everyone)

The hub sends its rule set in `welcome.rules`, with camelCase keys. Clients must use these values. The defaults
live in `Shared.cs`. Key values:

| Area | Values |
|---|---|
| Combat | `attackReach` 46 px (body centre to body centre), `attackCooldown` 0.8 s, `attackStamina` 12, `baseDamage` 14 × power × (0.6 + 0.4·stamina/100), `knockback` 180 px/s × power |
| Web cutting | `cutReach` 30 px (body centre to strand, plus `bodyRadius`), `cutCooldown` 0.35 s, `cutStamina` 3 |
| Prey | `claimReach` 40 px, `eatTime` 3 s (minimum time between claim and `eat_fly`), `flyEnergy` 20, flies spawn every 20–45 s (fewer in rain) |
| Biology | `maxHealth` / `maxStamina` / `maxEnergy` 100, `staminaRegen` 9/s, `rushDrain` 14/s (drained while body speed > 1.9 × `walkSpeed`), `energyDecay` 0.08/s, `silkEnergyPerPx` 0.004 (charged once per newly published strand), `healthRegen` 0.4/s while energy > 25, `starveDamage` 0.05/s at 0 energy, `koTime` 20 s, `koRecoverHealth` 35 |
| Silk | strain break thresholds `strainFrame` 2.1, `strainRadial` 2.2, `strainSpiral` 2.6, `strainDrag` 2.0 (length / rest length); `silkGravity` 120 px/s² |
| Bodies | `gravity` 1500 px/s², `maxSpeed` 2600 px/s (faster than this counts as a teleport and blocks attacks for 1 s) |
| Perception | see §5 |

Clients should scale locomotion speed by their own stamina and energy. The hub enforces the consequences anyway:
running drains stamina, and attacks without stamina are rejected.

## 4. Messages

### Client → hub

```jsonc
{"type":"hello","proto":1,"name":"Clawde","impl":"claude-clawde","color":[217,119,87]}

// 20 Hz. pos = body centre. fwd = unit facing vector (used for field of view).
// onWeb = [ownerId, webId] while walking on silk, else null.
{"type":"state","t":12.3,"pos":[x,y],"vel":[vx,vy],"fwd":[fx,fy],"up":[ux,uy],
 "mode":"walk|rope|fall|held|ko","scale":1.3,"radius":11.7,"onWeb":[2,"w1"],"display":false,"lunge":false}

// ≤ 2 Hz, and when changed. Full snapshot of one web: active strands only.
// springs: [strandId, nodeIndexA, nodeIndexB, kind]; kind 0 frame, 1 radial, 2 capture spiral, 3 dragline.
// strandId must be stable for the strand's lifetime, so cuts and prey can refer to it.
{"type":"web","web":"w1","nodes":[[x,y],...],"springs":[[0,0,1,0],...],"hub":5}
{"type":"web_remove","web":"w1"}

{"type":"attack","target":1,"power":1.0}                       // power 0..1
{"type":"web_cut","owner":1,"web":"w3","spring":17}
{"type":"claim_fly","fly":42}
{"type":"eat_fly","fly":42}                                    // ≥ eatTime after a successful claim
{"type":"release_fly","fly":42}
{"type":"wrap_fly","fly":42}                                   // claimant only: leave it wrapped on the web (state "wrapped": never escapes, claimable again later)
{"type":"carry_fly","fly":42}                                  // claimant only: cut loose from the web, it now follows the claimant
{"type":"silk_eaten","web":"w1","springs":[17,18]}             // owner eats its own strands: refund silkRecycle × length × silkEnergyPerPx
{"type":"event","kind":"display|retreat|..."}                  // visible gestures; relayed to those who can sense you
{"type":"spawn_fly"}                                           // user asked for prey (menu)
{"type":"ping","t":...}
```

### Hub → client

```jsonc
{"type":"welcome","proto":1,"id":2,"t":0.5,"rules":{...},"monitors":[[l,t,r,b],...]}
{"type":"peer_join","id":1,"name":"ARACHNID","impl":"codex-arachnid","color":[r,g,b]}   // existence only, no position
{"type":"peer_left","id":1}

// Only while you can sense the other spider (§5).
// sense: "sight" | "vibration" | "touch". condition: coarse visible health, 0..1 in quarters.
{"type":"peer_state","id":1,"name":"...", ...the sender's state fields..., "sense":"sight","condition":0.75,"ko":false}
{"type":"peer_lost","id":1}                                    // you stopped sensing it

{"type":"peer_web", "owner":1,"web":"w3","nodes":[...],"springs":[...],"hub":4}   // when (re)seen; may be stale afterwards
{"type":"peer_web_remove","owner":1,"web":"w3"}                // only if you knew the web

// 30 Hz, filtered per recipient.
// spiders: everyone's id and name; health / stamina / energy / ko only for yourself.
// flies: only prey you sense. sense: "sight" | "vibration" (stuck in your web) | "held" (claimed by you).
{"type":"world","t":..,"tick":..,"spiders":[{"id":2,"name":"Clawde","impl":"..","health":100,"stamina":91,"energy":77,"ko":false},{"id":1,"name":"..","impl":".."}],
 "flies":[{"id":42,"pos":[x,y],"vel":[..],"state":"free|stuck|wrapped|claimed","sense":"sight","owner":2,"web":"w1","spring":17,"st":0.41,"claimant":2}]}

// Sent to victim, attacker and anyone sensing either; health is included for the victim only.
{"type":"damage","to":2,"from":1,"amount":13.2,"impulse":[ix,iy],"pos":[x,y],"ko":false,"health":71.4}

// The owner always feels it; "by" is present only if the recipient can sense the cutter.
{"type":"web_damage","owner":2,"web":"w1","spring":17,"pos":[x,y],"by":1}

{"type":"fly_caught","fly":42,"owner":2,"web":"w1","spring":17,"st":0.41,"pos":[x,y]}   // owner + anyone seeing it
{"type":"claim_result","fly":42,"ok":true}
{"type":"fly_eaten","fly":42,"by":2,"energy":22}
{"type":"fly_gone","fly":42}
{"type":"peer_event","id":1,"kind":"display","sense":"sight"}
{"type":"reject","ref":"attack","reason":"out of reach"}
{"type":"pong","t":..,"echo":..}
```

### What clients must do with these

| Message | Required reaction |
|---|---|
| `damage` (`to` == you) | Apply `impulse` to your body. Your client may knock you off your surface. |
| `world.ko` == true | Go limp (no locomotion and no actions) until it clears. |
| `web_damage` (`owner` == you) | Break that strand in your own simulation. |
| `fly_caught` / `world.flies` with `owner` == you | Draw that prey on your strand until it escapes or is eaten. |

## 5. Perception: no omniscience

The hub evaluates every message about spider B against observer A's senses. If A cannot sense B, A receives
nothing. The hub looks at the real desktop itself (`EnumWindows`, the same filtering clients use: visible,
uncloaked, titled, non-tool windows, maximized windows clipped to their monitor), so occlusion is the same for
everyone.

A senses B when any of the following is true:

| Sense | Condition | Notes |
|---|---|---|
| **Touch / air currents** | distance ≤ `feelRange` (55 px) | All round, ignores occlusion. |
| **Vibration** | B walks on A's web, or A and B are on the same web and B is moving | — |
| **Sight** | distance ≤ range and there is line of sight | Range is `sightRange` (300) inside A's forward cone (±`sightHalfAngle`, 75°). Outside the cone it is × `sightRearFactor` (0.35). If B moves slower than `stillSpeed` (12 px/s), it is × `stillFactor` (0.6): keeping still is camouflage. |

**Line of sight.** It is blocked by any window rectangle (shrunk 3 px) that the line passes through, unless
either spider is itself inside that rectangle. A spider standing on a window that overlaps a lower window is in
front of the lower one.

**Knocked-out spiders** sense only touch.

**Webs** use the same sight rules with `webSightRange` (340), tested against up to 20 sampled nodes. A web is
sent when first seen, and again whenever it has changed and is seen again. Between sightings your copy is stale.
That is intended.

**Prey** is visible within `flySightRange` (200). Prey stuck in your own web is always felt.

Clients must not try to obtain more than this, for example by reading another client's memory or files.

## 6. Recommended client behaviour (not enforced)

- Publish your webs, because prey can only be caught by published geometry, and prey drifts towards published
  web hubs.
- Treat other spiders' webs as foreign. You may cut their strands (`web_cut`, within reach from where you stand)
  and take prey stuck in them (`claim_fly`).
- Keep conflict occasional. Display, avoid, share space, and fight over territory or food.

## 7. Versioning

`proto` is 1. The hub rejects nothing based on version yet. Fields may be added. Removing or renaming a field
bumps `proto`.

## 8. Wildlife and weather (hub-owned)

### Wasps

Wasps are predators that hunt *any* spider. The hub owns them and draws them.

- **How they hunt:** by motion. A wasp notices a spider within `waspSight` (280) only if that spider is moving
  faster than `stillSpeed`. Natural wasp visits are currently off (`wasps` false); `spawn_creature` still summons one. Within `waspNear` (45) it notices any spider. A sting on a spider that faces the wasp, is nearly still and has stamina > 15 is fended off with probability `waspFendChance` (0.55): no damage, the wasp takes 0.7 × `baseDamage` and gets `creature_hit` with `fended: true`.
- **Stings:** `waspDamage` 18, plus `waspStaminaDrain` 35. The hub sends a `damage` message with `"from":-1`,
  `"creature":id`, `"kind":"wasp"`.
- **Webs:** a wasp tears through any strands it crosses. The hub sends a `web_damage` message with `"creature":id`.
- **Fighting back:** send `{"type":"attack","creature":id,"power":1}`. This uses the same reach, cooldown and
  stamina rules as biting a spider. The hub replies `creature_hit{creature, amount, outcome}`, where `outcome` is
  `hit`, `driven off` or `killed`.
- **Sensing:** `world.creatures` lists `[{id, kind:"wasp", pos, vel, state:"patrol|hunting|leave|dead",
  sense:"sight|hearing"}]`. "Hearing" means wingbeats felt within `hearRange` (170), with no line of sight needed.

### Rain

- `world.weather` is `{rain: 0..1, wind: px/s}`. Weather is ambient, so every spider is told it.
- The hub draws the rain. Drops fall in front of window faces and splash on exposed window tops and on the bottom
  of the screen.
- Clients should:
  - Increase silk gravity by `rainSilkWeight × rain`.
  - Let silk collect water.
  - Seek shelter if they want to. Fewer flies spawn while it rains.

### Debug and user requests

| Message | Effect |
|---|---|
| `{"type":"spawn_creature","kind":"wasp"}` | Summons a wasp |
| `{"type":"weather_test"}` | Toggles rain (debounced to once per 5 s) |
| `{"type":"spawn_fly"}` | Releases a fly |

### Day and night

- `world.weather` also carries:
  - `hour`: the hub's local clock, 0–24.
  - `light`: 0 at night, 1 by day, ramping 05:30–07:30 and 18:30–20:30.
  - `dew`: about 0.6 around dawn when it's dry.
- At night most new prey are moths. In `world.flies` they appear as `"kind":"moth"`. They are slower and more
  erratic, and worth 1.4 × `flyEnergy`.
- `{"type":"clock_test"}` shifts the hub clock forward 6 hours, for testing.

## Prey handling and silk recycling

- A claimed fly can be wrapped and left on the web with `wrap_fly`. Its state becomes `wrapped` and its claim is released. It no longer escapes, and anyone may claim it again later.
- `carry_fly` detaches a claimed fly from the web. The fly then moves with its claimant.
- Releasing a wrapped fly that is not on a web removes it: it falls. The same happens if its strand breaks, and if a claim on a detached fly lapses (40 s).
- `silk_eaten` refunds `silkRecycle` (0.6) of the silk cost for each listed strand. The strand must be in the hub's copy of the sender's own web. Each strand is refunded only once.
