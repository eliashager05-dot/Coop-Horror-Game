using System.Linq;
using Nachtwache.Core;
using Nachtwache.Core.Net;
using Nachtwache.Game.Player;
using UnityEngine;

namespace Nachtwache.Game.UI
{
    /// <summary>In-game overlay: objective, bars, inventory, hints, toasts, overlays and modal panels (note, symbol lock).</summary>
    public sealed class Hud
    {
        private readonly string[] _code = new string[3];
        private float _lockShake;
        public bool ShowPlayerList;
        /// <summary>Voice chat, for "who is talking" markers (may be null).</summary>
        public Nachtwache.Game.Net.IVoiceChat Voice;

        public bool ModalOpen(ClientGame g) => g.SymbolLockOpen || g.ReadingNote != null;

        public void CloseModals(ClientGame g)
        {
            g.SymbolLockOpen = false;
            g.ReadingNote = null;
            for (int i = 0; i < 3; i++) _code[i] = null;
        }

        public void Draw(ClientGame g, LobbyStateMsg lobby, float pingMs)
        {
            UiKit.Ensure();
            float s = UiKit.Scale;
            float W = Screen.width, H = Screen.height;
            var me = g.Me;
            var lp = g.Local;

            DrawOverlays(g, W, H);
            DrawNameTags(g);

            if ((me.State == LifeState.Alive || me.State == LifeState.Captured) && !lp.InCatchScene)
            {
                // crosshair
                if (me.Hidden == null) UiKit.Fill(new Rect(W / 2 - 2 * s, H / 2 - 2 * s, 4 * s, 4 * s), new Color(1, 1, 1, lp.Target.Kind != TargetKind.None ? 0.9f : 0.35f));
                // interaction hint
                var t = lp.Target;
                if (t.Kind != TargetKind.None && !string.IsNullOrEmpty(t.Hint) && !ModalOpen(g))
                {
                    var r = new Rect(W / 2 - 400 * s, H / 2 + 40 * s, 800 * s, 34 * s);
                    UiKit.Shadowed(r, t.Hint, UiKit.Hint);
                    if (t.Hold)
                        UiKit.Bar(new Rect(W / 2 - 120 * s, H / 2 + 80 * s, 240 * s, 8 * s), t.Progress, UiKit.Accent, new Color(0, 0, 0, 0.6f));
                }
                DrawBars(g, s, H);
                DrawInventory(g, s, W, H);
            }
            DrawObjective(g, s);
            DrawToasts(g, s, W);
            DrawStatus(g, s, W, H);
            DrawVoice(g, s, W, H);
            if (g.Objects.RitualActive && !g.Objects.RitualDone)
            {
                var r = new Rect(W / 2 - 250 * s, 20 * s, 500 * s, 14 * s);
                UiKit.Bar(r, g.Objects.RitualProgress, new Color(0.85f, 0.15f, 0.1f), new Color(0, 0, 0, 0.6f));
                UiKit.Shadowed(new Rect(r.x, r.yMax + 2 * s, r.width, 26 * s), "Ritual – bleibt am Altar!", UiKit.Center);
            }
            if (g.LagWarning) UiKit.Shadowed(new Rect(W - 330 * s, H - 40 * s, 320 * s, 30 * s), "Verbindung instabil …", UiKit.Small, UiKit.Danger);
            if (ShowPlayerList) DrawPlayerList(g, lobby, pingMs, s, W);
            if (g.ReadingNote != null) DrawNote(g, s, W, H);
            if (g.SymbolLockOpen) DrawSymbolLock(g, s, W, H);
            if (g.Blackout > 0.001f)
            {
                var old = GUI.color;
                GUI.color = new Color(0, 0, 0, Mathf.Clamp01(g.Blackout));
                GUI.DrawTexture(new Rect(0, 0, W, H), UiKit.White);
                GUI.color = old;
            }
        }

