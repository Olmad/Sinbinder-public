#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Sinbinder.Gameplay;
using Sinbinder.Core;

namespace Sinbinder.Dev
{
    /// <summary>
    /// Обратимый визуальный эксперимент. Не подменяет Warrior, коллайдеры,
    /// навмеш, аниматор, приказы или камеру. Работает только в Play Mode редактора.
    /// </summary>
    public sealed class Pseudo3DPreview : MonoBehaviour
    {
        private const string BodyName = "Тело";
        private const int Width = 96, Height = 144;
        private const string MenuRoot = "Sinbinder/Эксперимент 2.5D/";
        private readonly Dictionary<Warrior, View> _views = new();
        private readonly Dictionary<string, Sprite> _sprites = new();
        private readonly List<UnityEngine.Object> _ownedAssets = new();
        private readonly List<Warrior> _remove = new();
        private float _scanAt;
        private bool _cleaned;
        private int _lastCount = -1;

        private sealed class View
        {
            public Transform Body;
            public SpriteRenderer Sprite;
            public readonly Dictionary<Renderer, bool> Originals = new();
            public float Height, WidthScale, Travel;
            public int Variant;
            public Vector3 Previous;
        }

        [MenuItem(MenuRoot + "Переключить 3D / 2.5D")]
        private static void Toggle()
        {
            var existing = UnityEngine.Object.FindFirstObjectByType<Pseudo3DPreview>();
            if (existing != null)
            {
                existing.enabled = false; // восстановить до конца кадра
                Destroy(existing.gameObject);
                return;
            }
            new GameObject("[EXPERIMENT] 2.5D visual preview").AddComponent<Pseudo3DPreview>();
        }

        [MenuItem(MenuRoot + "Переключить 3D / 2.5D", true)]
        private static bool CanToggle() => EditorApplication.isPlaying && !EditorApplication.isPaused;

        [MenuItem(MenuRoot + "Статистика")]
        private static void Statistics()
        {
            var preview = UnityEngine.Object.FindFirstObjectByType<Pseudo3DPreview>();
            if (preview == null) { Debug.Log("[2.5D] Выключен; отображаются исходные модели."); return; }
            int shown = 0;
            foreach (var v in preview._views.Values)
                if (v.Sprite != null && v.Sprite.enabled) shown++;
            Debug.Log($"[2.5D] Воинов со спрайтами: {shown}/{preview._views.Count}; " +
                      $"кэш спрайтов: {preview._sprites.Count}. Это не замер производительности.");
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (Time.unscaledTime >= _scanAt)
            {
                _scanAt = Time.unscaledTime + 0.5f;
                Scan();
            }

            _remove.Clear();
            foreach (var pair in _views)
            {
                var w = pair.Key;
                var v = pair.Value;
                if (w == null || w.IsDead || v.Body == null || v.Sprite == null)
                {
                    Restore(v);
                    _remove.Add(w);
                    continue;
                }

                // Считать только собственную видимость 3D-источника; не менять
                // Renderer.enabled, который принадлежит туману и игре.
                bool visible = cam != null && w.isActiveAndEnabled && !FogOfWar.Hides(w)
                               && v.Body.gameObject.activeInHierarchy;
                bool hasVisibleMesh = false;
                foreach (var original in v.Originals)
                    if (original.Key != null && original.Key.enabled &&
                        original.Key.gameObject.activeInHierarchy && !original.Value)
                        hasVisibleMesh = true;
                visible &= hasVisibleMesh;

                if (!visible)
                {
                    v.Sprite.enabled = false;
                    ShowOriginal(v);
                    v.Previous = w.transform.position;
                    continue;
                }

                var p = w.transform.position;
                var movement = p - v.Previous;
                movement.y = 0f;
                float step = movement.magnitude;
                if (step < 2f) v.Travel += step; // телепорт не является шагом
                v.Previous = p;
                int frame = step > 0.001f && Time.deltaTime > 0f
                    ? 1 + Mathf.FloorToInt(v.Travel * 5f) % 2 : 0;

                Vector3 toCamera = cam.orthographic ? -cam.transform.forward : cam.transform.position - p;
                toCamera.y = 0f;
                if (toCamera.sqrMagnitude < 0.0001f)
                {
                    toCamera = -cam.transform.up;
                    toCamera.y = 0f;
                }
                int sector = DirectionSector(w.transform.forward, toCamera);
                int facing = sector > 4 ? 8 - sector : sector;
                var sprite = GetSprite(w.Shell, v.Variant, facing, frame);
                if (sprite == null)
                {
                    v.Sprite.enabled = false;
                    ShowOriginal(v);
                    continue;
                }

                // Поворот по плоскости камеры работает также в верхнем режиме:
                // опора в ногах, а не в центре рисунка. Лучи выбора идут в
                // исходные коллайдеры, новый объект их вообще не имеет.
                v.Sprite.transform.SetPositionAndRotation(p + Vector3.up * 0.025f, cam.transform.rotation);
                float spriteHeight = Mathf.Max(0.01f, sprite.bounds.size.y);
                float scale = v.Height / spriteHeight;
                v.Sprite.transform.localScale = new Vector3(scale * v.WidthScale, scale, scale);
                v.Sprite.sprite = sprite;
                v.Sprite.flipX = sector > 4;
                v.Sprite.enabled = true;
                foreach (var original in v.Originals)
                    if (original.Key != null) original.Key.forceRenderingOff = true;
            }
            foreach (var w in _remove) _views.Remove(w);
        }

