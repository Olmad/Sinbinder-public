using System;
using System.Collections.Generic;
using Layout = Sinbinder.Utilets.PrologueForestGreyboxLayout;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;

namespace Sinbinder.Gameplay
{
    // Pure planning state for the actual greybox grid. Does not claim that
    // a warning was shown, actors entered, or the pocket has been discovered.
    internal sealed class ForestPursuitPlacement
    {
        internal enum Evidence { None, MaterialTrail, Seen, Heard }

        internal readonly struct Point
        {
            internal readonly float X, Y, Z;
            internal Point(float x, float y, float z) { X = x; Y = y; Z = z; }

            internal static Point At(Cell c, float dx = 0f) =>
                new Point(c.X * Layout.TileSize + dx, 0f, c.Z * Layout.TileSize);
            internal float DistanceSquared(Point p) =>
                (X-p.X)*(X-p.X) + (Y-p.Y)*(Y-p.Y) + (Z-p.Z)*(Z-p.Z);
            private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
            internal bool FinitePosition => Finite(X) && Finite(Y) && Finite(Z);
        }

        // The Unity proof provider supplies actual snapped positions, densely
        // sampled complete corners, and visibility from every scene camera.
        // Unknown is represented by null. A hidden label is not a proof.
        internal sealed class NavProof
        {
            internal readonly bool Complete, Hidden;
            internal readonly IReadOnlyList<Point> Samples;
            internal NavProof(bool complete, bool hidden, IReadOnlyList<Point> samples)
            { Complete = complete; Hidden = hidden; Samples = samples; }
        }

        internal readonly struct Placement
        {
            internal readonly string BodyId;
            internal readonly Point Position;
            internal Placement(string id, Point position) { BodyId = id; Position = position; }
        }

        private static readonly (int X, int Z)[] Neighbors =
            { (0,1), (0,-1), (1,0), (-1,0) };
        private const float MinimumRearGap = 6f;
        internal const float MaximumNavGap = .32f;
        internal const float MaximumSnap = .2f;

        private readonly Dictionary<Cell, Layout.Surface> _floors;
        private readonly IReadOnlyList<ForestHunterDeparture> _manifest;
        private readonly Func<bool> _stillOwned;
        private readonly float _warningAt, _leadTime;
        private readonly HashSet<string> _knownBodies = new(StringComparer.Ordinal);
        private readonly struct Cue
        {
            internal readonly string Id;
            internal readonly double Expiry;
            internal Cue(string id, double expiry) { Id = id; Expiry = expiry; }
        }

        private const int MaximumCueReceipts = 128;
        private readonly Dictionary<Cell,Cue> _evidence = new();
        private readonly HashSet<string> _seenIds = new(StringComparer.Ordinal);
        private readonly HashSet<Cell> _traversed = new();
        private Cell? _current, _warningCell;
        private string _warningId;
        private bool _ended;
        private double _activeClock;
        private float _exposure, _lead;
        private double FreshFor => Math.Max(6d,(double)_warningAt + _leadTime + 1d);

        internal ForestPursuitPlacement(IReadOnlyList<ForestHunterDeparture> manifest, Func<bool> stillOwned,
                float warningAt, float leadTime, IEnumerable<(Cell Cell, Layout.Surface Surface)> floors = null)
        {
            if (!(warningAt > 0f) || !(leadTime > 0f) || float.IsInfinity(warningAt) || float.IsInfinity(leadTime))
                throw new ArgumentOutOfRangeException(nameof(warningAt));
            _floors = new Dictionary<Cell, Layout.Surface>();
            foreach (var tile in floors ?? Layout.Floors()) _floors.Add(tile.Cell,tile.Surface);
            _manifest = manifest;
            _stillOwned = stillOwned;
            _warningAt = warningAt;
            _leadTime = leadTime;
            if (manifest == null) return;
            var souls = new HashSet<string>(StringComparer.Ordinal);
            var people = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in manifest)
            {
                if (entry.Valid && _knownBodies.Add(entry.BodyId)
                    && souls.Add(entry.SoulId) && people.Add(entry.PersonId)) continue;
                _knownBodies.Clear();
                break;
            }
        }

        private bool Enabled()
        {
            if (_ended || _knownBodies.Count == 0 || _knownBodies.Count != _manifest.Count) return false;
            if (_stillOwned?.Invoke() == true) return true;
            // The exact scene/hero/receipt ended. Never reuse this instance
            // if identical-looking ownership reconnects in a later visit.
            _ended = true;
            ClearRun();
            return false;
        }