        private void DrawOverlays(ClientGame g, float W, float H)
        {
            var me = g.Me;
            var full = new Rect(0, 0, W, H);
            var old = GUI.color;
            // permanent soft vignette, stronger when hurt / hunted
            float danger = Mathf.Clamp01(g.RedFlash);
            GUI.color = new Color(0, 0, 0, 0.75f);
            GUI.DrawTexture(full, UiKit.Vignette);
            if (me.State == LifeState.Captured)
            {
                GUI.color = new Color(0.5f, 0, 0, 0.55f + Mathf.Sin(Time.time * 2f) * 0.1f);
                GUI.DrawTexture(full, UiKit.Vignette);
            }
            if (danger > 0)
            {
                GUI.color = new Color(0.6f, 0, 0, danger * 0.6f);
                GUI.DrawTexture(full, UiKit.White);
            }
            if (g.WhiteFlash > 0)
            {
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01(g.WhiteFlash) * 0.7f);
                GUI.DrawTexture(full, UiKit.White);
            }
            if (me.Hidden != null && me.State == LifeState.Alive)
            {
                // looking out through the gap between the wardrobe doors
                float gap = W * 0.07f;
                GUI.color = new Color(0.01f, 0.008f, 0.006f, 0.97f);
                GUI.DrawTexture(new Rect(0, 0, W / 2 - gap / 2, H), UiKit.White);
                GUI.DrawTexture(new Rect(W / 2 + gap / 2, 0, W / 2 - gap / 2, H), UiKit.White);
            }
            if (me.State == LifeState.Dead || me.State == LifeState.Escaped)
            {
                GUI.color = new Color(0.1f, 0.1f, 0.12f, 0.35f);
                GUI.DrawTexture(full, UiKit.White);
            }
            GUI.color = old;
        }

        private void DrawNameTags(ClientGame g)
        {
            var cam = g.Local.Camera;
            float s = UiKit.Scale;
            foreach (var av in g.Avatars.Values)
            {
                if ((av.Gone && !av.Captured) || !av.gameObject.activeSelf) continue;
                var p = av.HeadPosition + Vector3.up * 0.4f;
                var sp = cam.WorldToScreenPoint(p);
                if (sp.z <= 0 || sp.z > 18f) continue;
                var camPos = cam.transform.position;
                int storey = GameConst.StoreyFromY(camPos.y - 1.2f);
                if (Mathf.Abs(p.y - 2f - camPos.y + 1.6f) > 2.5f) continue;
                if (!g.Map.LineOfSight(storey, camPos.x, camPos.z, p.x, p.z)) continue;
                float y = Screen.height - sp.y;
                var r = new Rect(sp.x - 120 * s, y - 14 * s, 240 * s, 26 * s);
                string text = av.Captured ? $"{av.Name} – gefangen!" : av.Name;
                if (Voice != null && Voice.IsSpeaking(av.Id)) text = "» " + text + " «";
                UiKit.Shadowed(r, text, UiKit.Center, av.Captured ? UiKit.Danger : Color.Lerp(av.Color, Color.white, 0.4f));
                if (av.Captured && av.Rescue > 0) UiKit.Bar(new Rect(sp.x - 50 * s, y + 12 * s, 100 * s, 6 * s), av.Rescue, UiKit.Accent, new Color(0, 0, 0, 0.6f));
            }
        }

        private void DrawBars(ClientGame g, float s, float H)
        {
            var me = g.Me;
            float x = 30 * s, y = H - 110 * s;
            float stamina = g.Local.LocalStamina / GameConst.StaminaMax;
            UiKit.Shadowed(new Rect(x, y - 4 * s, 200 * s, 24 * s), "Ausdauer", UiKit.Small);
            UiKit.Bar(new Rect(x + 110 * s, y + 4 * s, 200 * s, 9 * s), stamina, me.Exhausted ? UiKit.Danger : new Color(0.75f, 0.72f, 0.65f), new Color(0, 0, 0, 0.55f));
            y += 30 * s;
            UiKit.Shadowed(new Rect(x, y - 4 * s, 200 * s, 24 * s), g.Local.FlashlightOn ? "Lampe [F]" : "Lampe aus [F]", UiKit.Small);
            float bat = me.Battery / GameConst.BatteryMax;
            UiKit.Bar(new Rect(x + 110 * s, y + 4 * s, 200 * s, 9 * s), bat, bat < 0.15f ? UiKit.Danger : new Color(0.95f, 0.85f, 0.45f), new Color(0, 0, 0, 0.55f));
            y += 30 * s;
            UiKit.Shadowed(new Rect(x, y - 4 * s, 320 * s, 24 * s), $"Leben: {new string('●', Mathf.Max(0, me.Lives))}", UiKit.Small);
        }

