// === PURPOSE: Draft overlay + HUD receipts (OnGUI, mouse or number keys; no game UI files touched) ===
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TaxmanMayhem
{
    public static class DraftUI
    {
        static GUIStyle _panel, _hdr, _hdrRed, _card, _cardTitle, _desc, _small, _dim, _hud, _hudTitle, _ledger, _ledgerTitle, _dimBack;
        static Texture2D _dimTex;
        static bool _init;
        static Key _inspectKey = Key.Tab; static string _inspectKeySrc;
        static Vector2 _ledgerScroll;
        static readonly Dictionary<int, string> _names = new Dictionary<int, string>();

        // hold-to-open ledger (Tab): everyone's Tax Breaks + the Audit, full descriptions
        public static bool InspectHeld
        {
            get
            {
                if (_inspectKeySrc != TMPlugin.InspectKey.Value) { _inspectKeySrc = TMPlugin.InspectKey.Value; Key k; if (System.Enum.TryParse(_inspectKeySrc, true, out k)) _inspectKey = k; }
                var kb = Keyboard.current;
                return kb != null && kb[_inspectKey].isPressed;
            }
        }

        static void Ensure()
        {
            if (_init) return;
            _init = true;
            _panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(14, 14, 10, 12), normal = { background = Tex(Color.black, 0.82f) } };
            _hdr = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white }, font = GUI.skin.label.font };
            _hdrRed = new GUIStyle(_hdr) { normal = { textColor = new Color(1f, 0.55f, 0.4f) } };
            _card = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft, wordWrap = true, padding = new RectOffset(10, 10, 8, 8), fixedHeight = 92 };
            _cardTitle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _desc = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.88f, 0.88f, 0.88f) } };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = new Color(0.75f, 0.75f, 0.75f) } };
            _dim = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = new Color(0.5f, 0.5f, 0.5f) } };
            _hud = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, normal = { textColor = new Color(0.95f, 0.9f, 0.75f) } };
            _hudTitle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.75f, 0.4f) } };
            _ledger = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = new Color(0.92f, 0.92f, 0.92f) }, richText = true, padding = new RectOffset(0, 0, 3, 3) };
            _ledgerTitle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = Color.white }, richText = true, padding = new RectOffset(0, 0, 10, 4) };
            _dimBack = new GUIStyle(GUI.skin.box) { normal = { background = Tex(Color.black, 0.6f) } };
            _dimTex = Tex(Color.black, 0.6f);
            _dimBack.normal.background = _dimTex;
        }

        static Texture2D Tex(Color c, float a)
        {
            var t = new Texture2D(1, 1); c.a = a; t.SetPixel(0, 0, c); t.Apply(); return t;
        }

        static string NameOf(string steam)
        {
            var pa = SemiFunc.PlayerAvatarGetFromSteamID(steam);
            string n = Effects.NameOf(pa);
            return string.IsNullOrEmpty(n) ? "a colleague" : n;
        }

        static Color TierColor(Tier t)
        {
            return t == Tier.Prismatic ? new Color(1f, 0.8f, 0.3f) : t == Tier.Gold ? new Color(0.95f, 0.72f, 0.25f) : new Color(0.75f, 0.78f, 0.85f);
        }

        public static void Draw()
        {
            var S = TMPlugin.S;
            var gd = GameDirector.instance;
            if (gd == null || gd.currentState != GameDirector.gameState.Main || SemiFunc.MenuLevel()) return;
            var local = SemiFunc.PlayerAvatarLocal();
            if (local == null) return;
            Ensure();
            string steam = TMPlugin.LocalSteam;
            if (string.IsNullOrEmpty(steam)) return;

            if (S.Phase == Phase.Awaiting && S.Offers.ContainsKey(steam)) DrawDraft(S, steam);
            else if (S.BackTaxRound > 0 && S.Offers.ContainsKey(steam)) DrawDraft(S, steam); // Back Taxes round for this player
            else if (S.Phase == Phase.Resolved && Time.time - S.ResolvedAt < 25f) DrawResolved(S);
            if (TMPlugin.ShowHud.Value) DrawHud(S, steam);
            if (S.HudExtraction || S.HudValuables) DrawMarkers(S, local);
            if (InspectHeld) DrawLedger(S, steam);
        }

        static GUIStyle _markerE, _markerV;
        // Bird Dog / Scope Creep: world -> screen tags (functional through-wall sight, no shaders)
        static void DrawMarkers(RunState S, PlayerAvatar local)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (_markerE == null)
            {
                _markerE = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.8f, 0.3f) }, padding = new RectOffset(4, 4, 1, 1) };
                _markerE.normal.background = Tex(Color.black, 0.55f);
                _markerV = new GUIStyle(_markerE) { fontSize = 11, fontStyle = FontStyle.Normal, normal = { textColor = new Color(0.85f, 1f, 0.85f) } };
                _markerV.normal.background = Tex(Color.black, 0.45f);
            }
            Vector3 from = local.transform.position;
            foreach (var ep in Effects.ExtractionCache)
            {
                if (ep == null) continue;
                Vector3 sp = cam.WorldToScreenPoint(ep.transform.position + Vector3.up * 1.5f);
                if (sp.z <= 0f) continue;
                float dist = Vector3.Distance(from, ep.transform.position);
                string label = "◆ EXTRACTION " + dist.ToString("0") + "m";
                var r = new Rect(sp.x - 70f, Screen.height - sp.y - 10f, 140f, 20f);
                GUI.Label(r, label, _markerE);
            }
            if (S.HudValuables)
            {
                foreach (var vo in Effects.ValuableCache)
                {
                    if (vo == null || Effects.F_DollarCurrent == null) continue;
                    float dist = Vector3.Distance(from, vo.transform.position);
                    if (dist > S.HudValuableRadius) continue;
                    Vector3 sp = cam.WorldToScreenPoint(vo.transform.position);
                    if (sp.z <= 0f) continue;
                    float v = (float)Effects.F_DollarCurrent.GetValue(vo);
                    string label = "$" + (Mathf.RoundToInt(v / 100f) * 100).ToString("N0");
                    var r = new Rect(sp.x - 40f, Screen.height - sp.y - 9f, 80f, 18f);
                    GUI.Label(r, label, _markerV);
                }
            }
        }

        static string Hex(Tier t)
        {
            var c = TierColor(t);
            return string.Format("#{0:X2}{1:X2}{2:X2}", (int)(c.r * 255f), (int)(c.g * 255f), (int)(c.b * 255f));
        }

        static void DrawLedger(RunState S, string steam)
        {
            // parked on the left, light dim: the truck map / game world stays readable (Tab = map key, never used here)
            float w = Mathf.Min(560f, Screen.width * 0.42f), h = Screen.height - 80f;
            float x = 16f, y = 40f;
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _panel);
            GUI.Label(new Rect(x + 16f, y + 10f, w - 32f, 26f), "TAXMAN LEDGER  —  L" + S.Level + "  —  hold " + TMPlugin.InspectKey.Value, _hdr);

            var body = new System.Text.StringBuilder();
            body.Append("<b><color=#ffb86b>AUDIT THIS LEVEL</color></b>\n");
            if (S.Audits.Count == 0) body.Append("<color=#888>No audit filed. The department is watching anyway.</color>\n");
            foreach (var a in S.Audits) body.Append("<color=" + Hex(a.Tier) + "><b>[" + a.TierName + "] " + a.Title + "</b></color> — " + a.Desc + "\n");
            var standing = S.Standing.Where(a => !S.Audits.Contains(a)).ToList();
            if (standing.Count > 0)
            {
                body.Append("\n<b><color=#ff6b6b>STANDING AUDITS</color></b> <color=#888>(carried from earlier levels)</color>\n");
                foreach (var a in standing) body.Append("<color=" + Hex(a.Tier) + "><b>[" + a.TierName + "] " + a.Title + "</b></color> — " + a.Desc + "\n");
            }
            body.Append("\n<b><color=#8be28b>TAX BREAKS</color></b>\n");
            var owners = S.Owned.Where(kv => kv.Value.Count > 0).ToList();
            if (owners.Count == 0) body.Append("<color=#888>Nobody has filed a break yet.</color>\n");
            foreach (var kv in owners)
            {
                string who = (kv.Key == steam ? " (you)" : "") ;
                body.Append("<b>" + NameOf(kv.Key) + who + "</b>\n");
                foreach (var a in kv.Value) body.Append("   <color=" + Hex(a.Tier) + "><b>[" + a.TierName + "] " + a.Title + "</b></color> — " + a.Desc + "\n");
            }
            var content = new GUIContent(body.ToString());
            float need = _ledger.CalcHeight(content, w - 60f) + 20f;
            _ledgerScroll = GUI.BeginScrollView(new Rect(x + 16f, y + 44f, w - 32f, h - 60f), _ledgerScroll, new Rect(0, 0, w - 60f, need));
            GUI.Label(new Rect(0, 0, w - 60f, need), content, _ledger);
            GUI.EndScrollView();
        }

        static void DrawDraft(RunState S, string steam)
        {
            float w = Mathf.Min(760f, Screen.width - 40f);
            float x = (Screen.width - w) / 2f;
            float y = 40f;
            var cards = S.Offers[steam];
            if (cards.Count == 0) { if (TMPlugin.ShowHud.Value) DrawHud(S, steam); return; }
            bool backTax = S.BackTaxRound > 0 && S.Phase != Phase.Awaiting;
            bool iAmPicker = !backTax && S.PickerSteam == steam && S.EnemyCandidates.Count > 0;
            bool showEnemyNow = iAmPicker && !S.EnemyPicked && (S.Order == "Open" || S.Picked);

            float panelH = 70f + (showEnemyNow ? 150f : 0f) + (!S.Picked ? 144f : 40f) + (TMPlugin.IsMP ? 78f : 54f);
            GUI.Box(new Rect(x, y, w, panelH), GUIContent.none, _panel);
            var tiers = cards.Select(a => a.Tier).Distinct().ToList();
            string tierLabel = tiers.Count > 1 ? "MIXED HAND" : (tiers.Count == 1 ? tiers[0].ToString().ToUpper() : "");
            GUI.Label(new Rect(x, y + 8f, w, 26f), backTax
                ? "TAXMAN MAYHEM  —  BACK TAXES  —  paperwork for level " + S.BackTaxForLevel + "  —  " + tierLabel
                : "TAXMAN MAYHEM  —  LEVEL " + S.Level + "  —  " + tierLabel + (S.Order == "Blind" ? "  —  BLIND" : ""), _hdr);

            float cy = y + 40f;
            if (!backTax && S.Order == "Open" && S.EnemyCandidates.Count > 0 && !iAmPicker)
            {
                GUI.Label(new Rect(x + 10f, cy, w - 20f, 40f), "AUDIT PREVIEW — one of these hits the lobby: " + string.Join("  /  ", S.EnemyCandidates.Select(a => a.Title)), _small);
                cy += 40f;
            }
            if (showEnemyNow)
            {
                GUI.Label(new Rect(x + 10f, cy, w - 20f, 22f), (S.Order == "Open" ? "YOU CHOOSE THE AUDIT" : "YOUR BURDEN: CHOOSE THE AUDIT") + "   (Q / W / E)", _hdrRed);
                cy += 24f;
                float cw = (w - 40f) / 3f;
                for (int i = 0; i < S.EnemyCandidates.Count; i++)
                {
                    var a = S.EnemyCandidates[i];
                    var r = new Rect(x + 10f + i * (cw + 10f), cy, cw, 100f);
                    if (GUI.Button(r, new GUIContent("[" + a.TierName + "]  " + (i == 0 ? "Q  " : i == 1 ? "W  " : "E  ") + a.Title + "\n" + a.Desc), _card)) TMPlugin.SubmitEnemyPick(i);
                }
                var ev = Event.current;
                if (ev.type == EventType.KeyDown)
                {
                    if (ev.keyCode == KeyCode.Q) TMPlugin.SubmitEnemyPick(0);
                    if (ev.keyCode == KeyCode.W) TMPlugin.SubmitEnemyPick(1);
                    if (ev.keyCode == KeyCode.E) TMPlugin.SubmitEnemyPick(2);
                }
                cy += 110f;
            }

            if (!S.Picked)
            {
                float cw = (w - 40f) / 3f;
                for (int i = 0; i < cards.Count; i++)
                {
                    var a = cards[i];
                    var r = new Rect(x + 10f + i * (cw + 10f), cy, cw, 112f);
                    var content = new GUIContent("[" + a.TierName + "]  " + (i + 1) + "  " + a.Title + "\n" + a.Desc);
                    var style = new GUIStyle(_card) { normal = { textColor = TierColor(a.Tier) } };
                    if (GUI.Button(r, content, style)) TMPlugin.SubmitPick(i);
                }
                var ev = Event.current;
                if (ev.type == EventType.KeyDown)
                {
                    if (ev.keyCode == KeyCode.Alpha1 || ev.keyCode == KeyCode.Keypad1) TMPlugin.SubmitPick(0);
                    if (ev.keyCode == KeyCode.Alpha2 || ev.keyCode == KeyCode.Keypad2) TMPlugin.SubmitPick(1);
                    if (ev.keyCode == KeyCode.Alpha3 || ev.keyCode == KeyCode.Keypad3) TMPlugin.SubmitPick(2);
                }
                cy += 120f;
                GUI.Label(new Rect(x + 10f, cy, w - 20f, 20f), "Click a card or press 1 / 2 / 3.  The Taxman chooses for you in " + Mathf.CeilToInt(S.DeadlineLeft) + "s.", _small);
                cy += 24f;
            }
            else
            {
                GUI.Label(new Rect(x + 10f, cy, w - 20f, 22f), "FILED: " + cards[Mathf.Clamp(S.PickIndex, 0, cards.Count - 1)].Title + "   —   waiting on the department...", _small);
                cy += 26f;
            }

            if (TMPlugin.IsMP)
            {
                var waiting = new List<string>();
                foreach (var p in SemiFunc.PlayerGetList())
                {
                    if (p == null || p.photonView == null || p.photonView.Owner == null) continue;
                    string ps = SemiFunc.PlayerGetSteamID(p);
                    if (backTax && !S.Offers.ContainsKey(ps)) continue; // only the player being caught up is "awaited"
                    if (!p.photonView.Owner.CustomProperties.ContainsKey(TMPlugin.PickKey(S.Level))) waiting.Add(NameOf(ps));
                }
                string extra = "";
                if (S.PickerSteam != "" && !S.EnemyPicked) extra = "  |  audit choice: " + NameOf(S.PickerSteam);
                GUI.Label(new Rect(x + 10f, cy, w - 20f, 22f), waiting.Count == 0 ? "All breaks filed." : "Awaiting: " + string.Join(", ", waiting) + extra, _small);
            }
        }

        static void DrawResolved(RunState S)
        {
            float w = Mathf.Min(620f, Screen.width - 40f);
            float x = (Screen.width - w) / 2f; float y = 40f;
            float h = 54f + (S.EnemyCandidates.Count > 0 ? 30f : 0f);
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _panel);
            GUI.Label(new Rect(x, y + 8f, w, 24f), S.Audits.Count == 0 ? "NO AUDIT THIS LEVEL. ENJOY IT." : "AUDIT APPROVED:  " + string.Join("  +  ", S.Audits.Select(a => a.Title)), _hdrRed);
            if (S.EnemyCandidates.Count > 0)
            {
                var rejected = S.EnemyCandidates.Where(a => !S.Audits.Contains(a)).Select(a => a.Title);
                GUI.Label(new Rect(x, y + 34f, w, 22f), "REJECTED: " + string.Join("  /  ", rejected), _dim);
            }
        }

        static void DrawHud(RunState S, string steam)
        {
            var owned = S.OwnedOf(steam);
            if (owned.Count == 0 && S.Audits.Count == 0) return;
            float x = 12f, y = Screen.height - 150f;
            string text = owned.Count == 0 ? "" : "TAX BREAKS  " + string.Join(" · ", owned.Select(a => a.Title)) + "\n";
            if (S.Audits.Count > 0) text += "AUDIT  " + string.Join(" · ", S.Audits.Select(a => a.Title));
            var content = new GUIContent(text);
            float h = _hud.CalcHeight(content, 380f) + 14f;
            GUI.Box(new Rect(x, Screen.height - h - 12f, 400f, h), GUIContent.none, _panel);
            GUI.Label(new Rect(x + 8f, Screen.height - h - 5f, 384f, h), text, _hud);
        }
    }
}
