# Clawde

A wireframe orb-weaver spider that lives on your Windows desktop. It walks along screen edges and window frames, spins physics-based webs in corners and gaps (never in empty space), and catches and eats the flies and moths that blunder into them. You can tear its webs by dragging through them or by moving windows. It repairs them, and it moves on when a spot stops paying off.

## Install (Windows 10/11)

**Easiest:** download `Clawde-win.zip` from the [latest release](https://github.com/BinyaminAli/clawde/releases/latest), unzip it anywhere and run `Clawde\Clawde.exe` (keep the `Arena` folder next to it). Windows SmartScreen may warn because the exe is unsigned: click *More info → Run anyway*.

**Mac (Apple Silicon):** download `Clawde-mac.zip` from the same release, unzip, then right-click `Clawde.app` and choose *Open* (it is unsigned). The spider lives in the menu bar (🕷). To let it see your windows, allow Clawde under System Settings → Privacy & Security → Screen Recording if asked. The Mac build is new: tell us what breaks.

**Or** let PowerShell build and install it (adds a Start menu entry and the updater):

Open PowerShell and run:

```powershell
irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1 | iex
```

The installer:
- downloads the source;
- compiles it with the C# compiler built into Windows (.NET Framework 4, nothing extra to install);
- installs it to `%LOCALAPPDATA%\Clawde`;
- adds **Clawde** to the Start menu, then starts it.

To also start it whenever you sign in:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1))) -Startup
```

## Update

Right-click the spider and choose **Check for updates**, or run `%LOCALAPPDATA%\Clawde\update.ps1`. Updating keeps the spider's memory.

## Using it

- **Right-click the spider** for the menu: release a fly, change the weather, skip the clock ahead, spider size, simulation speed, quit.
- **Drag the spider** to pick it up. **Drag through silk** to break strands.
- **Move the mouse fast at it** and it reacts like it would to a predator: it shakes its web, drops on a safety line, freezes or runs. It gets used to it if you keep doing it.

## What it does

- **Webs:**
  - frame, radials and a sticky capture spiral, with Verlet-physics silk that sags in rain and beads with dew;
  - loose threads are gathered up and broken strands re-spun;
  - an old or wrecked web is eaten and rebuilt.
- **Hunting:**
  - feels a catch through the web, turns, rushes, bites and wraps;
  - carries prey to the hub to feed, then drops the husk;
  - when full, it stores wrapped prey for later.
- **Ecology:**
  - day/night from your clock: rests in a retreat by day, moths at night;
  - rain storms send it to shelter under windows;
  - it drinks dew in the morning.
- **Choosing a site:** hungry spiders build bigger webs, and it prefers places where it has seen prey. It gives up on unproductive sites and wanders off to explore new ones.

## Layout

- `Clawde/`: the spider client (rendering, physics, behaviour).
- `Arena/`: the hub process that owns the clock, weather, prey and perception. Clawde starts it automatically. Message protocol: `Arena/PROTOCOL.md`.

Build by hand with `powershell -File Clawde\build.ps1`.
