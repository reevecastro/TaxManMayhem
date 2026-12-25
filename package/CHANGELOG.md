# Changelog

## 1.6.13
- MULTIPLAYER SWEEP: Steady Hands / Item Whisperer now protect every player's held item (item damage is only computed on the host, so the host applies it for everyone). Healing Beam / Medic Beam now works when a guest heals a teammate (routed through the host; the game drops heals from anyone but the host or the avatar owner). Fixed a per-frame error when a protected item was destroyed.

## 1.6.12
- FIXED Big Spender for real: the game only deducts money on the HOST at checkout (DestroyTheFirstPhysObjectsInShopList / DestroyAllPhysObjectsInShoppingList). The mod now hooks those two calls and measures the purchase there, so it works for every player in every lobby. Every purchase is logged.

## 1.6.11
- Diagnostics: Big Spender logs every balance drop it sees and whether it counted it.

## 1.6.10
- Big Spender reworked: the team balance is watched in real time and any drop counts as spending (shop, truck upgrade stand, rerolls). The HP upgrade itself is the game's own, which already applies immediately.

## 1.6.9
- Big Spender: the +20 max health now applies to the owner immediately in the shop (the game only reads the stat at level start), and logs when it triggers.

## 1.6.8
- Audit count now scales with lobby size: 1 player = 1 audit, up to 16 players = 16 audits per level. The draft still decides the first; the rest are dealt from the same tier without repeating one already filed this run.

## 1.6.7
- FIXED Big Spender: shop spending was counted in the game's ,000 units, so it never reached the ,000 threshold.

## 1.6.6
- Multiplier audits (Gnome Horde, Gnome Apocalypse, Shadow Games, Rugrat Riot, Mind Games) now bring their own monsters when the level has none to multiply. Card text updated.

## 1.6.5
- FIXED a per-frame error (ArgumentNullException: key) that started once a shielded item or a monster was destroyed while still tracked by the mod.

## 1.6.4
- FIXED Tax Evasion: the 10% payout bonus was lost in the game's money rounding. It now adds 10% after the game credits a payout (rounded to the nearest ,000).

## 1.6.3
- Hard Targets (and the other named-monster audits) now send in one of each target monster if none is on the map, so the buff always has someone to buff.

## 1.6.2
- FIXED money payouts being 1000x too large (Shop Stipend paid $500,000, Life Insurance would have paid $2,000,000). The game stores money in thousands.
- Shop Stipend is now +$1,000 per shop visit (the game has no $500 unit; money moves in $1,000 steps).

## 1.6.1
- FIXED Hug It Out: never spawned anything (wrong internal lookup, and it was multiplayer-only). Every monster now gets its Heart Hugger, solo included.
- Magnet Semibot now pulls valuables only. Doors, props and furniture stay put.


## 1.5.7
- FIXED Head Start: the valuable was never actually moved (the code looked for its physics body in the wrong place). Now teleported properly and cannot break on arrival.

## 1.5.6
- FIXED: monster-spawning audits did nothing. The game chooses its monsters while generating the level, before the draft, so Clown Car, Duck Season, Gnome Horde, Bounty Hunters, Final Boss and every other spawn card were picked too late to apply. The host now restaffs the level right after the draft: replacements spawn in place, extras spawn beside existing monsters.
- Magnet Semibot: pulled items cannot break in flight or for 2 seconds after.
- Renamed "Loom Everywhere" to "Full Disclosure" (it gives every monster wallhack vision; it never spawned Shadows and the name implied it did).

## 1.5.5
- FIXED multiplayer: damage and physics effects only worked for the host. The game silently drops enemy-damage RPCs and item impulses from non-host players, so Tumble Weaponry, Explosive Personality, Slingshot, Head Hopper, Rubber Duck God, Magnet Semibot and Repo Man did nothing for clients. They now route through the host (a lightweight request on player properties), so every player's cards work in every lobby.
- Repo Man now pulls orbs toward every player who owns it, not just the host.
- PERFORMANCE: cached the per-enemy vision components (was allocating new arrays every frame).
- Battery Sip: text said +25s dead-head battery but granted +5s. Now grants ~+14s and says so.

## 1.5.4
- FIXED walk-speed augments: Spring Heels and Mule stopped working at the next level (or after any tumble), and Adrenaline / Carry Heavy could leave you permanently slower, because the game resets MoveSpeed on its own. Speed is now baked into the game's base speed every frame, so it survives every reset.

## 1.5.3
- Audit Memory (Stat Only) now persists only enemy-stat audits (HP/speed/vision/hearing/damage, sturdy bones, no health packs, instant alarm...). Level gimmicks like Tar Pit, Heavy Gravity, Static Field, Gambit Casino, quota hikes and orb audits expire with their level again.
- Fixed Back Taxes results refunding a spent Second Wind / Nine Lives charge.

