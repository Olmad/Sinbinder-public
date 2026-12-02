// Assets/Scripts/Gameplay/Gaze.cs
using UnityEngine;

namespace Sinbinder.Gameplay
{
    /// <summary>Interaction ranking, after the caller has checked physical reach.
    /// First person: actual reticle hits first, then a narrow visible fallback for
    /// small or colliderless props. Tactical: distance from the hero, not camera.
    /// </summary>
    public static class Gaze
    {
        public const float Slack = 0.018f;
        public const float Away = float.MaxValue;

        public static bool Eyes
        {
            get
            {
                var cam = Camera.main;
                var view = cam != null ? cam.GetComponent<RTS_Camera>() : null;
                return view != null && view.FirstPersonNow;
            }
        }

        public static Vector2 Aim => Eyes && Camera.main != null
            ? Camera.main.pixelRect.center : (Vector2)Input.mousePosition;

        /// <summary>Begin one selection after camera and scene transforms have updated.</summary>
        public static void BeginSelection() => _frame = -1;

        private static bool HeroCollider(Collider col)
            => col != null && SinbinderPlayer.Exists &&
               col.transform.IsChildOf(SinbinderPlayer.Instance.transform);

        private static bool Owns(Transform root, Collider col)
            => root != null && col != null && col.transform.IsChildOf(root);

        // Cache only the reticle ray. Recompute if the camera moved or turned
        // since another caller queried it in the same frame.
        private static int _frame = -1;
        private static Camera _camera;
        private static Vector3 _eye;
        private static Quaternion _rotation;
        private static RaycastHit[] _hits = new RaycastHit[0];

