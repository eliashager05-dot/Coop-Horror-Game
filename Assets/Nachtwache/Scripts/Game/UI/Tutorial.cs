using System;
using System.Collections.Generic;
using System.Linq;
using Nachtwache.Core.Net;
using Nachtwache.Game.Player;
using UnityEngine;

namespace Nachtwache.Game.UI
{
    /// <summary>
    /// Short first-minute tutorial: a few basic steps that advance when the player does the thing
    /// (or after a while), shown once per installation, plus one-time hints when something new
    /// happens (first sight of the Hollow or the doll, first capture, low battery …).
    /// Both can be switched off in the settings ("Einsteiger-Tipps").
    /// </summary>
    public sealed class Tutorial
    {
        private sealed class Step
        {
            public string Text;
            public Func<ClientGame, bool> Done;
            public float MinTime = 3f;
            public float MaxTime = 20f;
        }

        private readonly Settings _settings;
        private readonly List<Step> _steps = new List<Step>();
        private readonly HashSet<string> _shown = new HashSet<string>();
        private int _index;
        private float _stepTime;
        private float _startDelay = 2.5f;
        private Vector3 _start;
        private bool _haveStart;
        private bool _lightAtStart;
        private bool _sprinted, _crouched;
        private string _context;
        private float _contextUntil;
        private float _fade;

        public Tutorial(Settings settings, bool multiplayer, bool rejoin)
        {
            _settings = settings;
            if (!settings.Tutorial || settings.TutorialBasicsDone || rejoin) return;
            _steps.Add(new Step
            {
                Text = "Willkommen im Anwesen Wolfsgrund. Bewege dich mit [W A S D] und sieh dich mit der Maus um.",
                Done = g => _haveStart && Vector3.Distance(g.Local.Position, _start) > 3f,
                MaxTime = 30f,
            });
            _steps.Add(new Step
            {
                Text = "[F] schaltet die Taschenlampe. Die Batterie ist knapp – und Licht im Gesicht reizt den Hohlen.",
                Done = g => g.Local.FlashlightOn != _lightAtStart,
            });
            _steps.Add(new Step
            {
                Text = "[Shift] sprinten ist schnell, aber laut. [Strg] schleichen ist leise. Lärm lockt ihn an.",
                Done = g => _sprinted && _crouched,
                MinTime = 4f, MaxTime = 14f,
            });
            _steps.Add(new Step
            {
                Text = "[E] öffnet Türen, hebt Gegenstände auf und versteckt dich in Schränken. Sucht Schlüssel, Notizen und Batterien.",
                Done = g => g.Me.Inventory.Any(i => i != null),
                MaxTime = 30f,
            });
            _steps.Add(new Step
            {
                Text = "Euer Ziel steht oben links: Findet die drei Siegelfragmente und bringt sie zum Altar im Keller. [Tab] zeigt alle Ermittler.",
                Done = _ => false,
                MinTime = 9f, MaxTime = 9f,
            });
            if (multiplayer)
                _steps.Add(new Step
                {
                    Text = "Halte [V], um zu sprechen. Nur wer in deiner Nähe ist, hört dich – der Hohle leider auch.",
                    Done = _ => InputAdapter.VoiceHeld,
                    MinTime = 2f, MaxTime = 9f,
                });
        }

        private bool BasicsRunning => _index < _steps.Count;

