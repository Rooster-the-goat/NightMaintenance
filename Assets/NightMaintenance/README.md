# Night Maintenance – Unity (co-op, 1–4 guards)

A co-op night shift in the pizzeria. Survive 12 AM to 6 AM and finish the night's checklist. If every guard is knocked out at once, the night is over.

## Open it

1. In Unity Hub: **Add › Add project from disk** and pick this folder. Open it with Unity **6000.0.74f1** (any Unity 6 works).
2. If Package Manager says a package version can't be found, accept the version it offers.
3. **Edit › Project Settings › Player › Active Input Handling** → **Input System Package (New)** or **Both**.
4. When the scripts compile, the scene builds itself (or use **Night Maintenance › Rebuild Scene**). Press **Play**.
5. For join codes: **Edit › Project Settings › Services**, sign in, **Create project ID**. Direct IP and Solo work without it.

## Your models, names and sounds

**Night Maintenance › Cast and Props** selects `Assets/NightMaintenance/NMCast.asset`. Rebuild Scene never touches it.

- **Characters:** one slot per animatronic id (`mopsy`, `thump`, `crank`, `drip`, `rattle`, `honk`, `hum`). Fill in the **Display Name**, drag in your **Model** prefab, and set its offset, rotation and scale. If the model has an Animator, the game sets `Speed` (float), `Chase` and `Attack` (bools). Add a looping **Tell** and **Footsteps** clip if you want them.
- **Junkers:** a name, one prefab per colour variant, and a tell.
- **Building sounds:** generator hum and sputter, camera flash, blind, doors, bang.
- **Props:** any prefab with a world position, rotation and scale. They're placed when the game starts.

Empty slots show a coloured stand-in or stay silent.

## What's new in this port

**Animatronics use the NavMesh.** The builder bakes it from the building's colliders and saves it to `Generated/NavMesh.asset`. The office floor is Not Walkable, so they stop in the doorways or at the window. They are still run only by the host. Clients mirror them.

**Planned change 1 – Mopsy uses both doors.** Each time Mopsy heads for the office he picks the west or east door at random. Only one animatronic fits in a doorway or at the window, so if his pick is taken he tries the other side.

**Planned change 2 – the window is behind the desk.** A service nook off the east hall leads to a back alcove behind the office. Honk goes there instead of a door.
- The blind drains power while it's down, and fails open at zero power like the doors.
- Close it from the chair with **W**, or stand at the window and press **E**.
- In the chair, **T** swivels you round to face the window. Door tells are muffled while you're turned round.
- A new **SERVICE NOOK** camera shows the way in.

**Planned change 3 – generator junkers (nights 5 and 6).** They gather in the restrooms, walk through Parts & Service and the corridor, and settle at the generator. While one is there, all power drain is doubled (×2 at most). There are two ways to drive them off:
- **X** on any camera that shows one. It costs 1.5% power and has a 5 s cooldown.
- A guard on foot holds a flashlight on one for 1.5 s.

The HUD flashes **GENERATOR ×2 DRAIN** while drain is doubled, and the generator hum sputters.

**Minigame stations (both shifts).** Every job now ends at a station with a minigame: pizza, wiring, mop, scrub, trash sorting, dish busing, dish washing and arcade repair. Walk up and press **E** to play.