        private void DrawInventory(ClientGame g, float s, float W, float H)
        {
            var me = g.Me;
            float size = 78 * s, gap = 10 * s;
            float total = GameConst.InventorySize * size + (GameConst.InventorySize - 1) * gap;
            float x0 = W / 2 - total / 2, y = H - size - 34 * s;
            for (int i = 0; i < GameConst.InventorySize; i++)
            {
                var r = new Rect(x0 + i * (size + gap), y, size, size);
                bool sel = i == me.Selected;
                UiKit.Fill(r, sel ? new Color(0.35f, 0.26f, 0.15f, 0.85f) : new Color(0, 0, 0, 0.55f));
                if (sel) { UiKit.Fill(new Rect(r.x, r.y, r.width, 3 * s), UiKit.Accent); }
                GUI.Label(new Rect(r.x + 5 * s, r.y + 2 * s, 30 * s, 20 * s), (i + 1).ToString(), UiKit.Small);
                string type = me.Inventory[i];
                if (type != null)
                {
                    var info = Items.Get(type);
                    var col = View.Gfx.Hex(info?.Color, Color.white);
                    UiKit.Fill(new Rect(r.center.x - 14 * s, r.y + 18 * s, 28 * s, 28 * s), col);
                    var st = new GUIStyle(UiKit.Small) { alignment = TextAnchor.LowerCenter, fontSize = (int)(13 * s), wordWrap = true };
                    st.normal.textColor = Color.white;
                    GUI.Label(new Rect(r.x + 2 * s, r.y, r.width - 4 * s, r.height - 3 * s), Items.Name(type), st);
                }
            }
            string sel2 = me.Inventory[me.Selected];
            if (sel2 != null)
            {
                var info = Items.Get(sel2);
                string help = info != null && info.Usable ? "[R/Linksklick] benutzen   [G] ablegen" : "[G] ablegen   – an Mitspieler geben: [E] auf Spieler";
                UiKit.Shadowed(new Rect(W / 2 - 400 * s, H - 30 * s, 800 * s, 26 * s), help, new GUIStyle(UiKit.Small) { alignment = TextAnchor.MiddleCenter });
            }
        }

        private void DrawObjective(ClientGame g, float s)
        {
            var o = g.Objective;
            if (o == null) return;
            float x = 26 * s, y = 22 * s, w = 470 * s;
            float h = (46 + o.Lines.Count * 28) * s;
            UiKit.Fill(new Rect(x - 10 * s, y - 8 * s, w, h), new Color(0, 0, 0, 0.42f));
            UiKit.Shadowed(new Rect(x, y, w, 30 * s), o.Phase, UiKit.Header);
            y += 38 * s;
            foreach (var line in o.Lines)
            {
                var st = line.Done ? UiKit.Small : UiKit.Label;
                string mark = line.Done ? "✓ " : "• ";
                UiKit.Shadowed(new Rect(x, y, w - 20 * s, 28 * s), mark + line.Text, new GUIStyle(st) { fontSize = (int)(18 * s), wordWrap = false });
                y += 28 * s;
            }
        }