        private static RaycastHit[] Reticle(Camera cam)
        {
            if (_frame != Time.frameCount || _camera != cam ||
                _eye != cam.transform.position || _rotation != cam.transform.rotation)
            {
                _frame = Time.frameCount;
                _camera = cam;
                _eye = cam.transform.position;
                _rotation = cam.transform.rotation;
                _hits = Physics.RaycastAll(cam.transform.position, cam.transform.forward,
                    12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                System.Array.Sort(_hits, (a, b) => a.distance.CompareTo(b.distance));
            }
            return _hits;
        }

        private static float Direct(Camera cam, Transform owner)
        {
            foreach (var hit in Reticle(cam))
            {
                if (hit.collider == null || HeroCollider(hit.collider)) continue;
                if (Owns(owner, hit.collider)) return hit.distance * 0.00001f;
                // Unrelated trigger volumes do not hide a physical object.
                if (!hit.collider.isTrigger) break;
            }
            return Away;
        }

        private static bool Visible(Camera cam, Vector3 point, Transform owner, float allowance)
        {
            Vector3 delta = point - cam.transform.position;
            float distance = delta.magnitude;
            if (distance <= 0.001f) return false;
            foreach (var hit in Physics.RaycastAll(cam.transform.position, delta / distance,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || HeroCollider(hit.collider) || Owns(owner, hit.collider)) continue;
                if (hit.distance < distance - allowance) return false;
            }
            return true;
        }

        public static float Miss(Vector3 centre, float radius)
        {
            if (!SinbinderPlayer.Exists) return Away;
            if (!Eyes) return CampFocus.GroundDistance(SinbinderPlayer.Where, centre);
            var cam = Camera.main;
            return cam == null ? Away : SphereMiss(cam, centre, radius, null);
        }

        /// <summary>A precise point on a known object's geometry, without a
        /// radius-sized permission to look through nearby unrelated walls.
        /// Unlike a whole-object score this distinguishes multiple shelf slots.</summary>
        public static float Miss(Transform owner, Vector3 centre, float radius)
        {
            if (!SinbinderPlayer.Exists) return Away;
            return ScorePoint(Camera.main, Eyes, SinbinderPlayer.Where, owner, centre, radius);
        }

        public static float ScorePoint(Camera cam, bool eyes, Vector3 hero,
            Transform owner, Vector3 centre, float radius)
        {
            if (!eyes) return CampFocus.GroundDistance(hero, centre);
            if (cam == null) return Away;
            return SphereMiss(cam, centre, radius, owner, true);
        }

        private static float SphereMiss(Camera cam, Vector3 centre, float radius, Transform owner,
            bool precise = false)
        {
            var s = cam.WorldToScreenPoint(centre);
            if (s.z <= 0.05f) return Away;
            var edge = cam.WorldToScreenPoint(centre + cam.transform.right * radius);
            float r = Vector2.Distance(s, edge);
            float h = Mathf.Max(1, cam.pixelHeight);
            float d = Vector2.Distance(s, cam.pixelRect.center);
            float miss = Mathf.Max(0f, d - r) / h;
            if (miss > Slack || !Visible(cam, centre, owner, precise || owner != null ? 0.02f : radius)) return Away;
            if (precise && ReticleBlocked(cam, owner, s.z)) return Away;
            return 0.01f + miss + Mathf.Min(d, r) / h * 0.01f + s.z * 1e-5f;
        }

        private static bool ReticleBlocked(Camera cam, Transform owner, float depth)
        {
            foreach (var hit in Reticle(cam))
            {
                if (hit.collider == null || HeroCollider(hit.collider) || hit.collider.isTrigger) continue;
                return !Owns(owner, hit.collider) && hit.distance < depth - 0.02f;
            }
            return false;
        }

        public static float Miss(Transform thing)
        {
            if (!SinbinderPlayer.Exists) return Away;
            return Score(Camera.main, Eyes, SinbinderPlayer.Where, thing);
        }

        /// <summary>Same ranking used by the game; explicit view/body for editor physics checks.</summary>
        public static float Score(Camera cam, bool eyes, Vector3 hero, Transform thing)
        {
            if (thing == null) return Away;
            if (!eyes) return CampFocus.GroundDistance(hero, thing.position);
            if (cam == null) return Away;
            float direct = Direct(cam, thing);
            if (direct < Away) return direct;

            float best = Away;
            bool any = false;
            // Score each visible part separately. One giant screen rectangle
            // around all renderers can contain empty space and steal the reticle.
            foreach (var r in thing.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer ||
                    r is LineRenderer || r.GetComponent<TextMesh>() != null) continue;
                any = true;
                var b = r.bounds;
                var min = new Vector2(float.MaxValue, float.MaxValue);
                var max = new Vector2(float.MinValue, float.MinValue);
                bool projected = false;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    var s = cam.WorldToScreenPoint(corner);
                    if (s.z <= 0.05f) continue;
                    projected = true;
                    min = Vector2.Min(min, s);
                    max = Vector2.Max(max, s);
                }
                if (!projected) continue;
                var aim = cam.pixelRect.center;
                float h = Mathf.Max(1, cam.pixelHeight);
                float dx = Mathf.Max(0f, Mathf.Max(min.x - aim.x, aim.x - max.x));
                float dy = Mathf.Max(0f, Mathf.Max(min.y - aim.y, aim.y - max.y));
                float miss = Mathf.Sqrt(dx * dx + dy * dy) / h;
                if (miss > Slack || !Visible(cam, b.center, thing, 0.02f)) continue;
                // A broad projected bound may overlap the crosshair while
                // the actual foreground is a different opaque prop.
                float depth = Vector3.Dot(b.center - cam.transform.position, cam.transform.forward);
                if (ReticleBlocked(cam, thing, depth)) continue;
                float middle = Vector2.Distance((min + max) * 0.5f, aim) / h;
                best = Mathf.Min(best, 0.01f + miss + middle * 0.01f +
                    Vector3.Distance(cam.transform.position, b.center) * 1e-5f);
            }
            return any ? best : SphereMiss(cam, thing.position + Vector3.up * 0.5f, 0.3f, thing);
        }
    }
}
