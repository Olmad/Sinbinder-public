using System;
using System.Collections.Generic;
using UnityEngine;
using Sinbinder.Gameplay;

namespace UnityEngine
{
    public static class Mathf
    { public static float Min(float a,float b)=>MathF.Min(a,b);public static float Max(float a,float b)=>MathF.Max(a,b);public static float Abs(float a)=>MathF.Abs(a);public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c); }
    public enum EventType { Layout, Repaint }
    public class Event { public static Event current=new(); public EventType type; }
    public struct Bounds {public Bounds(Vector3 a,Vector3 b){}}
    public static class GeometryUtility
    {
        public static Camera CalculateFrustumPlanes(Camera c)=>c;
        public static bool TestPlanesAABB(Camera c,Bounds bounds)=>c.FootprintVisible;
    }
}
namespace Sinbinder.Gameplay
{
    // Observer records only the exact checked call into staging.
    // Production transaction/actor assembly has its separate body fixture.
    internal sealed class ForestHunterVisualGroup
    {
        internal static int Calls, Count;
        public void Dispose(){}
        internal void BeginMarch(Func<bool> paused,Func<Vector3?> target,Func<Vector3,Vector3,Vector3?> stepOnNav,Func<Vector3,bool> clearOfCompanions){}
        internal static bool TryStage(Transform root,IReadOnlyList<ForestHunterDeparture> manifest,
            IReadOnlyList<ForestPursuitPlacement.Placement> spots,Func<bool> owns,
            Func<Vector3,bool> visibleGuard,out ForestHunterVisualGroup group)
        {
            group=null;
            if (!owns() || spots.Count!=manifest.Count) return false;
            foreach(var s in spots)
                if (!visibleGuard(new Vector3(s.Position.X,s.Position.Y,s.Position.Z))) return false;
            ++Calls; Count=spots.Count; group=new ForestHunterVisualGroup();return true;
        }
    }
}
