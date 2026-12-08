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

**Windows changing.** As soon as windows settle after a move, it re-checks what it was planning.
If a window now covers part of a planned web it hasn't laid yet, it drops that plan and picks a site
straight away, with the same ambition. The thinking overlay refreshes at the same moment.

### Phase 3: continuous development (shipped in v1.46)
Done: silk ages (fresh threads draw brighter; rest lengths creep about 2% an hour, so old webs slacken)
and the spider re-tightens a web once a fifth of it has gone slack. Grown sheets keep extending in
phased sessions. Orb weavers do what real ones do instead of bolting rings onto a finished orb: a web
that has paid its way (2+ catches, more than 1 an hour) is taken down and respun bigger, usually in the
same place (success raises the spider's aspiration; the site memory remembers the good hunting).
Since v1.48: prey seen slipping past the web (within its reach, uncaught) counts double in where it
grows; strands record what they catch, and sheet threads that have caught nothing for half an hour, in a
part of the sheet where nothing's been caught, are pruned and their silk eaten back; a sheet over 300px
gets a second retreat at a well-tied anchor on the far side, and the spider sometimes keeps watch from it.

### Phase 4: territory and migration (shipped in v1.46)
Done: relocation on poor hunting or restlessness (existing), scouting of unexplored surface, and
recycling: a scouting spider that finds an abandoned web eats its silk back. Since v1.48: a home range
centred on where it has lived (wider for a restless spider) biases site choice unless it has decided to
move away; a scouting spider with no web that finds a sound abandoned web of its own kind moves in and
mends it instead of building.

### Phase 5: learning and interaction (shipped in v1.46)
Done: catches per site kind (corner, gap, framework, span) are learned and bias future site choice
(saved with the spider). Plucks already habituate (false alarms lower the response). Since v1.48: a pluck followed
within 25s by something caught in its web is learned as a food signal: it stops habituating and comes
when you pluck (the association fades if not kept up).

### Phase 6: performance (shipped in v1.46)
Done: webs at rest sleep (no physics) until a strand is laid, broken, plucked, flexed, hit by prey,
rain or wind, the spider comes near, or an anchor's window moves. Grown sheets are saved and restored.
Since v1.48: abandoned webs get a coarser solve (4 passes, not 12); flies only test strands of webs
whose bounding box they're in; silk collides with the surfaces its web is anchored to.

## Research basis: what is documented and what is ours

Sources read (abstracts or full text): Krink & Vollrath 1998 (Proc R Soc B 265:2051, virtual web
building); Krink & Vollrath 2000 (Naturwissenschaften 87:90, webs in narrowed frames); Vollrath & Krink
2020 (J R Soc Interface, "Spider webs inspiring soft robotics", full text, which summarises their
model); Su et al. 2021 (PNAS, PMC8379916, 3D scans of a cobweb spider's web growing over days); Corver,
Wilkerson, Miller & Gordus 2021 (abstract only: stereotyped stages, leg-movement states). Not
accessible from here: the full PDFs of the two Krink & Vollrath papers, the Gordus preprint and the
Melpomene (Agelenidae) sheet-web paper.

**Documented (orb weavers):**
- The web is built from local information only: touch and vibration through the legs, plus
  proprioception and path integration back to the hub. There is no global plan.
- Construction alternates between walking along existing threads and attaching or cutting one; each
  new junction is placed relative to the one before it.
- Sequence: frame and anchors; radials; an auxiliary spiral laid inside out; a capture spiral laid
  outside in, which cuts out the auxiliary spiral as it passes.
- Capture-spiral placement uses local cues (the previous sticky turn, the auxiliary spiral, the
  radials) and one global cue (gravity). The front legs measure the spacing.
- The up-down asymmetry of real orbs comes from gravity and prey arriving more often below the hub.
- In narrowed frames spiders keep the shape and shrink the capture area. The auxiliary spiral is
  adjusted to the frame, which suggests the frame is surveyed first.

**Documented (cobweb and sheet spiders, Su et al. and the work they cite):**
- Exploration, then anchoring the retreat, then scaffolding, then the sheet or tangle.
- The foundation goes in early (within about two days). Later nights add short reinforcing fibres.
- Most junctions join three threads.

**What Clawde now does with it:**
- Orb capture spiral (WebDesign.cs). Each attachment is placed one step in from the previous turn on
  that radial. The step is set by the auxiliary-spiral mesh where the spider stands, so it gets
  shorter where the aux turns close up near the hub. A radial is finished when the next step would
  enter the hub's free zone, and the spiral turns back there, so turn-backs and lopsidedness emerge
  from an off-centre hub instead of being drawn.
- Orb auxiliary spiral: geometric, laid inside out, with the same number of turns fitted along every
  radial, so it squeezes in narrow frames (the 2000 result).
- House spider: retreat first, then a structural scaffold of tensioned bridges and supports, then
  sheet filling, ring by ring outwards over many sessions (Phase 2). This matches the documented
  order; the house spider's ring cycle itself is our design.

**Our approximations, not documented:**
- The exact spacing function: 0.75 to 1.25 times a leg-length step, depending on the aux mesh.
- The egg-shaped outline the first capture turn follows.
- The number of aux turns.
- Gravity acts only through the raised hub, not through spacing.
- Rebuild thresholds (catch rate, age, silk).
- The house spider's ring radius and phase quotas.
- Physics: strands are position-based springs with pretension, not measured silk mechanics.

Still possible with the full papers: Krink & Vollrath's exact condition-action rules (their "Theseus"
interpreter), and the leg-movement statistics from Gordus's lab.

## Audit and review (v1.46)

**Works well:**
- Sheets: tensioned, foundation-first, phased, saved across restarts.
- Replanning when a window lands on the planned site (1 to 2 s).
- Scouting toward unexplored surface.
- Ants stick in webs.
- The orb spiral fills its frame.
- The status card fades when not in use.

**Bugs found and fixed in this pass:**
- The "is a window over this spot" check ignored z-order, so anchors on an edge in front of a larger
  window counted as hidden. Grown sheets silently stopped growing.
- Routing to a fresh, untied anchor failed.
- A run of failed growth sessions ratcheted the growth radius outwards.

**Weak spots:**
- No profiling under many webs.
- Physics is per-web with no spatial grid.
- Orb rebuild-bigger depends on catches, so in a quiet setup an orb can sit at one size for a long
  time. That matches biology (sated spiders build small), but it can look static.
- The capture rule is local in its spacing but still computed at design time. The spider then walks
  it in order; it does not re-measure strand by strand if the web is disturbed mid-spiral.
- Not yet tested over long runs: aging visuals, recycling, kind learning.

## Behaviour review (v1.48)

Every way the spider can sit doing nothing was reviewed:
- **Rain.** An orb weaver used to tuck in for up to 4 minutes and re-shelter every 20 seconds, so a
  long rain meant a long freeze. Now:
  - Light rain doesn't move an orb weaver with a working web.
  - In heavy rain it shelters 40 to 80 seconds and goes back out.
  - Anything caught in its web ends the wait.
  - A house spider never leaves its web for rain: the funnel is its shelter, and it carries on working
    from it.
- **All waiting** (shelter, rest, huddling, bracing in wind, daytime naps) now runs through one
  routine. It grooms, shifts its feet and looks around, and anything caught in its web ends the wait.
- **Wind and cold** used to mean up to six 15 to 30 second freezes in a row. Now it waits briefly,
  then scouts in the lulls.
- **"Lost":** a startle or a drag more than 420px from its web used to abandon the web. It only does
  now if it can't find a route back.
- **Brief damage:** a grown sheet is no longer abandoned when its retreat briefly has only two
  threads.

Left as they are, because each one is short, reacts to what's happening and has an exit:
- freezing at the start of typing (it gets used to it);
- freezing for a wasp;
- standing still for a courting male;
- moulting.

## Test environments (each phase)
Single empty monitor; two adjacent monitors; narrow vertical gap; long horizontal gap; scattered
windows; frequently moving windows; large stable regions; existing damaged and abandoned webs.
Long runs at simulated speed, with two spiders of different personality in the same layout.