        private void DrawToasts(ClientGame g, float s, float W)
        {
            float y = 120 * s;
            foreach (var t in g.Toasts)
            {
                float a = Mathf.Clamp01(t.Until - Time.time);
                var col = t.Style == ToastStyle.Danger ? new Color(1f, 0.45f, 0.4f, a) : t.Style == ToastStyle.Important ? new Color(1f, 0.85f, 0.55f, a) : new Color(0.92f, 0.9f, 0.86f, a);
                var r = new Rect(W / 2 - 480 * s, y, 960 * s, 30 * s);
                UiKit.Fill(new Rect(r.x + 120 * s, r.y, r.width - 240 * s, r.height), new Color(0, 0, 0, 0.35f * a));
                UiKit.Shadowed(r, t.Text, UiKit.Toast, col);
                y += 34 * s;
            }
        }

        /// <summary>Small list of who is talking right now (and whether you are), bottom right.</summary>
        private void DrawVoice(ClientGame g, float s, float W, float H)
        {
            if (Voice == null) return;
            float y = H - 80 * s;
            var style = new GUIStyle(UiKit.Small) { alignment = TextAnchor.MiddleRight };
            if (Voice.Transmitting)
            {
                UiKit.Shadowed(new Rect(W - 340 * s, y, 320 * s, 24 * s), "Du sprichst – der Hohle hört mit", style, UiKit.Accent);
                y -= 26 * s;
            }
            foreach (var info in g.Infos.Values)
            {
                if (info.Id == g.You || !Voice.IsSpeaking(info.Id)) continue;
                UiKit.Shadowed(new Rect(W - 340 * s, y, 320 * s, 24 * s), info.Name + " spricht", style, Color.Lerp(View.Gfx.Hex(info.Color, Color.gray), Color.white, 0.4f));
                y -= 26 * s;
            }
        }

        private void DrawStatus(ClientGame g, float s, float W, float H)
        {
            var me = g.Me;
            var big = new GUIStyle(UiKit.Header) { alignment = TextAnchor.MiddleCenter, fontSize = (int)(34 * s) };
            if (me.State == LifeState.Captured)
            {
                UiKit.Shadowed(new Rect(0, H * 0.25f, W, 44 * s), "DU WURDEST VERSCHLEPPT", big, UiKit.Danger);
                UiKit.Shadowed(new Rect(0, H * 0.25f + 48 * s, W, 30 * s), $"Noch {Mathf.CeilToInt(me.CaptureTimer)} s. Halte [E] um dich zu befreien – oder warte auf Hilfe.", UiKit.Center);
                UiKit.Bar(new Rect(W / 2 - 150 * s, H * 0.25f + 86 * s, 300 * s, 8 * s), me.FreeProgress, UiKit.Accent, new Color(0, 0, 0, 0.6f));
                if (me.RescueProgress > 0)
                {
                    UiKit.Shadowed(new Rect(0, H * 0.25f + 100 * s, W, 28 * s), "Jemand befreit dich …", UiKit.Center, new Color(0.7f, 1f, 0.7f));
                    UiKit.Bar(new Rect(W / 2 - 150 * s, H * 0.25f + 130 * s, 300 * s, 8 * s), me.RescueProgress, new Color(0.5f, 0.9f, 0.5f), new Color(0, 0, 0, 0.6f));
                }
            }
            else if (me.State == LifeState.Dead || me.State == LifeState.Escaped)
            {
                string head = me.State == LifeState.Dead ? "DU BIST VERLOREN" : "DU BIST ENTKOMMEN";
                UiKit.Shadowed(new Rect(0, 60 * s, W, 44 * s), head, big, me.State == LifeState.Dead ? UiKit.Danger : new Color(0.7f, 0.9f, 1f));
                string sub = g.Local.SpectateName != null ? $"Du beobachtest {g.Local.SpectateName}  –  [Linksklick] wechseln" : "Warte auf das Ende der Partie …";
                if (me.State == LifeState.Dead && !string.IsNullOrEmpty(g.DeathReason)) sub = g.DeathReason + "   " + sub;
                UiKit.Shadowed(new Rect(0, 106 * s, W, 30 * s), sub, UiKit.Center);
            }
            else if (me.Hidden != null)
            {
                UiKit.Shadowed(new Rect(0, H - 170 * s, W, 30 * s), "Versteckt. Halte den Atem an … [E] verlassen", UiKit.Center, UiKit.Muted);
            }
        }

