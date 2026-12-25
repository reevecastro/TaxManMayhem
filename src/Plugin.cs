// === PURPOSE: Taxman Mayhem core — BepInEx plugin, run state, Photon property sync, Taxman announcer ===
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System.IO;
using Photon.Pun;
using Photon.Realtime;
using ExitGames.Client.Photon;
using UnityEngine;

namespace TaxmanMayhem
{
    public enum Phase { Idle, Awaiting, Resolved }

    // === RUN STATE (lives for the session; rebuilt per run) ===
    public class RunState
    {
        public bool InRun;
        public Phase Phase;
        public int Level, OffersLevel = -1, ResolvedLevel = -1, LevelSeen;
        public Tier LastTier = Tier.Gold; // sentinel: 'Gold' = no screen yet (so level 1 may roll Silver)
        public float LevelSeenAt;
        public float ResolvedAt;
        public Tier Tier;
        public string Order = "Open", PickerSteam = "", Mode = "Roulette", RunToken = "";
        public List<Augment> EnemyCandidates = new List<Augment>();
        public Dictionary<string, List<Augment>> Offers = new Dictionary<string, List<Augment>>();
        public Dictionary<string, List<Augment>> Owned = new Dictionary<string, List<Augment>>(); // steamId -> augments
        public List<Augment> Audits = new List<Augment>();                                       // current level only
        public List<Augment> Standing = new List<Augment>();                                     // Audit Memory: audits that persist across levels
        public string AuditMemoryMode = "";                                                      // host's AuditMemory as received through results (clients)
        // BACK TAXES: catch-up drafts for players who missed earlier levels (dealt by the host after the main draft resolves)
        public int BackTaxRound;                      // >0 while a catch-up round is on the table (monotonic per run: it names the pick key)
        public string BackTaxSteam = "";             // the player being caught up
        public int BackTaxForLevel;                   // the missed level this round files paperwork for
        public Tier BackTaxTier;                      // the tier that level actually rolled
        public int BackTaxPending;                    // host: level whose resolution just asked for a catch-up sweep
        public readonly Queue<Tuple<string, int, Tier>> BackTaxQueue = new Queue<Tuple<string, int, Tier>>();
        public readonly Dictionary<int, int> LevelTier = new Dictionary<int, int>();   // host: level -> tier rolled
        public HashSet<string> AppliedResults = new HashSet<string>();
        public readonly HashSet<string> UsedAudits = new HashSet<string>(); // audits already filed this run (extras avoid repeats)
        public bool Picked, EnemyPicked;
        public int PickIndex = -1, EnemyPickIndex = -1;
        public float Deadline;
        public float DeadlineLeft { get { return Mathf.Max(0f, Deadline - Time.time); } }

        // enemy-side modifiers (level scoped)
        public float HPMult = 1f, SpeedMult = 1f, VisionMult = 1f, HearingMult = 1f, DamageMult = 1f, GambitChance = 0f, QuotaMult = 1f;
        public bool Blind, Omniscient;
        // audit-level (reset each level)
        public float DespawnLinger, AuditAlarmMult = 1f; public bool EnemyOvercharge, OrbsExplode, CarryHeavy;
        public Dictionary<string, float> EnemyDmgByName = new Dictionary<string, float>();
        // team-wide player passives (recomputed from ownership each level)
        public float PlayerAlarmMult = 1f, CrouchVisionMult = 1f, ExtractionCashBonus, HaulBonus, ShopDiscount;
        public int GnomeValuables;
        public HashSet<ValuableObject> HaulBoosted = new HashSet<ValuableObject>();
        public bool ShopDiscountApplied;
        public float AlarmMult { get { return PlayerAlarmMult * AuditAlarmMult; } }
        // local-player flags
        public bool QuietFeet, BeamTeam, HealingBeam, GhostStep, OrbMagnet, AntiOvercharge, CarrySlowActive;
        public float TumbleDmg, TumbleRadius = 3f, TumbleCooldown, HealAccum, OverchargeTimer, OrbTimer;
        public float CarrySlowFactor = 1f;
        // v3 hook set
        public float SteadyHands, SurplusBonus, PlayerOrbFlat, AuditOrbFlat; public bool ItemWhisperer, HudExtraction, HudValuables, HeadStart, Trampoline, GhostGrabber, DuckGod, OrbPoker;
        public float HudValuableRadius = 10f, DuckCooldown, PrevTumbleVy; public bool BouncedThisTumble;
        public bool SturdyBones, BlindRage, InstantAlarm, NoHealthPacks, AlarmActivated, HealthPacksCleared, HeadStartDelivered, OriginalMaskStored, SurplusPaidThisExtraction;
        public int OriginalGrabMask;
        public Dictionary<PhysGrabObject, float[]> FragRestore = new Dictionary<PhysGrabObject, float[]>();
        public Dictionary<Animator, float> RageAnimators = new Dictionary<Animator, float>();
        // v4 hook set
        public static int ActSeq;                                   // host-bridge request counter (tm_act)
        public readonly Dictionary<int, int> ActSeen = new Dictionary<int, int>(); // host: last executed request id per actor
        public float BaseMoveSpeed; // pristine playerOriginalMoveSpeed captured once per run (walk-speed augments are baked into the base from this)
        public float LightPack, ExplosionSize, StunResetSpeed, GrabForceMult, InvestigateRange, SpawnNearExtraction, MidasSeconds = 10f, MidasMult = 1.25f;
        public bool HideSeek, OrbTough, Midas;
        public Dictionary<GrabForce, float> GrabForceOriginal = new Dictionary<GrabForce, float>();
        public HashSet<EnemyValuable> OrbHitOnce = new HashSet<EnemyValuable>();
        public Dictionary<EnemyParent, Renderer[]> HideRenderers = new Dictionary<EnemyParent, Renderer[]>();
        public Dictionary<int, float> MidasHeld = new Dictionary<int, float>();
        public HashSet<int> MidasMarked = new HashSet<int>();
        public HashSet<int> MidasBoosted = new HashSet<int>();
        public HashSet<EnemyParent> EnemySetupDone = new HashSet<EnemyParent>();
        // v5 hook set
        public bool QuickHands, Slingshot, HeadHopper, Adrenaline, Blink, AdrenalineActive;
        public float SlingshotBonus, HeadHopperDmg = 100f, AdrenalineBonus, BlinkDistance = 6f, HeadCooldown, BlinkCooldown, SlingsRadius = 1.5f;
        public Dictionary<PhysGrabObject, float> RecentlyHeld = new Dictionary<PhysGrabObject, float>(), SlingCooled = new Dictionary<PhysGrabObject, float>();
        public Dictionary<string, float> EnemyHPByName = new Dictionary<string, float>();
        public bool SpawnHoldingValuable, SnatcherRent, HugItOut; public string HuggerPath; public bool HuggerResolved;
        public bool QuotaApplied;
        public Queue<EnemySetup> ForcedQueue = new Queue<EnemySetup>();
        public Queue<EnemySetup> DupQueue = new Queue<EnemySetup>();
        public HashSet<EnemyVision> VisionDone = new HashSet<EnemyVision>();
        public readonly Dictionary<PhysGrabObject, float[]> MagnetShieldOrig = new Dictionary<PhysGrabObject, float[]>(); // Magnet Semibot shield: item -> its own fragility values
        public readonly Dictionary<PhysGrabObject, float> MagnetShieldUntil = new Dictionary<PhysGrabObject, float>();  // item -> shield expiry (Time.time)
        public readonly Dictionary<EnemyParent, EnemyVision[]> VisionCache = new Dictionary<EnemyParent, EnemyVision[]>(); // per-frame lookup cache

