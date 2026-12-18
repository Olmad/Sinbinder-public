// Small, deliberately non-rendering Unity surface used by ReplayIdentityChecks.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object { public static void Destroy(Object _) {} }
    public class Component : Object
    {
        internal GameObject owner;
        public Transform transform => owner.transform;
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new();
        public string name;
        public int layer;
        public bool activeSelf = true;
        public Transform transform = new();
        public GameObject(string name) { this.name = name; transform.owner = this; }
        public static GameObject CreatePrimitive(PrimitiveType p)
        {
            var go = new GameObject(p.ToString());
            go.AddComponent<MeshRenderer>();
            go.AddComponent<Collider>();
            return go;
        }
        public T AddComponent<T>() where T : Component, new()
        {
            var c = new T { owner = this };
            components[typeof(T)] = c;
            return c;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (var c in components.Values) if (c is T t) return t;
            return null;
        }
        public void SetActive(bool value) => activeSelf = value;
    }
    public class Transform
    {
        public Vector3 position, localPosition, localScale;
        public GameObject owner;
        public Quaternion localRotation, rotation;
        public void SetParent(Transform _, bool worldPositionStays) {}
        public void LookAt(Vector3 _) {}
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero => new(0,0,0);
        public static Vector3 up => new(0,1,0);
        public float sqrMagnitude => x*x+y*y+z*z;
        public Vector3 normalized => sqrMagnitude > 0 ? this * (1f / MathF.Sqrt(sqrMagnitude)) : zero;
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t) => a+(b-a)*t;
    }
    public struct Quaternion
    {
        public static Quaternion identity => new();
        public static Quaternion Euler(float x,float y,float z) => new();
        public static Quaternion LookRotation(Vector3 direction) => new();
    }
    public struct Color { public float r,g,b; public Color(float r,float g,float b) { this.r=r;this.g=g;this.b=b; } public static Color white => new(1,1,1); }
    public enum PrimitiveType { Cube, Cylinder, Capsule }
    public enum LightType { Directional }
    public enum CameraClearFlags { SolidColor }
    public enum RenderTextureFormat { ARGB32 }
    public enum TextAnchor { MiddleCenter }
    public enum TextAlignment { Center }
    public class Collider : Component {}
    public class MaterialPropertyBlock { public Color Tint; public void SetColor(string name,Color color) => Tint=color; }
    public class Renderer : Component { public Color Tint; public void SetPropertyBlock(MaterialPropertyBlock block) => Tint=block.Tint; }
    public class MeshRenderer : Renderer { public int sortingOrder; }
    public class TextMesh : Component
    {
        public string text;
        public TextAnchor anchor;
        public TextAlignment alignment;
        public int fontSize;
        public float characterSize;
        public Color color;
    }
    public class Light : Component { public LightType type; public float intensity; public int cullingMask; }
    public class Camera : Component
    {
        public CameraClearFlags clearFlags; public Color backgroundColor;
        public int cullingMask; public bool orthographic;
        public float orthographicSize, nearClipPlane, farClipPlane;
        public RenderTexture targetTexture;
    }
    public class RenderTexture : Object
    {
        public RenderTexture(int a,int b,int c, RenderTextureFormat fmt) {}
        public string name; public void Create() {} public void Release() {}
    }
    public static class Mathf
    {
        public static int Clamp(int x,int a,int b) => Math.Clamp(x,a,b);
        public static float Clamp01(float x) => Math.Clamp(x,0f,1f);
        public static float SmoothStep(float a,float b,float t) => a+(b-a)*t*t*(3-2*t);
    }
    public class TextAsset : Object { public string text; }
    public static class Resources
    {
        public static TextAsset English;
        public static T Load<T>(string name) where T : Object => name == "Lang/en" ? English as T : null;
    }
}
