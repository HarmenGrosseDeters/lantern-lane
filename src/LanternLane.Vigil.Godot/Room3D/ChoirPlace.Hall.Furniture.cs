using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hall's furniture from outside models (credits in Furnishings/CREDITS.md). All of it stands behind the outline of the fighting
/// floor or within 0.3 m of it, and leaves the doors, the stair's runner and the window light on the floor free.
/// </summary>
public sealed partial class ChoirPlace
{
    private void HallFurniture()
    {
        var batch = new Furnishing.Batch();
        // a piece standing at a point of the room; squeezed where it has to be shallower than the model
        void Put(string name, double x, double y, double z, double turn = 0, double size = 1, double deep = 1, bool shadow = false) =>
            batch.Add(name, new Transform3D(Basis.FromEuler(new Vector3(0, (float)turn, 0)) * Basis.FromScale(new Vector3((float)size, (float)size, (float)(size * deep))),
                MeshBin.ToGodot(new Vector3d(x, y, z))), shadow);

        // under the flight: the clock beside the iron door, as in the concept
        Put("clock", 9.6, FlightFace - 0.23, 0, shadow: true);
        // on the landing, against the back wall: the cabinet with its bust and candles. Further east the doors and piers hide it.
        const double cabinet = 0.86, at = 2.45, back = BackWall - 0.3;
        Put("cabinet", at, back, Landing, size: cabinet, deep: 0.68, shadow: true);
        Put("bust", at - 0.3, back + 0.02, Landing + 1.90 * cabinet, size: 0.8);
        Put("candelabrum", at + 0.35, back + 0.02, Landing + 1.90 * cabinet);
        // a watcher on the landing and one on the capital of the pier by the front door, looking into the hall
        Put("thinker", 1.2, 14.5, Landing, turn: -0.35);
        Put("gargoyle", 0.36, 4.75, 2.94, turn: Math.PI / 2, size: 0.65, shadow: true);
        // the chandelier hangs dark above the second flight: amber belongs to the lantern
        const double lamp = 5.7, over = 13.7;
        Put("chandelier", 7.8, over, lamp);
        // the hall's own meshes are built by now, so the chain needs one of its own
        var chain = new MeshBin();
        Hunter3D.Ring(chain, new(7.8, over, lamp - 0.02), new(7.8, over, HallHigh), 0.018, 0.018, DarkIron, 6);
        this.Put(chain, Surfaces.Of("iron"));
        Triangles += batch.Commit(this);
    }
}