        private void DrawPlayerList(ClientGame g, LobbyStateMsg lobby, float pingMs, float s, float W)
        {
            var players = g.LastSnap?.Players;
            float w = 520 * s, x = W / 2 - w / 2, y = 160 * s;
            int n = g.Infos.Count;
            UiKit.Fill(new Rect(x, y, w, (70 + n * 34) * s), new Color(0, 0, 0, 0.8f));
            GUI.Label(new Rect(x + 20 * s, y + 10 * s, w, 34 * s), "Ermittler", UiKit.Header);
            y += 52 * s;
            foreach (var info in g.Infos.Values)
            {
                var snap = players?.FirstOrDefault(p => p.Id == info.Id);
                string state = snap == null ? "getrennt"
                    : (snap.Flags & PlayerFlags.Dead) != 0 ? "verloren"
                    : (snap.Flags & PlayerFlags.Escaped) != 0 ? "entkommen"
                    : (snap.Flags & PlayerFlags.Captured) != 0 ? "gefangen"
                    : (snap.Flags & PlayerFlags.Hidden) != 0 ? "versteckt" : "aktiv";
                UiKit.Fill(new Rect(x + 20 * s, y + 8 * s, 14 * s, 14 * s), View.Gfx.Hex(info.Color, Color.gray));
                GUI.Label(new Rect(x + 44 * s, y, 280 * s, 30 * s), info.Name + (info.Id == g.You ? " (du)" : ""), UiKit.Label);
                GUI.Label(new Rect(x + 320 * s, y, 180 * s, 30 * s), state, UiKit.Small);
                y += 34 * s;
            }
            GUI.Label(new Rect(x + 20 * s, y, w, 26 * s), $"Ping: {pingMs:0} ms   ·   Schwierigkeit: {DifficultySettings.Label(g.StartInfo.Difficulty)}", UiKit.Small);
        }

        private void DrawNote(ClientGame g, float s, float W, float H)
        {
            var n = g.ReadingNote;
            float w = 640 * s, h = 640 * s;
            var r = new Rect(W / 2 - w / 2, H / 2 - h / 2, w, h);
            UiKit.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
            UiKit.Fill(r, new Color(0.82f, 0.76f, 0.62f, 0.98f));
            UiKit.Fill(new Rect(r.x + 8 * s, r.y + 8 * s, r.width - 16 * s, r.height - 16 * s), new Color(0.86f, 0.8f, 0.66f, 1f));
            GUI.Label(new Rect(r.x + 40 * s, r.y + 34 * s, w - 80 * s, 44 * s), n.Title, UiKit.PaperTitle);
            float textTop = r.y + 92 * s;
            if (n.Symbol != null)
            {
                var glyph = UiKit.Glyph(n.Symbol);
                var old = GUI.color;
                GUI.color = new Color(0.35f, 0.08f, 0.05f, 0.95f);
                GUI.DrawTexture(new Rect(r.center.x - 56 * s, textTop, 112 * s, 112 * s), glyph);
                GUI.color = old;
                textTop += 124 * s;
            }
            GUI.Label(new Rect(r.x + 50 * s, textTop, w - 100 * s, r.yMax - textTop - 60 * s), n.Text, UiKit.Paper);
            if (GUI.Button(new Rect(r.center.x - 90 * s, r.yMax - 58 * s, 180 * s, 42 * s), "Weglegen [E/Esc]", UiKit.Button)) g.ReadingNote = null;
        }

