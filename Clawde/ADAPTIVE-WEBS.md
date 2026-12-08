# Adaptive web architecture: plan

Goal: Clawde should be a spider that *discovers how and where* to build, not a generator that places a
web. This file records what limits that today, and the order the work is being done in. Each phase ships
on its own, keeps the existing strand-by-strand building and physics, and is tested before the next.

## What limits it today (audit, v1.40)

| Area | Today | Problem |
|---|---|---|
| Site search (`FindSite`) | Every visible window edge on every monitor is a candidate. A distance cut (550 px, house 2200) stands in for perception | Omniscient. No exploring before choosing |
| Site shapes | Three templates: corner triangle, ceiling-floor gap, wall-wall gap | No spans between unrelated windows, window-to-screen-edge spans that aren't directly opposite, irregular spaces |
| Size | Corner legs `R(120,240)` × a small energy factor; gaps 70-240 px, height ≤150 | Webs are always small, whatever the space, the spider or its history |
| Orb design | Radials clamped 12-34, mesh 6.5-10 px; the capture spiral fills the frame | Large frames would only make scaled-up small webs; no "capture area inside a big support framework" |
| Funnel design | A fixed tube + rim + radials template in a corner | Not a sheet that grows into the space it finds |
| After building | The web is finished; only repairs and rebuilds follow | No expansion, reinforcement, extra anchors or extra retreats |
| Silk | Unlimited | No trade-offs between building, repairing, expanding and saving |
| Learning | `Places` (160 px cells: catch, danger, wet, visit) feeds site scores | Nothing learns which windows are stable anchors, which strategies worked, or which spot was abandoned and why |
| Diagnostics | Debug log only | You can't see why a site was chosen |
| Physics | Every active strand of every web is simulated every step | Large webs and old abandoned webs will cost CPU |

## Scale (acceptance criteria for every phase)

Scale is not a set of size classes; it emerges from personality, life history (webs that caught well raise a
spider's aspiration, failures lower it), silk, energy and a wide, heavy-tailed spread per decision. Over time the
desktop should show the whole range, without debug commands or rigged layouts:

- small opportunistic webs, 100-200 px;
- established hunting webs, 300-600 px;
- large territorial webs, 800-1,500 px;
- now and then an exceptional project of 2,000-4,000 px or more, across windows and monitors.

Total structural span and active capture area are separate. A big project can start with very long
support lines between distant surfaces, then grow its capture area over many silk refills: hours or days
of building, broken up by hunting, resting and recovering silk. Funnel-sheets spread through connected
space (a gap, along the taskbar, into the next gap) and take whatever shape their history gives them.
Not every spider builds big; some should surprise us.

## Phases

### Phase 1: perception, ambition, silk, diagnostics (shipped in v1.41)
- **Surface memory** (`Survey.cs`). The spider remembers only the stretches of window and screen edges it has
  actually been near (a perception radius that varies by species). Each window's stability is learned:
  how often it moves or vanishes, per window class, and the classes are kept between runs.
- **Exploring first.** A spider without a web surveys before choosing. Personality sets how long: a
  cautious one settles for the first decent site; a curious, bold one keeps looking for something better.
- **General spans.** Besides corners, any two remembered surfaces that face each other across open
  space make a candidate: two unrelated windows, a window and a screen edge, or spaces across adjacent
  monitors. No fixed size templates.
- **Ambition.** One number decides how big a web this spider wants now. It combines silk, energy, age,
  personality, recent hunting, how stable the anchors are and nearby competition, and it scales the
  frame size. Large frames keep a capture area sized to the spider, slung inside long support lines,
  rather than a scaled-up small web.
- **Silk economy.** A finite reserve. Laying a strand costs silk by length and type. Eating old silk gives
  most of it back. Feeding and time refill it. Building pauses when it runs out ("out of silk, resting")
  and resumes later, and ambition takes the reserve into account.
- **Diagnostics overlay** (tray menu: "Show what it knows"). Remembered surfaces, candidate sites coloured
  by score, the chosen site and the reason it won. Silk is shown on the status card.

### Phase 2: progressive sheet building (house / funnel spiders) (shipped in v1.45)
The funnel template is gone. The house spider picks a retreat corner by the room around it to grow
into (not by whether a web of a given size fits), spins the tube, and then grows the sheet by local
decisions (Grow.cs), foundation first, ring by ring out from the retreat:
1. **Frame:** bridge lines strung between two surfaces it knows (any surfaces within its present
   reach, not just the corner's two walls), and support lines from the web out to surfaces.
2. **Tie-in:** braces from the retreat into the frame, and from any slack knot to a firm one.
3. **Weave:** zig-zag threads between two frame lines that meet at an angle, knot i on one to knot
   n-i on the other. The straight threads cross to trace a curve, as in string art.
4. **Knit:** short fills, but only between knots that are actually held taut.

Then it reaches further out and repeats. Within each stage it takes the nearest job worth doing.
Every thread is laid pre-tensioned (bridges hardest). Slack is taken up as it goes, and on
inspection rounds it plucks loose threads and reels them in. That stops short of knots already
under strain, so it can't ratchet the web tight until it snaps. A grown sheet is never replaced
wholesale. It is mended, tightened and added to for as long as the spider lives there.

**Where the droop came from.** Measured, not guessed (the debug `SAG:` log line): 40 of 66 springs
were *slack* (rest length 30% longer than the thread), not over-stretched. So the solver was keeping
up. The template laid the tube at natural length while the ties around it were pulled 3–6% tighter,
which slackened the tube, and the sheet hung off a few taut lines. Nothing ever took up slack.

**Windows are solid.** A window dragged into a web shoves the silk out ahead of its edge (a few px a
step). Threads strain and the overstretched ones snap. Once the window stops, the spider looks the
web over, takes up the slack and restarts its build cycle. Maximised and full-screen windows don't
push; the web is just behind them.

### Phase 3: continuous development
A finished web keeps changing. It extends toward regions where prey keeps passing uncaught, adds
support lines to new or moved windows, reinforces strands that keep breaking, removes strands that
never catch anything, and adds second retreats. Each change says why on the diagnostics overlay.

### Phase 4: territory and migration
A home range around the web. It explores beyond it and relocates on poor hunting, competition,
repeated disturbance or a better discovered site, not only when the web is destroyed. Abandoned webs
stay, weather and decay. Others investigate, recycle or incorporate them.

### Phase 5: learning and interaction
Per-spider learned weights (utility AI with experience-adjusted weights, not random noise): site
features → outcomes (catch, damage, abandonment). Plucking strands and vibration patterns, with
associations learned between your pattern and food. Harmless repeated interactions lower fear;
disturbed spots are remembered.

### Phase 6: performance
Webs at rest sleep: no physics until something touches them. Abandoned webs drop to a coarse
simulation. Spatial grid for strand queries. Budgeted so it can run all day.

## Test environments (each phase)
Single empty monitor; two adjacent monitors; narrow vertical gap; long horizontal gap; scattered
windows; frequently moving windows; large stable regions; existing damaged and abandoned webs.
Long runs at simulated speed, with two spiders of different personality in the same layout.
