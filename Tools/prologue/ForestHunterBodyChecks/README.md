# A74: isolated forest Hunter body data (no spawn)

Base: A73 tree `5ef311acdf8498f379e46b47dfd7acd090cdbfcd`.

Capture stays behind A73's current second wave + genuine departure gate. Only its
living Order enemies can contribute. The detached snapshot preserves body, soul
and person IDs; current/max HP; soul name/spectra/level, biography seed, trade,
kin and earned title; current title/commander/legend state; and actual equipped
slots, item IDs and item values. This is not a copy of transient AI goals,
mid-fight animation state, global live AOS ledger, or navigation. No call reads
or mutates the friendly roster to prepare pursuers.

`TryPrepare` can take the existing `SquadRoster.TryReadForestHunters` receipt
from the actual settled forest. No runtime caller is added. A read-only
identity availability check must cover all body/soul/person domains for the
destination scene. A conflicting or corrupt batch fails closed with no partial
output. A missing receipt and a confirmed empty receipt are different.
Calling prepare twice yields detached copies of the same data, not permission to
create twice. A future spawn adapter owns scene identity, one-shot reservation,
valid spawn positions, existing role rig/appearance, `RestoreBoundBody` (not a
new binding), and mapping exact HP against an unchanged max. It must bail rather
than silently replace invalid data or heal a wounded Hunter.

Checks reference production SoulData, MemorySeed, InventoryItem, route/receipt
and body-data helper; Warrior and Damageable scene inputs are fixture objects.
They do not verify Unity actor assembly, navigation, first sighting or pursuit.

```sh
dotnet run --project Tools/prologue/ForestHunterBodyChecks
```


Development-only hunter visual adapter: `TryCreateVisuals` may publish the exact
group only after the existing scoped receipt/route/placement checks. Each living
figure keeps its body/soul/person identity, rig and rank clothes. When admitted,
the formation advances along the authored straight approach at 2.6 m/s maximum,
validating the floor of this scene and a continuous Walkable NavMesh ray for each
member before any member moves. The renderers can be seen after entering; they
do not deal damage, obstruct the alternate route, alter the roster or issue an
outcome. Leaving A ends this pass, a pause freezes it, and a scene/ownership
change deactivates and disposes the whole batch. These fixtures do not prove a
baked Unity scene, animation import or runtime fairness. Starting this behavior
still requires a real trail observer to call the scoped probe after warning.