        public void Update(ClientGame g, float dt)
        {
            if (g == null || g.Local == null || !_settings.Tutorial) return;
            if (!_haveStart)
            {
                _start = g.Local.Position;
                _lightAtStart = g.Local.FlashlightOn;
                _haveStart = true;
            }
            if (InputAdapter.Sprint) _sprinted = true;
            if (InputAdapter.Crouch) _crouched = true;

            if (_startDelay > 0) _startDelay -= dt;
            else if (BasicsRunning && g.Me.State == LifeState.Alive && !g.Local.InCatchScene)
            {
                _stepTime += dt;
                var st = _steps[_index];
                if ((_stepTime >= st.MinTime && st.Done(g)) || _stepTime >= st.MaxTime)
                {
                    _index++;
                    _stepTime = 0f;
                    if (st.Text.StartsWith("[F]")) _lightAtStart = g.Local.FlashlightOn;
                    if (!BasicsRunning)
                    {
                        _settings.TutorialBasicsDone = true;
                        _settings.Save();
                    }
                }
            }
            CheckContext(g);
            bool visible = (BasicsRunning && _startDelay <= 0 && g.Me.State == LifeState.Alive) || Time.time < _contextUntil;
            _fade = Mathf.MoveTowards(_fade, visible && !g.Local.InCatchScene ? 1f : 0f, dt * 3f);
        }

        private void Hint(string key, string text, float seconds = 9f)
        {
            if (!_shown.Add(key)) return;
            _context = text;
            _contextUntil = Time.time + seconds;
        }

        private void CheckContext(ClientGame g)
        {
            if (Time.time < _contextUntil || g.Local.InCatchScene) return; // one at a time
            var me = g.Me;
            var cam = g.Local.Camera.transform.position;
            if (me.State == LifeState.Captured)
                Hint("captured", "Verschleppt! Halte [E], um dich zu befreien – oder ruf um Hilfe. Mitspieler befreien dich viel schneller.");
            else if (me.State == LifeState.Alive && g.Enemy.VisibleAlpha > 0.5f && Vector3.Distance(cam, g.Enemy.Position) < 14f)
                Hint("hollow", "Das ist der Hohle. Er hört Lärm und sieht Licht. Lauf, versteck dich in einem Schrank [E] – oder streu geweihtes Salz [R].");
            else if (me.State == LifeState.Alive && g.Doll.HeldByView)
                Hint("doll", "Die Puppe bewegt sich nur, wenn niemand hinsieht. Behaltet sie im Blick, schließt Türen hinter euch – oder leuchtet ihr lange ins Gesicht.", 11f);
            else if (me.State == LifeState.Alive && g.Avatars.Values.Any(a => a.Captured))
                Hint("rescue", "Ein Mitspieler wurde verschleppt! Finde ihn und halte [E], um ihn zu befreien.");
            else if (me.State == LifeState.Alive && me.Battery < 20f && me.Battery > 0f)
                Hint("battery", "Die Batterie wird schwach. Lege eine neue ein: auswählen [1–4] und [R] drücken.");
            else if (me.State == LifeState.Alive && g.Objects.Placed.Count >= 3 && !g.Objects.RitualActive && !g.Objects.RitualDone)
                Hint("ritual", "Alle Fragmente liegen auf dem Altar. Startet das Ritual [E] – und bleibt im Kreis, bis es vollendet ist.");
        }

        public void Draw(ClientGame g)
        {
            if (_fade <= 0.01f || g == null) return;
            string text = Time.time < _contextUntil ? _context : BasicsRunning ? _steps[_index].Text : null;
            if (string.IsNullOrEmpty(text)) return;
            float s = UiKit.Scale;
            float W = UnityEngine.Screen.width;
            float w = 780 * s, x = W / 2 - w / 2, y = 52 * s;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, _fade);
            UiKit.Fill(new Rect(x, y, w, 86 * s), new Color(0.02f, 0.02f, 0.03f, 0.78f * _fade));
            UiKit.Fill(new Rect(x, y, 4 * s, 86 * s), new Color(UiKit.Accent.r, UiKit.Accent.g, UiKit.Accent.b, _fade));
            string head = Time.time < _contextUntil ? "HINWEIS" : $"TIPP {_index + 1}/{_steps.Count}";
            GUI.Label(new Rect(x + 18 * s, y + 4 * s, w - 30 * s, 22 * s), head, UiKit.Small);
            GUI.Label(new Rect(x + 18 * s, y + 24 * s, w - 30 * s, 60 * s), text, UiKit.Label);
            GUI.color = old;
        }
    }
}
