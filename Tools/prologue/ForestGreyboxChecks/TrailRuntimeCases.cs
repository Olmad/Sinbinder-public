#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using Sinbinder.Gameplay;
using UnityEngine;
using Cell=Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;
static partial class Program
{
    private static void CheckTrailDriver(PrologueForestHeroWalking driver,SinbinderPlayer hero,GameObject[] authored)
    {
        const BindingFlags methods=BindingFlags.NonPublic|BindingFlags.Instance;
        const string warning="На тропе остаются твои следы. Не задерживайся.";
        var late=typeof(PrologueForestHeroWalking).GetMethod("LateUpdate",methods);
        var gui=typeof(PrologueForestHeroWalking).GetMethod("OnGUI",methods);
        var marks=authored.Select(o=>o.GetComponent<ForestTrailGround>()).Where(o=>o!=null).ToArray();
        var prints=authored.Where(o=>o.name=="Player track (unmarked)").ToArray();
        var original=hero.transform.position;
        try
        {
            C(marks.Length==5 && marks.Select(m=>m.Tile.Z).OrderBy(x=>x).SequenceEqual(new[]{4,5,6,7,8})
                && marks.All(m=>m.Tile.X==0), "runtime: only five actual interior main floors hold a mark source");
            C(prints.Length==5 && prints.All(m=>!m.GetComponent<Renderer>().enabled && m.GetComponent<Collider>()==null),
                "runtime: no preset tracks are visible or have collision before the hero steps");
            bool disabled=false;
            Collider Floor(Vector3 p)
            {
                int x=(int)Math.Floor(p.x/2f+.5f), z=(int)Math.Floor(p.z/2f+.5f);
                if(disabled) return null;
                return authored.FirstOrDefault(o=>o.name.EndsWith("tile "+new Cell(x,z)))?.GetComponent<Collider>();
            }
            Physics.Floor=Floor;
            bool Frame(float x,float z,EventType render=EventType.Repaint,bool paint=true)
            {
                hero.transform.position=new Vector3(x,0,z);Time.deltaTime=.05f;Time.unscaledDeltaTime=.05f;
                Time.frameCount++;late.Invoke(driver,null); GUI.Labels.Clear(); Event.current.type=render;
                if(paint) gui.Invoke(driver,null);
                return GUI.Labels.Contains(warning);
            }
            bool Stroke(float from,float to,int frames)
            { bool any=false;for(int i=0;i<frames;i++) any|=Frame(.24f,from+(to-from)*(i+1)/frames);return any; }
            bool Dwell(int count,EventType pass=EventType.Repaint,bool paint=true)
            {bool any=false;for(int i=0;i<count;i++)any|=Frame(.24f,14f,pass,paint);return any;}

            Frame(0,6); C(!Stroke(6,18,60), "runtime: uninterrupted normal walk across actual A produces no warning");
            C(prints.All(m=>m.GetComponent<Renderer>().enabled) && ForestHunterVisualGroup.Calls==0,
                "runtime: actual contact reveals marks, not hunters, during ordinary walk");
            Frame(-6f,12f); Frame(-6f,12f); Frame(.24f,14f); Frame(.26f,14f); // gap → first real new scuff
            Dwell(120,EventType.Layout);
            C(ForestHunterVisualGroup.Calls==0,"runtime: layout events never acknowledge a cue or stage hunters");
            // Detour and return to acquire a genuinely new receipt; global evidence is never enough.
            Frame(-6f,12f);Frame(-6f,12f);Frame(.24f,14f);Frame(.20f,14f);
            Sinbinder.Dev.PhotoMode.Active=true;bool photo=Dwell(80);Sinbinder.Dev.PhotoMode.Active=false;
            C(!photo&&ForestHunterVisualGroup.Calls==0,"runtime: photo mode does not issue a warning, countdown or visuals");
            Sinbinder.UI.Modal.Any=true;bool modal=Dwell(80);Sinbinder.UI.Modal.Any=false;
            C(!modal&&ForestHunterVisualGroup.Calls==0,"runtime: modal overlay never paints pursuit warning");
            // Source can physically disappear; remaining A coordinate must not advance a ghost observation.
            disabled=true;C(!Dwell(120)&&ForestHunterVisualGroup.Calls==0,"runtime: no floor ray, no evidence"); disabled=false;
            // A camera facing back can veto every rearguard slot until the
            // receipt ages out. A stationary body must not mint a new receipt.
            Camera.main.FootprintVisible=true;
            Frame(.21f,14f);Frame(.24f,14f);
            C(Dwell(153)&&ForestHunterVisualGroup.Calls==0,
                "runtime: visible spawn positions cannot publish during the first real warning");
            Camera.main.FootprintVisible=false;
            C(!Dwell(140)&&ForestHunterVisualGroup.Calls==0,
                "runtime: a stationary hero does not recycle an expired warning when camera turns away");
            // Still in exactly the same A cell: only this new physical step
            // may produce new material evidence and a complete new warning.
            Frame(.21f,14f);Frame(.24f,14f);Dwell(50); C(ForestHunterVisualGroup.Calls==0,"runtime: no premature reappearance before new warning");
            bool visible=Dwell(35);C(visible&&ForestHunterVisualGroup.Calls==0,"runtime: distinct actual on-screen repaint warns with no immediate approach");
            C(Dwell(34)&&ForestHunterVisualGroup.Calls==1&&ForestHunterVisualGroup.Count==2,
                "runtime: after shown warning plus lead, exactly the actual pair enters the staging seam");
            Dwell(100); C(ForestHunterVisualGroup.Calls==1,"runtime: no repeat group on same journey");
        }
        finally
        {Physics.Floor=null; Camera.main.FootprintVisible=false; hero.transform.position=original; Event.current.type=EventType.Layout; Sinbinder.Dev.PhotoMode.Active=false; Sinbinder.UI.Modal.Any=false;}
    }
}
#endif