        private void Scan()
        {
            // Только реальные воины с известным швом внешности. Греховод,
            // его руки, камера и остальные рендереры не участвуют.
            foreach (var w in UnityEngine.Object.FindObjectsByType<Warrior>(FindObjectsSortMode.None))
            {
                if (w == null || w is SinbinderPlayer || w.IsDead || !w.isActiveAndEnabled) continue;
                var body = w.transform.Find(BodyName);
                if (body == null) continue; // незнакомый prefab оставить в 3D
                if (_views.TryGetValue(w, out var old))
                {
                    if (old.Body == body)
                    {
                        RememberMeshes(old);
                        continue;
                    }
                    Restore(old);
                    _views.Remove(w);
                }
                var v = new View { Body = body, Previous = w.transform.position,
                    Variant = StableVariant(w.Id) };
                RememberMeshes(v);
                if (v.Originals.Count == 0) continue;
                var height = Mathf.Abs(body.lossyScale.y);
                v.Height = Mathf.Clamp(height, 0.7f, 3.2f);
                v.WidthScale = Mathf.Clamp(Mathf.Abs(body.lossyScale.x) / Mathf.Max(0.01f, height), 0.75f, 1.35f);
                // Куб-заглушка имеет метрическую толщину, а не масштаб рига.
                if (body.GetComponent<MeshRenderer>() != null && body.GetComponent<Collider>() != null)
                    v.WidthScale = 1f;
                var go = new GameObject("2.5D sprite (visual only)");
                go.transform.SetParent(transform, false);
                go.layer = body.gameObject.layer;
                v.Sprite = go.AddComponent<SpriteRenderer>();
                v.Sprite.enabled = false;
                v.Sprite.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                v.Sprite.receiveShadows = false;
                _views.Add(w, v);
            }
            if (_lastCount != _views.Count)
            {
                _lastCount = _views.Count;
                Debug.Log($"[2.5D] Подготовлено визуальных замен: {_lastCount}. Греховод и механики оставлены.");
            }
        }

        private static void RememberMeshes(View v)
        {
            foreach (var r in v.Body.GetComponentsInChildren<Renderer>(true))
                if ((r is MeshRenderer || r is SkinnedMeshRenderer) && !v.Originals.ContainsKey(r))
                    v.Originals.Add(r, r.forceRenderingOff);
        }

        private static void ShowOriginal(View v)
        {
            foreach (var original in v.Originals)
                if (original.Key != null) original.Key.forceRenderingOff = original.Value;
        }