        // The owner supplies evidence from a real observer. Occupancy only
        // chooses which existing exact tile receipt may advance the walk.
        internal bool Observe(string evidenceId, Cell cell, Evidence evidence, bool sourceVerified,
                              string knownObserver = null)
        {
            if (!Enabled() || !sourceVerified || string.IsNullOrWhiteSpace(evidenceId)
                || !IsPressureTile(cell)
                || (evidence != Evidence.MaterialTrail &&
                    ((evidence != Evidence.Seen && evidence != Evidence.Heard)
                     || string.IsNullOrWhiteSpace(knownObserver) || !_knownBodies.Contains(knownObserver)))
                || _seenIds.Count >= MaximumCueReceipts || !_seenIds.Add(evidenceId))
                return false;

            if (_warningCell.HasValue && _warningCell.Value.Equals(cell)) ClearWarning();
            _evidence[cell] = new Cue(evidenceId,_activeClock + FreshFor);
            return true;
        }

        internal void LoseContact(Cell cell)
        {
            if (_traversed.Contains(cell)) ClearRun();
            else _evidence.Remove(cell);
        }

        private bool TryFresh(Cell cell,double time,out Cue cue) =>
            _evidence.TryGetValue(cell,out cue) && cue.Expiry > time;

        private bool ExactCurrent(Point player,bool paused,out Cell occupied,out Cue cue)
        {
            occupied = default;
            cue = default;
            return Enabled() && !paused && _current.HasValue && TryCell(player,out occupied)
                && _current.Value.Equals(occupied) && TryFresh(occupied,_activeClock,out cue);
        }

        private bool WarningActive() => _warningCell.HasValue && TryFresh(_warningCell.Value,_activeClock,out var cue)
            && cue.Id == _warningId;

        private void ClearWarning()
        {
            _warningCell = null;
            _warningId = null;
            _lead = 0f;
        }

        private void ClearRun()
        {
            _current = null;
            _exposure = 0f;
            _traversed.Clear();
            _evidence.Clear();
            ClearWarning();
            // Do not clear the replay fence. Lost/expired cues cannot be
            // requeued on return using the same event ID.
        }

        internal bool Advance(Point player,float gameplaySeconds,bool paused)
        {
            if (!Enabled() || paused || !(gameplaySeconds > 0f) || float.IsInfinity(gameplaySeconds))
                return false;

            double before = _activeClock;
            _activeClock += gameplaySeconds;
            if (!TryCell(player,out var occupied) || !IsPressureTile(occupied)
                || !TryFresh(occupied,_activeClock,out _))
            {
                if (_current.HasValue) ClearRun();
                return false;
            }

            if (_current.HasValue)
            {
                var prior = _current.Value;
                bool same = occupied.Equals(prior);
                bool adjacent = occupied.X == prior.X && Math.Abs(occupied.Z-prior.Z) == 1;
                if ((!same && !adjacent) || !TryFresh(prior,before,out _))
                {
                    // A warp, detour, gap, or stale prior segment isn't
                    // continuous exposure. Require a new observation.
                    ClearRun();
                    return false;
                }
            }

            _current = occupied;
            _traversed.Add(occupied);
            if (WarningActive()) _lead = Math.Min(_leadTime,_lead + gameplaySeconds);
            else
            {
                ClearWarning();
                _exposure = Math.Min(_warningAt,_exposure + gameplaySeconds);
            }
            return true;
        }

        internal string WarningFor(Point player,bool paused) =>
            ExactCurrent(player,paused,out _,out var cue) && !WarningActive() && _exposure >= _warningAt
                ? cue.Id : null;

        internal bool ConfirmDelivered(Point player,bool paused,string evidenceId)
        {
            if (!ExactCurrent(player,paused,out var current,out var cue) || WarningActive()
                || _exposure < _warningAt || string.IsNullOrEmpty(evidenceId) || cue.Id != evidenceId)
                return false;
            _warningCell = current;
            _warningId = cue.Id;
            _lead = 0f;
            return true;
        }

