using System;
using Sinbinder.Gameplay;
using UnityEditor;
using UnityEngine;

// Tests the production score with real Unity colliders and a real camera.
// Run in Edit Mode; no save, scene data or player settings are modified.
public static class GazeInteractionRegression
{
    [MenuItem("Tools/Sinbinder/Check gaze interaction ranking")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run in Edit Mode.");
        var root = new GameObject("GazeInteractionRegression") { hideFlags = HideFlags.HideAndDontSave };
        var rt = new RenderTexture(640, 480, 0);
        int checks = 0;
        try
        {
            var cam = root.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.transform.position = new Vector3(10000f, 10000f, 10000f);
            cam.transform.rotation = Quaternion.identity;
            cam.fieldOfView = 60f;
            var eye = cam.transform.position;
            GameObject Cube(Vector3 offset, Vector3 scale)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.SetParent(root.transform, false);
                go.transform.position = eye + offset;
                go.transform.localScale = scale;
                return go;
            }
            void Refresh() { Physics.SyncTransforms(); Gaze.BeginSelection(); }
            void Check(bool ok, string what)
            {
                if (!ok) throw new InvalidOperationException("GAZE FAIL: " + what);
                checks++;
            }
            float Score(GameObject target, bool firstPerson = true)
                => Gaze.Score(cam, firstPerson, eye, target.transform);

            var aimed = Cube(new Vector3(0f, 0f, 3f), Vector3.one * 0.35f);
            var near = Cube(new Vector3(1.2f, 0f, 1.3f), Vector3.one * 0.3f);
            Refresh();
            Check(Score(aimed) < Gaze.Away && Score(near) == Gaze.Away,
                "first person chooses aimed object, not closer off-screen object");
            Check(Score(near, false) < Score(aimed, false),
                "tactical mode chooses nearest to hero");
            var foreground = Cube(new Vector3(0f, 0f, 1.5f), Vector3.one * 0.6f);
            Refresh();
            Check(Score(foreground) < Gaze.Away && Score(aimed) == Gaze.Away,
                "opaque foreground blocks the target behind it");
            foreground.GetComponent<Collider>().isTrigger = true;
            Refresh();
            Check(Score(aimed) < Gaze.Away, "unrelated trigger does not hide target");
            foreground.SetActive(false);
            Refresh();
            Check(Score(aimed) < Gaze.Away, "target selectable again after obstruction removed");
            aimed.GetComponent<Collider>().enabled = false;
            Refresh();
            Check(Score(aimed) < Gaze.Away, "visible colliderless prop uses narrow fallback");
            aimed.transform.position = eye + new Vector3(0f, 0f, -2f);
            Refresh();
            Check(Score(aimed) == Gaze.Away, "behind camera is never selected");
            aimed.transform.position = eye + new Vector3(0f, 0f, 3f);
            foreground.SetActive(true);
            foreground.GetComponent<Collider>().isTrigger = false;
            foreground.transform.position = eye + new Vector3(0f, 0f, 2.8f);
            foreground.transform.localScale = new Vector3(0.7f, 0.7f, 0.08f);
            Refresh();
            Check(Gaze.ScorePoint(cam, true, eye, aimed.transform, aimed.transform.position, 0.75f) == Gaze.Away,
                "large target tolerance never licenses interaction through a thin wall");
            foreground.SetActive(false);
            aimed.GetComponent<Collider>().enabled = true;
            Refresh();
            Check(Gaze.ScorePoint(cam, true, eye, aimed.transform, aimed.transform.position, 0.75f) < Gaze.Away,
                "the target's own collider is not an obstacle to its interaction point");
            near.transform.position = eye + new Vector3(0.7f, 0f, 3f);
            Refresh();
            Check(Score(near) == Gaze.Away,
                "small object off the reticle cannot steal a press");
            Debug.Log($"GAZE {checks}/{checks} PASS (Edit Mode; not gameplay)");
        }
        finally
        {
            Gaze.BeginSelection();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
