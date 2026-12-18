#if UNITY_EDITOR
using UnityEngine;

namespace Sinbinder.Utilets
{
    // Pure floor accents for the playable walking candidate. Keep outside
    // the NavMeshSurface Children root, with no collision or game scripts.
    internal static class PrologueForestPocketDressing
    {
        internal static void Place(Transform parent, Material gravel, Material stone)
        {
            Mark(parent, "b_damp_edge_before", -5.36f, 8.25f, 0.38f, 1.25f, -12f, stone);
            Mark(parent, "b_damp_edge_near", -5.36f, 10.25f, 0.38f, 1.22f, 9f, stone);
            Mark(parent, "b_damp_edge_after", -5.36f, 14.1f, 0.38f, 1.25f, -7f, stone);
            Mark(parent, "pocket_scuffed_wet_rim", -6.7f, 11.33f, 0.22f, 0.17f, -11f, stone);
            Mark(parent, "pocket_scuffed_dry_rim", -7.68f, 11.33f, 0.25f, 0.17f, 8f, gravel);
        }

        internal static Transform Carve(Transform parent, Vector3 backWallCentre, Material stone, Material vein)
        {
            var detail = new GameObject("Notched stone").transform;
            detail.SetParent(parent, false);
            // Inner face of the 16 cm-wide rail is 8 cm east of its centre.
            detail.position = backWallCentre + new Vector3(.084f, -.13f, .26f);
            Stroke(detail, "Upper notch",  .075f, -.018f, .19f, -10f, stone);
            Stroke(detail, "Middle notch", .012f, -.023f, .16f, -11f, stone);
            Stroke(detail, "Lower notch", -.052f, -.053f, .10f, -12f, stone);
            Stroke(detail, "Pale vein", -.01f, .006f, .25f, 80f, vein);
            return detail;
        }

        private static void Stroke(Transform parent, string name, float y, float z, float length,
                                   float tilt, Material material)
        {
            var stroke = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stroke.name = name;
            stroke.transform.SetParent(parent, false);
            stroke.transform.localPosition = new Vector3(0, y, z);
            stroke.transform.localRotation = Quaternion.Euler(tilt, 0, 0);
            stroke.transform.localScale = new Vector3(.004f, .014f, length);
            stroke.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(stroke.GetComponent<Collider>());
        }

        private static void Mark(Transform parent, string name, float x, float z,
                                 float width, float depth, float rotation, Material material)
        {
            var mark = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mark.name = "Trail accent: " + name;
            mark.transform.SetParent(parent, false);
            mark.transform.position = new Vector3(x, .003f, z);
            mark.transform.localScale = new Vector3(width, .001f, depth);
            mark.transform.rotation = Quaternion.Euler(0f, rotation, 0f);
            mark.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(mark.GetComponent<Collider>());
        }
    }
}
#endif
