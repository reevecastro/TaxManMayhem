// === PURPOSE: The 120 augment definitions (Tax Breaks for players, Audits for enemies) — data only ===
using System;
using System.Collections.Generic;
using System.Linq;

namespace TaxmanMayhem
{
    public enum Side { Player, Enemy }
    public enum Tier { Silver = 1, Gold = 2, Prismatic = 3 }

    // Effect kinds. Player vanilla-* map straight onto R.E.P.O.'s own shop upgrades (networked + saved by the game).
    public enum Kind
    {
        None,
        GrabRange, GrabStrength, ThrowStrength, Stamina, SprintSpeed, Health, ExtraJump, TumbleLaunch, TumbleClimb, TumbleWings, CrouchRest, HeadBattery,
        MoveSpeed, JumpForce, HurtTaken, EnvHurtTaken, AutoSurviveLevel, AutoSurviveRun, FullRevive, HealBonus, Magnet, StartHurt,
        CurrencyPerShop, CurrencyOnDeath, SpenderHP, KillExtraValuable,
        EnemyHP, EnemySpeed, EnemyVision, EnemyHearing, EnemyDamage, Gambit, Blind, Omniscient, Quota,
        SpawnReplace, SpawnDuplicate, SpawnMultiply, SpawnForce, SpawnExtra, GrabberRangeDebuff, PlayerJumpDebuff,
        // v2 hook set
        QuietFeet, BeamTeam, HealingBeam, GhostStep, OrbMagnet, AntiOvercharge, TumbleImpactDamage, Gremlin, ExtractionCashBonus, HaulValueBonus, ShopDiscount, GnomeValuables,
        AlarmRadius, DespawnLinger, EnemyOvercharge, OrbsExplode, CarryHeavy, EnemyDamageByName,
        // v3 hook set
        SteadyHands, ItemWhisperer, HudExtraction, HudValuables, SurplusBonus, HeadStart, Trampoline, GhostGrabber, DuckGod, OrbValueFlat, OrbPoker,
        SturdyBones, BlindRage, InstantAlarm, NoHealthPacks,
        // v4 hook set
        LightPack, MidasBeam, ExplosionSize, StunResetSpeed, HideSeek, GrabForceMult, OrbTough, InvestigateRange, SpawnNearExtraction,
        // v5 hook set
        QuickHands, Slingshot, HeadHopper, Adrenaline, Blink, EnemyHPByName, SpawnHoldingValuable, SnatcherRent, HugItOut
    }

    public class Eff
    {
        public Kind Kind; public float Value; public string Name;
        public Eff(Kind kind, float value, string name = null) { Kind = kind; Value = value; Name = name ?? ""; }
    }

    public class Augment
    {
        public string Id; public Side Side; public Tier Tier; public string Title; public string Desc; public Eff[] Effects;
        public bool Live;       // false = designed for v2, held out of the draft pool (no dud cards)
        public Augment(string id, Side side, Tier tier, string title, string desc, bool live, params Eff[] effects)
        { Id = id; Side = side; Tier = tier; Title = title; Desc = desc; Live = live; Effects = effects; }
        public bool IsUnique { get { return Side == Side.Player && Tier == Tier.Prismatic; } }
        public string TierName { get { return Tier == Tier.Prismatic ? "PRISMATIC" : Tier == Tier.Gold ? "GOLD" : "SILVER"; } }
    }

    public static class Augments
    {
        public static readonly List<Augment> All = new List<Augment>(); // APPEND-ONLY: saves store augment INDEX+1, so never insert/reorder — new augments go at the end
        static Augments() { BuildPlayers(); BuildEnemies(); }
        public static Augment Find(string id) { return All.FirstOrDefault(a => a.Id == id); }
        public static List<Augment> Pool(Side side, Tier tier) { return All.Where(a => a.Side == side && a.Tier == tier && a.Live).ToList(); }
        public static int LiveCount { get { return All.Count(a => a.Live); } }

        const Side P = Side.Player, E = Side.Enemy;
        const Tier S1 = Tier.Silver, S2 = Tier.Gold, S3 = Tier.Prismatic;

        static void Add(string id, Side side, Tier tier, string title, string desc, bool live, params Eff[] fx)
        { All.Add(new Augment(id, side, tier, title, desc, live, fx)); }