        private static void Restore(View v)
        {
            ShowOriginal(v);
            if (v.Sprite != null)
            {
                v.Sprite.enabled = false;
                Destroy(v.Sprite.gameObject);
            }
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();

        private void Cleanup()
        {
            if (_cleaned) return;
            _cleaned = true;
            foreach (var v in _views.Values) Restore(v);
            _views.Clear();
            foreach (var a in _ownedAssets) if (a != null) Destroy(a);
            _ownedAssets.Clear();
            _sprites.Clear();
        }

        private static int StableVariant(string id)
        {
            uint hash = 2166136261;
            if (id != null)
                foreach (char c in id) hash = unchecked((hash ^ c) * 16777619u);
            return (int)(hash % 3u);
        }

        // 0 = лицо, 2 = профиль, 4 = спина, 6 = другой профиль.
        internal static int DirectionSector(Vector3 forward, Vector3 toCamera)
        {
            forward.y = toCamera.y = 0f;
            if (forward.sqrMagnitude < 0.0001f || toCamera.sqrMagnitude < 0.0001f) return 0;
            return (Mathf.RoundToInt(Vector3.SignedAngle(forward, toCamera, Vector3.up) / 45f) + 8) % 8;
        }

        [MenuItem(MenuRoot + "Самопроверка ракурсов")]
        private static void CheckDirections()
        {
            Vector3[] inputs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left, Vector3.up };
            int[] expected = { 0, 2, 4, 6, 0 };
            for (int i = 0; i < inputs.Length; i++)
                if (DirectionSector(Vector3.forward, inputs[i]) != expected[i])
                    throw new InvalidOperationException("[2.5D] Неверный сектор " + i);
            Debug.Log("[2.5D] 5 проверок выбора ракурса PASS (не игровая приёмка).");
        }

        private Sprite GetSprite(ShellType shell, int variant, int facing, int frame)
        {
            string asset = $"{shell}_{facing}_{frame}";
            string key = $"{asset}_{variant}";
            if (_sprites.TryGetValue(key, out var cached)) return cached;

            // Художник может заменить рисунки без правки кода: прозрачный PNG,
            // Sprite (Single), pivot Bottom Center, одинаковая композиция.
            var imported = Resources.Load<Sprite>("Pseudo3D/" + asset);
            if (imported != null) { _sprites[key] = imported; return imported; }

            var canvas = new Ink();
            Draw(canvas, shell, variant, facing, frame);
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.name = "2.5D_" + key;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(canvas.Pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, Width, Height),
                new Vector2(0.5f, 0.035f), Height, 0, SpriteMeshType.FullRect);
            sprite.name = texture.name;
            _ownedAssets.Add(sprite);
            _ownedAssets.Add(texture);
            _sprites.Add(key, sprite);
            return sprite;
        }

