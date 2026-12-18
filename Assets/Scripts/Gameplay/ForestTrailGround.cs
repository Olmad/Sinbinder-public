using UnityEngine;
using Cell = Sinbinder.Utilets.PrologueForestGreyboxLayout.Cell;
using Grid = Sinbinder.Utilets.PrologueForestGreyboxLayout;

namespace Sinbinder.Gameplay
{
    // Authored on the five actual A floor colliders, never on B or on a rail.
    // The shoe-shaped gravel scuff starts hidden. No collider is added to it.
    public sealed class ForestTrailGround : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private int _x, _z;
        [SerializeField] private Renderer _scuff;
        internal Cell Tile => new Cell(_x,_z);
#if UNITY_EDITOR
        public void Author(Cell tile, Renderer mark)
        {
            _x=tile.X; _z=tile.Z; _scuff=mark;
            if (mark != null) mark.enabled=false;
        }
#endif
        internal bool MarkPresent => isActiveAndEnabled && _scuff != null && _scuff.enabled
            && _scuff.sharedMaterial != null && _scuff.gameObject.activeInHierarchy
            && _scuff.gameObject.scene == gameObject.scene;

        internal bool At(Vector3 feet)
        {
            var c = transform.position;
            return _x==Grid.Entry.X && _z>Grid.Fork.Z && _z<Grid.Join.Z
                && Mathf.Abs(c.x-_x*Grid.TileSize)<.01f && Mathf.Abs(c.z-_z*Grid.TileSize)<.01f
                && Mathf.Abs(feet.x-c.x)<=1f && Mathf.Abs(feet.z-c.z)<=1f
                && feet.y>=-.10f && feet.y<1.43f;
        }

        internal bool Stamp(Vector3 contact)
        {
            if (!isActiveAndEnabled || _scuff==null || _scuff.sharedMaterial==null
                || _scuff.gameObject.scene!=gameObject.scene || !_scuff.gameObject.activeInHierarchy
                || !At(contact) || Mathf.Abs(contact.y)>.08f) return false;
            // A small inset keeps the actual ground mark out of the gap between two tiles.
            var center=transform.position;
            _scuff.transform.position=new Vector3(
                Mathf.Clamp(contact.x,center.x-.79f,center.x+.79f),contact.y+.006f,
                Mathf.Clamp(contact.z,center.z-.79f,center.z+.79f));
            _scuff.enabled=true;
            return MarkPresent;
        }
#endif
    }
}