        // === PLAYER TAX BREAKS ===
        static void BuildPlayers()
        {
            // SILVER — small, stackable
            Add("p_long_arm", P, S1, "Long Arm of the Taxman", "Grab Range +1.", true, new Eff(Kind.GrabRange, 1));
            Add("p_quiet_feet", P, S1, "Quiet Feet", "Walking and crouch-walking make no sound bubble (sprinting still does).", true, new Eff(Kind.QuietFeet, 1));
            Add("p_pocket_change", P, S1, "Pocket Change", "Enemy Valuables +$500 (team-wide).", true, new Eff(Kind.OrbValueFlat, 500));
            Add("p_duck_cover", P, S1, "Duck and Cover", "Crouch Rest +1: stamina regenerates while crouched.", true, new Eff(Kind.CrouchRest, 1));
            Add("p_light_pack", P, S1, "Light Pack", "Items in your beam turn and handle as if half their weight.", true, new Eff(Kind.LightPack, 0.5f));
            Add("p_cheap_legs", P, S1, "Cheap Legs", "+10 stamina.", true, new Eff(Kind.Stamina, 1));
            Add("p_thick_plating", P, S1, "Thick Plating", "+20 max health.", true, new Eff(Kind.Health, 1));
            Add("p_spring_heels", P, S1, "Spring Heels", "+12% walk speed.", true, new Eff(Kind.MoveSpeed, 0.12f));
            Add("p_steady_hands", P, S1, "Steady Hands", "Items in your beam take 50% less impact damage (and for 2s after you let go).", true, new Eff(Kind.SteadyHands, 0.5f));
            Add("p_bird_dog", P, S1, "Bird Dog", "Extraction points show as HUD markers through walls.", true, new Eff(Kind.HudExtraction, 1));
            Add("p_shop_stipend", P, S1, "Shop Stipend", "+$1,000 team money every shop visit.", true, new Eff(Kind.CurrencyPerShop, 1000));
            Add("p_sprinters_lung", P, S1, "Sprinter's Lung", "+10 stamina.", true, new Eff(Kind.Stamina, 1));
            Add("p_soft_landing", P, S1, "Soft Landing", "Fall, pit and environmental damage -25%.", true, new Eff(Kind.EnvHurtTaken, 0.25f));
            Add("p_battery_sip", P, S1, "Battery Sip", "Dead-head battery lasts ~14s longer.", true, new Eff(Kind.HeadBattery, 3));
            Add("p_scope_creep", P, S1, "Scope Creep", "Valuables within 10m show as HUD price tags through walls.", true, new Eff(Kind.HudValuables, 10));
            Add("p_tumble_tech", P, S1, "Tumble Tech", "Tumble Launch +1 force.", true, new Eff(Kind.TumbleLaunch, 1));
            Add("p_grabby", P, S1, "Grabby", "+1 grab strength (counts toward stun breakpoints).", true, new Eff(Kind.GrabStrength, 1));
            Add("p_quick_hands", P, S1, "Quick Hands", "Grab wind-up cut by 80%: your beam latches almost instantly.", true, new Eff(Kind.QuickHands, 1));
            Add("p_health_pack_hunter", P, S1, "Health Pack Hunter", "All healing you receive +50%.", true, new Eff(Kind.HealBonus, 0.5f));
            Add("p_tax_break", P, S1, "Tax Break", "5% of the quota overage is paid to the team at every extraction.", true, new Eff(Kind.SurplusBonus, 0.05f));

            // GOLD — changes how you play
            Add("p_mule", P, S2, "Mule", "Grab Strength +2, walk speed -12%.", true, new Eff(Kind.GrabStrength, 2), new Eff(Kind.MoveSpeed, -0.12f));
            Add("p_glass_cannonbot", P, S2, "Glass Cannonbot", "Grab Strength +4, enemy damage taken +25%.", true, new Eff(Kind.GrabStrength, 4), new Eff(Kind.HurtTaken, 0.25f)); // was Throw +2, but the vanilla Throw upgrade is unused by the game
            Add("p_rugrat_tax", P, S2, "Rugrat Tax", "Monsters drop +1 valuable on death (team-wide).", true, new Eff(Kind.KillExtraValuable, 1));
            Add("p_beam_team", P, S2, "Beam Team", "Grabbing a teammate heals both of you 3 HP/s.", true, new Eff(Kind.BeamTeam, 1));
            Add("p_gremlin", P, S2, "Gremlin", "Monsters' crouched-detection range -25% (team-wide).", true, new Eff(Kind.Gremlin, 1));
            Add("p_tax_evasion", P, S2, "Tax Evasion", "Every extraction payout +10% cash, team-wide (rounded to the nearest $1,000).", true, new Eff(Kind.ExtractionCashBonus, 0.1f));
            Add("p_orb_poker", P, S2, "Orb Poker", "Enemy Orbs: 25% worth triple, 10% pop when destroyed (team-wide).", true, new Eff(Kind.OrbPoker, 1));
            Add("p_tumble_weaponry", P, S2, "Tumble Weaponry", "Tumble impacts deal +30 damage to monsters within 3m.", true, new Eff(Kind.TumbleImpactDamage, 30, "3"));
            Add("p_second_wind", P, S2, "Second Wind", "Once per level, survive a lethal hit at 1 HP.", true, new Eff(Kind.AutoSurviveLevel, 1));
            Add("p_item_whisperer", P, S2, "Item Whisperer", "Items in your beam can't break from impact (and for 2s after you let go).", true, new Eff(Kind.ItemWhisperer, 1));
            Add("p_shoplifter", P, S2, "Shoplifter's Charm", "Shop prices 20% off (team-wide).", true, new Eff(Kind.ShopDiscount, 0.2f));
            Add("p_heavy_hitter", P, S2, "Heavy Hitter", "Grab Strength +2: grab-stun counts +2 vs monsters.", true, new Eff(Kind.GrabStrength, 2));
            Add("p_ghost_step", P, S2, "Ghost Step", "While you crouch, Peeper and Oogly can't see.", true, new Eff(Kind.GhostStep, 1));
            Add("p_big_spender", P, S2, "Big Spender", "Every $10,000 spent at the shop: +20 max health.", true, new Eff(Kind.SpenderHP, 10000));
            Add("p_head_start", P, S2, "Head Start", "A random small valuable is delivered to the truck at level start (team-wide).", true, new Eff(Kind.HeadStart, 1));
            Add("p_slingshot", P, S2, "Slingshot", "Light items you throw deal +50 impact damage in a 1.5m splash.", true, new Eff(Kind.Slingshot, 50, "1.5"));
            Add("p_trampoline", P, S2, "Trampoline", "Landing from a tumble gives one extra bounce.", true, new Eff(Kind.Trampoline, 1));
            Add("p_life_insurance", P, S2, "Life Insurance", "Your death pays the team $2,000.", true, new Eff(Kind.CurrencyOnDeath, 2000));
            Add("p_radio_silence", P, S2, "Radio Silence", "Extraction alarms pull monsters from half as far (team-wide).", true, new Eff(Kind.AlarmRadius, -0.5f));
            Add("p_hoarder", P, S2, "Hoarder's Instinct", "+10% haul value on everything extracted (team-wide).", true, new Eff(Kind.HaulValueBonus, 0.1f));

            // PRISMATIC — headliners, broken on purpose
            Add("p_zero_g", P, S3, "Zero-G Thursday", "Permanent Tumble Wings glide.", true, new Eff(Kind.TumbleWings, 1));
            Add("p_magnet", P, S3, "Magnet Semibot", "Press G: items within 5m fly toward you and cannot break in flight (10s cooldown).", true, new Eff(Kind.Magnet, 5));
            Add("p_nine_lives", P, S3, "Nine Lives", "3x per run, survive a lethal hit at 1 HP.", true, new Eff(Kind.AutoSurviveRun, 3));
            Add("p_taxman_favorite", P, S3, "Taxman's Favorite", "Shop prices half off, quota +25%.", true, new Eff(Kind.ShopDiscount, 0.5f), new Eff(Kind.Quota, 0.25f));
            Add("p_ghost_grabber", P, S3, "Ghost Grabber", "Your beam targets items and monsters through walls.", true, new Eff(Kind.GhostGrabber, 1));
            Add("p_swarm_keeper", P, S3, "Swarm Keeper", "Every Gnome drops +2 extra valuables.", true, new Eff(Kind.GnomeValuables, 2));
            Add("p_head_hopper", P, S3, "Head Hopper", "As a dead head, press G to detonate: 100 damage to monsters within 4m (20s cooldown).", true, new Eff(Kind.HeadHopper, 100));
            Add("p_antiovercharge", P, S3, "Anti-Overcharge", "Your grabber never overcharges.", true, new Eff(Kind.AntiOvercharge, 1));
            Add("p_pocket_dimension", P, S3, "Adrenaline", "+35% move speed while below half health.", true, new Eff(Kind.Adrenaline, 0.35f));
            Add("p_duck_god", P, S3, "Rubber Duck God", "Your rubber duck's quack knocks down every monster within 20m (60s cooldown).", true, new Eff(Kind.DuckGod, 1));
            Add("p_vault_runner", P, S3, "Phase Sprint", "Sprint speed +40% and +20 stamina.", true, new Eff(Kind.SprintSpeed, 2), new Eff(Kind.Stamina, 2));
            Add("p_midas_beam", P, S3, "Midas Beam", "Items you hold for 10s gain +25% value (banked at extraction).", true, new Eff(Kind.MidasBeam, 10, "1.25"));
            Add("p_strength_20", P, S3, "Strength 20", "+20 grab strength: stun-grab anything.", true, new Eff(Kind.GrabStrength, 20));
            Add("p_healing_beam", P, S3, "Healing Beam", "Grabbing a teammate heals them 10 HP/s.", true, new Eff(Kind.HealingBeam, 1));
            Add("p_explosive_personality", P, S3, "Explosive Personality", "Tumble impacts create a 100 damage shockwave within 4m.", true, new Eff(Kind.TumbleImpactDamage, 100, "4"));
            Add("p_cart_holding", P, S3, "Heavy Lifter", "Grab Strength +10 and Tumble Launch +2: you lift anything alone.", true, new Eff(Kind.GrabStrength, 10), new Eff(Kind.TumbleLaunch, 2));
            Add("p_phase_walker", P, S3, "Blink", "Press H to teleport 6m forward (15s cooldown, stops at walls).", true, new Eff(Kind.Blink, 6));
            Add("p_repo_man", P, S3, "Repo Man", "Enemy Orbs within 15m drift toward you.", true, new Eff(Kind.OrbMagnet, 1));
            Add("p_second_skeleton", P, S3, "Second Skeleton", "Revive at full HP instead of 1.", true, new Eff(Kind.FullRevive, 1));
            Add("p_taxman_kin", P, S3, "Taxman's Kin", "Quota -30%, but you start each level at 50 HP.", true, new Eff(Kind.Quota, -0.3f), new Eff(Kind.StartHurt, 50));
        }