        private void DrawSymbolLock(ClientGame g, float s, float W, float H)
        {
            if (g.SymbolLockShake) { _lockShake = 0.5f; g.SymbolLockShake = false; for (int i = 0; i < 3; i++) _code[i] = null; }
            _lockShake = Mathf.Max(0, _lockShake - Time.unscaledDeltaTime);
            float shakeX = _lockShake > 0 ? Mathf.Sin(Time.unscaledTime * 60f) * 10f * s * _lockShake : 0f;
            float w = 760 * s, h = 560 * s;
            var r = new Rect(W / 2 - w / 2 + shakeX, H / 2 - h / 2, w, h);
            UiKit.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            UiKit.Fill(r, new Color(0.12f, 0.09f, 0.06f, 0.97f));
            GUI.Label(new Rect(r.x, r.y + 20 * s, w, 40 * s), "Das Symbolschloss", new GUIStyle(UiKit.Header) { alignment = TextAnchor.MiddleCenter });
            GUI.Label(new Rect(r.x + 40 * s, r.y + 64 * s, w - 80 * s, 50 * s), "Drei Messingscheiben. Die Reihenfolge steht in den verstreuten Notizen. Ein falscher Versuch hallt durch das ganze Haus.", new GUIStyle(UiKit.Small) { alignment = TextAnchor.MiddleCenter, wordWrap = true });
            // the three slots
            for (int i = 0; i < 3; i++)
            {
                var sr = new Rect(r.center.x - 210 * s + i * 150 * s, r.y + 130 * s, 120 * s, 120 * s);
                UiKit.Fill(sr, new Color(0.3f, 0.22f, 0.12f, 1f));
                UiKit.Fill(new Rect(sr.x + 4 * s, sr.y + 4 * s, sr.width - 8 * s, sr.height - 8 * s), new Color(0.07f, 0.05f, 0.04f, 1f));
                if (_code[i] != null)
                {
                    var old = GUI.color;
                    GUI.color = new Color(0.9f, 0.72f, 0.4f);
                    GUI.DrawTexture(new Rect(sr.x + 14 * s, sr.y + 14 * s, sr.width - 28 * s, sr.height - 28 * s), UiKit.Glyph(_code[i]));
                    GUI.color = old;
                }
                GUI.Label(new Rect(sr.x, sr.yMax + 2 * s, sr.width, 24 * s), Symbols.Ordinals[i], new GUIStyle(UiKit.Small) { alignment = TextAnchor.MiddleCenter });
            }
            // the symbol buttons
            for (int k = 0; k < Symbols.All.Length; k++)
            {
                string sym = Symbols.All[k];
                var br = new Rect(r.center.x - 3 * 100 * s + k * 100 * s + 5 * s, r.y + 300 * s, 90 * s, 110 * s);
                if (GUI.Button(br, "", UiKit.Button))
                {
                    int free = System.Array.IndexOf(_code, null);
                    if (free >= 0) _code[free] = sym;
                    g.Audio?.Play2D("click", 0.5f, 0.8f + k * 0.05f);
                }
                var old = GUI.color;
                GUI.color = new Color(0.88f, 0.8f, 0.65f);
                GUI.DrawTexture(new Rect(br.x + 15 * s, br.y + 8 * s, 60 * s, 60 * s), UiKit.Glyph(sym));
                GUI.color = old;
                GUI.Label(new Rect(br.x, br.y + 72 * s, br.width, 30 * s), Symbols.Names[sym], new GUIStyle(UiKit.Small) { alignment = TextAnchor.MiddleCenter });
            }
            if (GUI.Button(new Rect(r.x + 60 * s, r.yMax - 80 * s, 180 * s, 48 * s), "Zurücksetzen", UiKit.Button))
                for (int i = 0; i < 3; i++) _code[i] = null;
            GUI.enabled = _code.All(c => c != null);
            if (GUI.Button(new Rect(r.center.x - 110 * s, r.yMax - 80 * s, 220 * s, 48 * s), "Drehen", UiKit.Button))
            {
                g.Net.Send(new SymbolSubmitMsg { Code = (string[])_code.Clone() });
            }
            GUI.enabled = true;
            if (GUI.Button(new Rect(r.xMax - 240 * s, r.yMax - 80 * s, 180 * s, 48 * s), "Schließen [Esc]", UiKit.Button)) CloseModals(g);
        }
    }
}