## 1.5.2 — bug sweep
- FIXED shop discounts: the fraction was inverted (Shoplifter's Charm gave 80% off, Taxman's Favorite 100% free). Now 20% / 50%.
- FIXED enemy speed audits: the multiplier compounded on every path reset (monsters silently accelerating) and was dropped when the game restored default speed. Now applied cleanly and kept.
- FIXED spawn audits: "30% of monsters are Ducks" only re-tagged monsters already named duck; "Mentalist ×3" could never match. Both resolve card names to real setups now.
- FIXED Loud Alarms: computed but never applied.
- FIXED stacked debuffs: jump debuffs leaked permanent jump loss across levels; by-name HP/damage audits overwrote instead of stacking.
- FIXED Big Spender announcing a bonus when nobody owned it.

## 1.5.1
- FIXED: Head Start delivered nothing — the delivery flag was consumed before the level's valuables had spawned. It now retries until a small valuable exists (and logs if none appears within 90s).

## 1.5.0
- NEW: Audit Memory (host setting, default StatOnly). Numeric audits — HP, speed, vision, hearing, damage, sturdy bones, no health packs... — now persist for the whole run so the monsters scale with your Tax Breaks; spawn-list audits (Duck Season, Clown Parade, Loom Everywhere...) still expire. Full mode keeps everything, with spawn-list audits replacing each other. Off = old behaviour. The ledger shows a STANDING AUDITS section. Saved with the run and synced to clients.

## 1.4.8
- Clown audits now spawn the real Clown (internally "Beamer", the laser clown) instead of the Tricycle.

## 1.4.7
- FIXED (for real this time): Tax Breaks still vanished between levels because the scene transition briefly nulls the game directors and the mod mistook that for 'run over'. It now waits through transitions and only resets at the actual menu. A log line names the reason whenever a reset happens.
- FIXED: spawn-type Audits (Clown Parade, Loom Everywhere, Final Boss, Duck Season…) failed because card names didn't match the game's internal setup names. Now mapped explicitly, and setups outside the difficulty pools are found too. 'Clown' is a trap in this build, so clown cards ride the Tricycle.

## 1.4.6
- NEW: Back Taxes. Players who join mid-run (or missed levels) get a catch-up draft after the main draft resolves — one pick per missed level, rolled at the SAME tier that level offered. Up to 5 picks are drafted; anything beyond is filed automatically. Tiers per level are stored with the run save so this survives Continue.

## 1.4.5
- NEW: Tax Breaks now survive Continue Run. Every draft result is written into the game's own save file (singleplayer and host-saved multiplayer runs), and loading a save rebuilds the full ledger — custom augments included. Audits still last one level, so only the restarted level keeps its audit.

## 1.4.4
- FIXED: Tax Breaks now truly persist across levels. The run state was being wiped at every level's result screen (the game's state is per-level), so the ledger — and custom augment effects — only ever showed the latest level's pick. Vanilla-stat breaks were unaffected.

## 1.4.3
- Glass Cannonbot now grants Grab Strength +4 (was Throw Strength +2 — the game never implemented the Throw upgrade, so it did nothing). Penalty unchanged: enemy damage taken +25%.

## 1.4.2
- Fixed a NullReferenceException in the log when a second run starts in the same lobby (the stale-result cleanup was being read as a real result). No gameplay effect, just a clean log.

## 1.4.1
- Ledger key moved from Tab (the game's map key) to L; ledger now sits left-side so the map stays visible. Existing configs auto-migrate.
- Plugin version string now matches the package version; removed a harmless startup warning.

## 1.4.0
- All 120 augments live (7 redesigned where the game's own UI/items made the original impossible).
- Taxman Ledger: hold Tab to see everyone's Tax Breaks and the current Audit with full descriptions.
- Real Mayhem tier rules: one random tier per screen for the whole lobby, first two screens can't both be Silver, no repeats within a run. Odds configurable per level.
- Run-scoped pick keys (no more instant auto-pick after exit → new game).
- HUD wall-hack tags (Bird Dog / Scope Creep), Ghost Grabber, Blink, Head Hopper, Rubber Duck God, Loot Goblins, Hug It Out.

## 1.0.0 — first playable
- Draft overlay between levels: 3 Tax Breaks per player, click or 1/2/3.
- Enemy Audit; Open/Blind order; Roulette / Nemesis / Taxman's Choice; Equal / Mayhem / Off.
- Taxman announcer types on the truck monitor (host-side in multiplayer).
- HUD receipts, multiplayer sync via room/player custom properties with late-join rebuild, singleplayer supported.
