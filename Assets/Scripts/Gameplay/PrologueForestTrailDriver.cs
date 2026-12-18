#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Sinbinder.Core;
using UnityEngine;
using UnityEngine.AI;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;

namespace Sinbinder.Gameplay
{
    // Actor-driven, not camera-driven. Only a real step on an authored contact
    // can expose the scuff and produce an evidence receipt. Out-of-route frames
    // are passed on so a detour can never inherit pressure from the direct route.
    internal sealed class PrologueForestTrailDriver
    {
        private readonly PrologueForestHeroWalking _owner;
        private readonly SinbinderPlayer _hero;
        private readonly Camera _camera;
        private readonly PrologueForestPursuitProbe _probe;
        private readonly Dictionary<Cell,ForestTrailGround> _marks=new();
        private readonly List<Cell> _lost=new();
        private ForestTrailGround _under;
        private Vector3 _prior;
        private bool _sampled, _published, _closed;
        private int _serial, _paintFrame=-1;
        private string _paintId;
        private GUIStyle _cueStyle;
        private float _paintSeconds, _linger, _retry;
        private ForestHunterVisualGroup _group;

        private PrologueForestTrailDriver(PrologueForestHeroWalking owner,SinbinderPlayer hero,
                Camera camera,PrologueForestPursuitProbe probe)
        { _owner=owner; _hero=hero; _camera=camera; _probe=probe; }

        internal static PrologueForestTrailDriver Open(PrologueForestHeroWalking owner,SinbinderPlayer hero, Camera camera)
        {
            if (owner==null || hero==null || camera==null || hero!=SinbinderPlayer.Instance
                || camera!=Camera.main || owner.gameObject.scene!=hero.gameObject.scene
                || camera.gameObject.scene!=owner.gameObject.scene
                || !PrologueForestPursuitProbe.TryOpen(owner.gameObject.scene,3.25f,2f,out var probe)) return null;
            return new PrologueForestTrailDriver(owner,hero,camera,probe);
        }

        internal void Stop()
        {
            _closed=true;
            if (_group!=null) _group.Dispose();
            _group=null;
        }

        internal void Suspend() { _sampled=false; ResetPaint(); }

        private bool Active => !_closed && _owner!=null && _owner.isActiveAndEnabled && _hero!=null
            && !_hero.IsDead && _camera!=null && _camera==Camera.main && _camera.isActiveAndEnabled
            && Application.isFocused && !Dev.PhotoMode.Active && !_probe.BlockedForTrail && _probe.OwnsTrail;

        private ForestTrailGround Contact(out Vector3 point)
        {
            point=default;
            if (!Active) return null;
            var agent=_hero.GetComponent<NavMeshAgent>();
            if (agent==null || !agent.enabled || !agent.isOnNavMesh) return null;
            var feet=_hero.transform.position;
            if (!Physics.Raycast(feet+Vector3.up*.22f,Vector3.down,out var hit,1.65f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider==null
                || hit.collider.gameObject.scene!=_owner.gameObject.scene) return null;
            var floor=hit.collider.GetComponent<ForestTrailGround>();
            if (floor==null || !floor.isActiveAndEnabled || !floor.At(feet)) return null;
            point=hit.point;
            return floor;
        }

        private void ResetPaint() { _paintFrame=-1; _paintSeconds=0; _paintId=null; }

        internal void Tick(float dt)
        {
            if (_closed) return;
            if (!_probe.OwnsTrail) { Stop(); return; }
            if (!Active || !(dt>0f) || float.IsInfinity(dt)) { Suspend(); return; }
            // Don't charge for a debugger stall/hidden window or treat a teleport as a step.
            var feet=_hero.transform.position;
            float dist=_sampled ? (feet-_prior).sqrMagnitude : 0f;
            bool stepped=_sampled && dist>.000001f && dist<2.25f && dt<=.30f;
            _sampled=true; _prior=feet;
            var floor=Contact(out var contact);
            if (dt>.30f || dist>=2.25f)
            { Invalidate(); return; }
            // Losing a previously accepted material observation invalidates
            // that segment, not merely its current texture in the frame.
            _lost.Clear();
            foreach(var mark in _marks)
                if (mark.Value==null || !mark.Value.MarkPresent) _lost.Add(mark.Key);
            foreach(var cell in _lost) { _probe.LoseContact(cell); _marks.Remove(cell); }
            if (floor==null)
            {
                Invalidate();
                _probe.Tick(dt);
                return;
            }
            if (floor!=_under && stepped && floor.Stamp(contact))
            {
                if (_probe.Observe("step:"+ (++_serial),floor.Tile,
                    ForestPursuitPlacement.Evidence.MaterialTrail,true))
                { _marks[floor.Tile]=floor; _under=floor; }
            }
            if (!_probe.Tick(dt))
            {
                // The scoped plan may have expired its receipt while the
                // hero stood on this exact renderer (e.g. a camera veto).
                // Drop the matching local latch too. No new receipt is
                // produced until another grounded step actually occurs.
                Invalidate();
                return;
            }
            _linger=Mathf.Max(0,_linger-dt);
            _retry-=dt;
            if (!_published && _retry<=0f)
            {
                _retry=.20f;
                if (_probe.TryCreateVisuals(_owner,out var group))
                { _group=group; _published=true; }
            }
        }

        private void Invalidate()
        {
            foreach (var mark in _marks) _probe.LoseContact(mark.Key);
            _marks.Clear(); _under=null; _linger=0; ResetPaint();
        }

        internal void Paint()
        {
            if (!Active || Event.current==null || Event.current.type!=EventType.Repaint
                || Screen.width<220 || Screen.height<240 || _camera.targetTexture!=null) return;
            var floor=Contact(out _);
            if (floor==null || floor!=_under || !floor.MarkPresent) return;
            string id=_probe.PendingCue;
            if (id==null && _linger<=0f) { ResetPaint(); return; }
            var rect=new Rect(16f,Screen.height-96f,Mathf.Min(Screen.width-32f,640f),70f);
            if (_cueStyle==null) _cueStyle=new GUIStyle(GUI.skin.box){wordWrap=true};
            GUI.Box(rect,Loc.T("На тропе остаются твои следы. Не задерживайся."),_cueStyle);
            // Only a real on-screen repaint can acknowledge the warning,
            // not Update, layout, a logger, a silent SFX event, or direct scene entry.
            if (id==null || _paintFrame==Time.frameCount) return;
            if (_paintId!=id || _paintFrame!=Time.frameCount-1) { _paintSeconds=0; _paintId=id; }
            _paintFrame=Time.frameCount;
            _paintSeconds+=Mathf.Min(Time.unscaledDeltaTime,.08f);
            if (_paintSeconds>=.35f && _probe.ConfirmPerceivedCue(id)) _linger=2f;
        }
    }
}
#endif