**Bigger building.** Every room except the office is 1.5× bigger (`MAP_SCALE` in `NMLevel.cs`). The office keeps its exact size. Counters, shelves, tables and the stage stretch with their rooms, while lockers, arcade cabinets and props keep their size. After changing `MAP_SCALE`, run **Night Maintenance > Rebuild Scene** so the walls and NavMesh are rebuilt. Extra furniture and wall art fill the bigger rooms (`DECOR_SRC` and `WALL_ART`). Any piece that would end up within 1 m of a task spot, doorway, hiding place or other furniture is left out automatically, so furniture never blocks a task. Parts & Service, the generator room and the back alley are cluttered with storage that fits the room (`CLUTTER_ROOMS` in `NMLevel.cs`): shelving, spare-part bins, costume rails and spare heads in Parts & Service; fuel drums, cable spools, a tool chest and pipes in the generator room; pallets, wheelie bins, cardboard and stacked chairs in the alley; a deck oven, shelves of plates and pizza boxes, a bin of cans, flour sacks and a mop bucket in the kitchen. The kitchen also has red and black quarry tiles, a pot rack over the prep island (hung high, clear of the pizza station's view), a range hood, a ticket rail and a dim, flickering light. The halls and back corridor get a two-tone wainscot with a red stripe, kids' drawings taped up in clusters, wall lamps and a pipe run by the ceiling, plus a few slim pieces spaced along the walls (benches, drinking fountains, a vending machine, a janitor's cart, a coat stand, a cardboard mascot cut-out). The walkway stays wide. The office has desk clutter (keyboard, papers, a phone, a desk fan, a soda can, a little plush of our mascot), a corkboard of notes, a clock, a calendar and kids' drawings on the wall behind the monitors, posters, a fuse box, a staff jacket on a hook, a ceiling lamp and fan, a filing cabinet and a water cooler. The chair, doors, window and spawn spots stay clear. It all lines the walls, so the middle of each room stays open, and it keeps 0.95 m from the room's other furniture so animatronics can get past.

**Task tools (nights only).** Each task has one animatronic that hunts guards doing it, and the others leave you alone while you work. About 20–30 seconds after you start (sooner if you make a mistake), that hunter walks up on you. It never runs at you. Press **F** to look up from the task (it keeps your progress), aim, left-click to use that task's tool, and press **F** again to get back to work. If the hunter isn't out that night, the task is safe.

| Task | Hunter | Tool |
|---|---|---|
| Wiring (repair bench) | Thump | Shock prod: let it get close, then zap it |
| Arcade repair | Honk | Flashlight burst: aim at its face |
| Pizza | Rattle | Fire extinguisher: short-range foam blast |
| Mopping | Drip | Wet floor sign: put up to 2 on the floor, and it slips when it runs over one |
| Busing / washing | Crank | Plate: throw it far away, and it drops the hunt and runs straight to the smash |
| Scrubbing grime | Hum | Lantern: hold the light on it to freeze it, and it gives up after 2 seconds |
| Sorting recycling | Mopsy | Alley floodlight: a wide, long stun with a long cooldown |

Tools have cooldowns, not charges (set `TOOL_CHARGES` in `NMTaskTools.cs` to limit them). **Co-op:** a teammate who isn't at a task can shine their flashlight on a hunter to stop it for a moment. That only works once per hunt, and the hunter turns on whoever flashed it. Drop your own tool models into the NMCast asset under *Task tools*.
- Only one guard can use a station at a time. Others see "In use by …".
- **ESC** or **right-click** quick-exits. Your progress on that station is kept until you come back.
- **At night**, finishing ticks the job off the checklist. Each mistake is a noise that carries 9 m and pulls animatronics in. You are out in the open while you play, so the screen edges pulse red when one is within 9 m.
- **Body cams.** On the guard-chair cameras, the last cameras in the list show each other guard's view. If they're at a station, you see its live progress.

**Day Shift.** After each night you survive, the team runs the pizzeria from 9 AM to 5 PM (4 minutes). Tickets pop up around the building. Finishing one pays the shared team wallet in money, prize tickets and stars. A ticket left too long walks out and costs 0.2 stars. The wallet is saved with PlayerPrefs on every player's computer. At closing time the host starts the next night.

### The new floor plan
The building follows your plan now (run **Night Maintenance > Rebuild Scene** after updating):
- **Top row:** Men's and Women's rooms (side by side, each with three stalls), Main Stage and Parts & Service. The Main Stage opens straight onto the Dining Area through a wide opening. The **North Hall** runs either side of it (west to the restrooms and encore stage, east to the kitchen hall, manager's office and Parts & Service).
- Every doorway has a name sign on both sides, showing the room it leads to. The map shows every room's name.
- The North Hall runs on through the Dining Area's north end, through an archway at each end.
- **Middle row:** Encore Stage over the Sound Booth, the Dining Area (party pit at its north end), the Kitchen over the Freezer, and the Manager's Office over the VIP Lounge. The **Stage Hall** and **Kitchen Hall** run between them.
- **Bottom row:** Record Arcade, Party Room, Ticket Booth / Main Entrance, the office, and the Generator Room over the Maintenance Hatch. The Back Alley is beside them. The **Arcade Hall** and **Party Hall** connect to the **Main Hall**.
- The office, its doors, the window behind the desk, the service nook and the back alcove are unchanged.
- Old rooms were moved whole (`MOVED` in NMLevel.cs), so their furniture, task spots, hiding places and animatronic homes came with them.
- New tasks:
  - Sound booth: patch the soundboard (wiring, hunted by Thump).
  - Party pit: an open carpeted area in front of the stage with two more party tables (busing) and spills (mop, Drip). Four more cafe tables sit around it.
  - Freezer: stock sorting (sorting, Mopsy).
  - VIP lounge: four more busing tables (Crank).
  - Party room: sticky tables (scrub, Hum).
  - Arcade: two more cabinets.
- The manager's office has a hiding locker, and there's a gap behind the sound booth's speaker stack.
- Your NMCast props were placed for the old building. The first Rebuild Scene moves each one with the room it was in, once, and logs each move in the Console.
- The shop computer stands on the ticket counter (`shopAt` / `shopScreen`). It isn't wired up yet.

### Cameras
- **CCTV look:** grain, scanlines, a dark edge, a green-grey tint and a timestamp. A burst of static plays when you switch cameras.
- **Panning:** the fixed cameras slowly pan ±22° over about 32 s (`CAM_PAN_DEG` and `CAM_PAN_PERIOD` in NMPlayer.cs). Scroll to zoom in, down to `CAM_FOV_MIN`. Each camera starts zoomed out.
- **Click map:** a map in the bottom right shows every camera as a numbered tag. Cameras are numbered like reading the map: top row first, west to east. Click one to jump to it. Body cams are listed under the map. The mouse is free while the cameras are up.
- There are no cameras in the restrooms.

### The office TV
- The monitor in front of the guard chair shows one camera live, at about 10 frames a second. Everyone in the office sees the same picture.
- A map of the building lies on the desk with a small button for each camera. Anyone in the office can aim at a button and click to put that camera on the TV.
- From the chair, aim at the TV and click, or press **C**, to watch it full screen with the click map, zoom and panning. Switching cameras there switches the TV too. **C** takes you back to the desk.
- The code is in `NMTv.cs`. The TV's camera is synced to everyone through the host.

### Your guards, the shop and the time clock
- **The guard model** comes from your Security Guard Studio: `Models/Guard/guard_male.glb` and `guard_female.glb`, with every part inside. Unity imports them with the glTFast package (added to `Packages/manifest.json`). Rebuild Scene fills in the Guards slots of Cast and Props. Each player's guard shows only what they wear, and is posed in code (idle, walk, run, crouch, sitting in the chair, torch raised): `NMGuard.cs`.
- **The wardrobe** (top right of the main menu and the lobby, or the shop computer). Gender, hair, skin and eyes are free. Headwear, uniform pieces, gear and clothing colours cost your own tickets, and you can only buy them at the shop computer. Your look, tickets and wardrobe are saved on your computer.
- **Tickets are yours.** Whoever finishes a Day Shift ticket earns its tickets. Money stays the team's.
- **The shop computer** on the ticket counter, during the day:
  - Upgrades are permanent and paid with the team's money. In co-op, one guard proposes and everyone has to agree (**Y**, or **N** to refuse) within 30 seconds. They are Power saver, Heavy-duty doors, Quick hands, Brighter flashlight and Camera tools.
  - Supplies last one night, and anyone can buy them: Spare battery, Energy drinks and Flash bulbs.
- **The time clock** is on the ticket booth's east wall. Once every guard has clocked in (**E**), the next night starts. Closing time no longer stops you, so you can shop first.
- The code is in `NMShop.cs`.

### Faults (night)
- Now and then something breaks: a west or east door jams half open and can't be shut, the west or east cameras go to static, the office fan stops (power drains 20% faster), or a hall's lights go out.
- Fix a fault at its panel with the hands-on wiring task (undo the cover's screws, then connect the wires):
  - door faults: the fuse box in the passage outside that door,
  - cameras: the office's left (west) or right (east) side monitor,
  - the fan: the box under the vent on the office's front wall,
  - lights: the fuse box in that hall.
- Faults aren't on the checklist. Expect about one a night at first and three or four by night 6, with at most one at once (two from night 4).
- The seated guard sees a blinking lamp on the desk and a warning under the power readout. Everyone sees faults in red on the map (TAB) and under the checklist.
- The shop sells the Sturdy wiring upgrade (faults happen 25% less often per level) and Spare fuses (two per night; press **R** at a fault's panel to fix it on the spot).
- The map editor can change every fault and add your own (see MAP EDITOR). The dev menu (CTRL+SHIFT+D) can break your own faults too.
- The code is in `NMFaults.cs`.

## Controls

| Key | Action |
|---|---|
| WASD / mouse | move / look |
| SHIFT / CTRL | run (loud) / crouch |
| F | flashlight |
| V | mask (Hum ignores you, but no flashlight) |
| E | chair, hide, office doors, window blind, pick up / put down, play a station |
| ESC / right-click | quick-exit a station minigame |
| F (at a night task) | look up and use the task's tool (left-click), F again to go back |
| Hold E | mop, scrub, assemble |
| G / TAB / ESC | ping / map / menu |

**In the guard chair:** Q west door · R east door · W blind · T turn round · C cameras · SPACE stand up.
**On cameras:** click a camera on the map (bottom right) or A / D, 1–9 to switch · L lure · F flick lights · X flash · G ping.

**Hands-on 3D tasks.** Every task is built from real 3D parts at its station. Press E and the camera moves in close. The mouse does the work, the mouse wheel leans you in and out, and ESC or right-click quick-exits.
- **Wiring** (repair bench): hold the mouse on each screw to undo the cover, then drag each plug to the terminal with the matching light.
- **Arcade** (at the cabinet): unscrew the coin door, pull out the coins, set the DIP switches, then press START.
- **Pizza** (prep counter): click the dough to flatten it and drag toppings from the tubs. Click the oven to bake and click it again in the green zone, then box the pizza. By day some orders also want a soda: hold the lever.
- **Mop** (the spill) and **Scrub** (wall or stage grime): hold the mouse and wipe. Going too fast fills the NOISE bar and makes a noise.
- **Trash run**: carry a bag out to the dumpster in the back alley. There's no minigame.
- **Sort recycling** (its own job, at a station against the alley wall next to the dumpster): drag each item into TRASH or RECYCLING, or press A / D.
- **Busing** (at the table): put plates in the tub biggest first, and cups in the rack.
- **Washing** (night only, the same Bus job): after busing, carry the bus tub to the sink. Drag each plate into the soapy water, rub the food off with the sponge, hold it under the tap to rinse, then put it in the drying rack. Letting go of a plate in mid-air smashes it, and racking a dirty or soapy plate is a mistake. Both make noise at night.

The other guards see each task's progress in the world. If you quick-exit, whoever comes next carries on from where you stopped. In `NMCast.asset` you can set your own hand, screwdriver and mop models and the click, zap and done sounds.

## Dev menu (testing)

Press **CTRL + SHIFT + D** in the Editor or a Development Build. It does nothing in a normal build. It can complete all tasks, skip to 6 AM, end the Day Shift, give full power, give money, turn the animatronics off (god mode), and jump to any night or a Day Shift. In co-op only the host can use it.

## The scripts (Assets/NightMaintenance/Scripts)

| File | What it does |
|---|---|
| `NMGame.cs` | shared state, the week and its save, main loop |
| `NMCast.cs` | the Inspector asset for your models, names, props and sounds |
| `NMLevel.cs` | the map (`MAP`): rooms, doorways, window, cameras, job spots |
| `NMBuild.cs` | builds the rooms, furniture, window, blind and lights |
| `NMNav.cs` | bakes and loads the NavMesh |
| `NMModels.cs` | stand-ins; swaps in your models, props and sounds at play time |
| `NMBots.cs` | the animatronics and the night table |
| `NMThreats.cs` | the window blind and the generator junkers |
| `NMJobs.cs` | the checklist's jobs |
| `NMStations.cs` | minigame stations: locks, quick exit, mistakes as noise, body cams |
| `NMTaskTools.cs` | task hunters, the F look-up and each task's tool, teammates' help |
| `NMDay.cs` | the Day Shift and the team wallet |
| `NMDev.cs` | the dev menu (CTRL + SHIFT + D) |
| `Minigames/Minigame3D.cs` | the base for hands-on 3D tasks (parts, picking, hand, close-up camera) |
| `Minigames/*.cs` | the seven hands-on tasks |
| `NMSim.cs` | the night (host), and the state and input messages |
| `NMNet.cs` | join code (Multiplayer Services + Relay) and direct IP |
| `NMPlayer.cs` | your controls, the chair, avatars, visuals |
| `NMUI.cs` | menus, HUD, map, name tags, pings |
| `../Editor/NMSceneBuilder.cs` | builds and saves the scene; the menu |

The host sends the world state about 15 times a second. Everyone else sends input about 20 times a second, using the same two custom messages as before.

## Seeing yourself + task hand animations
- Your own guard body is drawn for you now: only the head (hair, eyes, hat, headset…) sits on layer 31, which your camera skips. Look down to see your legs; arms show in front while you walk.
- `GuardRig.Hold` drives arm poses and stand-in props (primitives) for: mop, scrub brush, trash bag, bus tub, carried items, pizza tray, dough, screwdriver (wiring/faults), reach (busing, arcade, held-E jobs), washing and sorting. The flashlight keeps its own arm pose.
- `NMGame.HoldFor(slot)` picks the hold from the carried job item, the hands-on task in progress, or the held-E job, so everyone sees the same thing. While a guard holds a job item, the old floating copy is hidden.
- The floating task hand inside the hands-on tasks is unchanged for now (to test side by side).
- Hands-on tasks: the task reports where your hands are (`Minigame3D.gripR/gripL/gripAim`; the mop gives both hands on its handle, the sponge one hand). Your body stands just behind them and two-bone IK (`GuardRig.ReachIK`) puts the wrists on them, so arms follow the mouse exactly. It's sent to everyone (`PlayerState.grip*`), with stand-in mop/sponge/screwdriver lined up to it. In the close-up your body stands under the camera (behind it when the camera is low) and your real arm does the task; the floating glove hides and your rig draws no stand-in tools (the task's own mop/sponge/screwdriver are in your hand), so nothing doubles up. If the hands are far, the guard leans in, then steps closer.
- Close-up camera: the near clip rises to half the distance to the task (max 0.38 m) so your own shoulders/sleeves by the camera are cut away and only the forearm and hand show. Your own guard never steps forward in a close-up; if the hand is out of reach, the shoulder slides toward it (hidden by the near clip). The free hand rests at your side.

## Floating hands (your own view)
- Your own camera no longer draws your guard body (it's all on layer 31); everyone else, the CCTV and the office TV still see it, arms and IK included.
- `NMFirstPerson.cs` draws floating hands on layer 30 (only your camera): holding a carried item either side, holding a stand-in torch when the flashlight is on, and on the task's exact grip points in hands-on tasks (both hands on the mop handle, one on the sponge/screwdriver/what you point at). Idle and walking with nothing in hand: no hands. Uses `NMCast.handModel` if set (right hand, left mirrored), else stand-in gloves. The task's own floating glove hides so there's only one pair.
- Camera faults are fixed ON the office's side monitor, from the chair: look at that monitor and press E (SPACE stands up while a camera fault is showing). You can also walk up to it. `MgCamLink` (MgKind.CamLink) turns the monitor's screen into the task: reboot the four NO SIGNAL tiles (don't click one mid-reboot), then keep the slider in the drifting green band until the signal fills. Door/fan/light faults keep the wiring panel, 10 cm off the wall.
- Your own view also gets a second copy of your guard on layer 29 (only your camera): head and arms shrunk to nothing, so you see your body and legs when you look down, and the floating hands do the arm work. Hidden in task close-ups.

## The office dog (NMDog.cs)
- A shared pet in the office. At the start of each night it trots from behind the chair to a free corner (away from the guards) and curls up.
- It barks, then growls, facing a door or the window when an animatronic is right outside. After a treat it also warns when one is within 7 m of a door.
- Licks a knocked-out guard in the office awake faster.
- E by it: pet it, 20 s of calm (footstep noise x0.6). Dog treats (shop supply, $30): each guard can give one treat a night, 40 s of calm + the extra warning.
- Wardrobe: name, coat and collar (colours 1-2 free, the rest 10 tickets each). The host keeps it (PlayerPrefs "nm_dog") and everyone sees it.
- Cast: `dogModel` (optional, else a stand-in), `dogBark`, `dogGrowl`, `dogPant`.

## The vents (NMVents.cs)
- A duct network in the ceilings: low wall grates (knee height, real frames and slats you can see) in the kitchen, dining area, main stage, parts & service, party room, record arcade and generator room feed a trunk over the main hall; one duct runs from it through the void between the west and east halls to the vent high on the office's front wall.
- Two vent crawlers (ids `slink` from night 3, `skitter` from night 5; set their names/models/crawling sounds in Cast > Animatronics after Rebuild Scene adds the slots). They crawl junction to junction, sometimes towards the office; you hear them in the ceiling. At the office vent their eyes glow behind the grate, then they come through and grab everyone in the office.
- Defences: the VENT DOOR (V in the chair, drains power like a door, fails at power-out) and SEALING the vent (stand under it in the office, hold E for 3 s: sealed for 75 s, no power; crawlers turn back).
- The VENT RADAR is on the office's right-hand side monitor (anyone in the office can read it; from the chair, look at it and scroll up to lean in on it): the duct map, the office vent's state, and a hazard blip per crawler, refreshed each 1.6 s sweep with a beep from the monitor (Cast: `ventBeep`, `ventDoor`).
- HIDING IN A VENT: walk up to any wall grate and press E to crawl in (E again to climb out). Animatronics in the rooms can't see you, but a vent crawler that passes through (or sleeps at) that grate drags you out and knocks you out.
- The office vent sits above the calendar (y 2.62); the corkboard frame no longer flickers. 3D labels that are far away or behind a wall are switched off, so no white specks through walls.
- The dog growls at the vent when a crawler is there. Dev menu: "Vent crawler → office duct".

## Main menu (NMMenu.cs)
- Your own guard stands big on the left (the wardrobe's live preview; drag to spin them) with a name tag and colour under them.
- A flickering neon NIGHT MAINTENANCE sign on a black stamp, a torch beam sweeping slowly across the room.
- Slanted black tape buttons that branch: PLAY SOLO (continue / new week / overtime), CO-OP (host with a code, join with a code, DIRECT IP > host on port / join IP), WARDROBE, QUIT. Esc or BACK goes up a level.

## Body shape (wardrobe > BODY)
- Height (±8%), Build (shoulder width) and Weight (body depth) sliders, free, synced to everyone. A taller guard's camera sits higher too.

## ROLES and THE KITCHEN (NMRush.cs)
Every Night Shift starts on the **Choose Your Role** cards (the clock waits until the host presses START THE NIGHT). The night's checklist is built from the roles that were picked, and in co-op everyone has their own jobs: only that role's guard can do them, unless nobody picked the role or that guard is knocked out.
- **COOK:** the kitchen. Tickets come in all night, and each one is made at the **PIZZA STATION** (the hands-on pizza minigame) with the ticket's extras: the topping, **rolling it into a pizzarito** (from night 2), **scooping a side** (click the right pot: BEANS or CORN) and **pouring a soda**. Some tickets are a **BURRITO** (lay out the tortilla, fill it with beans or corn, microwave it, roll it up; +$4 tip) or **NACHOS** (pour the chips, drag the cheese on, microwave them, top them with beans or corn; +$2 tip). Sauce or meat on those is a mistake. Faster service, a good score and streaks mean bigger tips. Serving tonight's orders (2 + the night number) is on the checklist. Every order leaves **dirty dishes**: from 2, there's a Wash job at the sink (the Wash minigame), and at 5 there are no clean plates until it's done.
- **SECURITY:** the guard chair is theirs: cameras, doors, the blind, lure, flick and flash. Peekers lean into the kitchen (crank at the hall or freezer door, skitter from the ceiling vent): flash the KITCHEN camera (X) to drive one off. The cook can also stare it down. Left too long, it knocks out a guard in the kitchen, or wrecks the tray if the kitchen is empty.
  - **THE BATTERY:** the power meter drains with the doors, the blind, the cameras and the tools. In the chair, **B** plugs in a battery (+20%). At 0% **the lights and the camera flash die**, but the doors and cameras still work.
- **MAINTENANCE:** faults, repairs, the soundboard, the arcade, and tonight's **broken animatronic** (it's off for the night). Pick it up off its spot, haul it (slowly) to Parts & Service, and rewire it at the bench. A mistake while rewiring can jolt it awake and knock you out.
- **JANITOR:** mop, scrub, trash runs, the recycling and bussing tables. When their list runs low, every order the cook serves leaves a dirty table (an extra job, not on the checklist, for a $4 tip).
- **Solo:** pick a role (your checklist is that role's jobs; SECURITY alone just has to survive till 6 AM), or **ALL JOBS** for the classic night.
- **ROLE GEAR (NMRoleGear.cs):** at night each role wears its gear over the wardrobe outfit. SECURITY gets a navy cap and the hi-vis vest, MAINTENANCE the full tool belt, gloves and a hard hat, the JANITOR a green cap, gloves and a mop on their back, and the COOK a chef hat and an apron. Your own models go in Cast and Props › ROLE GEAR (`cookHat`, `cookApron`, `maintHardHat`, `janitorBackMop`, plus `roleHatLift` to nudge hats up or down); empty slots use simple stand-ins.
- **FREE ROAM:** after the role cards, everyone walks about with the clock stopped and nothing awake. Restock, get ready, press **ENTER**. The night starts when everyone is ready.
- **SUPPLIES (NMSupplies.cs):** each role's stock runs out, and only that role restocks it at night (anyone can by day). Stock carries over from the Day Shift, and each day starts low.
  - COOK: dough (a pizza), tortillas (a burrito), chips and cheese (nachos), cups (a soda) and beans / corn. Grab a crate at the **FREEZER SHELF** (dough, cheese) or the **DRY STORE** in the kitchen hall (cups, tortillas, chips, cans), carry it to the **PIZZA STATION** and press E to stock it.
  - SECURITY: **batteries** from the **BATTERY SHELF** in the service nook behind the office (up to 3 on your belt).
  - JANITOR: **bin liners** (one per trash run) from the **JANITOR CLOSET** in the party hall, and **mop water** (one per mop/scrub) from the **MOP SINK** in the men's room.
  - MAINTENANCE: **wire spools** (one per wiring repair, including the broken animatronic) from the **PARTS SHELF** in Parts & Service, and **spare fuses** from the **FUSE CABINET** in the generator room.
  - At a rack: E takes the emptiest, or a number key to choose. The racks' spots are in the `SOURCES` table at the top of NMSupplies.cs: move them there if one ends up inside furniture.
- Tips go into the team wallet when the night ends. Cast and Props: `rushKnock`, `rushScare`, `rushBell` (empty = stand-in beeps); the peekers use crank's and skitter's models from Animatronics.

## The look (NMLook.cs)
- Every texture is made in code the first time the scene is built, and saved in `Materials/Generated`. Floors, walls and ceilings tile by the metre and have normal maps:
  - **Floors:** vinyl tiles in most rooms, checkerboard in the dining area, quarry tiles in the kitchen, stage boards on both stages, small tiles in the restrooms and freezer, and concrete in the back rooms.
  - **Rock-star carpet:** neon stars, bolts and rings on dark purple. It's in the party room, arcade, ticket booth, VIP lounge, sound booth and party pit.
  - **Walls:** plaster, wall tiles, brick in the alley and concrete. The ceilings are acoustic tiles.
  - **Furniture:** picks wood grain (browns), brushed metal (greys) or a light grime (everything else) by its colour.
- **Your own textures:** NMCast > **SURFACES**. Fill a slot (texture, optional normal map, metres per repeat) and the scene rebuilds with it.
- **The rock show:** the main stage has speaker stacks, amps, a drum kit, a mic for each of the band, a lighting truss with three coloured spotlights on the band, and neon stars and bolts on the backdrop. The encore stage has speakers, an amp, a mic and a big neon star. It's an original glam-rock band, not anyone else's characters.
- **The band:** the animatronics' stand-ins now have elbows and knees, hands, platform boots, shoulder pads, a star on the chest, teeth and brows. Each also has its own look and instrument:
  - mopsy: bass
  - thump: drumsticks
  - crank: star guitar and star shades
  - drip: mic and scarf
  - rattle: keytar
  - honk: top hat and tambourine
  - hum: headphones
- **Arcade cabinets:** side art, glowing edges, a coin door, a sloped control panel with a stick and buttons, a tipped-back screen showing one of four pixel-art games, and a lit marquee.
- **The office monitors:** CRT casings with a bezel, vents, a power light and knobs. The side screens idle on a green system screen.
- **Posters:** rock posters (stars, guitars, bolts, records, mics, a band) in each poster's colour.
- **Your models instead:** NMCast > *arcadeCabinetModel* (feet at 0, front +Z) and *officeMonitorModel* (pivot at the middle of the screen, front +Z) replace the game's own when the game starts. Any other piece can be removed or swapped in the map editor's PROPS tab.
- The **freezer** is now only reached through the kitchen. Its door to the back corridor is gone.

- **Model detail (scene version 13):**
  - **The band:** fingers and thumbs, heavy eyelids, cheek fluff, top teeth and a lower lip, knee pads, buckled boots with a star, belly seams, rivets on the pads, and a speaker pack on each back. Each member also gets its own extras: tails, whiskers, fins, spikes, feathers, a bow tie or a light-up belly meter.
  - **The office:** the guard chair has a five-star base on casters, a gas lift, armrests, a lumbar pad and a headrest. The desk has side panels, edge trim and drawers. The security doors are riveted, with a raised panel and chevrons on the hazard stripe where the two halves meet. The door panels have buttons.
  - **The dining hall:** party tables stand on trestle legs, and each has six chrome chairs that face it in the party colours. The booths have tufted backs, gold caps, bench bases, a mustard and a napkin holder.
  - **Arcade cabinets (scene version 14):** the sides are cut to a classic profile (control panel lip, sloped screen, marquee overhang) with rounded corners. The side art is cut to the same shape, with glowing T-molding round every edge. The panel has a rounded front, domed buttons and 1P/2P start buttons, and the screen's tube bulges out behind the bezel.
  - **Kitchen (scene version 15):** steel cupboard doors and a splashback along the cooking line, an oven with a glowing window, a bar handle and knobs under the hob, burner grates, a twin-basket fryer, a gooseneck tap and a drying rack at the sink, a two-door cheese fridge with a temperature readout, a stand mixer, filter panels and a lit strip on the hood, drawers and cupboards round the prep island, and a handle on the pantry. The stations themselves don't move.
  - **Doors, window and vents (scene version 16):** every doorway has a moulded casing on both sides, plinth blocks, steel kick guards and a steel threshold. The office window has a frame, a sill ledge, a mullion and rubber seals. The office vent and the room grates have angled louvres and screws. The grates also have a flange and a dark duct going back, and the vent door has ribs and a pull handle.
  - **Small props (scene version 17):** the bunting has triangle pennants on a sagging string, and the balloons are shiny, with knots and strings down to a weight. Plants have long leaves, a rim and soil. Bins have ribs, a bag lip and a swing lid. The mop bucket has a wringer, casters and a wet-floor sign beside it, and the desk plush has ears, a muzzle, arms, feet and a star.
  - **Stand-in guards and torch:** used only when NMCast has no guard .glb or hand model. The guard has a uniform in the player's colour, trousers, boots, a duty belt, a radio, a badge, a cap with a peak, and the torch held out in the right hand. The first-person stand-in torch has knurling, a switch, a flared head, a chrome bezel and a strap loop. Your own guard models are untouched.
  - **Your guard models (guard_male.glb / guard_female.glb):** the faces are reshaped. The nose is smaller (pulled in by how far it sticks out), with wings either side, and there are cheekbones, slimmer cheeks, smile lines, fuller lips, a groove above the lip and a stronger chin. The eyes and eyelids are left alone. Shirts, trousers, jackets and ponchos have folds at the elbows, shoulders, knees and ankles, and the shirts gather at the belt. The clothes, skin, boots, belts, pouches, gloves and hats now have UVs in metres and tangents. NMGuardCloth.cs gives them fine detail: poplin shirts, twill or denim trousers, ripstop jackets, cordura or hi-vis mesh vests, leather grain, knit beanies and skin pores, all still tinted by the wardrobe colours. The originals are backed up in the project files (unity-port/backups), with the script that made the changes.
  - **Pirate cove, party room and back rooms (scene version 18):**
    - Pirate cove: a plank deck, a sagging rope rail, a ship's wheel, a treasure chest spilling gold, a hooped barrel, an anchor on the wall, curtain folds with gold tie-backs, a fringed valance and a frame on the sign.
    - Party room: pennant bunting, balloon strings to a weight, icing drips and lit candles on the cake, and ribbons and bows on the presents.
    - Arcade: a shelf of plush prizes, a ticket dispenser and a lit PRIZES sign behind the counter.
    - Parts & Service: shelf uprights, yellow edges and bin labels, plus a vice, tools and a work lamp on the bench.
    - Generator: a skid frame, cooling fins, a control panel with gauges, lights and a stop button, an exhaust stack, a day tank with a fuel line, cables, floor hazard stripes and a fire extinguisher.
    - Alley: dumpster lids, lifting pockets, wheels and rust, tied bin bags, puddles, a drainpipe and a pallet.
    - Maintenance hatch: spokes on its wheel and bolts round the rim.
  - **The band plays (NMBand.cs):** home on the stage, each animatronic puts its hands on its instrument (two-bone IK on the stand-in arms, which now bend at a "Fore" elbow joint) and plays to one shared beat, 120 BPM, kept in step with the host's synced clock so every player sees the same thing. The guitarists strum and move up the neck each bar, the keytar player runs the keys, the drummer alternates sticks, the singer holds the mic to its mouth and sings, the tambourine shakes and hits the backbeat, and the headphones player holds one ear and pumps a fist. Heads nod, hips sway and a foot taps. Arms stay out of the body: hands that would land inside it come out the front, and each elbow picks whichever direction (out and back, out, or forward) keeps the arm clear of the torso, the belly and the instrument (its body and neck), and the hands rest on the strings and keys rather than inside them. The instruments sit clear of the belly, and slung ones sit clear of the speaker pack. Away from the stage, guitars and the keytar swing round onto their backs; drumsticks, the mic and the tambourine can't be slung, so they stay on the stage. It's all procedural, so no animation clips are needed. Models in your NMCast slots keep using their own Animator.
  - **Lockers:** a handle, a padlock, a number plate, hinges, low vents, a top lip and feet.

## MAP EDITOR (NMMapData.cs, NMMapEdits.cs, NMMapEdit.cs, Editor/NMMapEditorWindow.cs)
You can move the props and decor, the animatronics' start spots and patrol points, the task spots and the fault panels. You can also set up the night's tasks and faults without touching code. Everything is saved in **Assets/NightMaintenance/NMMap.asset**. A rebuild never overwrites it, so your edits stay when you reload the scene. When an editor first opens, it copies the map as it is into that file. Nothing moves when it does this.
- **In Unity: Night Maintenance > Map Editor.** It has six tabs:
  - **Props:** click any prop in the Scene view and use Unity's own **Move (W)** and **Rotate (E)** tools. Clicking part of a prop picks the whole prop. Delete removes it. Copy, Remove and Frame it are in the window. Put your own prefabs in **Your prop models**, then use *Add … where the Scene view is looking*.
  - **Animatronics:** click an animatronic (or *Pick* in the window) and move or turn it with the Move and Rotate tools. That is its start spot and the way it faces. The **pink dots** are the places they wander to: click one and drag its arrows, and use *Add* or *Remove*. A room with no patrol points is left alone.
  - **Task spots:** dots coloured by task, for mop spills, trash bags, grime, tables, spare parts and supply racks. Click one and drag its arrows. The white circle is where you stand to do the task. **◀ ▶** jumps from one to the next.
  - **Faults:** a list of every fault. Click one to open it. The tick switches it on or off. For each fault you can set:
    - its name, and the messages when it breaks and when it's fixed (empty means the usual message),
    - what it does while it's broken: nothing, a door or the blind stuck open, west, east or all cameras on static, faster power drain (and how much), its room going dark or flickering, or the kitchen's stock spoiling (and how often),
    - whether it fixes itself after a while,
    - where it's fixed (its own panel, a hall fuse box, or the left or right side monitor) and with which task (wiring, arcade board, mop, scrub or wash; difficulty by night or fixed),
    - whether a spare fuse fixes it, who fixes it on a role night, how likely it is next to the others, and the panel's model (one of **Your prop models**, pivot at the box's middle, front facing +Z; or the grey fuse box).
    - **+ Add a new fault** makes your own, with its own panel where the Scene view is looking. Your faults can be removed; the built-in six have *Back to how it was*.
    - The **pink** dots are each fault's own panel, and the **blue** dots are the hall fuse boxes (add or remove those). Below them: how soon the first fault comes, the time between faults on night 1 and night 6, and the most at once.
  - **Tasks:** your own checklist mix (which tasks come up, how many, how often and their names), plus the cook's orders and the burrito and nachos chances.
  - **Play:** pick a night (and a role) or a Day Shift. **▶ Play from here** at the bottom of the window starts you where the Scene view is looking.
  - **Rebuild the scene** (or just pressing Play) updates the walls you bump into and the animatronics' paths.
- **In the game: main menu > MAP EDITOR.** It has five tabs: PROPS, ANIMATRONICS, TASK SPOTS, FAULTS and TASKS.
  - To fly: hold the right mouse button to look, use WASD to move, SPACE and CTRL to go up and down, SHIFT to go faster and the mouse wheel to zoom.
  - Point at something to see its name. Click it, then drag it. **G** snaps to a 25 cm grid. **Z / X** turn the picked thing (props and start spots). **F** copies a prop, or adds a spot where the mouse points (a patrol point on ANIMATRONICS, a fuse box on FAULTS, and the kind chosen with 1-5 on TASK SPOTS). **PAGE UP / DOWN** lift a spot's object. **DELETE** removes the picked thing. **CTRL+Z** undoes a move.
  - The FAULTS tab has the same fault list and settings as Unity's, with **◀ ▶** to pick each choice, *ADD A NEW FAULT* (its panel goes where you're looking) and *REMOVE THIS FAULT* for your own. While you type in a box the keys don't fly the camera; click off the panel or press ENTER to let go.
  - SAVE keeps your edits and DISCARD throws them away. In Unity, SAVE writes into NMMap.asset. In a build, it writes to `nm_map.json` in the game's save folder.
- **Co-op:** everyone needs the same map. Edit in Unity so the edits go into the build, or share `nm_map.json`.
- The fixed task stations can't be moved: the kitchen counter, the sink, the bench, the arcade cabinets and the sorting tables are part of the building.