        // player-side custom (local player only unless noted)
        public int SurviveLevel, SurviveRun;
        public bool FullRevive, Magnet, SpenderHP, WasDead;
        public float HurtTaken = 1f, EnvHurtTaken = 1f, HealBonus = 1f, MagnetCooldown;
        public float GrabRangeDelta, JumpDebuffFactor = 1f;
        public int SpendAccum, LastCurrency = -1;
        public bool WasShop, WasShopAnnounced;
        public Dictionary<string, bool> DeadWatch = new Dictionary<string, bool>();

        public void ResetRun()
        {
            InRun = false; Phase = Phase.Idle; OffersLevel = -1; ResolvedLevel = -1; LastTier = Tier.Gold;
            Offers.Clear(); Owned.Clear(); Audits.Clear(); AppliedResults.Clear();
            PickerSteam = ""; EnemyCandidates.Clear();
            ResetLevelMods();
            SurviveRun = 0; FullRevive = false; Magnet = false; SpenderHP = false;
            HurtTaken = EnvHurtTaken = HealBonus = 1f; SpendAccum = 0; LastCurrency = -1; WasShop = false; DeadWatch.Clear();
            PlayerAlarmMult = CrouchVisionMult = 1f; ExtractionCashBonus = HaulBonus = ShopDiscount = 0f; GnomeValuables = 0; Effects.KillExtraValuable = 0; Effects.UsedRun = 0;
            QuietFeet = BeamTeam = HealingBeam = GhostStep = OrbMagnet = AntiOvercharge = false; TumbleDmg = 0f; ShopDiscountApplied = false;
            BackTaxRound = 0; BackTaxSteam = ""; BackTaxForLevel = 0; BackTaxPending = 0; BackTaxQueue.Clear(); LevelTier.Clear(); Standing.Clear(); AuditMemoryMode = ""; UsedAudits.Clear();
            SteadyHands = SurplusBonus = PlayerOrbFlat = 0f; ItemWhisperer = HudExtraction = HudValuables = HeadStart = Trampoline = GhostGrabber = DuckGod = OrbPoker = false; DuckCooldown = 0f;
            LightPack = 0f; Midas = false;
            QuickHands = Slingshot = HeadHopper = Adrenaline = Blink = false; SlingshotBonus = 0f; AdrenalineBonus = 0f;
            Effects.ResetGrabMask(); BaseMoveSpeed = 0f; ActSeen.Clear();
        }

