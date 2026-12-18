# Placement proof, not in-game pursuit

The same immutable grid now drives the existing scene builder and the detached
planner; its tiles, edges, positions, and materials are unchanged. The editor
grid source moved to Gameplay (same GUID and namespace) so both runtimes
compile the same geometry. The code makes no scene, never registers globally,
creates no actor or collision, and there is no automatic event/cue caller.

The dormant probe can open only with the real live Sinbinder in the owning,
settled developer forest; it reads the actual manifest and every later call
revalidates the exact scene, hero and receipt. Loss ends this probe instance even
if a superficially identical owner reappears. A later real observer must verify
each exact cue; a player position alone never invents a trail.

- On A only, feed the live position every active frame, including frames
  outside the eligible strip. The clock carries exposure between adjacent
  confirmed tiles of the same interior strip. A jump, an unproved tile, an
  off-strip move, or explicit loss of a contributing clue clears this run.
- Clues expire in active game time after the larger of six seconds or
  configured exposure + lead + one second. They cannot replay under the same
  receipt ID. The modal/menu pause freezes aging, exposure and lead and bars
  cue acknowledgment or placement. A different cue replacing the warning
  source invalidates its lead.
- The actual warning must be delivered on its current exact occupied cue
  tile. Only then may lead accumulate across further adjacent currently
  confirmed A tiles. Proof requests target the current exact tile, not the
  stale warning location. No Play/GUI/audio caller is installed.
- B, pocket, fork, rejoin and gate stay outside the eligible strip. A
  provisional trial setting is 3.25s exposure + 2.0s lead; mock timing is
  not live Unity balance.

A placement proposal is atomic for the original body IDs, never a spawn or a
reservation. It considers only rear-entry slots, requires six metres from the
player, distinct candidate feet, actual same-scene ground, a DFS/BFS-equivalent
four-neighbor authored corridor, a complete sampled NavMesh path inside that
corridor and a conservative out-of-frustum check on every active same-scene
camera. Missing visibility, void/foreign terrain, partial paths and save
callbacks fail closed. An early A tile may be too close to fit all six.
The existing technical overhead camera can veto every slot; the forest build
has no independently confirmed baked navigation. A failed proof does not
justify hidden actors. Later tests need real geometry, verified live evidence,
occlusion and exact one-shot actor reservation/clearance before spawning.

```sh
dotnet run --project Tools/prologue/ForestPursuitPlacementChecks
```

The harness compiles actual planner/probe/grid and models Unity camera, floor,
nav and scene ownership APIs. It does not claim a Unity runtime playthrough.