        internal bool TryPlan(Point player, bool paused, Func<Point, Point, NavProof> getProof,
                              out IReadOnlyList<Placement> positions)
        {
            positions = null;
            if (!ExactCurrent(player,paused,out var occupied,out _) || !WarningActive()
                || _lead < _leadTime || getProof == null)
                return false;

            var found = new List<Point>(_manifest.Count);
            // Leave soldiers strictly camp-side of the authored fork.
            // Never choose the occupied tile, a hiding tile, or the crypt gate.
            for (int z = Layout.Entry.Z; z < Layout.Fork.Z && found.Count < _manifest.Count; z++)
            {
                var tile = new Cell(Layout.Entry.X,z);
                if (!TryRoute(tile,occupied,out var chain)) continue;
                foreach (float offset in new[] { -.44f, +.44f })
                {
                    var slot = Point.At(tile,offset);
                    if (slot.DistanceSquared(player) < MinimumRearGap * MinimumRearGap) continue;
                    var target = Point.At(occupied);
                    var proof = getProof(slot,target);
                    if (!AcceptProof(proof,slot,target,chain,out var snapped)
                        || snapped.DistanceSquared(player) < MinimumRearGap * MinimumRearGap) continue;
                    bool overlaps = false;
                    foreach (var existing in found)
                        if (existing.DistanceSquared(snapped) < .76f * .76f) { overlaps = true; break; }
                    if (overlaps) continue;
                    found.Add(snapped);
                    if (found.Count == _manifest.Count) break;
                }
            }
            if (found.Count != _manifest.Count || !ExactCurrent(player,paused,out _,out _) || !WarningActive())
                return false;
            var done = new List<Placement>(found.Count);
            for (int i = 0; i < found.Count; i++) done.Add(new Placement(_manifest[i].BodyId,found[i]));
            positions = done.AsReadOnly();
            return true;
        }

        // No point on B, the hiding pocket, fork, rejoin or gate can
        // carry the A-only exposure or acknowledge a warning.
        private bool IsPressureTile(Cell cell) => cell.X == Layout.Entry.X
            && cell.Z > Layout.Fork.Z && cell.Z < Layout.Join.Z
            && _floors.TryGetValue(cell,out var type) && type == Layout.Surface.Main;

        private bool TryCell(Point p, out Cell c)
        {
            c = default;
            if (!p.FinitePosition || Math.Abs(p.X) > 1000f || Math.Abs(p.Z) > 1000f
                || p.Y < -.25f || p.Y > 2.3f) return false;
            var x = p.X / Layout.TileSize;
            var z = p.Z / Layout.TileSize;
            c = new Cell((int)Math.Floor(x + .5f),(int)Math.Floor(z + .5f));
            return _floors.ContainsKey(c);
        }

        private bool TryRoute(Cell from, Cell last, out HashSet<Cell> chain)
        {
            chain = null;
            if (!PathTile(from) || !PathTile(last)) return false;
            // Walk only four-directionally adjacent authored floor. Searching
            // the projection never traverses walls, the pocket or the rejoin.
            var parent = new Dictionary<Cell,Cell> { [from] = from };
            var open = new Queue<Cell>();
            open.Enqueue(from);
            while (open.Count != 0)
            {
                var c = open.Dequeue();
                if (c.Equals(last))
                {
                    chain = new HashSet<Cell> { c };
                    while (!c.Equals(from)) { c = parent[c]; chain.Add(c); }
                    return true;
                }
                foreach (var d in Neighbors)
                {
                    var next = c.Offset(d.X,d.Z);
                    if (!PathTile(next) || parent.ContainsKey(next)) continue;
                    parent.Add(next,c);
                    open.Enqueue(next);
                }
            }
            return false;
        }

        private bool PathTile(Cell cell) => cell.X == Layout.Entry.X && cell.Z < Layout.Join.Z
            && _floors.TryGetValue(cell,out var type) && type == Layout.Surface.Main;

        private bool AcceptProof(NavProof proof, Point slot, Point target, HashSet<Cell> chain, out Point start)
        {
            start = default;
            if (proof == null || !proof.Complete || !proof.Hidden || proof.Samples == null
                || proof.Samples.Count < 2 || proof.Samples.Count > 1500)
                return false;
            start = proof.Samples[0];
            if (start.DistanceSquared(slot) > MaximumSnap*MaximumSnap
                || proof.Samples[proof.Samples.Count-1].DistanceSquared(target) > MaximumSnap*MaximumSnap)
                return false;
            Point previous = start;
            foreach (var p in proof.Samples)
            {
                if (!TryCell(p,out var c) || !chain.Contains(c) ||
                    p.DistanceSquared(previous) > MaximumNavGap * MaximumNavGap)
                    return false;
                previous = p;
            }
            return true;
        }
    }
}
