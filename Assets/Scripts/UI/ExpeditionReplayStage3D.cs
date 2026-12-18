// Event-faithful 3D playback of automatic AOS expeditions.
// The auto-battle resolver is non-spatial. Positions in this isolated stage
// are illustrative, while every action and consequence comes from saved facts.
// No AOS logic, rewards, damage or campaign state runs during playback.
using System;
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Gameplay;
using Sinbinder.Core;

namespace Sinbinder.UI
{
    internal sealed class ExpeditionReplayStage3D : IDisposable
    {
        private const int ReplayLayer = 29; // unused by game layers (TagManager.asset)
        private sealed class Figure
        {
            public GameObject Root;
            public Transform Body;
            public Vector3 Home;
            public bool Friendly;
            public bool Fallen;
            public bool Escaped;
        }

        private readonly ExpeditionReplayData _data;
        private readonly ExpeditionReplayCast _cast;
        private readonly Dictionary<ExpeditionReplayCast.Participant, Figure> _figures = new();
        private readonly List<Figure> _all = new List<Figure>();
        private GameObject _root;
        private Camera _camera;
        private RenderTexture _texture;
        private int _shown = -1;

        public RenderTexture Texture => _texture;

        public ExpeditionReplayStage3D(ExpeditionReplayData data)
        {
            if (data == null || data.Frames == null || data.Frames.Count == 0)
                throw new ArgumentException("Empty expedition replay", nameof(data));
            _data = data;
            _cast = new ExpeditionReplayCast(data,
                data.Combatants == null || data.Combatants.Count == 0 ? LegacyEnglishNames() : null);
            _root = new GameObject("Expedition replay: isolated display only");
            _root.transform.position = new Vector3(12000f, 5000f, 12000f);
            _root.layer = ReplayLayer;

            MakePrimitive("Replay ground", PrimitiveType.Cube,
                new Vector3(0, -0.2f, 0), new Vector3(28f, 0.3f, 19f),
                new Color(0.19f, 0.23f, 0.20f));
            MakePrimitive("Route", PrimitiveType.Cube,
                new Vector3(0, -0.035f, 0), new Vector3(4f, 0.02f, 17f),
                new Color(0.38f, 0.32f, 0.23f));
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -12f : 12f;
                float z = (i / 2 == 0 ? -7f : 7f);
                MakePrimitive("Map marker", PrimitiveType.Cylinder,
                    new Vector3(x, 0.42f, z), new Vector3(0.52f, 0.42f, 0.52f),
                    new Color(0.45f, 0.47f, 0.43f));
            }

            var lightGo = new GameObject("Replay-only light");
            lightGo.layer = ReplayLayer;
            lightGo.transform.SetParent(_root.transform, false);
            lightGo.transform.localRotation = Quaternion.Euler(52f, -35f, 0f);
            var lamp = lightGo.AddComponent<Light>();
            lamp.type = LightType.Directional;
            lamp.intensity = 1.5f;
            lamp.cullingMask = 1 << ReplayLayer;

