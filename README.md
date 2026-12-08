# Clawde

A wireframe orb-weaver spider that lives on your Windows desktop. It walks along screen edges and window frames, spins physics-based webs in corners and gaps (never in empty space), and catches and eats the flies and moths that blunder into them. You can tear its webs by dragging through them or by moving windows. It repairs them, and it moves on when a spot stops paying off.

## Install (Windows 10/11)

**Easiest:** download `Clawde-win.zip` from the [latest release](https://github.com/BinyaminAli/clawde/releases/latest), unzip it anywhere and run `Clawde\Clawde.exe` (keep the `Arena` folder next to it). Windows SmartScreen may warn because the exe is unsigned: click *More info → Run anyway*.

**Mac:** not available for now. The Mac port's source is still in `Mac/` but isn't built or released.

**Or** let PowerShell build and install it (adds a Start menu entry and the updater):

Open PowerShell and run:

```powershell
irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1 | iex
```

The installer:
- downloads the ready-made app from the latest GitHub release (nothing is compiled on your PC);
- installs it to `%LOCALAPPDATA%\Clawde`;
- adds **Clawde** to the Start menu, then starts it.

To also start it whenever you sign in:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1))) -Startup
```

## Update

Clawde updates itself. Each time it starts, the splash screen checks GitHub for a newer release. If there is one, it downloads and installs it into the install folder (so the update sticks), then restarts. No console window appears, and if you're offline it just starts as it is. You can still right-click → **Check for updates**, or run `%LOCALAPPDATA%\Clawde\update.ps1`. Updating keeps the spider's memory.

**Saves:** a house spider's grown sheet is saved and restored when it restarts. The spider's life (growth, trust, eggs, children, journal, rival memories) is saved beside the app and carries on between runs and updates. To begin again from a tiny spiderling, right-click it and choose **Start over as** and pick a species. This can't be undone.

## Using it

- **Right-click the spider** for the menu: release a fly, change the weather, skip the clock ahead, web style, the **journal**, the **family**, a **photo of the web**, spider size, simulation speed, start over, quit.
- **Hover over the spider** for its card: what it's doing (with a progress bar), food, growth, eggs, how fresh its web is, and how much it trusts you. Away from the cursor the spider only shows its thoughts, so you can watch it build without a bar over its body.
- **Status card:** a small pixel card at the top right of the main screen, drawn on the desktop like the spider: what it's doing and how far along, mood, and gauges for health, stamina, food, silk, web, growth and trust. Any window covers it, so it only shows on a clear desktop, and it fades away when the pointer isn't near it (move the pointer to the top right to bring it back). Click the little four-eyed icon on the card to see through the spider's eyes: what it knows of the desktop and the lines it's thinking of adding to its web. Right-click the card for the spider's commands and the simulation settings.
- **House spider sheets:** the house spider builds its web foundation-first and ring by ring out from its retreat: bridge lines between surfaces, braces, a string-art weave between the frame lines, then knitting. It keeps adding to the same sheet for as long as it lives there. Drop a window over the spot it was about to build on and it changes its plan straight away. Ants walking where a web comes down to their ledge can get stuck in it, and the spider treats them like any other catch.
- **Drag the spider** to pick it up. **Drag through silk** to break strands.
- **Move the mouse fast at it** and it reacts like it would to a predator: it shakes its web, drops on a safety line, freezes or runs. It gets used to it if you keep doing it.

## What it does

- **Choosing where to build** (see `Clawde/ADAPTIVE-WEBS.md` for the plan this is part of):
  - it only knows the window and screen edges it has actually been near, and explores before it builds. A cautious or hungry spider settles quickly; a bold, restless one looks around longer and so finds more;
  - sites are corners, gaps between facing surfaces of any two windows (or a window and the screen edge), and spans between surfaces that don't meet. They're sized by its **ambition** (personality, silk, energy, age, competition), not a fixed template. Now and then a bold spider sets out to build something big;
  - it learns which kinds of window move or close a lot and avoids anchoring to them; this is remembered between runs;
  - **silk** is limited: strands cost silk by length (sticky spiral more), eating old silk gives most of it back, and meals and rest refill it. If it runs out mid-build it rests and then carries on;
  - tray menu → **Show what it knows** draws the edges it remembers, the candidate sites (brighter = better), each window's learned stability, and why it picked its site.

- **Webs:**
  - **Advanced** (default): a realistic orb with the hub set high, a dense hub mesh, a temporary scaffold spiral it eats as it lays the sticky one, and a sticky spiral placed by local rules taken from web-building research. Each attachment is a step in from the last turn, sized by the scaffold spiral where the spider stands, and it turns back short of the hub. An orb that's been catching well is taken down and respun bigger. **Legacy** keeps the original design (right-click → Web style);
  - Verlet-physics silk that sags in rain and beads with dew;
  - broken strands are re-laid in order: frame, then spokes, then spiral, and then it hauls in the slack until the web is taut again;
  - silk ages: the glue dries and gathers dust, so an old web catches less and looks greyer. It eats and rebuilds tired webs at dusk.
- **Hunting:**
  - feels a catch through the web, turns, rushes, bites and wraps;
  - carries prey to the hub to feed, then drops the husk;
  - when full, it stores wrapped prey for later;
  - prey varies: flies, quick gnats (a snack), and moths (a big meal, mostly at night);
  - stalks flies that land on window edges and the taskbar.
- **Species:**
  - **orb weaver** (Clawde): wheel-shaped orb webs;
  - **house spider**: big and brown, with long hairy legs splayed wide and a low-slung body. It moves in fast dashes and dead stops. It spins a dense sheet web with a funnel retreat at one side, bolts back into the funnel when startled, and prowls at night;
  - **daddy long-legs**: a tiny pale body on very long, thin legs, with a big, loose tangle web. When threatened it whirls on its web until it's a blur;
  - **jumping spider**: no web. Big front eyes; it watches your pointer, turning its whole body round to keep it in front of it and rearing up when it passes overhead (spiders have no neck). It moves in quick darts and freezes, stalks resting flies and leaps onto flying ones. It also leaps between window tops: it bobs its head to judge the gap, and only jumps if the arc will land. To court, a male stops in front of the female and dances, side-stepping with his front legs waving. She either lets him in or pounces.

  **Adopt a spider** (right-click) brings a spider of any species to share the desktop. Adopted spiders are housemates, not family: they aren't related to anyone, so they compete like strangers, and a spider-eater may hunt the others. Tick **Housemates get along** to stop all fighting and hunting between your spiders. **Quit** on the main spider also closes the arena hub.
- **Web variety:** no two orb webs are the same. Hub height, spoke count and mesh vary, tidy spiders spin finer meshes, young spiders spin small fine webs, and some webs have an open sector.
- **Personality:** each spider is born bold or shy, restless or a homebody, tidy or scruffy, sociable or a loner. It changes how close you can get, how often it goes out, how soon it mends or rebuilds, and how often it visits family. Children inherit their mother's temperament, give or take.
- **Family:** one spiderling from each egg sac stays and grows up nearby. When one stays you get a notification: click it to name the spiderling, or rename it later from **Family...**, which also lists each relative's stage, personality, meals and webs. Relatives visit each other's webs and say hello.
- **Photos:** **Save a photo of the web** writes a large PNG of the current web, with the spider on it, to `Pictures\Clawde`.
- **Journal:** a diary of each day (meals, webs, repairs, moults, eggs) and the milestones of its life.
- **Ecology:**
  - day/night from your clock: rests in a retreat by day, moths at night;
  - rain storms send it to shelter under windows;
  - dew beads the web at dawn: drops glint in the low sun, heavy ones drip off, and it drinks them;
  - after a shower it bounces the web to shake the rain off, and at night its eyes catch the light;
  - weather moods: cold makes it sluggish and keeps it tucked in at home, and a strong wind stops it spinning or dangling and has it clinging to its hub. Warm evenings bring the moths out, and it waits keenly at the hub;
- **Moulting:** the cast skin drops away as a little ragdoll. It falls, tumbles in the wind, lands on a window top or the taskbar, rides along (wobbling) when that window moves, and you can pick it up and fling it. After half an hour or so it crumbles into dust that drifts off on the air.
- **Eggs:** the mother guards a new sac for a while and warns off anything that comes near it, including your pointer, and she rushes back if something pokes at it. Spiderlings that stay in the family often float off on a silk thread to settle somewhere of their own.
- **Choosing a site:** hungry spiders build bigger webs, and it prefers places where it has seen prey. It gives up on unproductive sites and wanders off to explore new ones.
- **Drives:** what it does comes from what it wants right now: hunger, fear, discomfort (cold, wet, wind), curiosity and tiredness, each built from what is actually happening to it. The hover card shows the strongest. A hungry spider forages and raids more, a frightened one backs down from fights, a curious one roams, and a tired one rests. Jumpers sleep at night and house spiders by day.
- **Place memory:** it remembers, across restarts, where on your desktop it caught prey, got hurt or frightened, and got rained on, and how often it has been there. Web sites and strolls lean towards good, safe, dry places and its home ground, or towards the unknown when it is curious. The memory fades over a few days, so a changed desktop is relearned.
- **Territory:** with **Housemates get along** on, a housemate wandering up to the edge of a web gets warned off: the owner raises its front legs and plucks its web hard, and the visitor backs away.
- **Your windows:** drag a window right next to its web and it rushes to the hub and clings on, a bit less each time as it learns moving windows are harmless.
- **Ants:** a colony moves in under the taskbar and builds an anthill on top of it, a little dome of dirt that stays and grows as they bring food home. On warm dry days foragers come out, and now and then a lone scout. They wander in stop-start bursts, touch antennae when they meet, turn back at ledge ends, scatter from a spider, and carry husks home. Find food and a recruit trail marches out for it. A spider that comes too close to the hill gets swarmed and bitten until it backs off. At night and in the rain they all go in. They are physical: one that goes over an edge tumbles and lands on whatever is below, and a flick of the pointer knocks them off.
- **House spider's funnel web:** it looks for somewhere low and dark, under a window or in a low corner, never up in the light. There it builds a proper funnel web from solid points: a woven tube out of the corner tied to both surfaces (it lives in the middle of it), a rim line across the open edge, radials fanning out from the funnel mouth, and dense cross-threads woven ring by ring. Nothing is left with a free end, and it tears like real silk.
- **Jumping spiders are friendly:** only the house spider is scared of the pointer. A jumper finds it fascinating. It turns to keep it in its big eyes, cocks its head when it stops, edges closer, and if it holds still within reach it crouches, wiggles its bum, and jumps at it. It is the most observant of the four, noticing everything that moves.
- **Courtship:** a visiting male drums on the edge of her web, his front legs on a thread, plucking it in quick bursts that shiver through to the hub, and now and then waving his legs. He inches closer between bursts. A willing female plucks back from the hub; an unwilling one goes very still, then rushes him.
- **Glances:** when idle, the spider notices things moving nearby, like a passing ant, a falling husk, a visitor or the pointer drifting past, and lifts its forelegs toward them for a moment. Jumpers and house spiders turn to look.
- **Splash:** the launch card shows your spider's own species. An orb weaver spins its orb, a house spider spreads a sheet from its funnel, a daddy long-legs hangs in a tangle and whirls, and a jumper hops along a ledge on its safety line.
- **Seasons:** the real date sets the season. Winter is colder (more huddling, fewer flies) and summer warmer.
- **Body:** the body bobs as each set of legs swings through, the abdomen swings out on turns, and it turns round through depth instead of flipping. The web gives under its weight, so the hub dips when it settles and bounces as it walks.
- **Building:** if the web is torn apart while it is building, it notices, eats the wreck and starts a fresh web, instead of finishing a broken one. Lighter damage is mended on the spot.
- **Photo album:** each time it builds its best web yet, a photo goes into Pictures\Clawde\Best webs. **Photo album...** in the menu opens the folder. The journal also shows totals for its life so far.
- **Sounds** (off by default, in the menu): a fly's buzz when one hits the web, a soft tick when you pluck a strand, and a chime for milestones.

## Layout

- `Clawde/`: the spider client (rendering, physics, behaviour).
- `Arena/`: the hub process that owns the clock, weather, prey and perception. Clawde starts it automatically. Message protocol: `Arena/PROTOCOL.md`.

Build by hand with `powershell -File Clawde\build.ps1`.