        // Оригинальные процедурные эскизы, не финальная графика.
        // Пять направлений + отражение; две фазы шага + покой.
        private static void Draw(Ink a, ShellType shell, int variant, int facing, int frame)
        {
            string kind = shell.ToString();
            bool ghost = kind == "Ghost", stone = kind == "Golem";
            bool bone = kind == "Skeleton", living = kind == "Living";
            bool rear = facing >= 3, profile = facing == 2;
            int tilt = facing == 0 || facing == 4 ? 0 : facing == 2 ? 8 : 5;
            int s = stone ? 8 : 0;
            int shoulder = profile ? 12 : 23 + s;
            int leg = frame == 1 ? 5 : frame == 2 ? -5 : 0;
            int bob = frame == 0 ? 0 : 2;
            int x = 48;
            int dark = 0x171A20, edge = 0x252832;
            int[] cloaks = { 0x52615D, 0x644747, 0x4F5068 };
            int[] folds = { 0x778477, 0x90665B, 0x73758D };
            int cloth = ghost ? 0x526F77 : cloaks[variant];
            int light = ghost ? 0x92B9B3 : folds[variant];
            int flesh = bone ? 0xD2C5A2 : stone ? 0x8A9290 : living ? 0xB5A28B : 0x88917A;
            int shade = bone ? 0x857D6F : stone ? 0x505B60 : living ? 0x705C57 : 0x4C5C50;
            int metal = 0x909A9D, glint = 0xC6CBC0;

            // Плащ с рваными краями, отдельные плоскости света и тени.
            a.P(dark, 48,18+bob, 48-shoulder-8,44+bob, 14-s,120, 28,131,
                40,124, 48,136, 56,125, 70,132, 82+s,118, 48+shoulder+8,44+bob);
            a.P(cloth, 48,25+bob, 48-shoulder-4,47+bob, 20-s,117, 34,124,
                42,116, 48,130, 56,119, 67,126, 77+s,116, 48+shoulder+4,47+bob);
            a.P(light, 31,48, 38,46, 29-s,108, 32,120, 23-s,116);
            a.P(edge, 56,47, 64,52, 70+s,116, 64,121, 60,99);
            if (!ghost)
            {
                // Ботинки/ноги читаются даже на верхней камере.
                a.P(dark, 29,92, 43,94, 41+leg,131, 43+leg,139, 23+leg,139, 26+leg,130);
                a.P(dark, 53,94, 66,92, 70-leg,132, 77-leg,139, 55-leg,139, 54-leg,131);
                a.P(shade, 33,100, 40,101, 38+leg,130, 27+leg,133);
                a.P(shade, 57,101, 62,99, 66-leg,132, 58-leg,134);
                if (bone) { a.P(flesh, 34,101, 39,101, 37+leg,125, 31+leg,126);
                            a.P(flesh, 57,102, 62,101, 65-leg,125, 59-leg,126); }
                a.P(edge, 24+leg,135, 40+leg,133, 41+leg,137, 24+leg,137);
                a.P(edge, 57-leg,134, 68-leg,133, 75-leg,137, 57-leg,137);
            }
            else
            {
                a.P(0x76959A, 27,92, 67,91, 59,112, 65,125, 51,119, 39,138, 36,121, 22,128);
                a.P(0xA1BDB4, 35,96, 44,99, 38,120, 32,123);
            }

            // Плечи, нагрудник и рука; задний ракурс без лица/рёбер.
            a.P(dark, x-shoulder-5,40+bob, x+shoulder+5,40+bob, x+shoulder+9,64,
                x+shoulder-2,78, x+15,95, x-15,95, x-shoulder+2,78, x-shoulder-9,62);
            a.P(shade, x-shoulder,42+bob, x+shoulder,42+bob, x+shoulder+4,61,
                x+shoulder-2,70, x+12,89, x-13,89, x-shoulder+2,70, x-shoulder-4,60);
            a.P(light, x-shoulder,43+bob, x-11,42+bob, x-12,59, x-shoulder-2,57);
            a.P(cloth, x-12,47, x+12,47, x+14,82, x,88, x-14,82);
            if (rear)
            {
                a.P(light, 34,47, 45,50, 48,81, 42,85, 37,64);
                a.P(edge, 52,48, 61,51, 57,81, 49,88);
                a.P(shade, 25,47, 32,45, 65,83, 60,86);
            }
            else if (bone)
            {
                for (int i = 0; i < 4; i++)
                {
                    int y = 54 + i * 6;
                    a.P(flesh, 35+tilt/2,y, 47+tilt/2,y+3, 47+tilt/2,y+6, 36+tilt/2,y+3);
                    if (!profile) a.P(shade, 49,y+3, 62,y, 61,y+3, 49,y+6);
                }
                a.P(glint, 46+tilt/2,49, 49+tilt/2,49, 49+tilt/2,80, 46+tilt/2,80);
            }
            else
            {
                a.P(metal, 34,49, 46,50, 44,70, 36,75, 31,65);
                a.P(shade, 49,50, 62,49, 65,65, 55,77, 48,71);
                a.P(glint, 35,51, 44,52, 43,54, 34,54);
            }
            a.P(dark, 31,81, 64,81, 64,89, 31,89);
            a.P(shade, 32,82, 63,82, 63,86, 32,86);
            if (!rear) { a.P(metal, 44,81, 53,81, 53,90, 44,90); a.P(dark, 46,83, 51,83, 51,88, 46,88); }

            // Капюшон/шлем/череп. Профиль и спина имеют свой силуэт.
            int hx = x + tilt;
            a.P(dark, hx-18,34+bob, hx-16,16+bob, hx-9,7+bob, hx+7,6+bob,
                hx+17,14+bob, hx+19,35+bob, hx+10,43+bob, hx-11,43+bob);
            a.P(cloth, hx-15,32+bob, hx-12,17+bob, hx-7,10+bob,
                hx+6,9+bob, hx+14,17+bob, hx+15,33+bob, hx+8,39+bob, hx-9,40+bob);
            a.P(light, hx-12,17+bob, hx-7,10+bob, hx+1,10+bob, hx-7,19+bob, hx-10,32+bob);
            if (!rear)
            {
                a.P(edge, hx-12,21+bob, hx+8,18+bob, hx+13,27+bob, hx+9,38+bob, hx-7,38+bob);
                a.P(flesh, hx-9,22+bob, hx+6,20+bob, hx+10,27+bob,
                    hx+6,36+bob, hx-4,37+bob, hx-9,31+bob);
                a.P(shade, hx+5,22+bob, hx+10,27+bob, hx+6,36+bob, hx+1,37+bob);
                a.P(dark, hx-8,26+bob, hx-2,26+bob, hx-2,30+bob, hx-8,30+bob);
                if (!profile) a.P(dark, hx+2,26+bob, hx+7,25+bob, hx+7,29+bob, hx+2,30+bob);
                int eye = ghost ? 0xB8EEE3 : 0xD9A75F;
                a.P(eye, hx-6,27+bob, hx-4,27+bob, hx-4,29+bob, hx-6,29+bob);
                if (!profile) a.P(eye, hx+3,27+bob, hx+5,27+bob, hx+5,29+bob, hx+3,29+bob);
                a.P(dark, hx-3,33+bob, hx+5,32+bob, hx+3,35+bob, hx-2,35+bob);
            }
            else
            {
                a.P(edge, hx+6,13+bob, hx+14,21+bob, hx+14,34+bob, hx+7,39+bob);
                a.P(light, hx-2,13+bob, hx+1,13+bob, hx+1,37+bob, hx-2,39+bob);
            }

            // Эскиз оружия, не визуализация реального инвентаря.
            // В бою это нужно будет заменить кадрами с экипировкой.
            int hand = profile ? 66 : 74;
            int swing = frame == 1 ? -3 : frame == 2 ? 3 : 0;
            a.P(dark, hand-4,73, hand+3,73, hand+17+swing,25, hand+13+swing,18, hand+8+swing,24, hand-4,70);
            a.P(metal, hand,70, hand+13+swing,25, hand+13+swing,22, hand+16+swing,27, hand+3,71);
            a.P(glint, hand+1,66, hand+12+swing,26, hand+13+swing,29, hand+3,67);
            a.P(dark, hand-7,72, hand+9,76, hand+8,81, hand-8,77);
            a.P(0xB69B70, hand-6,73, hand+8,77, hand+7,79, hand-7,75);
            a.P(flesh, hand-4,79, hand+3,79, hand+5,86, hand-3,88);
            if (!profile && !rear)
            {
                a.P(dark, 12,61, 28,57, 39,63, 38,87, 25,102, 12,88);
                a.P(metal, 15,64, 28,60, 36,65, 35,86, 25,98, 15,86);
                a.P(cloth, 18,66, 28,63, 33,67, 32,85, 25,94, 18,85);
                a.P(light, 24,67, 27,66, 27,90, 24,91);
                a.P(glint, 22,76, 29,76, 29,80, 22,80);
            }
        }