            var cameraGo = new GameObject("Replay-only 3D camera");
            cameraGo.layer = ReplayLayer;
            cameraGo.transform.SetParent(_root.transform, false);
            cameraGo.transform.localPosition = new Vector3(0f, 19f, -19f);
            cameraGo.transform.LookAt(_root.transform.position + new Vector3(0, 0, 0));
            _camera = cameraGo.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.09f, 0.12f, 0.11f);
            _camera.cullingMask = 1 << ReplayLayer;
            _camera.orthographic = true;
            _camera.orthographicSize = 13f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 120f;
            _texture = new RenderTexture(960, 570, 16, RenderTextureFormat.ARGB32);
            _texture.name = "Sinbinder expedition replay 3D";
            _texture.Create();
            _camera.targetTexture = _texture;
            CollectActors();
        }

        private static Func<string, string> LegacyEnglishNames()
        {
            // Existing English archives can be opened in Russian. Do not
            // change the current locale to recover the old label's alias.
            var catalog = Resources.Load<TextAsset>("Lang/en");
            if (catalog == null) return Loc.Latin;
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            Loc.Parse(catalog.text, table);
            return name => Loc.NameFromCatalog(name, table);
        }

        // Homecoming receives a verified crew record and its canonical name.
        // Combat instead uses its own (possibly ambiguous) legacy alias map.
        private Figure Find(string id, string name)
        {
            var person = string.IsNullOrEmpty(id) ? _cast.Crew(name) : _cast.Find(id, name);
            return person != null && _figures.TryGetValue(person, out var figure) ? figure : null;
        }

        private Figure FindCombatant(string id, string name)
        {
            var person = _cast.Find(id, name);
            return person != null && _figures.TryGetValue(person, out var figure) ? figure : null;
        }

        private void MakeFigure(ExpeditionReplayCast.Participant person)
        {
            bool friendly = person.Origin == ExpeditionReplayCast.Side.Friendly;
            var figure = new Figure { Friendly = friendly };
            string name = Loc.Name(person.Name);
            var pawn = new GameObject("AOS record · " + name);
            pawn.layer = ReplayLayer;
            pawn.transform.SetParent(_root.transform, false);
            var body = MakePrimitive("Replay fighter", PrimitiveType.Capsule,
                Vector3.zero, new Vector3(0.85f, 1f, 0.85f),
                friendly ? new Color(0.30f, 0.75f, 0.80f)
                         : person.Origin == ExpeditionReplayCast.Side.Enemy
                             ? new Color(0.83f, 0.36f, 0.30f) : new Color(0.61f, 0.62f, 0.63f),
                pawn.transform);
            body.transform.localPosition = Vector3.up;
            figure.Root = pawn;
            figure.Body = body.transform;
            var label = new GameObject("Recorded name");
            label.layer = ReplayLayer;
            label.transform.SetParent(pawn.transform, false);
            label.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            label.transform.rotation = _camera.transform.rotation;
            var text = label.AddComponent<TextMesh>();
            text.text = name ?? "";
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 46;
            text.characterSize = 0.14f;
            text.color = Color.white;
            var r = label.GetComponent<MeshRenderer>();
            if (r != null) r.sortingOrder = 4;
            _figures.Add(person, figure);
            _all.Add(figure);
        }

        private void CollectActors()
        {
            // First, the recorded roster. This is an illustrative formation,
            // never a claim that the physical expedition had these positions.
            foreach (var person in _cast.All) MakeFigure(person);

            int ally = 0, enemy = 0;
            foreach (var figure in _all)
            {
                int index = figure.Friendly ? ally++ : enemy++;
                float z = figure.Friendly ? -4.6f : 4.6f;
                float x = ((index % 7) - 3) * 2.3f;
                z += (index / 7) * (figure.Friendly ? -2.4f : 2.4f);
                figure.Home = new Vector3(x, 0f, z);
                figure.Root.transform.localPosition = figure.Home;
            }
        }

        private GameObject MakePrimitive(string name, PrimitiveType primitive,
            Vector3 position, Vector3 size, Color color, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.layer = ReplayLayer;
            go.transform.SetParent(parent != null ? parent : _root.transform, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            var collider = go.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", color);
                block.SetColor("_Color", color);
                renderer.SetPropertyBlock(block);
            }
            return go;
        }

        private void ResetFigures()
        {
            foreach (var f in _all)
            {
                f.Fallen = false; f.Escaped = false;
                f.Root.SetActive(true);
                f.Root.transform.localPosition = f.Home;
                f.Root.transform.localRotation = Quaternion.identity;
                f.Body.localPosition = Vector3.up;
                f.Body.localScale = new Vector3(0.85f, 1f, 0.85f);
            }
        }

        private void ApplyPast(ExpeditionReplayFrame frame)
        {
            if (frame == null || frame.Kind != ExpeditionReplayKind.CombatAction) return;
            var actor = FindCombatant(frame.ActorId, frame.Actor);
            if (frame.ActionCode == "Flee" && frame.Resolved && actor != null)
                actor.Escaped = true;
            if (frame.TargetKilled)
            {
                var target = FindCombatant(frame.Target, frame.TargetName);
                if (target != null) target.Fallen = true;
            }
        }

        private void ApplyRecordedReturn()
        {
            if (_data.Crew == null) return;
            foreach (var member in _data.Crew)
            {
                if (member == null || member.Outcome != RecordedExpeditionReturn.Returned ||
                    _data.CrewMember(member.PersonId) != member ||
                    string.IsNullOrWhiteSpace(member.RosterName)) continue;
                // Flee ends participation in this encounter, not the person's
                // life. Only the verified returned crew reappears at home.
                var figure = Find("", member.RosterName);
                if (figure != null && figure.Friendly && figure.Escaped && !figure.Fallen)
                    figure.Escaped = false;
            }
        }

        private void RestoreFates()
        {
            foreach (var f in _all)
            {
                if (f.Escaped) { f.Root.SetActive(false); continue; }
                if (f.Fallen)
                {
                    f.Body.localPosition = new Vector3(0f, 0.18f, 0f);
                    f.Body.localScale = new Vector3(1.2f, 0.16f, 0.85f);
                }
            }
        }

        // Seeking always rebuilds state from the actual chronological record.
        // Skips, pauses, reverse and speed changes cannot reroll AOS actions.
        public void Show(int index, float fraction)
        {
            if (_root == null || _data.Frames == null || _data.Frames.Count == 0)
                return;
            index = Mathf.Clamp(index, 0, _data.Frames.Count - 1);
            if (_shown != index)
            {
                ResetFigures();
                for (int i = 0; i < index; i++) ApplyPast(_data.Frames[i]);
                if (_data.Frames[index]?.Kind == ExpeditionReplayKind.Return)
                    ApplyRecordedReturn();
                RestoreFates();
                _shown = index;
            }
            var frame = _data.Frames[index];
            if (frame == null) return;
            fraction = Mathf.Clamp01(fraction);
            foreach (var f in _all)
                if (!f.Fallen && !f.Escaped)
                {
                    f.Root.transform.localPosition = f.Home;
                    f.Root.transform.localRotation = Quaternion.identity;
                    f.Body.localScale = new Vector3(0.85f, 1f, 0.85f);
                }

            if (frame.Kind != ExpeditionReplayKind.CombatAction)
            {
                // Departure, march, commander choices, loot and return are
                // shown as illustrative travel beats. The source stores
                // no physical path, so these are NOT historical coordinates.
                float travel = frame.Kind switch
                {
                    ExpeditionReplayKind.Departure => -3f + fraction * 2f,
                    ExpeditionReplayKind.March => -1f + fraction * 4f,
                    ExpeditionReplayKind.CommandDecision => 2f,
                    ExpeditionReplayKind.Loot => 2.6f,
                    ExpeditionReplayKind.Return => 2f - fraction * 5f,
                    _ => 0f
                };
                foreach (var figure in _all)
                    if (figure.Friendly && !figure.Fallen && !figure.Escaped)
                        figure.Root.transform.localPosition = figure.Home +
                            new Vector3(0f, 0f, travel);
                return;
            }
            var actor = FindCombatant(frame.ActorId, frame.Actor);
            var target = FindCombatant(frame.Target, frame.TargetName);
            if (actor == null || actor.Escaped || actor.Fallen) return;
            if (target != null && !target.Escaped && frame.ActionCode != "Idle")
            {
                Vector3 delta = target.Home - actor.Home;
                Vector3 close = target.Home - delta.normalized * 1.45f;
                float approach = fraction < 0.5f ? fraction * 2f : (1f - fraction) * 2f;
                actor.Root.transform.localPosition = Vector3.Lerp(actor.Home, close,
                    Mathf.SmoothStep(0f, 1f, approach) * 0.85f);
                if (delta.sqrMagnitude > 0.001f)
                    actor.Root.transform.rotation = Quaternion.LookRotation(delta.normalized);
                // Re-enact the recorded target's reaction, not invented damage.
                if (frame.Resolved && fraction > 0.38f && fraction < 0.70f)
                    target.Body.localScale = new Vector3(1.05f, 0.86f, 1.05f);
            }
            if (frame.ActionCode == "Flee" && frame.Resolved)
                actor.Root.transform.localPosition = actor.Home +
                    new Vector3(0f, 0f, actor.Friendly ? -12f : 12f) * fraction;
            if (frame.TargetKilled && target != null && fraction > 0.75f)
            {
                target.Body.localPosition = new Vector3(0f, 0.18f, 0f);
                target.Body.localScale = new Vector3(1.2f, 0.16f, 0.85f);
            }
        }

        public void Dispose()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_texture != null)
            {
                _texture.Release();
                UnityEngine.Object.Destroy(_texture);
                _texture = null;
            }
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
        }
    }
}
