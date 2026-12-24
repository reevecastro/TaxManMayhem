# Tax Breaks — an augment draft for R.E.P.O.

Between every level you draft. **Tax Breaks** are your augments; the **Audit** is the monsters'. **The tier is one random roll per screen for the whole lobby** (everyone's cards share it, the audit too), the first two screens can't both be Silver, and augments never repeat within a run. Odds drift from Silver-heavy at level 1 to mostly Prismatic by level 5 (configurable). 120 augments (60 player / 60 enemy), all live.

> Previously listed as "Taxman Mayhem". If you still have that build, delete its folder from `BepInEx\plugins\` before installing this one (same plugin, twice = load error).

Multiplayer-safe: the host runs the draft, picks sync via room/player properties, everyone must have the mod installed.

## Install (every player)
1. BepInEx 5.4.23 x64 into the R.E.P.O. folder (already done on this PC: `winhttp.dll` + `BepInEx\`).
2. Drop `TaxmanMayhem.dll` into `BepInEx\plugins\`.
3. Launch once → `BepInEx\config\reeve.taxmanmayhem.cfg` appears.

## How a draft plays
1. Level loads, everyone in the truck → overlay appears: 3 cards, click or press **1 / 2 / 3**.
2. The audit flips (Open: you saw it before picking; Blind: after). The two rejected cards show greyed.
3. Taxman types it all on the truck monitor. 45 s idle = he picks for you.
4. Tax Breaks are permanent for the run. Audits last one level.

**Nemesis / Taxman's Choice:** the player with the fewest / most Tax Breaks chooses the audit (keys **Q / W / E**).

**Magnet Semibot:** press **G**.

## Settings (config file)
| Key | Values | Default |
|---|---|---|
| Order | Open / Blind | Open |
| EnemyDraft | Roulette / Nemesis / TaxmansChoice | Roulette |
| EnemyAggression | Equal / Mayhem (enemies +1 audit) / Off | Equal |
| AutoPickSeconds | any | 45 |
| TierOdds | per-level rows of silver/gold/prismatic % — one roll per screen for the whole lobby | 60/35/5, 40/45/15, 20/45/35, 0/45/55, 0/30/70 |
| Lines | All / AuditsOnly / Silent | All |
| InspectKey | hold to open the Taxman Ledger: every player's Tax Breaks + the current Audit, full descriptions | L |

## Live augments (120)
**Players (Silver):** Long Arm · Quiet Feet · Pocket Change · Duck and Cover · Cheap Legs · Thick Plating · Spring Heels · Steady Hands · Bird Dog · Shop Stipend · Sprinter's Lung · Soft Landing · Battery Sip · Scope Creep · Tumble Tech · Grabby · Quick Hands · Health Pack Hunter · Tax Break · Light Pack
**(Gold):** Mule · Glass Cannonbot · Rugrat Tax · Beam Team · Gremlin · Tax Evasion · Orb Poker · Tumble Weaponry · Second Wind · Item Whisperer · Shoplifter's Charm · Heavy Hitter · Ghost Step · Big Spender · Head Start · Slingshot · Trampoline · Radio Silence · Hoarder's Instinct · Life Insurance
**(Prismatic):** Zero-G Thursday · Magnet Semibot · Nine Lives · Taxman's Favorite · Ghost Grabber · Anti-Overcharge · Rubber Duck God · Head Hopper · Strength 20 · Healing Beam · Explosive Personality · Second Skeleton · Taxman's Kin · Swarm Keeper · Repo Man · Midas Beam · Adrenaline · Phase Sprint · Heavy Lifter · Blink

**Enemies (Silver):** Sharp Eyes · Light Sleepers · Thick Skin · Faster Legs · Long Fuse · Pack Tactics · Heavy Hitters · Cold Blooded · Wide Eyes · Shrinking Orbs · Loud Alarms · Sensitive Ears · Sturdy Bones · Night Vision · Tough Orbs · Tough Hide · Sneaky Spawns · Relentless · Rubber Legs · Sharp Teeth
**(Gold):** Duck Season · Twin Trouble · Overcharged · Speedrun Sunday · Gnome Horde · Second Shift · Bounty Hunters · Clown Parade · Hearing Aids · Eye in the Sky · Shadow Games · Rugrat Riot · Cold Storage · Static Field · Tar Pit · Loud Neighbors · Blind Rage · Explosive Temper · Rugrat Rent · Hard Targets
**(Prismatic):** Huntsman's Day Off · Gambit Casino · Headman Parade · Everything Explodes · Trudge Simulator · Loom Everywhere · Reaper Rush · Clown Car · Double Trouble · Taxman's Enforcers · Gnome Apocalypse · Speed Demon · Heavy Gravity · Apex Council · Mind Games · Final Boss · Instant Alarm · Hide and Seek · Loot Goblins · Hug It Out

**Keys:** Magnet Semibot = G · Head Hopper = G while a dead head · Blink = H · Ledger = hold L.

**Redesigned (original mechanic impossible in this build):** Pocket Dimension → Adrenaline · Cart of Holding → Heavy Lifter · Phase Walker → Blink (no Phase Bridge item exists here) · Vault Runner → Phase Sprint · Heart Attack → Hard Targets (hugger has no latch timer) · Hazmat → Loot Goblins (no Cleanup Crew class) · Sharp Teeth → Snatchers hit harder (the Rugrat is the Snatcher prefab, value-scaling is internal).

Team-wide player augments (Gremlin, Tax Evasion, Shoplifter, Radio Silence, Hoarder, Swarm Keeper, Rugrat Tax) apply once anyone owns them; the rest are personal.

Enemy "forced" audits (Headman Parade etc.) are additive: the monster that would have spawned still does.

Approximations, honestly: Bird Dog / Scope Creep = HUD tags (functional wall-hack, no shaders). Rubber Duck God = knockdown instead of a stun. Head Start = the small valuable is teleported to the truck, not placed in your hands. Trampoline = one extra bounce per tumble. Blind Rage = animation speed +20% for 5s after a hurt. Light Pack = turning/handling mass halved (lift requirements untouched). Tough Hide = +50% force to grab-stun (threshold asset, restored at level end). Relentless = wider search area. Sneaky Spawns = 50% chance the first spawn is next to an extraction point. Hide and Seek = invisible until Chase/Stunned. Midas Beam = +25% is applied by the host at haul time via a synced ViewID list.

## Notes / known limits
- Stats-type Tax Breaks call the game's own upgrade functions, so they're saved with the run. Custom ones (speed, survival charges) live for the session; a "Continue Save" next session keeps the vanilla stats but not the custom effects.
- In multiplayer only the host's Taxman lines appear (the game's truck screen ignores lines from clients by design).
- Enemy names are matched by substring ("duck", "clown", "gnome", "headman", "loom", "reaper", "apex", "trudge", "shadow", "mentalist", "rugrat"). If one doesn't match the game's asset name, the BepInEx log lists all setup names — easy fix.
- Uninstall = delete `BepInEx\plugins\TaxmanMayhem\`.

## Build
`build.ps1` — compiles with the dotnet SDK's Roslyn against the game's own assemblies and installs the DLL.
