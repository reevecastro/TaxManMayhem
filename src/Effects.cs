// === PURPOSE: Effect engine — applies Tax Breaks/Audits and the Harmony hooks that make them real ===
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using Photon.Pun;
using ExitGames.Client.Photon;

namespace TaxmanMayhem
{
    public static class Effects
    {
        // reflection handles (game fields are internal)
        public static readonly FieldInfo F_Health = AccessTools.Field(typeof(PlayerHealth), "health");
        public static readonly FieldInfo F_MaxHealth = AccessTools.Field(typeof(PlayerHealth), "maxHealth");
        public static readonly FieldInfo F_HealthCurrent = AccessTools.Field(typeof(EnemyHealth), "healthCurrent");
        public static readonly FieldInfo F_Agent = AccessTools.Field(typeof(EnemyNavMeshAgent), "Agent");
        public static readonly FieldInfo F_DefaultSpeed = AccessTools.Field(typeof(EnemyNavMeshAgent), "DefaultSpeed");
        public static readonly FieldInfo F_OrigMoveSpeed = AccessTools.Field(typeof(PlayerController), "playerOriginalMoveSpeed"); // every game-side speed reset reads this // speed audits: re-apply after the game restores the default
        static readonly FieldInfo F_DisableTimer = AccessTools.Field(typeof(EnemyVision), "DisableTimer");
        static readonly FieldInfo F_HaulGoal = AccessTools.Field(typeof(RoundDirector), "haulGoal");