        // clears everything scoped to one level; reverts temporary debuffs
        public void ResetLevelMods()
        {
            var local = SemiFunc.PlayerAvatarLocal();
            if (local != null && local.physGrabber != null && Mathf.Abs(GrabRangeDelta) > 0.0001f)
            {
                local.physGrabber.grabRange -= GrabRangeDelta;
                GrabRangeDelta = 0f;
            }
            if (PlayerController.instance != null && Mathf.Abs(JumpDebuffFactor - 1f) > 0.0001f)
            {
                PlayerController.instance.JumpForce /= JumpDebuffFactor;
                JumpDebuffFactor = 1f;
            }
            HPMult = SpeedMult = VisionMult = HearingMult = DamageMult = QuotaMult = 1f; GambitChance = 0f;
            Blind = Omniscient = false; QuotaApplied = false;
            DespawnLinger = 0f; AuditAlarmMult = 1f; EnemyOvercharge = OrbsExplode = CarryHeavy = false; EnemyDmgByName.Clear();
            CarrySlowActive = false; CarrySlowFactor = 1f; // speed is enforced from the base every frame (Effects.Tick) TumbleCooldown = 0f; OverchargeTimer = 0f;
            SturdyBones = BlindRage = InstantAlarm = NoHealthPacks = false; AlarmActivated = HealthPacksCleared = HeadStartDelivered = SurplusPaidThisExtraction = false; AuditOrbFlat = 0f;
            ForcedQueue.Clear(); DupQueue.Clear(); VisionDone.Clear(); VisionCache.Clear(); HaulBoosted.Clear();
            Effects.MagnetShieldClear();
            // restore fragility edits on anything still held
            foreach (var kv in FragRestore) { var d = Effects.Detector(kv.Key); if (d != null) { d.fragilityMultiplier = kv.Value[0]; d.impactFragilityMultiplier = kv.Value[1]; } }
            FragRestore.Clear();
            // restore shared GrabForce assets + hidden renderers
            foreach (var kv in GrabForceOriginal) if (kv.Key != null) kv.Key.amount = kv.Value;
            GrabForceOriginal.Clear();
            foreach (var kv in HideRenderers) foreach (var r in kv.Value) if (r != null) r.enabled = true;
            HideRenderers.Clear(); OrbHitOnce.Clear(); EnemySetupDone.Clear();
            ExplosionSize = StunResetSpeed = GrabForceMult = InvestigateRange = SpawnNearExtraction = 0f; HideSeek = OrbTough = false;
            EnemyHPByName.Clear(); SpawnHoldingValuable = SnatcherRent = HugItOut = false; HuggerPath = null; HuggerResolved = false;
            RecentlyHeld.Clear(); SlingCooled.Clear(); HeadCooldown = BlinkCooldown = 0f;
            AdrenalineActive = false;
            MidasMarked.Clear(); MidasBoosted.Clear(); MidasHeld.Clear();
            if (TMPlugin.IsMP && PhotonNetwork.LocalPlayer != null) PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "tm_midas", new int[0] } });
            Audits.Clear(); SurviveLevel = 0; Picked = EnemyPicked = false; PickIndex = EnemyPickIndex = -1;
        }

        public void BeginLevel(int level)
        {
            ResetLevelMods();
            Level = level; Picked = false; EnemyPicked = false; PickIndex = -1; EnemyPickIndex = -1;
            Phase = Phase.Awaiting;
        }

        public List<Augment> OwnedOf(string steamId)
        {
            List<Augment> list;
            if (!Owned.TryGetValue(steamId, out list)) { list = new List<Augment>(); Owned[steamId] = list; }
            return list;
        }
    }

    // === TAXMAN VOICE — types lines on the truck monitor ===
    public static class Taxman
    {
        struct Line { public string Text; public float Next; public int Tries; }
        static readonly List<Line> _queue = new List<Line>();

        public static void Say(string text)
        {
            if (TMPlugin.TaxmanLines.Value.StartsWith("S")) return;
            if (TMPlugin.TaxmanLines.Value.StartsWith("A") && !text.StartsWith("AUDIT")) return;
            _queue.Add(new Line { Text = text, Next = 0f });
        }

        public static void Tick()
        {
            if (_queue.Count == 0) return;
            var screen = TruckScreenText.instance;
            if (screen == null || screen.textMesh == null) return;
            var line = _queue[0];
            if (Time.time < line.Next) return;
            string tagged = SemiFunc.EmojiText(line.Text);
            if (screen.textMesh.text.Contains(tagged)) { _queue.RemoveAt(0); return; } // already on screen
            if (line.Tries >= 20) { _queue.RemoveAt(0); return; }
            screen.MessageSendCustom("", line.Text, 0);
            line.Tries++; line.Next = Time.time + 3f;
            _queue[0] = line;
        }
    }

    [BepInPlugin(Guid, Name, Version)]
    public class TMPlugin : BaseUnityPlugin, IInRoomCallbacks, IMatchmakingCallbacks, IConnectionCallbacks
    {
        public const string Guid = "reeve.taxmanmayhem";
        public const string Name = "Taxman Mayhem";
        public const string Version = "1.6.13";
        public static TMPlugin Instance;
        public static ManualLogSource Log;
        public static RunState S = new RunState();
        Harmony _harmony;
        float _poll;

        public static ConfigEntry<bool> Enabled, ShowHud;
        public static ConfigEntry<string> DraftOrder, EnemyDraft, EnemyAggression, TierOdds, TaxmanLines, AuditMemory;
        public static ConfigEntry<int> AutoPickSeconds;
        public static ConfigEntry<string> InspectKey;

        public void Awake()
        {
            Instance = this; Log = Logger;
            Enabled = Config.Bind("1. General", "Enabled", true, "Master switch for the Tax Break draft.");
            DraftOrder = Config.Bind("2. Draft", "Order", "Open", "Open = audit preview first, then pick. Blind = pick first, audit reveals after.");
            EnemyDraft = Config.Bind("2. Draft", "EnemyDraft", "Roulette", "Roulette / Nemesis (least Tax Breaks picks the audit) / TaxmansChoice (most picks).");
            EnemyAggression = Config.Bind("2. Draft", "EnemyAggression", "Equal", "Equal / Mayhem (enemies get one extra audit) / Off (no audits).");
            AuditMemory = Config.Bind("2. Draft", "AuditMemory", "StatOnly", "Off = every audit dies with its level. StatOnly = numeric audits (HP/speed/vision/hearing/damage...) persist for the whole run; spawn-list audits expire. Full = everything persists; spawn-list audits replace each other. Host setting.");
            AutoPickSeconds = Config.Bind("2. Draft", "AutoPickSeconds", 45, "Seconds before the Taxman picks on an idle player's behalf.");
            InspectKey = Config.Bind("3. Taxman", "InspectKey", "L", "Hold this key to open the ledger: every player's Tax Breaks + the current Audit, with descriptions (InputSystem key name). Tab is the game's map key, so it is not used.");
            if (string.Equals(InspectKey.Value, "Tab", StringComparison.OrdinalIgnoreCase)) { InspectKey.Value = "L"; Config.Save(); } // migrate the old default off the map key
            TierOdds = Config.Bind("2. Draft", "TierOdds", "60/35/5,40/45/15,20/45/35,0/45/55,0/30/70", "Tier odds per level, silver/gold/prismatic % (Mayhem rule: one random tier per screen for the WHOLE lobby, first two screens can't both be Silver). Last row repeats.");
            TaxmanLines = Config.Bind("3. Taxman", "Lines", "All", "All / AuditsOnly / Silent.");
            ShowHud = Config.Bind("3. Taxman", "Hud", true, "Show Tax Break receipts and the current audit on screen.");

            _harmony = new Harmony(Guid);
            _harmony.PatchAll();
            PhotonNetwork.AddCallbackTarget(this);
            DontDestroyOnLoad(gameObject);
            Log.LogInfo("Taxman Mayhem " + Version + " loaded — " + Augments.All.Count(a => a.Live) + " live augments.");
        }

        public void OnDestroy()
        {
            PhotonNetwork.RemoveCallbackTarget(this);
            if (_harmony != null) _harmony.UnpatchSelf();
        }

        public static string LocalSteam { get { var p = SemiFunc.PlayerAvatarLocal(); return p == null ? "" : SemiFunc.PlayerGetSteamID(p); } }
        public static bool IsMP { get { return SemiFunc.IsMultiplayer() && PhotonNetwork.CurrentRoom != null; } }
        public static bool IsHost { get { return SemiFunc.IsMasterClientOrSingleplayer(); } }

        // === MAIN LOOP ===
        void Update()
        {
            if (!Enabled.Value) return;
            Taxman.Tick();
            Effects.Tick();
            Effects.SpendTick();
            _poll += Time.deltaTime;
            if (_poll < 0.5f) return;
            _poll = 0f;
            DraftPoll();
        }

        void OnGUI()
        {
            if (Enabled.Value) DraftUI.Draw();
        }

        // Mayhem rule: one random tier per screen for the whole lobby; first two screens can't both be Silver.
        static float[][] _oddsCache; static string _oddsSource;
        static float[][] ParseOdds()
        {
            if (_oddsCache != null && _oddsSource == TierOdds.Value) return _oddsCache;
            var rows = new List<float[]>();
            foreach (var row in TierOdds.Value.Split(','))
            {
                var p = row.Trim().Split('/');
                if (p.Length < 3) continue;
                float a, b, c;
                if (float.TryParse(p[0].Trim(), out a) && float.TryParse(p[1].Trim(), out b) && float.TryParse(p[2].Trim(), out c)) rows.Add(new[] { a, b, c });
            }
            if (rows.Count == 0) rows.Add(new[] { 85f, 15f, 0f });
            _oddsCache = rows.ToArray(); _oddsSource = TierOdds.Value;
            return _oddsCache;
        }
        public static Tier RollTier(int level)
        {
            var rows = ParseOdds();
            var row = rows[Mathf.Clamp(level - 1, 0, rows.Length - 1)];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                float total = Mathf.Max(1f, row[0] + row[1] + row[2]);
                float r = (float)_rng.NextDouble() * total;
                Tier tier = r < row[0] ? Tier.Silver : (r < row[0] + row[1] ? Tier.Gold : Tier.Prismatic);
                if (tier == Tier.Silver && level <= 2 && S.LastTier == Tier.Silver) continue; // Mayhem guarantee: first two screens never both Silver
                S.LastTier = tier;
                return tier;
            }
            S.LastTier = Tier.Gold;
            return Tier.Gold;
        }

        // === DRAFT TRIGGER ===
        void DraftPoll()
        {
            var gd = GameDirector.instance;
            // A run ends only at the menu/lobby. Scene transitions null out the directors for a few frames and the
            // gameState is per-level (Load/Start/Main/Outro/Result/End) — neither may wipe the run. Just wait for them.
            var rmNow = RunManager.instance;
            if (gd == null || rmNow == null || rmNow.levelCurrent == null) return;
            if (SemiFunc.MenuLevel())
            {
                if (S.InRun) { Log.LogInfo("Taxman Mayhem: run reset — back at menu level " + rmNow.levelCurrent.name); S.ResetRun(); }
                return;
            }
            var rm = RunManager.instance;
            if (rm == null || rm.levelCurrent == null) return;

            if (SemiFunc.RunIsShop())
            {
                Effects.ShopTick();
                S.WasShop = true;
                return;
            }
            if (SemiFunc.IsLevelArena(rm.levelCurrent) || SemiFunc.IsLevelShop(rm.levelCurrent)) return;
            if (rm.levels == null || !rm.levels.Contains(rm.levelCurrent)) return;
            if (S.WasShop) { S.WasShop = false; S.LastCurrency = -1; Effects.LeftShop(); }

            if (!S.InRun) { S.InRun = true; S.RunToken = IsHost ? Path.GetRandomFileName().Replace(".", "").Substring(0, 6) : ""; } // new run = new token (stale picks from a previous run can never match)
            RegisterSaveDicts();
            if (SaveLoaded) RebuildFromSave(); // continued from a save: Tax Breaks come back before the draft logic runs
            int level = rm.levelsCompleted + 1;
            if (S.LevelSeen != level) { S.LevelSeen = level; S.LevelSeenAt = Time.time; }

            bool inTruck = SemiFunc.PlayersAllInTruck();
            bool overdue = Time.time - S.LevelSeenAt > 90f;
            if (IsHost && S.Phase != Phase.Awaiting)
            {
                if (S.BackTaxPending > 0) { int pl = S.BackTaxPending; S.BackTaxPending = 0; if (pl == level) HostQueueBackTaxes(level); }
                if (S.BackTaxRound > 0) HostBackTaxCheck(level);
            }

            if (S.Phase == Phase.Idle && S.ResolvedLevel != level && S.OffersLevel != level && IsHost && (inTruck || overdue))
                HostStartDraft(level);

            if (S.Phase == Phase.Awaiting && IsHost)
                HostResolveCheck(level);

            // HUD banner expiry
            if (S.Phase == Phase.Resolved && Time.time - S.ResolvedAt > 25f) S.Phase = Phase.Idle;
        }

        // === HOST: build offers ===
        static readonly System.Random _rng = new System.Random();
        static readonly HashSet<string> _autoPicked = new HashSet<string>();
        static List<Augment> PickDistinct(List<Augment> pool, int n, Func<Augment, bool> exclude = null)
        {
            var src = pool.Where(a => exclude == null || !exclude(a)).ToList();
            if (src.Count == 0) src = pool.ToList(); // pool exhausted: allow repeats
            var result = new List<Augment>();
            while (result.Count < n && src.Count > 0)
            {
                int i = _rng.Next(src.Count);
                result.Add(src[i]); src.RemoveAt(i);
            }
            return result;
        }

        void HostStartDraft(int level)
        {
            S.BeginLevel(level);
            var playerPools = new[] { Augments.Pool(Side.Player, Tier.Silver), Augments.Pool(Side.Player, Tier.Gold), Augments.Pool(Side.Player, Tier.Prismatic) };
            var enemyPools = new[] { Augments.Pool(Side.Enemy, Tier.Silver), Augments.Pool(Side.Enemy, Tier.Gold), Augments.Pool(Side.Enemy, Tier.Prismatic) };
            Tier tier = Tier.Silver;
            string order = DraftOrder.Value.StartsWith("B", StringComparison.OrdinalIgnoreCase) ? "Blind" : "Open";
            string aggression = EnemyAggression.Value.StartsWith("O", StringComparison.OrdinalIgnoreCase) ? "Off" : EnemyAggression.Value;
            string mode = EnemyDraft.Value.StartsWith("N", StringComparison.OrdinalIgnoreCase) ? "Nemesis" : (EnemyDraft.Value.StartsWith("T", StringComparison.OrdinalIgnoreCase) ? "TaxmansChoice" : "Roulette");
            if (aggression == "Off") mode = "Off";

            var players = SemiFunc.PlayerGetList().Where(p => p != null && p.photonView != null).ToList();
            tier = RollTier(level);
            S.LastTier = tier;
            S.LevelTier[level] = (int)tier; SaveTiers[level.ToString()] = (int)tier; // remembered for Back Taxes + saved with the run
            var enemyCands = mode == "Off" ? new List<Augment>() : PickDistinct(enemyPools[(int)tier - 1], 3);

            string picker = "";
            if (mode == "Nemesis" || mode == "TaxmansChoice")
            {
                var ranked = players.Select(p => new { P = p, N = S.OwnedOf(SemiFunc.PlayerGetSteamID(p)).Count }).OrderBy(x => x.N).ToList();
                int count = mode == "Nemesis" ? ranked[0].N : ranked[ranked.Count - 1].N;
                var tied = ranked.Where(x => x.N == count).ToList();
                picker = SemiFunc.PlayerGetSteamID(tied[_rng.Next(tied.Count)].P);
            }

            var offers = new Dictionary<string, List<Augment>>();
            foreach (var p in players)
            {
                string steam = SemiFunc.PlayerGetSteamID(p);
                var owned = S.OwnedOf(steam);
                offers[steam] = PickDistinct(playerPools[(int)tier - 1], 3, a => owned.Any(o => o.Id == a.Id)); // Mayhem: no repeats within a run (pool exhaustion falls back to repeats)
            }

            S.Tier = tier; S.Order = order; S.Mode = mode; S.PickerSteam = picker; S.EnemyCandidates = enemyCands; S.Offers = offers;
            S.OffersLevel = level; S.Deadline = Time.time + AutoPickSeconds.Value;

            string payload = SerializeOffers(level, tier, order, mode, picker, S.RunToken, enemyCands, offers);
            if (IsMP)
            {
                var props = new Hashtable { { "tm_offers", payload } };
                if (level == 1) { props["tm_log"] = null; props["tm_result"] = null; } // fresh run in the same room: drop last run's ledger
                PhotonNetwork.CurrentRoom.SetCustomProperties(props);
            }
            else OnOffers(payload);

            if (IsHost) Taxman.Say(tier == Tier.Prismatic
                ? "GOLD-FOIL BREAKS ON THE TABLE, LEVEL " + level + ". Do not make me regret this. {:o}"
                : "LEVEL " + level + ". " + (order == "Open" ? "Audit preview is on the monitor. Pick your break." : "Three breaks each. Pick one. The other two were never real."));
        }

        // === HOST: BACK TAXES — catch-up drafts for players with no pick on earlier levels (same tier that level rolled) ===
        Tier TierFor(int lv)
        {
            int t; if (S.LevelTier.TryGetValue(lv, out t)) return (Tier)t;
            if (SaveTiers.TryGetValue(lv.ToString(), out t)) return (Tier)t;
            return Tier.Silver;
        }

        void HostQueueBackTaxes(int level)
        {
            const int MaxDrafts = 5;
            var players = SemiFunc.PlayerGetList().Where(p => p != null && p.photonView != null).ToList();
            var auto = new List<string>();
            foreach (var p in players)
            {
                string steam = SemiFunc.PlayerGetSteamID(p);
                var missed = new List<int>();
                for (int lv = 1; lv < level; lv++)
                    if (!SavePicks.ContainsKey(steam + "|" + lv) && !S.BackTaxQueue.Any(q => q.Item1 == steam && q.Item2 == lv)) missed.Add(lv);
                if (missed.Count == 0) continue;
                int drafts = Math.Min(missed.Count, MaxDrafts);
                for (int i = 0; i < missed.Count; i++)
                {
                    if (i < drafts) S.BackTaxQueue.Enqueue(Tuple.Create(steam, missed[i], TierFor(missed[i])));
                    else
                                       {
                        // too many to sit through: the department signs on their behalf
                        var owned = S.OwnedOf(steam); var pool = Augments.Pool(Side.Player, TierFor(missed[i]));
                        var options = pool.Where(a => !owned.Any(o => o.Id == a.Id)).ToList();
                        if (options.Count == 0) options = pool;
                        var aug = options[_rng.Next(options.Count)];
                        string autoRes = SerializeResult(level, new List<string>(), new Dictionary<string, string> { { steam, aug.Id } }, missed[i], aug.Tier, 0);
                        OnResult(autoRes, false); auto.Add(Names.Of(steam) + " — level " + missed[i] + ": " + aug.Title);
                    }
                }
            }
            if (auto.Count > 0)
            {
                Taxman.Say("BACK TAXES, bulk filing: " + string.Join("; ", auto) + ". {:D}");
                if (IsMP) PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "tm_log", string.Join("\n", S.AppliedResults) } });
            }
            HostDealNextBackTax(level);
        }

        void HostDealNextBackTax(int level)
        {
            while (S.BackTaxQueue.Count > 0 && SemiFunc.PlayerAvatarGetFromSteamID(S.BackTaxQueue.Peek().Item1) == null) S.BackTaxQueue.Dequeue();
            if (S.BackTaxQueue.Count == 0) { S.BackTaxRound = 0; S.BackTaxSteam = ""; return; }
            var item = S.BackTaxQueue.Dequeue();
            S.BackTaxRound++; S.BackTaxSteam = item.Item1; S.BackTaxForLevel = item.Item2; S.BackTaxTier = item.Item3;
            var owned = S.OwnedOf(item.Item1);
            var offers = new Dictionary<string, List<Augment>> { { item.Item1, PickDistinct(Augments.Pool(Side.Player, item.Item3), 3, a => owned.Any(o => o.Id == a.Id)) } };
            S.Offers = offers; S.OffersLevel = level; S.Deadline = Time.time + AutoPickSeconds.Value; S.Picked = false; S.PickIndex = -1;
            string payload = SerializeOffers(level, item.Item3, "Open", "Roulette", "", S.RunToken, new List<Augment>(), offers, S.BackTaxRound, item.Item2);
            if (IsMP) PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "tm_offers", payload } }); else OnOffers(payload);
            Taxman.Say("BACK TAXES. " + Names.Of(item.Item1) + " filed late — paperwork for level " + item.Item2 + " (" + item.Item3 + "). {:o}");
        }

        void HostBackTaxCheck(int level)
        {
            string steam = S.BackTaxSteam; List<Augment> list;
            var av = steam == "" ? null : SemiFunc.PlayerAvatarGetFromSteamID(steam);
            if (av == null || !S.Offers.TryGetValue(steam, out list) || list.Count == 0) { HostDealNextBackTax(level); return; }
            int idx = -1;
            if (IsMP && av.photonView.Owner != null) { object o; if (av.photonView.Owner.CustomProperties.TryGetValue(PickKey(level), out o)) idx = (int)o; }
            else if (steam == LocalSteam && S.Picked) idx = S.PickIndex;
            if (idx < 0)
            {
                if (Time.time < S.Deadline) return;
                idx = _rng.Next(list.Count);
                Taxman.Say(Names.Of(steam) + " didn't sign the back taxes. The department signed for them. {fedup}");
            }
            var aug = list[idx];
            int round = S.BackTaxRound;
            string result = SerializeResult(level, new List<string>(), new Dictionary<string, string> { { steam, aug.Id } }, S.BackTaxForLevel, S.BackTaxTier, round);
            if (IsMP)
            {
                string log = S.AppliedResults.Contains(result) ? string.Join("\n", S.AppliedResults) : string.Join("\n", S.AppliedResults) + "\n" + result;
                PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "tm_result", result }, { "tm_log", log } });
            }
            else OnResult(result, false);
            Taxman.Say("BACK TAXES settled (level " + S.BackTaxForLevel + "): " + Names.Of(steam) + " — " + aug.Title + ". Recorded. {:D}");
            HostDealNextBackTax(level);
        }

        // === HOST: wait for picks, resolve ===
        void HostResolveCheck(int level)
        {
            var players = SemiFunc.PlayerGetList().Where(p => p != null && p.photonView != null).ToList();
            var picks = new Dictionary<string, int>();
            bool all = true;
            bool timeout = Time.time > S.Deadline;
            foreach (var p in players)
            {
                string steam = SemiFunc.PlayerGetSteamID(p);
                List<Augment> offerList;
                if (!S.Offers.TryGetValue(steam, out offerList) || offerList.Count == 0) continue;
                int idx = -1;
                if (IsMP && p.photonView.Owner != null)
                {
                    object o; if (p.photonView.Owner.CustomProperties.TryGetValue(PickKey(level), out o)) idx = (int)o;
                }
                else if (steam == LocalSteam && S.Picked) idx = S.PickIndex;
                if (idx < 0)
                {
                    if (!timeout) { all = false; break; }
                    var list = offerList;
                    idx = _rng.Next(list.Count);
                    _autoPicked.Add(steam);
                    Taxman.Say(Names.Of(steam) + " was indecisive. The department selected on their behalf. {fedup}");
                }
                picks[steam] = idx;
            }
            if (!all) return;

            // enemy picks
            var enemyIds = new List<string>();
            if (S.EnemyCandidates.Count > 0)
            {
                bool mayhem = !EnemyAggression.Value.StartsWith("E", StringComparison.OrdinalIgnoreCase) && !EnemyAggression.Value.StartsWith("O", StringComparison.OrdinalIgnoreCase);
                int chosen = -1;
                if (S.PickerSteam != "")
                {
                    var pickerAvatar = SemiFunc.PlayerAvatarGetFromSteamID(S.PickerSteam);
                    if (IsMP && pickerAvatar != null && pickerAvatar.photonView.Owner != null)
                    {
                        object o; if (pickerAvatar.photonView.Owner.CustomProperties.TryGetValue(EnemyPickKey(level), out o)) chosen = (int)o;
                    }
                    else if (S.PickerSteam == LocalSteam && S.EnemyPicked) chosen = S.EnemyPickIndex;
                    if (chosen < 0 && !timeout) return;
                }
                if (chosen < 0) chosen = _rng.Next(S.EnemyCandidates.Count);
                enemyIds.Add(S.EnemyCandidates[chosen].Id);
                if (mayhem && S.EnemyCandidates.Count > 1)
                {
                    int extra = _rng.Next(S.EnemyCandidates.Count);
                    while (extra == chosen) extra = _rng.Next(S.EnemyCandidates.Count);
                    enemyIds.Add(S.EnemyCandidates[extra].Id);
                }
                // audit count scales with lobby size: 1 player = 1 audit, 16 players = 16. The draft's pick is always the first;
                // the rest are dealt from the same tier, skipping anything already filed this run (pool dry = repeats allowed)
                int auditTarget = Mathf.Clamp(players.Count, 1, 16) + (mayhem ? 1 : 0);
                if (enemyIds.Count < auditTarget)
                {
                    var more = PickDistinct(Augments.Pool(Side.Enemy, S.Tier), auditTarget - enemyIds.Count, a => enemyIds.Contains(a.Id) || S.UsedAudits.Contains(a.Id));
                    enemyIds.AddRange(more.Select(a => a.Id));
                }
                foreach (var id in enemyIds) S.UsedAudits.Add(id);
                if (S.PickerSteam != "")
                {
                    string pn = Names.Of(S.PickerSteam);
                    Taxman.Say("AUDIT " + (S.Mode == "Nemesis" ? "(Hardship Exemption, " + pn + ")" : "(Lobby Leader's Burden, " + pn + ")") + ": " + string.Join(" + ", enemyIds.Select(id => Augments.Find(id).Title)) + ". Enforcers notified.");
                }
                else Taxman.Say("AUDIT approved: " + string.Join(" + ", enemyIds.Select(id => Augments.Find(id).Title)) + ". The department thanks you for your compliance.");
            }

            var pickIds = new Dictionary<string, string>();
            foreach (var kv in picks)
            {
                pickIds[kv.Key] = S.Offers[kv.Key][kv.Value].Id;
                if (!IsMP || !_autoPicked.Contains(kv.Key)) Taxman.Say(Names.Of(kv.Key) + " accepted: " + S.Offers[kv.Key][kv.Value].Title + ". Recorded. {:D}");
            }
            _autoPicked.Clear();
            string result = SerializeResult(level, enemyIds, pickIds, level, S.Tier, 0);
            S.Phase = Phase.Resolved;
            if (IsMP)
            {
                string log = S.AppliedResults.Count == 0 ? result : string.Join("\n", S.AppliedResults) + "\n" + result;
                PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "tm_result", result }, { "tm_log", log } });
            }
            else OnResult(result, false);
        }

        // === SERIALIZATION (tiny, no JSON deps) ===
        static string SerializeOffers(int level, Tier tier, string order, string mode, string picker, string token, List<Augment> enemy, Dictionary<string, List<Augment>> offers, int bt = 0, int forLevel = 0)
        {
            var parts = new List<string>();
            foreach (var kv in offers) parts.Add(kv.Key + ":" + string.Join(",", kv.Value.Select(a => a.Id)));
            return string.Join(";", new[] { level.ToString(), ((int)tier).ToString(), order, mode, picker, token, string.Join(",", enemy.Select(a => a.Id)), string.Join("|", parts), bt.ToString(), forLevel.ToString() });
        }

        // Pick keys are scoped to the run token: Photon keeps player custom properties across rooms,
        // so a bare per-level key would make last run's pick look like an instant pick in a new run.
        public static string PickKey(int level)
        {
            if (S.BackTaxRound > 0 && S.Phase != Phase.Awaiting) return "tm_" + S.RunToken + "_bt_" + S.BackTaxRound; // Back Taxes round key (unique per round per run)
            return "tm_" + S.RunToken + "_pick_" + level;
        }
        public static string EnemyPickKey(int level) { return "tm_" + S.RunToken + "_epick_" + level; }

        public static void ClearStalePickProps()
        {
            if (!IsMP || PhotonNetwork.LocalPlayer == null) return;
            try
            {
                var wipe = new Hashtable();
                foreach (var k in PhotonNetwork.LocalPlayer.CustomProperties.Keys) { var s = k as string; if (s != null && s.StartsWith("tm_")) wipe[s] = null; }
                if (wipe.Count > 0) PhotonNetwork.LocalPlayer.SetCustomProperties(wipe);
            }
            catch (Exception e) { Log.LogDebug("pick-prop wipe skipped: " + e.Message); }
        }
        // result payload: level;enemyIds;steam:augId|...;forLevel;tier;btRound   (forLevel != level only for Back Taxes paperwork)
        static string SerializeResult(int level, List<string> enemy, Dictionary<string, string> picks, int forLevel, Tier tier, int btRound)
        {
            var parts = new List<string>();
            foreach (var kv in picks) parts.Add(kv.Key + ":" + kv.Value);
            return string.Join(";", new[] { level.ToString(), string.Join(",", enemy), string.Join("|", parts), forLevel.ToString(), ((int)tier).ToString(), btRound.ToString(), IsHost ? AuditMemory.Value : "" });
        }

        // === APPLY INCOMING ===
        void OnOffers(string payload)
        {
            var f = payload.Split(';');
            if (f.Length < 8) return;
            int level = int.Parse(f[0]);
            int bt = f.Length > 8 ? int.Parse(f[8]) : 0;
            int forLevel = f.Length > 9 ? int.Parse(f[9]) : 0;
            if (bt > 0)
            {
                // BACK TAXES round: only the cards + deadline change; the resolved level's audit state stays untouched
                S.BackTaxRound = bt; S.BackTaxForLevel = forLevel; S.BackTaxTier = (Tier)int.Parse(f[1]); S.RunToken = f[5];
                S.Picked = false; S.PickIndex = -1; S.Phase = Phase.Resolved;
                S.Offers = new Dictionary<string, List<Augment>>();
                foreach (var part in f[7].Split('|'))
                {
                    var kv = part.Split(':');
                    if (kv.Length != 2) continue;
                    S.Offers[kv[0]] = kv[1].Split(',').Select(id => Augments.Find(id)).Where(a => a != null).ToList();
                    S.BackTaxSteam = kv[0];
                }
                S.OffersLevel = level; S.Deadline = Time.time + AutoPickSeconds.Value;
                return;
            }
            S.BackTaxRound = 0; S.BackTaxSteam = "";
            S.BeginLevel(level);
            S.Tier = (Tier)int.Parse(f[1]); S.Order = f[2]; S.Mode = f[3]; S.PickerSteam = f[4]; S.RunToken = f[5];
            S.EnemyCandidates = f[6].Split(',').Where(s => s.Length > 0).Select(id => Augments.Find(id)).Where(a => a != null).ToList();
            S.Offers = new Dictionary<string, List<Augment>>();
            foreach (var part in f[7].Split('|'))
            {
                var kv = part.Split(':');
                if (kv.Length != 2) continue;
                S.Offers[kv[0]] = kv[1].Split(',').Select(id => Augments.Find(id)).Where(a => a != null).ToList();
            }
            S.OffersLevel = level; S.Deadline = Time.time + AutoPickSeconds.Value;
            if (!IsHost && S.Phase == Phase.Awaiting) Taxman.Say("LEVEL " + level + ". The Taxman is dealing. Check your screen.");
        }

        void OnResult(string payload, bool fromLog)
        {
            if (string.IsNullOrEmpty(payload) || S.AppliedResults.Contains(payload)) return;
            S.AppliedResults.Add(payload);
            var f = payload.Split(';');
            int level = int.Parse(f[0]);
            int forLevel = f.Length > 3 ? int.Parse(f[3]) : level;
            Tier tier = f.Length > 4 ? (Tier)int.Parse(f[4]) : S.Tier;
            int btRound = f.Length > 5 ? int.Parse(f[5]) : 0;
            if (f.Length > 6 && f[6].Length > 0) S.AuditMemoryMode = f[6];
            bool isBackTax = forLevel != level;   // Back Taxes paperwork for a missed level: never touches the live level's state
            if (!fromLog && !isBackTax)
            {
                S.BeginLevel(level);
                S.Phase = Phase.Resolved; S.ResolvedAt = Time.time;
            }
            if (isBackTax && !fromLog && btRound > 0 && btRound == S.BackTaxRound)
            {
                S.Offers.Clear(); S.BackTaxRound = 0; S.BackTaxSteam = ""; // round filed (a newer round already on the table stays)
            }
            var enemies = f[1].Split(',').Where(s => s.Length > 0).Select(id => Augments.Find(id)).Where(a => a != null).ToList();
            var picks = new Dictionary<string, Augment>();
            foreach (var part in f[2].Split('|'))
            {
                var kv = part.Split(':');
                if (kv.Length != 2) continue;
                var a = Augments.Find(kv[1]);
                if (a != null) picks[kv[0]] = a;
            }
            int sl = S.SurviveLevel, sr = S.SurviveRun;
            Effects.ApplyResolution(level, picks, enemies, !fromLog);
            if (!isBackTax && !fromLog && IsHost) Effects.RetroSpawn(); // monsters were picked before the draft; apply spawn audits to the live level
            if (isBackTax && fromLog == false) { S.SurviveLevel = sl; S.SurviveRun = sr; } // back-tax paperwork must not refund a spent Second Wind / Nine Lives charge
            if (!isBackTax) S.ResolvedLevel = level;
            RecordToSave(forLevel, picks, enemies, tier);
            if (!isBackTax && fromLog) S.LevelTier[level] = (int)tier;
            if (!isBackTax && !fromLog && IsHost) S.BackTaxPending = level; // main draft resolved: sweep for late joiners' Back Taxes
        }

        // === SAVE PERSISTENCE — the ledger rides the game's own save file (StatsManager dictionary registry) ===
        // Keys: tmPicks["<steam>|<level>"] = augment index+1 · tmAudits["<level>|<slot>"] = augment index+1
        public static Dictionary<string, int> SavePicks = new Dictionary<string, int>();
        public static Dictionary<string, int> SaveAudits = new Dictionary<string, int>();
        public static Dictionary<string, int> SaveTiers = new Dictionary<string, int>();          // "<level>" -> tier rolled (1/2/3)
        public static bool SaveDictsRegistered, SaveLoaded;
        static AccessTools.FieldRef<StatsManager, SortedDictionary<string, Dictionary<string, int>>> _registryRef;

        public static void RegisterSaveDicts()
        {
            if (SaveDictsRegistered) return;
            var sm = StatsManager.instance; if (sm == null) return;
            if (_registryRef == null) _registryRef = AccessTools.FieldRefAccess<StatsManager, SortedDictionary<string, Dictionary<string, int>>>("dictionaryOfDictionaries");
            var reg = _registryRef(sm); if (reg == null) return;
            // adopt an existing entry if the game already loaded one; otherwise register ours (saved/cleared by the game itself)
            if (reg.ContainsKey("tmPicks")) SavePicks = reg["tmPicks"]; else reg["tmPicks"] = SavePicks;
            if (reg.ContainsKey("tmAudits")) SaveAudits = reg["tmAudits"]; else reg["tmAudits"] = SaveAudits;
            if (reg.ContainsKey("tmTiers")) SaveTiers = reg["tmTiers"]; else reg["tmTiers"] = SaveTiers;
            SaveDictsRegistered = true;
        }

        static Augment AugmentAt(int stored) { return stored <= 0 || stored > Augments.All.Count ? null : Augments.All[stored - 1]; }

        static void RecordToSave(int level, Dictionary<string, Augment> picks, List<Augment> enemies, Tier tier)
        {
            RegisterSaveDicts();
            foreach (var kv in picks) SavePicks[kv.Key + "|" + level] = Augments.All.IndexOf(kv.Value) + 1;
            if (!SaveDictsRegistered) return;
            for (int i = 0; i < enemies.Count; i++) SaveAudits[level + "|" + i] = Augments.All.IndexOf(enemies[i]) + 1;
        }

        // called once when a run begins right after StatsManager.LoadGame: rebuild the ledger from the save
        void RebuildFromSave()
        {
            SaveLoaded = false; RegisterSaveDicts();
            if (!SaveDictsRegistered) { Log.LogWarning("Taxman Mayhem: save loaded but the stat registry was unavailable; Tax Breaks not rebuilt"); return; }
            var rm = RunManager.instance; int current = rm != null ? rm.levelsCompleted + 1 : int.MaxValue;
            var byLevel = new SortedDictionary<int, Dictionary<string, Augment>>();
            var auditsByLevel = new Dictionary<int, List<Augment>>();
            foreach (var kv in SavePicks)
            {
                var f = kv.Key.Split('|'); int lv; if (f.Length != 2 || !int.TryParse(f[1], out lv)) continue;
                var a = AugmentAt(kv.Value); if (a == null) continue;
                Dictionary<string, Augment> d; if (!byLevel.TryGetValue(lv, out d)) byLevel[lv] = d = new Dictionary<string, Augment>();
                d[f[0]] = a;
            }
            foreach (var kv in SaveAudits)
            {
                var f = kv.Key.Split('|'); int lv; if (f.Length != 2 || !int.TryParse(f[0], out lv)) continue;
                var a = AugmentAt(kv.Value); if (a == null) continue;
                List<Augment> l; if (!auditsByLevel.TryGetValue(lv, out l)) auditsByLevel[lv] = l = new List<Augment>();
                l.Add(a);
            }
            foreach (var kv in SaveTiers) { int tl; if (int.TryParse(kv.Key, out tl)) S.LevelTier[tl] = kv.Value; }
            int n = 0;
            foreach (var lv in byLevel.Keys)
            {
                // audits last one level: only the level being restarted keeps its audit
                List<Augment> audits = null; bool hasAudits = lv == current && auditsByLevel.TryGetValue(lv, out audits);
                int tierRolled; Tier tr = S.LevelTier.TryGetValue(lv, out tierRolled) ? (Tier)tierRolled : Tier.Silver;
                string payload = SerializeResult(lv, hasAudits ? audits.Select(a => a.Id).ToList() : new List<string>(), byLevel[lv].ToDictionary(p => p.Key, p => p.Value.Id), lv, tr, 0);
                if (!hasAudits && auditsByLevel.TryGetValue(lv, out audits)) Effects.TrackStanding(audits); // Audit Memory: past levels' audits join the standing list without being applied
                OnResult(payload, true); n++;
            }
            if (!byLevel.ContainsKey(current) && auditsByLevel.ContainsKey(current))
                OnResult(current + ";" + string.Join(",", auditsByLevel[current].Select(a => a.Id)) + ";", true);
            Log.LogInfo("Taxman Mayhem: save loaded — rebuilt " + n + " levels of Tax Breaks");
            if (IsMP && IsHost && S.AppliedResults.Count > 0)
                PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { "tm_log", string.Join("\n", S.AppliedResults) } });
        }

        void OnLog(string log)
        {
            foreach (var line in log.Split('\n'))
                if (line.Length > 0 && !S.AppliedResults.Contains(line)) OnResult(line, true);
        }

        // === PICK SUBMISSION (from UI) ===
        public static void SubmitPick(int idx)
        {
            string steam = LocalSteam;
            List<Augment> list;
            if (S.Picked || !S.Offers.TryGetValue(steam, out list) || idx < 0 || idx >= list.Count) return;
            S.Picked = true; S.PickIndex = idx;
            if (!IsMP) Taxman.Say(Names.Of(steam) + " accepted: " + list[idx].Title + ". Recorded. {:D}");
            if (IsMP) PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { PickKey(S.Level), idx } });
            else if (IsHost && S.BackTaxRound == 0 && S.PickerSteam == steam && S.EnemyCandidates.Count > 0 && !S.EnemyPicked)
            {
                S.EnemyPicked = true; S.EnemyPickIndex = 0; // solo picker auto-takes first audit (UI offers choice first)
            }
        }

        public static void SubmitEnemyPick(int idx)
        {
            if (S.EnemyPicked || idx < 0 || idx >= S.EnemyCandidates.Count) return;
            S.EnemyPicked = true; S.EnemyPickIndex = idx;
            if (IsMP) PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { EnemyPickKey(S.Level), idx } });
        }

        // === PHOTON CALLBACKS ===
        public void OnRoomPropertiesUpdate(Hashtable props)
        {
            // Photon delivers nulled props (host clearing a run) as key -> null; skip them instead of dereferencing
            string offers = props["tm_offers"] as string; if (!string.IsNullOrEmpty(offers)) OnOffers(offers);
            string result = props["tm_result"] as string; if (!string.IsNullOrEmpty(result)) OnResult(result, false);
            string log = props["tm_log"] as string; if (!string.IsNullOrEmpty(log)) OnLog(log);
        }
        public void OnPlayerPropertiesUpdate(Player target, Hashtable changedProps) { }
        public void OnPlayerEnteredRoom(Player newPlayer) { }
        public void OnPlayerLeftRoom(Player otherPlayer) { }
        public void OnMasterClientSwitched(Player newMaster) { }
        // IMatchmakingCallbacks
        public void OnFriendListUpdate(List<FriendInfo> friendList) { }
        public void OnCreatedRoom() { }
        public void OnCreateRoomFailed(short returnCode, string message) { }
        public void OnJoinRoomFailed(short returnCode, string message) { }
        public void OnJoinRandomFailed(short returnCode, string message) { }
        // IConnectionCallbacks
        public void OnConnected() { }
        public void OnConnectedToMaster() { }
        public void OnDisconnected(DisconnectCause cause) { S.ResetRun(); ClearStalePickProps(); }
        public void OnRegionListReceived(RegionHandler regionHandler) { }
        public void OnCustomAuthenticationResponse(Dictionary<string, object> data) { }
        public void OnCustomAuthenticationFailed(string debugMessage) { }
        public void OnJoinedLobby() { }
        public void OnLeftLobby() { }
        public void OnJoinedRoom() { if (IsMP && PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey("tm_log")) OnLog((string)PhotonNetwork.CurrentRoom.CustomProperties["tm_log"]); }
        public void OnLeftRoom() { S.ResetRun(); ClearStalePickProps(); }
    }

    public static class Names
    {
        public static string Of(string steamId)
        {
            var pa = SemiFunc.PlayerAvatarGetFromSteamID(steamId);
            string n = Effects.NameOf(pa);
            return string.IsNullOrEmpty(n) ? "a colleague" : n;
        }
    }
}