        // === ENEMY AUDITS (one level each) ===
        static void BuildEnemies()
        {
            // SILVER
            Add("e_sharp_eyes", E, S1, "Sharp Eyes", "Monster sight range +20% this level.", true, new Eff(Kind.EnemyVision, 0.2f));
            Add("e_light_sleepers", E, S1, "Light Sleepers", "Noises carry 20% farther to monsters this level.", true, new Eff(Kind.EnemyHearing, 0.2f));
            Add("e_thick_skin", E, S1, "Thick Skin", "Monsters +10% HP this level.", true, new Eff(Kind.EnemyHP, 0.1f));
            Add("e_faster_legs", E, S1, "Faster Legs", "Monsters +10% speed this level.", true, new Eff(Kind.EnemySpeed, 0.1f));
            Add("e_long_fuse", E, S1, "Long Fuse", "Monsters linger 20% longer before leaving.", true, new Eff(Kind.DespawnLinger, 0.2f));
            Add("e_pack_tactics", E, S1, "Pack Tactics", "10% chance monsters arrive in pairs this level.", true, new Eff(Kind.SpawnDuplicate, 0.1f));
            Add("e_heavy_hitters", E, S1, "Heavy Hitters", "Monster damage +10% this level.", true, new Eff(Kind.EnemyDamage, 0.1f));
            Add("e_cold_blooded", E, S1, "Cold Blooded", "Monsters move 10% faster this level.", true, new Eff(Kind.EnemySpeed, 0.1f));
            Add("e_wide_eyes", E, S1, "Wide Eyes", "Monster sight range +10% this level.", true, new Eff(Kind.EnemyVision, 0.1f));
            Add("e_shrinking_orbs", E, S1, "Shrinking Orbs", "Enemy Valuables -$500 this level.", true, new Eff(Kind.OrbValueFlat, -500));
            Add("e_loud_alarms", E, S1, "Loud Alarms", "Extraction alarms pull monsters from 20% farther.", true, new Eff(Kind.AlarmRadius, 0.2f));
            Add("e_sensitive_ears", E, S1, "Sensitive Ears", "Sprint noise bubbles +20% radius this level.", true, new Eff(Kind.EnemyHearing, 0.2f));
            Add("e_tough_orbs", E, S1, "Tough Orbs", "Enemy Orbs take 2 hits to destroy this level.", true, new Eff(Kind.OrbTough, 1));
            Add("e_sturdy_bones", E, S1, "Sturdy Bones", "Heavy knockdowns on monsters become medium ones this level.", true, new Eff(Kind.SturdyBones, 1));
            Add("e_night_vision", E, S1, "Night Vision", "Monster sight range +10% this level.", true, new Eff(Kind.EnemyVision, 0.1f));
            Add("e_tough_hide", E, S1, "Tough Hide", "Monsters need 50% more force to grab-stun this level.", true, new Eff(Kind.GrabForceMult, 0.5f));
            Add("e_sneaky_spawns", E, S1, "Sneaky Spawns", "Monsters first appear near an extraction point half the time this level.", true, new Eff(Kind.SpawnNearExtraction, 0.5f));
            Add("e_relentless", E, S1, "Relentless", "Lost monsters search a 20% wider area this level.", true, new Eff(Kind.InvestigateRange, 0.2f));
            Add("e_rubber_legs", E, S1, "Rubber Legs", "Monsters recover from stumbles 20% faster this level.", true, new Eff(Kind.StunResetSpeed, 0.2f));
            Add("e_sharp_teeth", E, S1, "Sharp Teeth", "Snatchers (Rugrats) hit 25% harder this level.", true, new Eff(Kind.EnemyDamageByName, 0.25f, "snatcher"));

            // GOLD
            Add("e_duck_season", E, S2, "Duck Season", "30% of monsters this level are Ducks.", true, new Eff(Kind.SpawnReplace, 0.3f, "duck"));
            Add("e_rugrat_rent", E, S2, "Rugrat Rent", "Every Snatcher (Rugrat) spawns holding a valuable this level.", true, new Eff(Kind.SnatcherRent, 1));
            Add("e_twin_trouble", E, S2, "Twin Trouble", "25% chance monsters spawn in pairs this level.", true, new Eff(Kind.SpawnDuplicate, 0.25f));
            Add("e_overcharged", E, S2, "Overcharged", "Grabbers overcharge while monsters are near, this level.", true, new Eff(Kind.EnemyOvercharge, 1));
            Add("e_loud_neighbors", E, S2, "Loud Neighbors", "Extraction alarms pull monsters from twice as far this level.", true, new Eff(Kind.AlarmRadius, 1f));
            Add("e_speedrun_sunday", E, S2, "Speedrun Sunday", "Monsters +20% speed, quota -20% this level.", true, new Eff(Kind.EnemySpeed, 0.2f), new Eff(Kind.Quota, -0.2f));
            Add("e_gnome_horde", E, S2, "Gnome Horde", "Gnome count x2 this level (brings 2 if there are none).", true, new Eff(Kind.SpawnMultiply, 2, "gnome"));
            Add("e_blind_rage", E, S2, "Blind Rage", "Monsters move 20% faster for 5s after being hurt this level.", true, new Eff(Kind.BlindRage, 0.2f));
            Add("e_second_shift", E, S2, "Second Shift", "+1 monster from each danger pool this level.", true, new Eff(Kind.SpawnExtra, 1));
            Add("e_bounty_hunters", E, S2, "Bounty Hunters", "A Headman spawns at level start.", true, new Eff(Kind.SpawnForce, 0, "headman"));
            Add("e_clown_parade", E, S2, "Clown Parade", "+2 Clowns this level.", true, new Eff(Kind.SpawnForce, 0, "clown+clown"));
            Add("e_hearing_aids", E, S2, "Hearing Aids", "All monsters hear twice as far this level.", true, new Eff(Kind.EnemyHearing, 1f));
            Add("e_eye_sky", E, S2, "Eye in the Sky", "Peeper stare damage x2 this level.", true, new Eff(Kind.EnemyDamageByName, 1f, "peeper"), new Eff(Kind.EnemyDamageByName, 1f, "ceiling"));
            Add("e_shadow_games", E, S2, "Shadow Games", "Shadow Child count x2 this level (brings 2 if there are none).", true, new Eff(Kind.SpawnMultiply, 2, "shadow"));
            Add("e_heart_attack", E, S2, "Hard Targets", "Headmen, Robes and Slow Walkers get +100% HP this level. Any that is not on the map is sent in.", true, new Eff(Kind.EnemyHPByName, 1f, "head"), new Eff(Kind.EnemyHPByName, 1f, "robe"), new Eff(Kind.EnemyHPByName, 1f, "slow walker"));
            Add("e_explosive_temper", E, S2, "Explosive Temper", "Banger explosions are 50% bigger this level.", true, new Eff(Kind.ExplosionSize, 0.5f));
            Add("e_rugrat_riot", E, S2, "Rugrat Riot", "+50% Rugrats this level (brings 2 if there are none).", true, new Eff(Kind.SpawnMultiply, 1.5f, "rugrat"));
            Add("e_cold_storage", E, S2, "Cold Storage", "No health packs this level.", true, new Eff(Kind.NoHealthPacks, 1));
            Add("e_tar_pit", E, S2, "Tar Pit", "Players 10% slower while carrying very heavy items this level.", true, new Eff(Kind.CarryHeavy, 0.1f));
            Add("e_static_field", E, S2, "Static Field", "Grabber range -20% this level.", true, new Eff(Kind.GrabberRangeDebuff, 0.2f));

            // PRISMATIC
            Add("e_huntsman_day_off", E, S3, "Huntsman's Day Off", "All monsters blind this level, but their count x2.", true, new Eff(Kind.Blind, 1), new Eff(Kind.SpawnDuplicate, 1f));
            Add("e_gambit_casino", E, S3, "Gambit Casino", "Every monster hit: 10% chance to set you to 1 HP.", true, new Eff(Kind.Gambit, 0.1f));
            Add("e_headman_parade", E, S3, "Headman Parade", "+1 Headman and +1 Loom this level.", true, new Eff(Kind.SpawnForce, 0, "headman+loom"));
            Add("e_everything_explodes", E, S3, "Everything Explodes", "Enemy Orbs detonate when destroyed this level.", true, new Eff(Kind.OrbsExplode, 1));
            Add("e_trudge_sim", E, S3, "Trudge Simulator", "Monsters +500% HP, quota -25% this level.", true, new Eff(Kind.EnemyHP, 5f), new Eff(Kind.Quota, -0.25f));
            Add("e_loom_everywhere", E, S3, "Full Disclosure", "Every monster always knows where you are this level.", true, new Eff(Kind.Omniscient, 1));
            Add("e_reaper_rush", E, S3, "Reaper Rush", "A Reaper hunts from level start.", true, new Eff(Kind.SpawnForce, 0, "reaper"));
            Add("e_hazmat", E, S3, "Loot Goblins", "Every monster arrives holding a valuable, but monster damage +50% this level.", true, new Eff(Kind.SpawnHoldingValuable, 1), new Eff(Kind.EnemyDamage, 0.5f));
            Add("e_clown_car", E, S3, "Clown Car", "Every monster this level is a Clown.", true, new Eff(Kind.SpawnReplace, 1f, "clown"));
            Add("e_hug_it_out", E, S3, "Hug It Out", "Every monster arrives with a Heart Hugger escort this level.", true, new Eff(Kind.HugItOut, 1));
            Add("e_double_trouble", E, S3, "Double Trouble", "Every monster has a twin this level.", true, new Eff(Kind.SpawnDuplicate, 1f));
            Add("e_enforcers", E, S3, "Taxman's Enforcers", "Monster damage +100% this level.", true, new Eff(Kind.EnemyDamage, 1f));
            Add("e_gnome_apocalypse", E, S3, "Gnome Apocalypse", "Gnome count x5 this level (brings 5 if there are none).", true, new Eff(Kind.SpawnMultiply, 5, "gnome"));
            Add("e_hide_seek", E, S3, "Hide and Seek", "Monsters are invisible until they are hunting someone this level.", true, new Eff(Kind.HideSeek, 1));
            Add("e_speed_demon", E, S3, "Speed Demon", "All monsters +50% speed this level.", true, new Eff(Kind.EnemySpeed, 0.5f));
            Add("e_heavy_gravity", E, S3, "Heavy Gravity", "Jump height halved this level.", true, new Eff(Kind.PlayerJumpDebuff, 0.5f));
            Add("e_instant_alarm", E, S3, "Instant Alarm", "Every extraction point opens and alarms the moment someone leaves the truck.", true, new Eff(Kind.InstantAlarm, 1));
            Add("e_apex_council", E, S3, "Apex Council", "3 Apex Predators this level.", true, new Eff(Kind.SpawnForce, 0, "apex+apex+apex"));
            Add("e_mind_games", E, S3, "Mind Games", "Mentalist count x3 this level (brings 3 if there are none).", true, new Eff(Kind.SpawnMultiply, 3, "mentalist"));
            Add("e_final_boss", E, S3, "Final Boss", "Loom + Headman + Clown + Trudge from the start.", true, new Eff(Kind.SpawnForce, 0, "loom+headman+clown+trudge"));
        }
    }
}