        // Простейший растр без зависимости от внешних ассетов, пакетов и сети.
        private sealed class Ink
        {
            public readonly Color32[] Pixels = new Color32[Width * Height];
            public void P(int rgb, params int[] points)
            {
                int n = points.Length / 2;
                if (n < 3) return;
                int minX = Width - 1, maxX = 0, minY = Height - 1, maxY = 0;
                for (int i = 0; i < n; i++)
                {
                    minX = Math.Min(minX, points[2*i]); maxX = Math.Max(maxX, points[2*i]);
                    minY = Math.Min(minY, points[2*i+1]); maxY = Math.Max(maxY, points[2*i+1]);
                }
                var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                for (int y = Math.Max(0, minY); y <= Math.Min(Height-1, maxY); y++)
                for (int x = Math.Max(0, minX); x <= Math.Min(Width-1, maxX); x++)
                {
                    bool inside = false;
                    for (int i = 0, j = n-1; i < n; j = i++)
                    {
                        int xi = points[2*i], yi = points[2*i+1], xj = points[2*j], yj = points[2*j+1];
                        if ((yi > y+0.5f) != (yj > y+0.5f) &&
                            x+0.5f < (xj-xi)*(y+0.5f-yi)/(yj-yi)+xi) inside = !inside;
                    }
                    if (inside) Pixels[(Height-1-y)*Width+x] = color;
                }
            }
        }
    }
}
#endif