        public static int KillExtraValuable;
        public static int UsedRun;
        public static readonly FieldInfo F_ExtractionHaul = AccessTools.Field(typeof(ExtractionPoint), "extractionHaul");
        public static readonly FieldInfo F_HasExplosion = AccessTools.Field(typeof(EnemyValuable), "hasExplosion");
        public static readonly FieldInfo F_DollarCurrent = AccessTools.Field(typeof(ValuableObject), "dollarValueCurrent");
        public static readonly FieldInfo F_ShoppingList = AccessTools.Field(typeof(ShopManager), "shoppingList");
        static readonly FieldInfo F_GrabbedObj = AccessTools.Field(typeof(PhysGrabber), "grabbedPhysGrabObject");
        static readonly FieldInfo F_Tumble = AccessTools.Field(typeof(PlayerAvatar), "tumble");
        static readonly FieldInfo F_ImpactDmg = AccessTools.Field(typeof(PlayerTumble), "impactHurtDamage");
        static readonly FieldInfo F_EnemyParent = AccessTools.Field(typeof(Enemy), "EnemyParent");
        public static readonly FieldInfo F_Surplus = AccessTools.Field(typeof(RoundDirector), "extractionPointSurplus");
        public static readonly FieldInfo F_GrabMask = AccessTools.Field(typeof(PhysGrabber), "mask");
        public static readonly FieldInfo F_TumbleObj = AccessTools.Field(typeof(PlayerTumble), "physGrabObject");
        public static readonly List<ValuableObject> ValuableCache = new List<ValuableObject>();
        public static readonly List<ExtractionPoint> ExtractionCache = new List<ExtractionPoint>();
        static readonly FieldInfo F_IsTumbling = AccessTools.Field(typeof(PlayerAvatar), "isTumbling");
        static readonly FieldInfo F_ImpactDetector = AccessTools.Field(typeof(PhysGrabObject), "impactDetector");
        public static readonly FieldInfo F_IndestructibleTimer = AccessTools.Field(typeof(EnemyValuable), "indestructibleTimer");
        static readonly FieldInfo F_DeathHead = AccessTools.Field(typeof(PlayerAvatar), "playerDeathHead");
        static readonly FieldInfo F_DetPhysObj = AccessTools.Field(typeof(PhysGrabObjectImpactDetector), "physGrabObject");
        public static PhysGrabObject DetectorObject(PhysGrabObjectImpactDetector d) { return d == null || F_DetPhysObj == null ? null : F_DetPhysObj.GetValue(d) as PhysGrabObject; }
        public static int LocalMaxHealth(PlayerHealth h)
        {
            var sm = StatsManager.instance; var pa = SemiFunc.PlayerAvatarLocal();
            return sm == null || pa == null ? 100 : sm.GetPlayerMaxHealth(SemiFunc.PlayerGetSteamID(pa));
        }
        public static bool LocalIsDeadHead(PlayerAvatar local)
        {
            if (local == null || F_DeathHead == null) return false;
            var h = F_DeathHead.GetValue(local) as PlayerDeathHead;
            return h != null && h.gameObject != null && h.gameObject.activeInHierarchy;
        }
        // === HOST BRIDGE === EnemyHealth.HurtRPC and item physics are MASTER-ONLY in R.E.P.O.: a non-host client's damage/impulse is silently dropped.
        // Clients publish a request on their player props (tm_act = "id|kind|x,y,z|dmg|radius"); the host executes it on their behalf.
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        public static void HurtEnemiesNear(Vector3 c, float radius, int dmg)
        {
            if (TMPlugin.IsHost) { HurtEnemiesNearHost(c, radius, dmg); return; }
            RequestHostAction("hit", c, dmg, radius);
        }
        static void HurtEnemiesNearHost(Vector3 c, float radius, int dmg)
        {
            foreach (var eh in UnityEngine.Object.FindObjectsOfType<EnemyHealth>())
            {
                if (eh == null || Vector3.Distance(eh.transform.position, c) > radius) continue;
                var pv = eh.GetComponent<PhotonView>();
                if (pv != null) pv.RPC("HurtRPC", RpcTarget.All, new object[] { dmg, (eh.transform.position - c).normalized });
            }
        }
        public static int DuckBlast(Vector3 c)
        {
            if (!TMPlugin.IsHost) { RequestHostAction("duck", c, 0f, 20f); return 0; }
            return DuckBlastHost(c);
        }
        static int DuckBlastHost(Vector3 c)
        {
            int n = 0;
            foreach (var er in UnityEngine.Object.FindObjectsOfType<EnemyRigidbody>())
            {
                if (er == null || Vector3.Distance(er.transform.position, c) > 20f) continue;
                er.HeavyImpact(); n++;
            }
            return n;
        }
        // Magnet Semibot: ungrabbed items within 5m fly toward the point (host owns item physics)
        public static void MagnetAt(Vector3 c)
        {
            if (!TMPlugin.IsHost) { RequestHostAction("magnet", c, 0f, 5f); return; }
            MagnetAtHost(c);
        }
        static void MagnetAtHost(Vector3 c)
        {
            foreach (var po in UnityEngine.Object.FindObjectsOfType<PhysGrabObject>())
            {
                if (po == null || po.grabbed) continue;
                // valuables only: doors, props and furniture stay where they are
                if (po.GetComponent<ValuableObject>() == null && po.GetComponentInParent<ValuableObject>() == null && po.GetComponentInChildren<ValuableObject>() == null) continue;
                var rb = po.GetComponent<Rigidbody>();
                if (rb == null) continue;
                Vector3 dir = c - po.transform.position;
                if (dir.magnitude > 5f) continue;
                rb.velocity = dir.normalized * 12f;
                // shield: dragged items are impact-proof while flying + 2s after (restored in MagnetShieldTick)
                S_MagnetShield(po, Time.time + 3.5f);
            }
        }
        static void S_MagnetShield(PhysGrabObject po, float until)
        {
            var S = TMPlugin.S;
            if (!S.MagnetShieldOrig.ContainsKey(po))
            {
                var d = Detector(po);
                if (d == null) return;
                S.MagnetShieldOrig[po] = new[] { d.impactFragilityMultiplier, d.fragilityMultiplier };
            }
            S.MagnetShieldUntil[po] = until;
        }
        // keeps shielded items at zero fragility until the timer runs out, then restores their own values.
        // Rebuilt each frame instead of looked up by key: a DESTROYED Unity object compares equal to null, and a
        // Dictionary throws ArgumentNullException on a null key — so a shattered shielded item used to error every frame.
        public static void MagnetShieldTick()
        {
            var S = TMPlugin.S;
            if (S.MagnetShieldUntil.Count == 0) return;
            var keepUntil = new Dictionary<PhysGrabObject, float>();
            var keepOrig = new Dictionary<PhysGrabObject, float[]>();
            foreach (var kv in S.MagnetShieldUntil)
            {
                var po = kv.Key;
                if (po == null) continue; // destroyed while shielded: nothing left to restore, drop it
                float[] orig;
                bool hasOrig = S.MagnetShieldOrig.TryGetValue(po, out orig);
                if (Time.time > kv.Value)
                {
                    var d = Detector(po);
                    if (hasOrig && d != null) { d.impactFragilityMultiplier = orig[0]; d.fragilityMultiplier = orig[1]; }
                    continue;
                }
                var dz = Detector(po);
                if (dz != null) { dz.impactFragilityMultiplier = 0f; dz.fragilityMultiplier = 0f; }
                keepUntil[po] = kv.Value;
                if (hasOrig) keepOrig[po] = orig;
            }
            S.MagnetShieldUntil.Clear(); foreach (var kv in keepUntil) S.MagnetShieldUntil[kv.Key] = kv.Value;
            S.MagnetShieldOrig.Clear(); foreach (var kv in keepOrig) S.MagnetShieldOrig[kv.Key] = kv.Value;
        }
        // level/reset: restore every shielded item that still exists, then forget all of them (dead keys are simply dropped)
        public static void MagnetShieldClear()
        {
            var S = TMPlugin.S;
            foreach (var kv in S.MagnetShieldUntil)
            {
                var po = kv.Key;
                if (po == null) continue;
                float[] orig;
                if (!S.MagnetShieldOrig.TryGetValue(po, out orig)) continue;
                var d = Detector(po);
                if (d != null) { d.impactFragilityMultiplier = orig[0]; d.fragilityMultiplier = orig[1]; }
            }
            S.MagnetShieldUntil.Clear(); S.MagnetShieldOrig.Clear();
        }
        static void RequestHostAction(string kind, Vector3 c, float dmg, float radius)
        {
            if (!TMPlugin.IsMP || PhotonNetwork.LocalPlayer == null) return;
            RunState.ActSeq++;
            string msg = RunState.ActSeq + "|" + kind + "|" + c.x.ToString("F2", Inv) + "," + c.y.ToString("F2", Inv) + "," + c.z.ToString("F2", Inv) + "|" + dmg.ToString("F0", Inv) + "|" + radius.ToString("F1", Inv);
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "tm_act", msg } });
        }
        // host side of the bridge
        public static void HostPollActions()
        {
            if (!TMPlugin.IsHost || !TMPlugin.IsMP || PhotonNetwork.PlayerList == null) return;
            var S = TMPlugin.S;
            foreach (var pl in PhotonNetwork.PlayerList)
            {
                object o; if (pl == null || pl.CustomProperties == null || !pl.CustomProperties.TryGetValue("tm_act", out o) || !(o is string)) continue;
                var f = ((string)o).Split('|'); int id; if (f.Length < 5 || !int.TryParse(f[0], out id)) continue;
                int last; if (S.ActSeen.TryGetValue(pl.ActorNumber, out last) && id <= last) continue;
                S.ActSeen[pl.ActorNumber] = id;
                try
                {
                    var p = f[2].Split(','); var pos = new Vector3(float.Parse(p[0], Inv), float.Parse(p[1], Inv), float.Parse(p[2], Inv));
                    float dmg = float.Parse(f[3], Inv), radius = float.Parse(f[4], Inv);
                    if (f[1] == "hit") HurtEnemiesNearHost(pos, radius, (int)dmg);
                    else if (f[1] == "duck") DuckBlastHost(pos);
                    else if (f[1] == "magnet") MagnetAtHost(pos);
                    else if (f[1] == "heal")
                    {
                        var pv = PhotonView.Find((int)radius); // radius carries the teammate's view id for heal requests
                        var av = pv == null ? null : (pv.GetComponentInParent<PlayerAvatar>() ?? pv.GetComponent<PlayerAvatar>());
                        if (av != null && av.playerHealth != null) av.playerHealth.HealOther((int)dmg, true);
                    }
                }
                catch (Exception e) { TMPlugin.Log.LogDebug("host action parse failed: " + e.Message); }
            }
        }
        static readonly FieldInfo F_ParentEnemy = AccessTools.Field(typeof(EnemyParent), "Enemy");
        static readonly FieldInfo F_StateInvestigate = AccessTools.Field(typeof(Enemy), "StateInvestigate");
        public static readonly FieldInfo F_FirstSpawnPoint = AccessTools.Field(typeof(EnemyParent), "firstSpawnPoint");
        public static Enemy EnemyOf(EnemyParent ep) { return ep == null || F_ParentEnemy == null ? null : F_ParentEnemy.GetValue(ep) as Enemy; }
        public static PhysGrabObjectImpactDetector Detector(PhysGrabObject o) { return o == null || F_ImpactDetector == null ? null : F_ImpactDetector.GetValue(o) as PhysGrabObjectImpactDetector; }
        public static bool IsTumbling(PlayerAvatar p) { return p != null && F_IsTumbling != null && (bool)F_IsTumbling.GetValue(p); }
        public static float ValuableCacheTimer;

        public static void ResetGrabMask()
        {
            var S = TMPlugin.S;
            var local = SemiFunc.PlayerAvatarLocal();
            if (S.OriginalMaskStored && local != null && local.physGrabber != null && F_GrabMask != null) F_GrabMask.SetValue(local.physGrabber, S.OriginalGrabMask);
            S.OriginalMaskStored = false;
        }

        public static PhysGrabObject HeldObject(PhysGrabber g) { return g == null ? null : (PhysGrabObject)F_GrabbedObj.GetValue(g); }
        public static EnemyParent ParentOf(Component c) { return c == null ? null : c.GetComponentInParent<EnemyParent>(); }
        public static EnemyParent ParentOfEnemy(Enemy e)
        {
            if (e == null) return null;
            var p = F_EnemyParent == null ? null : F_EnemyParent.GetValue(e) as EnemyParent;
            return p ?? ParentOf(e);
        }
        static float _omniTimer, _magnetCd;
        static readonly System.Random Rng = new System.Random();
        static Dictionary<string, EnemySetup> _setupByName;
        static bool _namesLogged;

        public static int LocalHealth(PlayerHealth h) { return (int)F_Health.GetValue(h); }

        static readonly FieldInfo F_PlayerName = AccessTools.Field(typeof(PlayerAvatar), "playerName");
        public static string NameOf(PlayerAvatar p) { return p == null || F_PlayerName == null ? "" : (F_PlayerName.GetValue(p) as string) ?? ""; }

        static readonly FieldInfo F_IsDisabled = AccessTools.Field(typeof(PlayerAvatar), "isDisabled");
        public static bool IsDisabled(PlayerAvatar p) { return p != null && F_IsDisabled != null && (bool)F_IsDisabled.GetValue(p); }

        static readonly FieldInfo F_SpawnedField = AccessTools.Field(typeof(EnemyParent), "Spawned");
        static readonly PropertyInfo F_SpawnedProp = AccessTools.Field(typeof(EnemyParent), "Spawned") == null ? AccessTools.Property(typeof(EnemyParent), "Spawned") : null; // only probe the property if the field lookup missed (avoids a noisy HarmonyX warning)
        public static bool IsSpawned(EnemyParent e)
        {
            if (e == null) return false;
            if (F_SpawnedField != null) return (bool)F_SpawnedField.GetValue(e);
            if (F_SpawnedProp != null) return (bool)F_SpawnedProp.GetValue(e, null);
            return true;
        }

        // === APPLY A RESOLVED DRAFT ===
        public static void ApplyResolution(int level, Dictionary<string, Augment> picks, List<Augment> enemies, bool vanilla)
        {
            var S = TMPlugin.S;
            foreach (var a in enemies) ApplyAudit(a);
            ApplyStandingAudits(enemies);
            foreach (var kv in picks)
                if (!S.OwnedOf(kv.Key).Contains(kv.Value))
                    ApplyPlayerAugment(kv.Key, kv.Value, vanilla);

            // recompute per-level / per-run survival charges from ownership
            var localOwned = S.OwnedOf(TMPlugin.LocalSteam);
            S.SurviveLevel = localOwned.Sum(a => a.Effects.Where(e => e.Kind == Kind.AutoSurviveLevel).Sum(e => (int)e.Value));
            int runTotal = localOwned.Sum(a => a.Effects.Where(e => e.Kind == Kind.AutoSurviveRun).Sum(e => (int)e.Value));
            S.SurviveRun = Math.Max(0, runTotal - UsedRun);

            // recompute team-wide passives from EVERYONE's ownership (survives level resets, rebuilt for late joiners)
            var allOwned = S.Owned.Values.SelectMany(l => l).SelectMany(a => a.Effects).ToList();
            S.PlayerAlarmMult = 1f; S.CrouchVisionMult = 1f; S.ExtractionCashBonus = 0f; S.HaulBonus = 0f; S.ShopDiscount = 0f; S.GnomeValuables = 0; KillExtraValuable = 0;
            S.SurplusBonus = 0f; S.PlayerOrbFlat = 0f; S.OrbPoker = false; S.HeadStart = false;
            foreach (var e in allOwned)
            {
                switch (e.Kind)
                {
                    case Kind.AlarmRadius: S.PlayerAlarmMult *= 1f + e.Value; break;
                    case Kind.Gremlin: S.CrouchVisionMult *= 0.75f; break;
                    case Kind.ExtractionCashBonus: S.ExtractionCashBonus += e.Value; break;
                    case Kind.HaulValueBonus: S.HaulBonus += e.Value; break;
                    case Kind.ShopDiscount: S.ShopDiscount = Mathf.Max(S.ShopDiscount, e.Value); break;
                    case Kind.GnomeValuables: S.GnomeValuables += (int)e.Value; break;
                    case Kind.KillExtraValuable: KillExtraValuable += (int)e.Value; break;
                    case Kind.SurplusBonus: S.SurplusBonus += e.Value; break;
                    case Kind.OrbValueFlat: S.PlayerOrbFlat += e.Value; break;
                    case Kind.OrbPoker: S.OrbPoker = true; break;
                    case Kind.HeadStart: S.HeadStart = true; break;
                }
            }

            // Taxman's Kin: start every level at 50 HP
            if (localOwned.Any(a => a.Effects.Any(e => e.Kind == Kind.StartHurt)))
            {
                var local = SemiFunc.PlayerAvatarLocal();
                if (local != null && local.playerHealth != null)
                {
                    int hp = LocalHealth(local.playerHealth);
                    if (hp > 50) local.playerHealth.Hurt(hp - 50, false, -1);
                }
            }
            ApplyQuota();
            TMPlugin.Log.LogInfo("Taxman Mayhem: level " + level + " resolved — " + picks.Count + " breaks, " + enemies.Count + " audits");
        }

        // === PLAYER SIDE ===
        public static void ApplyPlayerAugment(string steam, Augment a, bool vanilla)
        {
            var S = TMPlugin.S;
            S.OwnedOf(steam).Add(a);
            bool isLocal = steam == TMPlugin.LocalSteam;
            var pm = PunManager.instance;
            foreach (var e in a.Effects)
            {
                int n = (int)e.Value;
                switch (e.Kind)
                {
                    case Kind.GrabRange: if (vanilla && pm != null) pm.UpgradePlayerGrabRange(steam, n); break;
                    case Kind.GrabStrength: if (vanilla && pm != null) pm.UpgradePlayerGrabStrength(steam, n); break;
                    case Kind.ThrowStrength: if (vanilla && pm != null) pm.UpgradePlayerThrowStrength(steam, n); break;
                    case Kind.Stamina: if (vanilla && pm != null) pm.UpgradePlayerEnergy(steam, n); break;
                    case Kind.SprintSpeed: if (vanilla && pm != null) pm.UpgradePlayerSprintSpeed(steam, n); break;
                    case Kind.Health: if (vanilla && pm != null) pm.UpgradePlayerHealth(steam, n); break;
                    case Kind.ExtraJump: if (vanilla && pm != null) pm.UpgradePlayerExtraJump(steam, n); break;
                    case Kind.TumbleLaunch: if (vanilla && pm != null) pm.UpgradePlayerTumbleLaunch(steam, n); break;
                    case Kind.TumbleClimb: if (vanilla && pm != null) pm.UpgradePlayerTumbleClimb(steam, n); break;
                    case Kind.TumbleWings: if (vanilla && pm != null) pm.UpgradePlayerTumbleWings(steam, n); break;
                    case Kind.CrouchRest: if (vanilla && pm != null) pm.UpgradePlayerCrouchRest(steam, n); break;
                    case Kind.HeadBattery: if (vanilla && pm != null) pm.UpgradeDeathHeadBattery(steam, n); break;
                    case Kind.MoveSpeed: break; // handled per-frame from the player's base speed (the game resets MoveSpeed on its own; poking it directly lost the bonus)
                    case Kind.HurtTaken: if (isLocal) S.HurtTaken += e.Value; break;
                    case Kind.EnvHurtTaken: if (isLocal) S.EnvHurtTaken = Mathf.Max(0.1f, S.EnvHurtTaken - e.Value); break;
                    case Kind.FullRevive: if (isLocal) S.FullRevive = true; break;
                    case Kind.HealBonus: if (isLocal) S.HealBonus += e.Value; break;
                    case Kind.Magnet: if (isLocal) S.Magnet = true; break;
                    case Kind.QuietFeet: if (isLocal) S.QuietFeet = true; break;
                    case Kind.BeamTeam: if (isLocal) S.BeamTeam = true; break;
                    case Kind.HealingBeam: if (isLocal) S.HealingBeam = true; break;
                    case Kind.GhostStep: if (isLocal) S.GhostStep = true; break;
                    case Kind.OrbMagnet: if (isLocal) S.OrbMagnet = true; break;
                    case Kind.AntiOvercharge: if (isLocal) S.AntiOvercharge = true; break;
                    case Kind.TumbleImpactDamage:
                        if (isLocal) { S.TumbleDmg = Mathf.Max(S.TumbleDmg, e.Value); S.TumbleRadius = Mathf.Max(S.TumbleRadius, e.Name.Length > 0 ? float.Parse(e.Name, System.Globalization.CultureInfo.InvariantCulture) : 3f); }
                        break;
                    case Kind.SteadyHands: if (isLocal) S.SteadyHands = Mathf.Max(S.SteadyHands, e.Value); break;
                    case Kind.ItemWhisperer: if (isLocal) S.ItemWhisperer = true; break;
                    case Kind.HudExtraction: if (isLocal) S.HudExtraction = true; break;
                    case Kind.HudValuables: if (isLocal) { S.HudValuables = true; S.HudValuableRadius = Mathf.Max(S.HudValuableRadius, e.Value); } break;
                    case Kind.Trampoline: if (isLocal) S.Trampoline = true; break;
                    case Kind.GhostGrabber: if (isLocal) S.GhostGrabber = true; break;
                    case Kind.DuckGod: if (isLocal) S.DuckGod = true; break;
                    case Kind.LightPack: if (isLocal) S.LightPack = Mathf.Max(S.LightPack, e.Value); break;
                    case Kind.QuickHands: if (isLocal) S.QuickHands = true; break;
                    case Kind.Slingshot: if (isLocal) { S.Slingshot = true; S.SlingshotBonus = Mathf.Max(S.SlingshotBonus, e.Value); if (e.Name.Length > 0) S.SlingsRadius = float.Parse(e.Name, System.Globalization.CultureInfo.InvariantCulture); } break;
                    case Kind.HeadHopper: if (isLocal) { S.HeadHopper = true; S.HeadHopperDmg = e.Value; } break;
                    case Kind.Adrenaline: if (isLocal) { S.Adrenaline = true; S.AdrenalineBonus = Mathf.Max(S.AdrenalineBonus, e.Value); } break;
                    case Kind.Blink: if (isLocal) { S.Blink = true; S.BlinkDistance = e.Value; } break;
                    case Kind.MidasBeam: if (isLocal) { S.Midas = true; S.MidasSeconds = e.Value; if (e.Name.Length > 0) S.MidasMult = float.Parse(e.Name, System.Globalization.CultureInfo.InvariantCulture); } break;
                }
            }
        }

        // === ENEMY SIDE (level scoped) ===
        // === AUDIT MEMORY — audits that persist across levels (host setting AuditMemory: Off / StatOnly / Full) ===
        static readonly HashSet<Kind> SpawnListKinds = new HashSet<Kind> { Kind.SpawnForce, Kind.SpawnReplace, Kind.SpawnMultiply, Kind.SpawnDuplicate, Kind.SpawnExtra, Kind.SpawnHoldingValuable, Kind.SnatcherRent, Kind.HugItOut, Kind.HideSeek, Kind.Blind, Kind.Omniscient };
        static bool IsSpawnList(Augment a) { return a.Effects.Any(e => SpawnListKinds.Contains(e.Kind)); }
        // StatOnly keeps ONLY these: enemy dials + the few 'environment' audits sold as persistent. Level gimmicks (debuffs on players, gambit, quota, orbs, economy) expire.
        static readonly HashSet<Kind> StandingKinds = new HashSet<Kind> { Kind.EnemyHP, Kind.EnemySpeed, Kind.EnemyVision, Kind.EnemyHearing, Kind.EnemyDamage, Kind.EnemyHPByName, Kind.EnemyDamageByName, Kind.SturdyBones, Kind.InvestigateRange, Kind.StunResetSpeed, Kind.GrabForceMult, Kind.AlarmRadius, Kind.DespawnLinger, Kind.BlindRage, Kind.EnemyOvercharge, Kind.NoHealthPacks, Kind.InstantAlarm };
        static bool IsStat(Augment a) { return !IsSpawnList(a) && a.Effects.Length > 0 && a.Effects.All(e => StandingKinds.Contains(e.Kind)); }
        static string MemoryMode()
        {
            string m = TMPlugin.IsHost ? TMPlugin.AuditMemory.Value : TMPlugin.S.AuditMemoryMode;
            return string.IsNullOrEmpty(m) ? "StatOnly" : m;
        }
        // update the standing list from a freshly resolved level's audits (no application)
        public static void TrackStanding(List<Augment> enemies)
        {
            var S = TMPlugin.S;
            string mode = MemoryMode();
            if (mode.StartsWith("O", StringComparison.OrdinalIgnoreCase)) { S.Standing.Clear(); return; }
            bool full = mode.StartsWith("F", StringComparison.OrdinalIgnoreCase);
            foreach (var a in enemies)
            {
                bool spawnList = IsSpawnList(a);
                if (!full && !IsStat(a)) continue;
                if (spawnList) S.Standing.RemoveAll(s => IsSpawnList(s) && s.Id != a.Id); // only the newest spawn-list audit counts
                if (!S.Standing.Contains(a)) S.Standing.Add(a);
            }
        }
        // after a level's own audits are applied: re-apply the standing ones (they were reset with the level state)
        static void ApplyStandingAudits(List<Augment> enemies)
        {
            var S = TMPlugin.S;
            TrackStanding(enemies);
            foreach (var a in S.Standing)
                if (!enemies.Contains(a) && !S.Audits.Contains(a)) ApplyAudit(a, false);
        }

        public static void ApplyAudit(Augment a) { ApplyAudit(a, true); }
        public static void ApplyAudit(Augment a, bool current)
        {
            var S = TMPlugin.S;
            if (current) { if (S.Audits.Contains(a)) return; S.Audits.Add(a); }
            foreach (var e in a.Effects)
            {
                switch (e.Kind)
                {
                    case Kind.EnemyHP: S.HPMult *= 1f + e.Value; break;
                    case Kind.EnemySpeed: S.SpeedMult *= 1f + e.Value; break;
                    case Kind.EnemyVision: S.VisionMult *= 1f + e.Value; break;
                    case Kind.EnemyHearing: S.HearingMult *= 1f + e.Value; break;
                    case Kind.EnemyDamage: S.DamageMult *= 1f + e.Value; break;
                    case Kind.Gambit: S.GambitChance += e.Value; break;
                    case Kind.Blind: S.Blind = true; break;
                    case Kind.Omniscient: S.Omniscient = true; break;
                    case Kind.Quota: S.QuotaMult *= 1f + e.Value; break;
                    case Kind.SpawnForce:
                        foreach (var key in e.Name.Split('+')) { var s = FindSetup(key); if (s != null) S.ForcedQueue.Enqueue(s); }
                        break;
                    case Kind.SpawnExtra:
                        var ed = EnemyDirector.instance;
                        if (ed != null)
                            for (int i = 0; i < (int)e.Value; i++)
                            {
                                EnqueueRandom(ed.enemiesDifficulty1); EnqueueRandom(ed.enemiesDifficulty2); EnqueueRandom(ed.enemiesDifficulty3);
                            }
                        break;
                    case Kind.GrabberRangeDebuff:
                        {
                            var local = SemiFunc.PlayerAvatarLocal();
                            if (local != null && local.physGrabber != null)
                            {
                                float old = local.physGrabber.grabRange;
                                local.physGrabber.grabRange *= 1f - e.Value;
                                S.GrabRangeDelta += local.physGrabber.grabRange - old;
                            }
                        }
                        break;
                    case Kind.PlayerJumpDebuff:
                        // accumulate the factor so two stacked debuffs revert fully at level end (assigning it leaked permanent jump loss)
                        if (PlayerController.instance != null) { PlayerController.instance.JumpForce *= 1f - e.Value; S.JumpDebuffFactor *= 1f - e.Value; }
                        break;
                    case Kind.DespawnLinger: S.DespawnLinger = Mathf.Max(S.DespawnLinger, e.Value); break;
                    case Kind.AlarmRadius: S.AuditAlarmMult *= 1f + e.Value; break;
                    case Kind.EnemyOvercharge: S.EnemyOvercharge = true; break;
                    case Kind.OrbsExplode: S.OrbsExplode = true; break;
                    case Kind.CarryHeavy: S.CarryHeavy = true; break;
                    case Kind.EnemyDamageByName: { string k = e.Name.ToLowerInvariant(); float cur; S.EnemyDmgByName[k] = (S.EnemyDmgByName.TryGetValue(k, out cur) ? cur : 1f) * (1f + e.Value); } break;
                    case Kind.SturdyBones: S.SturdyBones = true; break;
                    case Kind.BlindRage: S.BlindRage = true; break;
                    case Kind.InstantAlarm: S.InstantAlarm = true; break;
                    case Kind.NoHealthPacks: S.NoHealthPacks = true; break;
                    case Kind.OrbValueFlat: S.AuditOrbFlat += e.Value; break;
                    case Kind.ExplosionSize: S.ExplosionSize = Mathf.Max(S.ExplosionSize, e.Value); break;
                    case Kind.StunResetSpeed: S.StunResetSpeed = Mathf.Max(S.StunResetSpeed, e.Value); break;
                    case Kind.HideSeek: S.HideSeek = true; break;
                    case Kind.GrabForceMult: S.GrabForceMult = Mathf.Max(S.GrabForceMult, e.Value); break;
                    case Kind.OrbTough: S.OrbTough = true; break;
                    case Kind.InvestigateRange: S.InvestigateRange = Mathf.Max(S.InvestigateRange, e.Value); break;
                    case Kind.SpawnNearExtraction: S.SpawnNearExtraction = Mathf.Max(S.SpawnNearExtraction, e.Value); break;
                    case Kind.EnemyHPByName: { string k = e.Name.ToLowerInvariant(); float cur; S.EnemyHPByName[k] = (S.EnemyHPByName.TryGetValue(k, out cur) ? cur : 1f) * (1f + e.Value); } break;
                    case Kind.SpawnHoldingValuable: S.SpawnHoldingValuable = true; break;
                    case Kind.SnatcherRent: S.SnatcherRent = true; break;
                    case Kind.HugItOut: S.HugItOut = true; break;
                }
            }
        }

        static void EnqueueRandom(List<EnemySetup> pool)
        {
            var live = pool.Where(x => x != null).ToList();
            if (live.Count > 0) TMPlugin.S.ForcedQueue.Enqueue(live[Rng.Next(live.Count)]);
        }

        public static void ApplyQuota()
        {
            var S = TMPlugin.S;
            if (S.QuotaApplied || Mathf.Abs(S.QuotaMult - 1f) < 0.001f) return;
            var rd = RoundDirector.instance;
            if (rd == null) return;
            int goal = (int)F_HaulGoal.GetValue(rd);
            if (goal <= 0) return;
            F_HaulGoal.SetValue(rd, Mathf.Max(1000, Mathf.RoundToInt(goal * S.QuotaMult)));
            S.QuotaApplied = true;
        }

        // === ENEMY SETUP LOOKUP BY NAME FRAGMENT ===
        public static EnemySetup FindSetup(string key)
        {
            var ed = EnemyDirector.instance;
            if (ed == null) return null;
            if (_setupByName == null)
            {
                _setupByName = new Dictionary<string, EnemySetup>();
                var all = ed.enemiesDifficulty1.Concat(ed.enemiesDifficulty2).Concat(ed.enemiesDifficulty3).Where(x => x != null).ToList();
                // setups that only exist outside the difficulty pools (level-specific lists) still count
                all = all.Concat(Resources.FindObjectsOfTypeAll<EnemySetup>().Where(x => x != null && !all.Contains(x))).ToList();
                if (!_namesLogged)
                {
                    _namesLogged = true;
                    TMPlugin.Log.LogInfo("Enemy setups: " + string.Join(", ", all.Select(x => x.name)));
                }
                    // card name -> the game's internal setup name (the Clown = "Enemy - Beamer", the laser clown; ClownTrap is the unrelated jack-in-the-box)
                var map = new Dictionary<string, string> {
                    { "duck", "Enemy - Duck" }, { "clown", "Enemy - Beamer" }, { "beamer", "Enemy - Beamer" }, { "gnome", "Enemy - Gnome" }, { "headman", "Enemy - Head" },
                    { "loom", "Enemy - Shadow" }, { "reaper", "Enemy - Robe" }, { "apex", "Enemy - Hunter" }, { "trudge", "Enemy - Slow Walker" },
                    { "shadow", "Enemy - Shadow" }, { "mentalist", "Enemy - Bowtie" }, { "rugrat", "Enemy - Snatcher" }, { "hugger", "Enemy - Heart Hugger" }, { "tricycle", "Enemy - Tricycle" },
                    { "hunter", "Enemy - Hunter" }, { "robe", "Enemy - Robe" }, { "slowwalker", "Enemy - Slow Walker" }, { "bowtie", "Enemy - Bowtie" }, { "snatcher", "Enemy - Snatcher" }
                };
                foreach (var kv in map)
                {
                    string want = kv.Value.ToLowerInvariant();
                    var hit = all.FirstOrDefault(x => x.name.ToLowerInvariant() == want) ?? all.FirstOrDefault(x => x.name.ToLowerInvariant().Contains(want));
                    if (hit != null) _setupByName[kv.Key] = hit;
                    else TMPlugin.Log.LogWarning("No enemy setup matched '" + kv.Key + "' (" + kv.Value + ")");
                }
            }
            EnemySetup setup;
            return _setupByName.TryGetValue(key.ToLowerInvariant(), out setup) ? setup : null;
        }

        // === RETRO SPAWN — spawn-type audits applied to the level that already generated (host only) ===
        // The game picks its monsters DURING level generation, before the draft resolves, so the GetEnemy hook
        // is always too late. After a fresh resolution the host edits the live enemy list instead:
        // SpawnReplace swaps a monster in place; Duplicate/Multiply/Force add monsters beside existing ones.
        public static bool RetroBusy;

        static EnemySetup SetupOf(EnemyParent ep)
        {
            if (ep == null || ep.gameObject == null) return null;
            string n = ep.gameObject.name;
            EnemySetup best = null;
            foreach (var s in _setupByName.Values)
            {
                if (s == null || string.IsNullOrEmpty(s.name) || !n.StartsWith(s.name, StringComparison.Ordinal)) continue;
                if (best == null || s.name.Length > best.name.Length) best = s;
            }
            return best;
        }

        // loose lookup for card names like "head" / "slow walker" / "peeper": exact key first, then the shortest setup whose name contains it (never a Group)
        static EnemySetup FindSetupLoose(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var exact = FindSetup(name);
            if (exact != null) return exact;
            string want = name.ToLowerInvariant();
            EnemySetup best = null;
            foreach (var s in _setupByName.Values)
            {
                if (s == null || string.IsNullOrEmpty(s.name) || s.name.Contains("Group")) continue;
                if (s.name.ToLowerInvariant().Contains(want) && (best == null || s.name.Length < best.name.Length)) best = s;
            }
            return best;
        }

        public static void RetroSpawn()
        {
            if (!TMPlugin.IsHost || TMPlugin.Instance == null || RetroBusy) return;
            RetroBusy = true;
            TMPlugin.Instance.StartCoroutine(RetroRoutine());
        }

        public static bool SpawnEnemy(EnemySetup s, Vector3 pos)
        {
            if (s == null || s.spawnObjects == null || s.spawnObjects.Count == 0) return false;
            if (s.spawnObjects.Any(p => p == null || p.Prefab == null)) return false;
            LevelGenerator.Instance.EnemySpawn(s, pos);
            if (RunManager.instance != null) RunManager.instance.enemiesSpawned.Add(s);
            return true;
        }

        // multiplayer room objects come from a prefab pool the level only pre-filled with ITS picks;
        // run the game's own PrefabsPrepare so a never-rolled monster (e.g. the Clown) exists on every client
        public static System.Collections.IEnumerator PrefabsReady(EnemySetup s)
        {
            if (!TMPlugin.IsMP || s == null || s.spawnObjects == null) yield break;
            if (!s.spawnObjects.Any(p => p == null || p.Prefab == null)) yield break;
            System.Collections.IEnumerator routine = null;
            try
            {
                var mi = typeof(LevelGenerator).GetMethod("PrefabsPrepare", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mi != null) routine = mi.Invoke(LevelGenerator.Instance, new object[] { s.spawnObjects, null, null }) as System.Collections.IEnumerator;
            }
            catch (Exception e) { TMPlugin.Log.LogWarning("[Taxman] PrefabsPrepare failed: " + e.GetBaseException().Message); }
            if (routine != null) yield return TMPlugin.Instance.StartCoroutine(routine);
            float t = 0f;
            while (t < 10f && s.spawnObjects.Any(p => p != null && p.Prefab == null)) { yield return null; t += Time.deltaTime; }
        }

        static void RemoveEnemy(EnemyParent ep, EnemySetup cur)
        {
            var ed = EnemyDirector.instance;
            if (ed != null && ed.enemiesSpawned != null) ed.enemiesSpawned.Remove(ep);
            if (cur != null && RunManager.instance != null) RunManager.instance.enemiesSpawned.Remove(cur);
            if (TMPlugin.IsMP && ep.photonView != null) PhotonNetwork.Destroy(ep.photonView);
            else if (ep.gameObject != null) UnityEngine.Object.Destroy(ep.gameObject);
        }

        static System.Collections.IEnumerator RetroRoutine()
        {
            var S = TMPlugin.S;
            EnemyDirector ed = null; float waited = 0f;
            while (waited < 6f)
            {
                ed = EnemyDirector.instance;
                if (ed != null && ed.enemiesSpawned != null && ed.enemiesSpawned.Count > 0) break;
                yield return null; waited += Time.deltaTime;
            }
            FindSetup("duck"); // makes sure the name map exists
            if (ed == null || ed.enemiesSpawned == null || LevelGenerator.Instance == null || GameDirector.instance == null)
            {
                TMPlugin.Log.LogWarning("[Taxman] retro spawn skipped: level not ready");
                S.ForcedQueue.Clear(); S.DupQueue.Clear(); RetroBusy = false; yield break;
            }

            var existing = ed.enemiesSpawned.Where(x => x != null).ToList();
            var spots = existing.Select(x => x.transform.position).ToList();
            var local = SemiFunc.PlayerAvatarLocal();
            while (spots.Count == 0 && local != null) spots.Add(local.transform.position + local.transform.forward * 10f);
            var extras = new List<KeyValuePair<EnemySetup, Vector3>>();

            int replaced = 0, added = 0;
            foreach (var ep in existing)
            {
                if (ep == null) continue;
                Vector3 pos = ep.transform.position;
                var cur = SetupOf(ep);
                var final = cur;
                foreach (var a in S.Audits)
                    foreach (var e in a.Effects)
                    {
                        if (e.Kind == Kind.SpawnReplace && UnityEngine.Random.value < e.Value) { var alt = FindSetup(e.Name); if (alt != null) final = alt; }
                        else if (e.Kind == Kind.SpawnDuplicate && final != null && UnityEngine.Random.value < e.Value) extras.Add(new KeyValuePair<EnemySetup, Vector3>(final, pos));
                        else if (e.Kind == Kind.SpawnMultiply)
                        {
                            var target = FindSetup(e.Name);
                            if (target == null || cur != target) continue; // identity match, same rule as the roll-time hook
                            int copies = (int)Math.Floor(e.Value - 1f);
                            if (UnityEngine.Random.value < (e.Value - 1f - copies)) copies++;
                            for (int i = 0; i < copies; i++) extras.Add(new KeyValuePair<EnemySetup, Vector3>(target, pos));
                        }
                    }
                if (final != null && cur != null && final != cur && spots.Count > 0)
                {
                    yield return PrefabsReady(final);
                    if (SpawnEnemy(final, pos + UnityEngine.Random.insideUnitSphere * 1.5f)) { RemoveEnemy(ep, cur); replaced++; }
                }
            }
            while (S.DupQueue.Count > 0) extras.Add(new KeyValuePair<EnemySetup, Vector3>(S.DupQueue.Dequeue(), spots.Count > 0 ? spots[UnityEngine.Random.Range(0, spots.Count)] : Vector3.zero));
            while (S.ForcedQueue.Count > 0)
            {
                var s = S.ForcedQueue.Dequeue();
                if (spots.Count > 0) extras.Add(new KeyValuePair<EnemySetup, Vector3>(s, spots[UnityEngine.Random.Range(0, spots.Count)]));
            }
            foreach (var kv in extras)
            {
                if (kv.Key == null || kv.Value == Vector3.zero) continue;
                yield return PrefabsReady(kv.Key);
                if (SpawnEnemy(kv.Key, kv.Value + UnityEngine.Random.insideUnitSphere * 2f)) added++;
                yield return null;
            }
            S.DupQueue.Clear();
            Hugger.Clear();
            // multiplier audits (Gnome Horde x2, Gnome Apocalypse x5...): x N of zero is zero, so if the monster is not on the map the card brings N of its own
            var multFor = new HashSet<string>();
            foreach (var a in S.Audits)
                foreach (var e in a.Effects)
                {
                    if (e.Kind != Kind.SpawnMultiply || e.Value <= 1f || !multFor.Add(e.Name) || spots.Count == 0) continue;
                    var target = FindSetupLoose(e.Name);
                    if (target == null || ed.enemiesSpawned.Any(x => x != null && SetupOf(x) == target)) continue;
                    int n = Mathf.Max(1, Mathf.RoundToInt(e.Value));
                    yield return PrefabsReady(target);
                    for (int i = 0; i < n; i++)
                    {
                        if (SpawnEnemy(target, spots[UnityEngine.Random.Range(0, spots.Count)] + UnityEngine.Random.insideUnitSphere * 2f)) added++;
                        yield return null;
                    }
                }
            // named-monster audits (Hard Targets, Sharp Teeth, Eye in the Sky): a target that is not on the map gets sent in, one each
            var sentFor = new HashSet<string>();
            foreach (var a in S.Audits)
                foreach (var e in a.Effects)
                {
                    if ((e.Kind != Kind.EnemyHPByName && e.Kind != Kind.EnemyDamageByName) || e.Value <= 0f || !sentFor.Add(e.Name)) continue;
                    var target = FindSetupLoose(e.Name);
                    if (target == null) continue;
                    bool present = ed.enemiesSpawned.Any(x => x != null && SetupOf(x) == target);
                    if (present || spots.Count == 0) continue;
                    yield return PrefabsReady(target);
                    if (SpawnEnemy(target, spots[UnityEngine.Random.Range(0, spots.Count)] + UnityEngine.Random.insideUnitSphere * 2f)) added++;
                    yield return null;
                }
            if (S.HugItOut)
            {
                var hugger = FindSetup("hugger");
                if (hugger != null)
                    foreach (var ep in ed.enemiesSpawned.ToList())
                    {
                        if (ep == null || ep.gameObject == null || ep.gameObject.name.Contains("Hugger")) continue;
                        yield return PrefabsReady(hugger);
                        if (SpawnEnemy(hugger, ep.transform.position + Vector3.up * 1.2f)) { Hugger.Mark(ep); added++; }
                        yield return null;
                    }
            }
            TMPlugin.Log.LogInfo("[Taxman] retro spawn: " + replaced + " swapped, " + added + " added");
            if (replaced + added > 0) Taxman.Say("AUDIT ENFORCED. The field audit has been... re-staffed.");
            RetroBusy = false;
        }

        // === PER-FRAME ===
        public static void Tick()
        {
            var S = TMPlugin.S;
            MagnetShieldTick();
            bool ghostCrouching = S.GhostStep && PlayerController.instance != null && PlayerController.instance.Crouching;
            var ed = EnemyDirector.instance;
            if (ed != null && ed.enemiesSpawned != null)
            {
                foreach (var ep in ed.enemiesSpawned)
                {
                    if (ep == null) continue;
                    // per-enemy one-time setup: stun recovery, grab-force threshold, investigate range
                    if (!S.EnemySetupDone.Contains(ep))
                    {
                        S.EnemySetupDone.Add(ep);
                        var er = ep.GetComponentInChildren<EnemyRigidbody>(true);
                        if (er != null)
                        {
                            if (S.StunResetSpeed > 0f) er.stunResetSpeed *= 1f + S.StunResetSpeed;
                            if (S.GrabForceMult > 0f && er.grabForceNeeded != null)
                            {
                                float orig; if (!S.GrabForceOriginal.TryGetValue(er.grabForceNeeded, out orig)) S.GrabForceOriginal[er.grabForceNeeded] = er.grabForceNeeded.amount;
                                er.grabForceNeeded.amount = orig * (1f + S.GrabForceMult);
                            }
                        }
                        if (S.InvestigateRange > 0f)
                        {
                            var en = EnemyOf(ep);
                            var inv = en == null || F_StateInvestigate == null ? null : F_StateInvestigate.GetValue(en) as EnemyStateInvestigate;
                            if (inv != null) inv.rangeMultiplier *= 1f + S.InvestigateRange;
                        }
                        if (S.HideSeek)
                        {
                            var rends = ep.GetComponentsInChildren<Renderer>(true);
                            var list = new List<Renderer>();
                            foreach (var r in rends) if (r != null && r.enabled) list.Add(r);
                            S.HideRenderers[ep] = list.ToArray();
                        }
                    }
                    // Hide and Seek: only visible while actively hunting
                    if (S.HideSeek && ep != null && IsSpawned(ep)) // destroyed Unity objects compare equal to null and must never become dictionary keys
                    {
                        Renderer[] rends2;
                        if (S.HideRenderers.TryGetValue(ep, out rends2))
                        {
                            var en2 = EnemyOf(ep);
                            var st = en2 == null ? EnemyState.None : en2.CurrentState;
                            bool show = st == EnemyState.Chase || st == EnemyState.ChaseBegin || st == EnemyState.ChaseSlow || st == EnemyState.Stunned || st == EnemyState.LookUnder;
                            foreach (var r in rends2) if (r != null) r.enabled = show;
                        }
                    }
                    // cached per enemy: GetComponentsInChildren allocates every call, and this loop runs every frame
                    EnemyVision[] visions;
                    if (ep == null) continue; // destroyed this frame: skip before it reaches the cache dictionary
                    if (!S.VisionCache.TryGetValue(ep, out visions)) { visions = ep.GetComponentsInChildren<EnemyVision>(true); S.VisionCache[ep] = visions; }
                    foreach (var v in visions)
                    {
                        if (!S.VisionDone.Contains(v))
                        {
                            S.VisionDone.Add(v);
                            if (Mathf.Abs(S.VisionMult - 1f) > 0.001f)
                            {
                                v.VisionDistance *= S.VisionMult; v.VisionDistanceClose *= S.VisionMult; v.VisionDistanceCloseCrouch *= S.VisionMult;
                            }
                            if (Mathf.Abs(S.CrouchVisionMult - 1f) > 0.001f) v.VisionDistanceCloseCrouch *= S.CrouchVisionMult; // Gremlin (team-wide)
                        }
                        bool blindNow = S.Blind;
                        if (!blindNow && ghostCrouching)
                        {
                            var par = ParentOf(v);
                            string n = par == null ? "" : (par.enemyName ?? "").ToLowerInvariant();
                            if (n.Contains("oogly") || n.Contains("peeper") || n.Contains("ceiling")) blindNow = true;
                        }
                        if (blindNow && IsSpawned(ep)) F_DisableTimer.SetValue(v, 0.5f);
                    }
                }
            }

            if (S.Omniscient && TMPlugin.IsHost)
            {
                _omniTimer -= Time.deltaTime;
                if (_omniTimer <= 0f && ed != null)
                {
                    _omniTimer = 3f;
                    var targets = SemiFunc.PlayerGetList().Where(p => !IsDisabled(p)).ToList();
                    if (targets.Count > 0) ed.SetInvestigate(targets[Rng.Next(targets.Count)].transform.position, 1000f, false);
                }
            }

            var local = SemiFunc.PlayerAvatarLocal();
            if (local == null) return;

            // Player walk speed: own the game's base (playerOriginalMoveSpeed) instead of MoveSpeed. The game resets MoveSpeed to that base on
            // tumbles/overrides/level start, so Spring Heels, Mule, Adrenaline and Carry Heavy are all baked into the base every frame. Idempotent.
            if (PlayerController.instance != null && F_OrigMoveSpeed != null)
            {
                var pc = PlayerController.instance;
                if (S.BaseMoveSpeed <= 0f) S.BaseMoveSpeed = (float)F_OrigMoveSpeed.GetValue(pc);
                if (S.BaseMoveSpeed > 0f)
                {
                    float want = 1f;
                    foreach (var a in S.OwnedOf(TMPlugin.LocalSteam)) foreach (var e in a.Effects) if (e.Kind == Kind.MoveSpeed) want *= 1f + e.Value;
                    if (S.AdrenalineActive) want *= 1f + S.AdrenalineBonus;
                    if (S.CarrySlowActive) want *= S.CarrySlowFactor;
                    float curOrig = (float)F_OrigMoveSpeed.GetValue(pc);
                    float target = S.BaseMoveSpeed * want;
                    if (Mathf.Abs(curOrig - target) > 0.00001f)
                    {
                        if (Mathf.Abs(pc.MoveSpeed - curOrig) < 0.00001f) pc.MoveSpeed = target; // only when the game is at rest (never mid-lerp/override)
                        F_OrigMoveSpeed.SetValue(pc, target);
                    }
                }
            }

            // Second Skeleton: dead -> revived at 1 HP -> full heal
            if (S.FullRevive && local.playerHealth != null)
            {
                int hp = LocalHealth(local.playerHealth);
                bool dead = hp <= 0 || IsDisabled(local);
                if (S.WasDead && !dead && hp > 0 && hp <= 1) { local.playerHealth.Heal(999, true); Taxman.Say("Second Skeleton invoked. Back on the clock. {:D}"); }
                S.WasDead = dead;
            }

            // Magnet Semibot (G)
            if (S.Magnet)
            {
                _magnetCd -= Time.deltaTime;
                var kb = Keyboard.current;
                if (kb != null && kb.gKey.wasPressedThisFrame && _magnetCd <= 0f)
                {
                    _magnetCd = 10f;
                    MagnetAt(local.transform.position); // host-bridged so non-host players can move host-owned items
                    Taxman.Say("Magnet authorized. {:D}");
                }
            }

            // === v3 hook set ===
            // Ghost Grabber: beam targets only grab-objects, so walls no longer stop the ray
            if (S.GhostGrabber && local.physGrabber != null && F_GrabMask != null)
            {
                if (!S.OriginalMaskStored) { S.OriginalMaskStored = true; S.OriginalGrabMask = (int)F_GrabMask.GetValue(local.physGrabber); }
                int layer = LayerMask.NameToLayer("Phys Grab Object");
                if (layer >= 0) F_GrabMask.SetValue(local.physGrabber, 1 << layer);
            }
            // Scope Creep / Bird Dog: cache world objects once a second for the HUD markers
            if (S.HudValuables || S.HudExtraction)
            {
                ValuableCacheTimer -= Time.deltaTime;
                if (ValuableCacheTimer <= 0f)
                {
                    ValuableCacheTimer = 1f;
                    ValuableCache.Clear(); ExtractionCache.Clear();
                    if (S.HudValuables) ValuableCache.AddRange(UnityEngine.Object.FindObjectsOfType<ValuableObject>());
                    if (S.HudExtraction) ExtractionCache.AddRange(UnityEngine.Object.FindObjectsOfType<ExtractionPoint>());
                }
            }
            // Trampoline: one extra bounce per tumble when landing hard
            if (S.Trampoline)
            {
                var tum = F_Tumble.GetValue(local) as PlayerTumble;
                var tobj = tum == null || F_TumbleObj == null ? null : F_TumbleObj.GetValue(tum) as PhysGrabObject;
                if (IsTumbling(local) && tobj != null && tobj.rb != null)
                {
                    float vy = tobj.rb.linearVelocity.y;
                    if (S.PrevTumbleVy < -4f && vy > -0.5f && !S.BouncedThisTumble) { tobj.rb.linearVelocity = new Vector3(tobj.rb.linearVelocity.x, 7f, tobj.rb.linearVelocity.z); S.BouncedThisTumble = true; }
                    S.PrevTumbleVy = vy;
                }
                else { S.BouncedThisTumble = false; S.PrevTumbleVy = 0f; }
            }
            S.DuckCooldown -= Time.deltaTime;
            // Steady Hands / Item Whisperer: item damage is computed ONLY on the host (ImpactDetector.FixedUpdate bails on
            // non-hosts), so the HOST enforces the softening for every player's held item, from each owner's synced augments
            if (TMPlugin.IsHost && GameDirector.instance != null && GameDirector.instance.PlayerList != null
                && S.Owned.Values.Any(l => l.Any(a => a.Effects.Any(e => e.Kind == Kind.SteadyHands || e.Kind == Kind.ItemWhisperer))))
            {
                foreach (var av in GameDirector.instance.PlayerList)
                {
                    var heldNow = HeldObject(av == null ? null : av.physGrabber);
                    if (heldNow == null) continue;
                    var owned = S.OwnedOf(SemiFunc.PlayerGetSteamID(av));
                    float sh = owned.Sum(a => a.Effects.Where(e => e.Kind == Kind.SteadyHands).Sum(e => e.Value));
                    bool iw = owned.Any(a => a.Effects.Any(e => e.Kind == Kind.ItemWhisperer));
                    if (sh <= 0f && !iw) continue;
                    var heldDet = Detector(heldNow);
                    if (heldDet == null) continue;
                    float[] orig;
                    if (!S.FragRestore.TryGetValue(heldNow, out orig))
                    {
                        orig = new[] { heldDet.fragilityMultiplier, heldDet.impactFragilityMultiplier, 0f };
                        S.FragRestore[heldNow] = orig;
                        heldDet.fragilityMultiplier *= iw ? 0.05f : (1f - sh);
                        heldDet.impactFragilityMultiplier *= iw ? 0.05f : (1f - sh);
                    }
                    orig[2] = Time.time; // last held
                }
            }
            // restore 2s after the last hold. Rebuilt, never Remove-by-key: a destroyed item compares equal to null and that throws.
            {
                var keepFrag = new Dictionary<PhysGrabObject, float[]>();
                foreach (var kv in S.FragRestore)
                {
                    if (kv.Key == null) continue;
                    if (Time.time - kv.Value[2] > 2f)
                    {
                        var d = Detector(kv.Key);
                        if (d != null) { d.fragilityMultiplier = kv.Value[0]; d.impactFragilityMultiplier = kv.Value[1]; }
                        continue;
                    }
                    keepFrag[kv.Key] = kv.Value;
                }
                S.FragRestore.Clear(); foreach (var kv in keepFrag) S.FragRestore[kv.Key] = kv.Value;
            }
            // Blind Rage: animators sped up after a hurt, restored after 5s
            if (S.BlindRage)
            {
                foreach (var kv in S.RageAnimators.ToList())
                {
                    if (kv.Key == null) { S.RageAnimators.Remove(kv.Key); continue; }
                    if (Time.time > kv.Value) { kv.Key.speed = 1f; S.RageAnimators.Remove(kv.Key); }
                }
            }
            // Head Start (host): deliver one small valuable to the truck for the lobby at level start
            // valuables spawn a few seconds into the level, so keep retrying (every ~0.25s) instead of burning the flag on an empty level
            if (S.HeadStart && TMPlugin.IsHost && !S.HeadStartDelivered && SemiFunc.PlayersAllInTruck() && Time.frameCount % 15 == 0)
            {
                if (Time.time - S.LevelSeenAt > 90f) { S.HeadStartDelivered = true; TMPlugin.Log.LogWarning("Head Start: no small valuable appeared within 90s — nothing delivered"); return; }
                ValuableObject best = null; float bestV = float.MaxValue;
                foreach (var vo in UnityEngine.Object.FindObjectsOfType<ValuableObject>())
                {
                    if (vo == null || F_DollarCurrent == null) continue;
                    float v = (float)F_DollarCurrent.GetValue(vo);
                    if (v <= 1500f && v < bestV && vo.transform.position.y > -50f) { best = vo; bestV = v; }
                }
                if (best != null)
                {
                    S.HeadStartDelivered = true;
                    // the physics body (PhysGrabObject) usually sits on the PARENT of the ValuableObject — search both ways
                    var pgo = best.GetComponentInParent<PhysGrabObject>() ?? best.GetComponentInChildren<PhysGrabObject>();
                    Vector3 spot = local.transform.position + local.transform.forward * 1.5f + Vector3.up * 0.6f;
                    if (pgo != null) { pgo.Teleport(spot, Quaternion.identity); S_MagnetShield(pgo, Time.time + 3.5f); }
                    else
                    {
                        var rb = best.GetComponentInParent<Rigidbody>() ?? best.GetComponentInChildren<Rigidbody>() ?? best.GetComponent<Rigidbody>();
                        if (rb != null) { rb.position = spot; rb.linearVelocity = Vector3.zero; } else best.transform.position = spot;
                    }
                    TMPlugin.Log.LogInfo("[Taxman] Head Start: moved '" + best.name + "' ($" + (int)bestV + ") to the truck");
                    Taxman.Say("Head Start delivered: one small asset, no charge. {:D}");
                }
            }
            // No Health Packs (host): sweep every health pack out of the level once it exists
            if (S.NoHealthPacks && TMPlugin.IsHost && !S.HealthPacksCleared && !SemiFunc.PlayersAllInTruck())
            {
                S.HealthPacksCleared = true;
                int n = 0;
                foreach (var hp in UnityEngine.Object.FindObjectsOfType<ItemHealthPack>())
                {
                    if (hp == null) continue;
                    var pv = hp.GetComponentInParent<PhotonView>() ?? hp.GetComponent<PhotonView>();
                    if (pv != null && pv.gameObject != null) PhotonNetwork.Destroy(pv.gameObject); else if (hp.gameObject != null) UnityEngine.Object.Destroy(hp.gameObject);
                    n++;
                }
                if (n > 0) Taxman.Say("Health packs recalled for audit. " + n + " units. {fedup}");
            }
            // Instant Alarm (host): open and alarm every extraction point the moment someone leaves the truck
            if (S.InstantAlarm && TMPlugin.IsHost && !S.AlarmActivated && !SemiFunc.PlayersAllInTruck())
            {
                S.AlarmActivated = true;
                int n = 0;
                foreach (var ep in UnityEngine.Object.FindObjectsOfType<ExtractionPoint>())
                {
                    var pv = ep == null ? null : ep.GetComponent<PhotonView>();
                    if (pv == null) continue;
                    RoundDirector.instance.ExtractionPointActivate(pv.ViewID); n++;
                }
                if (n > 0) Taxman.Say("All extraction points alarmed from the start. " + n + " of them. {:o}");
            }

            // Midas Beam: items held N seconds get flagged; the host applies the bump at haul time
            var midasObj = HeldObject(local.physGrabber);
            if (S.Midas && midasObj != null)
            {
                var vo = midasObj.GetComponent<ValuableObject>() ?? midasObj.GetComponentInChildren<ValuableObject>();
                var pvo = vo == null ? null : vo.GetComponent<PhotonView>() ?? vo.GetComponentInParent<PhotonView>();
                if (vo != null && pvo != null)
                {
                    int id = pvo.ViewID;
                    float t; S.MidasHeld.TryGetValue(id, out t); t += Time.deltaTime; S.MidasHeld[id] = t;
                    if (t >= S.MidasSeconds && !S.MidasMarked.Contains(id))
                    {
                        S.MidasMarked.Add(id);
                        if (TMPlugin.IsMP) { var arr = new List<int>(S.MidasMarked); PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "tm_midas", arr.ToArray() } }); }
                        Taxman.Say("Asset appraised: +25%. Hold it longer next time. {:D}");
                    }
                }
            }

            // Quick Hands: cut the grab press delay to near zero
            if (S.QuickHands && local.physGrabber != null && local.physGrabber.initialPressTimer > 0.02f) local.physGrabber.initialPressTimer = 0.02f;
            // Slingshot: remember what the local player held (3s grace after release)
            if (S.Slingshot)
            {
                var sh = HeldObject(local.physGrabber);
                if (sh != null) S.RecentlyHeld[sh] = Time.time + 3f;
                foreach (var kv in S.RecentlyHeld.ToList()) if (kv.Key == null || Time.time > kv.Value) S.RecentlyHeld.Remove(kv.Key);
            }
            // Adrenaline: faster while below half health
            if (S.Adrenaline)
            {
                int hp = LocalHealth(local.playerHealth);
                bool low = hp > 0 && hp * 2 <= Effects.LocalMaxHealth(local.playerHealth);
                if (low && !S.AdrenalineActive && PlayerController.instance != null) S.AdrenalineActive = true;   // speed itself is enforced per-frame from the base
                else if (!low && S.AdrenalineActive && PlayerController.instance != null) S.AdrenalineActive = false;
            }
            S.HeadCooldown -= Time.deltaTime; S.BlinkCooldown -= Time.deltaTime;
            var kb2 = Keyboard.current;
            // Head Hopper: as a dead head, G detonates for 100 around you
            if (S.HeadHopper && S.HeadCooldown <= 0f && kb2 != null && kb2.gKey.wasPressedThisFrame && LocalIsDeadHead(local))
            {
                S.HeadCooldown = 20f;
                Vector3 c = local.transform.position;
                HurtEnemiesNear(c, 4f, (int)S.HeadHopperDmg);
                Taxman.Say("Head Hopper detonation filed. HR will hear about this. {:o}");
            }
            // Blink: H teleports you forward (stops short of walls)
            if (S.Blink && S.BlinkCooldown <= 0f && kb2 != null && kb2.hKey.wasPressedThisFrame && !LocalIsDeadHead(local))
            {
                S.BlinkCooldown = 15f;
                Transform cam = Camera.main != null ? Camera.main.transform : local.transform;
                Vector3 dir = cam.forward; dir.y = 0f; if (dir.sqrMagnitude < 0.01f) dir = local.transform.forward;
                dir.Normalize();
                float dist = S.BlinkDistance;
                RaycastHit hit;
                if (Physics.Raycast(local.transform.position + Vector3.up * 0.5f, dir, out hit, dist + 0.5f, ~0, QueryTriggerInteraction.Ignore)) dist = Mathf.Max(0f, hit.distance - 0.6f);
                var rb = local.GetComponent<Rigidbody>() ?? (PlayerController.instance != null ? PlayerController.instance.GetComponent<Rigidbody>() : null);
                Vector3 delta = dir * dist;
                if (rb != null) rb.position += delta; else local.transform.position += delta;
                Taxman.Say("Blink approved. {:D}");
            }

            // === held-item based effects (local player) ===
            var held = HeldObject(local.physGrabber);
            // Tar Pit: carrying something very heavy slows you 10%
            if (S.CarryHeavy && PlayerController.instance != null)
            {
                bool heavy = held != null && held.rb != null && held.rb.mass >= 5f;
                if (heavy && !S.CarrySlowActive) { S.CarrySlowFactor = 0.9f; S.CarrySlowActive = true; }      // speed enforced from the base every frame
                else if (!heavy && S.CarrySlowActive) { S.CarrySlowActive = false; S.CarrySlowFactor = 1f; }
            }
            // Overcharged audit: monsters nearby overcharge your beam while you hold something
            if (S.EnemyOvercharge && held != null && ed != null && ed.enemiesSpawned != null)
            {
                S.OverchargeTimer -= Time.deltaTime;
                if (S.OverchargeTimer <= 0f)
                {
                    bool near = false;
                    foreach (var ep in ed.enemiesSpawned) if (ep != null && IsSpawned(ep) && Vector3.Distance(ep.transform.position, local.transform.position) < 10f) { near = true; break; }
                    if (near) { local.physGrabber.PhysGrabOverCharge(0.15f, 1f); S.OverchargeTimer = 0.5f; }
                }
            }
            // Beam Team / Healing Beam: grabbing a teammate's neck heals
            if ((S.BeamTeam || S.HealingBeam) && held != null)
            {
                var mate = held.GetComponentInParent<PlayerAvatar>();
                if (mate != null && mate != local && mate.playerHealth != null)
                {
                    S.HealAccum += Time.deltaTime;
                    if (S.HealAccum >= 1f)
                    {
                        int amt = (int)(S.HealAccum * (S.HealingBeam ? 10f : 3f));
                        S.HealAccum = 0f;
                        // HealOtherRPC only accepts the host or the avatar's owner as sender: a guest healing a TEAMMATE must go through the host
                        if (TMPlugin.IsMP && !TMPlugin.IsHost) RequestHostAction("heal", mate.transform.position, amt, mate.photonView.ViewID);
                        else mate.playerHealth.HealOther(amt, true);
                        if (S.BeamTeam) local.playerHealth.Heal(amt, true);
                    }
                }
            }
            // Tumble Weaponry / Explosive Personality: tumble impact -> splash damage
            if (S.TumbleDmg > 0f)
            {
                S.TumbleCooldown -= Time.deltaTime;
                var tumble = F_Tumble.GetValue(local) as PlayerTumble;
                if (tumble != null && S.TumbleCooldown <= 0f)
                {
                    var dmgObj = F_ImpactDmg.GetValue(tumble);
                    float dealt = dmgObj == null ? 0f : System.Convert.ToSingle(dmgObj);
                    if (dealt > 0f)
                    {
                        S.TumbleCooldown = 1.2f;
                        HurtEnemiesNear(local.transform.position, S.TumbleRadius, (int)S.TumbleDmg); // host-bridged
                    }
                }
            }
            // Repo Man: nearby Enemy Orbs drift toward every player who owns it (host-driven: item physics is host-authoritative)
            S.OrbTimer -= Time.deltaTime;
            if (TMPlugin.IsHost && S.OrbTimer <= 0f && S.Owned.Values.Any(l => l.Any(a => a.Effects.Any(e => e.Kind == Kind.OrbMagnet))))
            {
                S.OrbTimer = 0.15f;
                var pullers = new List<Vector3>();
                foreach (var pa in SemiFunc.PlayerGetList())
                {
                    if (pa == null || IsDisabled(pa)) continue;
                    if (S.OwnedOf(SemiFunc.PlayerGetSteamID(pa)).Any(a => a.Effects.Any(e => e.Kind == Kind.OrbMagnet))) pullers.Add(pa.transform.position);
                }
                if (pullers.Count > 0)
                    foreach (var orb in UnityEngine.Object.FindObjectsOfType<EnemyValuable>())
                    {
                        if (orb == null) continue;
                        var pgo = orb.GetComponentInChildren<PhysGrabObject>();
                        if (pgo != null && pgo.grabbed) continue;
                        var rb = orb.GetComponent<Rigidbody>() ?? orb.GetComponentInChildren<Rigidbody>();
                        if (rb == null) continue;
                        foreach (var to in pullers) { Vector3 d = to - orb.transform.position; if (d.magnitude > 15f || d.magnitude < 1f) continue; rb.velocity = d.normalized * 10f; break; }
                    }
            }
            HostPollActions(); // execute client-requested host-only actions

            // Life Insurance (host pays the team when an insured player dies)
            if (TMPlugin.IsHost)
            {
                foreach (var p in SemiFunc.PlayerGetList())
                {
                    if (p == null) continue;
                    string steam = SemiFunc.PlayerGetSteamID(p);
                    bool dead = IsDisabled(p);
                    bool prev;
                    if (!S.DeadWatch.TryGetValue(steam, out prev)) prev = false;
                    if (dead && !prev)
                    {
                        int pay = S.OwnedOf(steam).Sum(a => a.Effects.Where(e => e.Kind == Kind.CurrencyOnDeath).Sum(e => (int)e.Value));
                        if (pay > 0) { AddCurrency(pay); Taxman.Say("Life Insurance claim approved: $" + pay + ". Condolences. {:(}"); }
                    }
                    S.DeadWatch[steam] = dead;
                }
            }
        }

        // amount is in DOLLARS. The game stores currency in THOUSANDS (extraction credits haul / 1000),
        // so raw dollars here read as x1000 on the HUD. Anything positive rounds up to the $1,000 minimum.
        public static void AddCurrency(int amount)
        {
            if (!TMPlugin.IsHost) return;
            amount = Mathf.CeilToInt(amount / 1000f);
            if (amount <= 0) return;
            var pm = PunManager.instance; var sm = StatsManager.instance;
            if (pm == null || sm == null) return;
            pm.SetRunStatSet("currency", sm.GetRunStatCurrency() + amount);
        }

        // === SHOP LEVEL (stipend on entry, Big Spender while spending) ===
        public static void ShopTick()
        {
            var S = TMPlugin.S;
            var sm = StatsManager.instance; if (sm == null) return;
            int cur = sm.GetRunStatCurrency();
            if (!S.WasShopAnnounced)
            {
                S.WasShopAnnounced = true; S.LastCurrency = cur; S.SpendAccum = 0;
                int stipend = S.Owned.Values.Sum(list => list.Sum(a => a.Effects.Where(e => e.Kind == Kind.CurrencyPerShop).Sum(e => (int)e.Value)));
                if (stipend > 0) { AddCurrency(stipend); Taxman.Say("Shop Stipend deposited: $" + stipend + ". Spend responsibly. I do not care. {:D}"); }
            }
            // team-wide shop discount, applied once the shelf is stocked (host writes the prices)
            var list = (ShopManager.instance == null || F_ShoppingList == null) ? null : F_ShoppingList.GetValue(ShopManager.instance) as List<ItemAttributes>;
            if (!S.ShopDiscountApplied && S.ShopDiscount > 0f && TMPlugin.IsHost && list != null && list.Count > 0)
            {
                S.ShopDiscountApplied = true;
                foreach (var item in list) if (item != null) item.ValueDiscount(S.ShopDiscount); // ValueDiscount takes the FRACTION OFF (0.2 = 20% off)
                Taxman.Say("Shop prices adjusted by department order. Do not ask why. {:D}");
            }
        }

        // Big Spender: the team balance is watched every frame. Money only goes DOWN by spending, so a drop = a purchase,
        // wherever it happens (shop checkout, truck upgrade stand, rerolls). Counted in real dollars; balance is in $1,000 units.
        public static void SpendTick()
        {
            var S = TMPlugin.S;
            var sm = StatsManager.instance; if (sm == null) return;
            S.LastCurrency = sm.GetRunStatCurrency(); // purchases are counted by the checkout hooks (ShopSpent), host-side
            if (S.SpendAccum >= 10000 && S.Owned.Values.Any(l => l.Any(a => a.Effects.Any(e => e.Kind == Kind.SpenderHP))))
            {
                while (S.SpendAccum >= 10000)
                {
                    S.SpendAccum -= 10000;
                    foreach (var kv in S.Owned)
                        foreach (var a in kv.Value)
                            foreach (var e in a.Effects)
                                if (e.Kind == Kind.SpenderHP && PunManager.instance != null)
                                {
                                    PunManager.instance.UpgradePlayerHealth(kv.Key, 1);
                                    // UpgradePlayerHealth applies the +20 max HP right away on every client (the game's own UpdateHealthRightAway)
                                    TMPlugin.Log.LogInfo("[Taxman] Big Spender: +20 max health for " + Names.Of(kv.Key));
                                }
                }
                Taxman.Say("Big Spender bonus: max health increased. The department rewards consumption. {:D}");
            }
        }
        public static void LeftShop() { TMPlugin.S.WasShopAnnounced = false; }
    }

    // === HARMONY HOOKS ===
    // A save was loaded (Continue Run): flag it so the run tick rebuilds the Tax Break ledger from the save dictionaries
    [HarmonyPatch(typeof(StatsManager), "LoadGame")]
    static class SaveLoadPatch
    {
        [HarmonyPostfix]
        static void Postfix() { TMPlugin.SaveLoaded = true; TMPlugin.RegisterSaveDicts(); }
    }

    [HarmonyPatch(typeof(PlayerHealth), "Hurt")]
    static class HurtPatch
    {
        [HarmonyPrefix]
        static void Prefix(PlayerHealth __instance, ref int damage, int enemyIndex, bool hurtByHeal)
        {
            var S = TMPlugin.S;
            var local = SemiFunc.PlayerAvatarLocal();
            if (local == null || local.playerHealth != __instance || hurtByHeal) return;
            if (enemyIndex != -1)
            {
                float mult = S.HurtTaken * S.DamageMult;
                if (enemyIndex >= 0 && S.EnemyDmgByName.Count > 0)
                {
                    var par = Effects.ParentOfEnemy(SemiFunc.EnemyGetFromIndex(enemyIndex));
                    if (par != null)
                    {
                        string n = (par.enemyName ?? "").ToLowerInvariant();
                        foreach (var kv in S.EnemyDmgByName) if (n.Contains(kv.Key)) mult *= kv.Value;
                    }
                }
                if (Mathf.Abs(mult - 1f) > 0.001f) damage = Math.Max(1, Mathf.RoundToInt(damage * mult));
                if (S.GambitChance > 0f && UnityEngine.Random.value < S.GambitChance) damage = Math.Max(1, Effects.LocalHealth(__instance) - 1);
            }
            else if (Mathf.Abs(S.EnvHurtTaken - 1f) > 0.001f)
                damage = Math.Max(1, Mathf.RoundToInt(damage * S.EnvHurtTaken));

            int hp = Effects.LocalHealth(__instance);
            if (damage < hp) return;
            if (S.SurviveLevel > 0) { S.SurviveLevel--; damage = Math.Max(0, hp - 1); __instance.InvincibleSet(2.5f); Taxman.Say("Second Wind filed. You are welcome. {:)"); }
            else if (S.SurviveRun > 0) { S.SurviveRun--; Effects.UsedRun++; damage = Math.Max(0, hp - 1); __instance.InvincibleSet(2.5f); Taxman.Say("Nine Lives, minus one. {eyes}"); }
        }
    }

    [HarmonyPatch(typeof(PlayerHealth), "Heal")]
    static class HealPatch
    {
        [HarmonyPrefix]
        static void Prefix(PlayerHealth __instance, ref int healAmount)
        {
            var local = SemiFunc.PlayerAvatarLocal();
            if (local == null || local.playerHealth != __instance) return;
            if (Mathf.Abs(TMPlugin.S.HealBonus) > 0.001f) healAmount = Mathf.RoundToInt(healAmount * (1f + TMPlugin.S.HealBonus));
        }
    }

    [HarmonyPatch(typeof(EnemyHealth), "OnSpawn")]
    static class EnemySpawnPatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyHealth __instance)
        {
            var S = TMPlugin.S;
            if (Mathf.Abs(S.HPMult - 1f) > 0.001f)
            {
                __instance.health = Mathf.Max(1, Mathf.RoundToInt(__instance.health * S.HPMult));
                int cur = (int)Effects.F_HealthCurrent.GetValue(__instance);
                Effects.F_HealthCurrent.SetValue(__instance, Mathf.Max(1, Mathf.RoundToInt(cur * S.HPMult)));
            }
            if (Effects.KillExtraValuable > 0) __instance.spawnValuableMax += Effects.KillExtraValuable;
            var parent = Effects.ParentOf(__instance);
            string pname = parent == null ? "" : (parent.enemyName ?? "").ToLowerInvariant();
            if (S.GnomeValuables > 0 && pname.Contains("gnome")) __instance.spawnValuableMax += S.GnomeValuables;
            // v5: per-name HP, spawn-with-valuable, hugger escort
            if (S.EnemyHPByName.Count > 0)
            {
                float mult = 1f;
                foreach (var kv in S.EnemyHPByName) if (pname.Contains(kv.Key)) mult *= kv.Value;
                if (mult > 1f) { __instance.health = Mathf.RoundToInt(__instance.health * mult); Effects.F_HealthCurrent.SetValue(__instance, Mathf.RoundToInt((int)Effects.F_HealthCurrent.GetValue(__instance) * mult)); }
            }
            if (TMPlugin.IsHost && parent != null && (S.SpawnHoldingValuable || (S.SnatcherRent && pname.Contains("snatcher"))) && AssetManager.instance != null && AssetManager.instance.enemyValuableSmall != null)
            {
                Vector3 pos = __instance.transform.position + Vector3.up * 0.8f;
                if (SemiFunc.IsMultiplayer()) PhotonNetwork.InstantiateRoomObject("Valuables/" + AssetManager.instance.enemyValuableSmall.name, pos, Quaternion.identity, 0, null);
                else UnityEngine.Object.Instantiate(AssetManager.instance.enemyValuableSmall, pos, Quaternion.identity);
            }
            if (TMPlugin.IsHost && S.HugItOut && parent != null && !pname.Contains("hugger"))
            {
                // 'Enemy - Heart Hugger' is a regular enemy setup: spawn it through the same path as every other monster card
                var hugger = Effects.FindSetup("hugger");
                if (hugger != null && TMPlugin.Instance != null && Hugger.Mark(parent)) Hugger.Spawn(hugger, parent.transform.position + Vector3.up * 1.2f);
            }
        }
    }

    // Hug It Out: one Heart Hugger per monster that spawns after the draft (monsters already present are covered by RetroRoutine)
    public static class Hugger
    {
        static readonly HashSet<EnemyParent> _hugged = new HashSet<EnemyParent>();
        public static bool Mark(EnemyParent ep) { return _hugged.Add(ep); }
        public static void Clear() { _hugged.Clear(); }
        public static void Spawn(EnemySetup hugger, Vector3 pos) { TMPlugin.Instance.StartCoroutine(Routine(hugger, pos)); }
        static System.Collections.IEnumerator Routine(EnemySetup hugger, Vector3 pos)
        {
            yield return Effects.PrefabsReady(hugger);
            Effects.SpawnEnemy(hugger, pos);
        }
    }

    // === SHOP CHECKOUT — the game only deducts money here, and only on the host (IsMasterClientOrSingleplayer) ===
    // Balance is read right before and right after each checkout call; the difference is a real purchase.
    public static class Checkout
    {
    static int _balanceBeforeCheckout = -1;
    public static void Before() { var sm = StatsManager.instance; _balanceBeforeCheckout = sm == null ? -1 : sm.GetRunStatCurrency(); }
    public static void Spent()
    {
        var S = TMPlugin.S;
        var sm = StatsManager.instance;
        if (_balanceBeforeCheckout < 0 || sm == null) return;
        int drop = _balanceBeforeCheckout - sm.GetRunStatCurrency();
        _balanceBeforeCheckout = -1;
        if (drop <= 0) return;
        int dollars = drop * 1000;
        S.SpendAccum += dollars;
        TMPlugin.Log.LogInfo("[Taxman] purchase seen: $" + dollars + " (run total $" + S.SpendAccum + ")");
    }
    }

    [HarmonyPatch(typeof(ExtractionPoint), "DestroyTheFirstPhysObjectsInShopList")]
    static class CheckoutPatch1
    {
        [HarmonyPrefix] static void Prefix() { Checkout.Before(); }
        [HarmonyPostfix] static void Postfix() { Checkout.Spent(); }
    }

    [HarmonyPatch(typeof(ExtractionPoint), "DestroyAllPhysObjectsInShoppingList")]
    static class CheckoutPatch2
    {
        [HarmonyPrefix] static void Prefix() { Checkout.Before(); }
        [HarmonyPostfix] static void Postfix() { Checkout.Spent(); }
    }

    // === v2 hook set ===
    [HarmonyPatch(typeof(PlayerAvatar), "Footstep")]
    static class QuietFeetPatch
    {
        [HarmonyPrefix]
        static bool Prefix(PlayerAvatar __instance, Materials.SoundType soundType)
        {
            var S = TMPlugin.S;
            if (!S.QuietFeet || soundType == Materials.SoundType.Heavy) return true;
            return SemiFunc.PlayerAvatarLocal() != __instance; // skip the whole footstep (audio + noise) for the Quiet Feet player
        }
    }

    [HarmonyPatch(typeof(EnemyDirector), "SetInvestigate")]
    static class AlarmPatch
    {
        [HarmonyPrefix]
        static void Prefix(ref float radius)
        {
            var S = TMPlugin.S;
            if (radius >= 15f && radius < 900f) radius *= S.AlarmMult * S.AuditAlarmMult; // extraction alarms / big noises only: player Radio Silence × audit Loud Alarms
        }
    }

    // Tax Evasion: every currency payout that INCREASES the team balance gets +X%, added after the game's own credit.
    // (The old hook multiplied the raw dollar haul before the game's /1000 integer step, so the bonus vanished.)
    [HarmonyPatch(typeof(SemiFunc), "StatSetRunCurrency")]
    static class TaxReturnPatch
    {
        [HarmonyPrefix]
        static void Prefix(ref int value)
        {
            var S = TMPlugin.S;
            if (S.ExtractionCashBonus <= 0f || !TMPlugin.IsHost) return;
            var sm = StatsManager.instance;
            if (sm == null) return;
            int delta = value - sm.GetRunStatCurrency();
            if (delta <= 0) return;
            value = value + (int)(delta * S.ExtractionCashBonus + 0.5f); // rounded to the nearest $1,000, the game's unit
        }
    }

    [HarmonyPatch(typeof(RoundDirector), "HaulCheck")]
    static class HaulBonusPatch
    {
        [HarmonyPrefix]
        static void Prefix()
        {
            var S = TMPlugin.S;
            if (!TMPlugin.IsHost) return;
            var rd = RoundDirector.instance;
            if (rd == null || rd.dollarHaulList == null) return;
            // Midas Beam marks (own list in singleplayer, every player's prop in multiplayer)
            var midasIds = new HashSet<int>(S.MidasMarked);
            if (TMPlugin.IsMP && PhotonNetwork.CurrentRoom != null)
                foreach (var pl in PhotonNetwork.PlayerList)
                {
                    object o; if (pl.CustomProperties != null && pl.CustomProperties.TryGetValue("tm_midas", out o) && o is int[]) foreach (var id in (int[])o) midasIds.Add(id);
                }
            foreach (var go in rd.dollarHaulList)
            {
                if (go == null) continue;
                var vo = go.GetComponent<ValuableObject>();
                if (vo == null || Effects.F_DollarCurrent == null) continue;
                var pvo = vo.GetComponent<PhotonView>() ?? vo.GetComponentInParent<PhotonView>();
                if (pvo != null && midasIds.Contains(pvo.ViewID) && !S.MidasBoosted.Contains(pvo.ViewID))
                {
                    Effects.F_DollarCurrent.SetValue(vo, (float)Effects.F_DollarCurrent.GetValue(vo) * S.MidasMult);
                    S.MidasBoosted.Add(pvo.ViewID);
                }
                if (S.HaulBonus > 0f && !S.HaulBoosted.Contains(vo))
                {
                    Effects.F_DollarCurrent.SetValue(vo, (float)Effects.F_DollarCurrent.GetValue(vo) * (1f + S.HaulBonus));
                    S.HaulBoosted.Add(vo);
                }
            }
        }
    }

    [HarmonyPatch(typeof(EnemyParent), "Despawn")]
    static class LongFusePatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyParent __instance)
        {
            var S = TMPlugin.S;
            if (S.DespawnLinger > 0f) __instance.DespawnedTimer *= 1f + S.DespawnLinger;
        }
    }

    [HarmonyPatch(typeof(EnemyValuable), "Start")]
    static class OrbExplodePatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyValuable __instance)
        {
            if (TMPlugin.S.OrbsExplode && Effects.F_HasExplosion != null) Effects.F_HasExplosion.SetValue(__instance, true);
        }
    }

    [HarmonyPatch(typeof(EnemyDirector), "AddEnemyValuable")]
    static class OrbValuePatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyDirector __instance, EnemyValuable _newValuable)
        {
            var S = TMPlugin.S;
            if (_newValuable == null) return;
            var vo = _newValuable.GetComponent<ValuableObject>() ?? _newValuable.GetComponentInChildren<ValuableObject>();
            if (vo == null || Effects.F_DollarCurrent == null) return;
            float v = (float)Effects.F_DollarCurrent.GetValue(vo);
            v = Mathf.Max(100f, v + S.PlayerOrbFlat + S.AuditOrbFlat);
            var pv = _newValuable.GetComponent<PhotonView>();
            int seed = pv == null ? UnityEngine.Random.Range(0, 100000) : pv.ViewID * 7 + S.Level;
            if (S.OrbPoker)
            {
                if (seed % 4 == 0) v *= 3f;                                              // 25% triple
                if (seed % 10 == 0 && Effects.F_HasExplosion != null) Effects.F_HasExplosion.SetValue(_newValuable, true); // 10% dud that pops
            }
            Effects.F_DollarCurrent.SetValue(vo, v);
        }
    }

    [HarmonyPatch(typeof(RoundDirector), "ExtractionCompleted")]
    static class SurplusPatch
    {
        [HarmonyPostfix]
        static void Postfix(RoundDirector __instance)
        {
            var S = TMPlugin.S;
            if (S.SurplusBonus <= 0f || !TMPlugin.IsHost || Effects.F_Surplus == null) return;
            int surplus = (int)Effects.F_Surplus.GetValue(__instance);
            if (surplus > 0) { int bonus = Mathf.CeilToInt(surplus * S.SurplusBonus); if (bonus > 0) { Effects.AddCurrency(bonus); Taxman.Say("Tax Break: 5% of the overage, " + bonus + ". The department rounds up. {:D}"); } }
        }
    }

    [HarmonyPatch(typeof(EnemyRigidbody), "HeavyImpact")]
    static class SturdyBonesPatch
    {
        [HarmonyPrefix]
        static bool Prefix(EnemyRigidbody __instance)
        {
            if (!TMPlugin.S.SturdyBones) return true;
            __instance.MediumImpact();
            return false;
        }
    }

    [HarmonyPatch(typeof(EnemyHealth), "Hurt")]
    static class BlindRagePatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyHealth __instance)
        {
            var S = TMPlugin.S;
            if (!S.BlindRage || S.RageAnimators.Count > 64) return;
            var anim = __instance == null ? null : __instance.GetComponentInChildren<Animator>();
            if (anim == null) return;
            anim.speed = 1.2f;
            S.RageAnimators[anim] = Time.time + 5f;
        }
    }

    [HarmonyPatch(typeof(ItemRubberDuck), "LilQuackJumpRPC")]
    static class DuckGodPatch
    {
        [HarmonyPostfix]
        static void Postfix(ItemRubberDuck __instance)
        {
            var S = TMPlugin.S;
            var local = SemiFunc.PlayerAvatarLocal();
            if (!S.DuckGod || S.DuckCooldown > 0f || local == null || __instance == null) return;
            if (Vector3.Distance(__instance.transform.position, local.transform.position) > 4f) return;
            S.DuckCooldown = 60f;
            int n = Effects.DuckBlast(__instance.transform.position); // host-bridged; clients report 0 (the host does the knocking)
            Taxman.Say("The duck has spoken. " + (TMPlugin.IsHost ? n.ToString() : "several") + " enforcers knocked down. {:o}");
        }
    }

    // Slingshot: light items the local player recently held deal bonus impact damage nearby
    static class SlingshotImpact
    {
        public static void Apply(PhysGrabObjectImpactDetector __instance, Vector3 contactPoint)
        {
            var S = TMPlugin.S;
            if (!S.Slingshot) return;
            var po = Effects.DetectorObject(__instance);
            if (po == null) return;
            float heldUntil; if (!S.RecentlyHeld.TryGetValue(po, out heldUntil) || Time.time > heldUntil) return;
            if (po.rb != null && po.rb.mass >= 3f) return;
            float cool; if (S.SlingCooled.TryGetValue(po, out cool) && Time.time < cool) return;
            S.SlingCooled[po] = Time.time + 0.6f;
            Effects.HurtEnemiesNear(contactPoint, S.SlingsRadius, (int)S.SlingshotBonus);
        }
    }
    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "ImpactHeavy")] static class SlingPatchH { [HarmonyPrefix] static void Prefix(PhysGrabObjectImpactDetector __instance, Vector3 contactPoint) { SlingshotImpact.Apply(__instance, contactPoint); } }
    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "ImpactMedium")] static class SlingPatchM { [HarmonyPrefix] static void Prefix(PhysGrabObjectImpactDetector __instance, Vector3 contactPoint) { SlingshotImpact.Apply(__instance, contactPoint); } }
    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "ImpactLight")] static class SlingPatchL { [HarmonyPrefix] static void Prefix(PhysGrabObjectImpactDetector __instance, Vector3 contactPoint) { SlingshotImpact.Apply(__instance, contactPoint); } }

    [HarmonyPatch(typeof(ParticleScriptExplosion), "Spawn")]
    static class ExplosiveTemperPatch
    {
        [HarmonyPrefix]
        static void Prefix(ParticleScriptExplosion __instance, ref float size)
        {
            var S = TMPlugin.S;
            if (S.ExplosionSize <= 0f || __instance == null) return;
            if (__instance.GetComponentInParent<EnemyBang>() != null) size *= 1f + S.ExplosionSize;
        }
    }

    [HarmonyPatch(typeof(PhysGrabber), "ObjectTurnAccelerationGet")]
    static class LightPackPatch
    {
        [HarmonyPrefix]
        static void Prefix(PhysGrabber __instance, ref float _mass)
        {
            var local = SemiFunc.PlayerAvatarLocal();
            if (TMPlugin.S.LightPack > 0f && local != null && local.physGrabber == __instance) _mass *= 1f - TMPlugin.S.LightPack;
        }
    }

    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "DestroyObject")]
    static class ToughOrbsPatch
    {
        [HarmonyPrefix]
        static bool Prefix(PhysGrabObjectImpactDetector __instance, bool forced)
        {
            var S = TMPlugin.S;
            if (forced || !S.OrbTough || __instance == null) return true;
            var ev = __instance.GetComponentInParent<EnemyValuable>() ?? __instance.GetComponent<EnemyValuable>();
            if (ev == null || S.OrbHitOnce.Contains(ev)) return true;
            S.OrbHitOnce.Add(ev);
            __instance.destroyDisable = true;
            if (Effects.F_IndestructibleTimer != null) Effects.F_IndestructibleTimer.SetValue(ev, 1.0f); // EnemyValuable.Update re-arms it
            return false;
        }
    }

    [HarmonyPatch(typeof(EnemyDirector), "FirstSpawnPointAdd")]
    static class SneakySpawnsPatch
    {
        [HarmonyPostfix]
        static void Postfix(EnemyDirector __instance, EnemyParent _enemyParent)
        {
            var S = TMPlugin.S;
            if (S.SpawnNearExtraction <= 0f || _enemyParent == null || UnityEngine.Random.value > S.SpawnNearExtraction || Effects.F_FirstSpawnPoint == null) return;
            var extractions = UnityEngine.Object.FindObjectsOfType<ExtractionPoint>();
            if (extractions.Length == 0) return;
            LevelPoint best = null; float bestD = float.MaxValue;
            foreach (var lp in SemiFunc.LevelPointsGetAll())
            {
                if (lp == null || lp.Truck) continue;
                foreach (var ex in extractions)
                {
                    if (ex == null) continue;
                    float d = Vector3.Distance(lp.transform.position, ex.transform.position);
                    if (d < bestD) { bestD = d; best = lp; }
                }
            }
            if (best != null) Effects.F_FirstSpawnPoint.SetValue(_enemyParent, best);
        }
    }

    [HarmonyPatch(typeof(PhysGrabber), "PhysGrabOverCharge")]
    static class AntiOverchargePatch
    {
        [HarmonyPrefix]
        static bool Prefix(PhysGrabber __instance)
        {
            var local = SemiFunc.PlayerAvatarLocal();
            return !(TMPlugin.S.AntiOvercharge && local != null && local.physGrabber == __instance);
        }
    }

    static class AgentSpeed
    {
        public static void Apply(EnemyNavMeshAgent __instance)
        {
            var S = TMPlugin.S;
            if (Mathf.Abs(S.SpeedMult - 1f) < 0.001f) return;
            var agent = (NavMeshAgent)Effects.F_Agent.GetValue(__instance);
            if (agent != null && agent.isActiveAndEnabled) agent.speed *= S.SpeedMult;
        }
    }
    [HarmonyPatch(typeof(EnemyNavMeshAgent), "OverrideAgent")]
    static class SpeedPatch1
    {
        [HarmonyPostfix]
        static void Postfix(EnemyNavMeshAgent __instance) { AgentSpeed.Apply(__instance); }
    }
    [HarmonyPatch(typeof(EnemyNavMeshAgent), "UpdateAgent")]
    static class SpeedPatch2
    {
        [HarmonyPostfix]
        static void Postfix(EnemyNavMeshAgent __instance) { AgentSpeed.Apply(__instance); }
    }
    // EnemyNavMeshAgent.Update restores DefaultSpeed when an override expires: re-apply the audit mult to that fresh default.
    // (ResetPath must NOT be hooked: it never touches speed, so a postfix there compounded the multiplier on every path reset.)
    static class AgentSpeedRestore
    {
        public static void Apply(EnemyNavMeshAgent __instance)
        {
            var S = TMPlugin.S;
            if (Mathf.Abs(S.SpeedMult - 1f) < 0.001f) return;
            var agent = (NavMeshAgent)Effects.F_Agent.GetValue(__instance);
            if (agent == null || !agent.isActiveAndEnabled || Effects.F_DefaultSpeed == null) return;
            float def = (float)Effects.F_DefaultSpeed.GetValue(__instance);
            if (Mathf.Abs(agent.speed - def) < 0.0001f) agent.speed = def * S.SpeedMult;
        }
    }
    [HarmonyPatch(typeof(EnemyNavMeshAgent), "Update")] static class SpeedPatch3 { [HarmonyPostfix] static void Postfix(EnemyNavMeshAgent __instance) { AgentSpeedRestore.Apply(__instance); } }

    [HarmonyPatch(typeof(SemiEyes), "Investigate")]
    static class HearingPatch
    {
        [HarmonyPrefix]
        static void Prefix(ref float _radius)
        {
            var S = TMPlugin.S;
            if (_radius < 900f && Mathf.Abs(S.HearingMult - 1f) > 0.001f) _radius *= S.HearingMult;
        }
    }

    [HarmonyPatch(typeof(RoundDirector), "StartRoundLogic")]
    static class RoundStartPatch
    {
        [HarmonyPrefix]
        static void Prefix(ref int value)
        {
            var S = TMPlugin.S;
            if (S.QuotaApplied || Mathf.Abs(S.QuotaMult - 1f) < 0.001f) return;
            value = Mathf.Max(1000, Mathf.RoundToInt(value * S.QuotaMult));
            S.QuotaApplied = true;
        }
    }

    // Enemy draft substitution — host authoritative spawn picks
    [HarmonyPatch(typeof(EnemyDirector), "GetEnemy")]
    static class GetEnemyPatch
    {
        [HarmonyPostfix]
        static void Postfix(ref EnemySetup __result)
        {
            if (!TMPlugin.IsHost || __result == null) return;
            var S = TMPlugin.S;
            if (S.Audits.Count == 0) return;
            if (S.ForcedQueue.Count > 0) { var forced = S.ForcedQueue.Dequeue(); S.DupQueue.Enqueue(__result); __result = forced; return; }  // additive: displaced pick still spawns
            if (S.DupQueue.Count > 0) { __result = S.DupQueue.Dequeue(); return; }

            string lower = (__result.name ?? "").ToLowerInvariant();
            foreach (var a in S.Audits)
                foreach (var e in a.Effects)
                    // SpawnReplace: with chance Value, ANY monster becomes the named one (FindSetup resolves card name -> setup)
                    if (e.Kind == Kind.SpawnReplace && UnityEngine.Random.value < e.Value)
                    { var alt = Effects.FindSetup(e.Name); if (alt != null) { __result = alt; lower = (alt.name ?? "").ToLowerInvariant(); } }

            foreach (var a in S.Audits)
                foreach (var e in a.Effects)
                {
                    if (e.Kind == Kind.SpawnDuplicate && UnityEngine.Random.value < e.Value) S.DupQueue.Enqueue(__result);
                    if (e.Kind == Kind.SpawnMultiply)
                    {
                        var target = Effects.FindSetup(e.Name); if (target == null || __result != target) continue; // identity match: card names like "mentalist" are "Enemy - Bowtie" in the game
                        int copies = (int)Math.Floor(e.Value - 1f);
                        if (UnityEngine.Random.value < (e.Value - 1f - copies)) copies++;
                        for (int i = 0; i < copies; i++) S.DupQueue.Enqueue(__result);
                    }
                }
        }
    }
}