namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The recordings kept with the game, Motions/100style.bin: one stride of a walk and one of a run out of 100STYLE (Mason,
/// Starke and Komura, CC BY 4.0; see Motions/CREDITS.md): the walk of the style "Proud", the run of "SwingShoulders". To make the file from the downloaded set:
/// <c>-- --bake-motion=&lt;folder with Proud_FW.bvh and SwingShoulders_FR.bvh&gt;</c>.
/// </summary>
public static class Motions
{
    private static (Recorded Walk, Recorded Run)? stored;
    private static bool looked;

    public static (Recorded Walk, Recorded Run)? Strides
    {
        get
        {
            if (looked) return stored;
            looked = true;
            using var stream = typeof(Motions).Assembly.GetManifestResourceStream("motion.100style");
            return stored = stream == null ? null : Read(stream);
        }
    }

    public static (Recorded Walk, Recorded Run) Read(Stream stream)
    {
        using var r = new BinaryReader(stream);
        return (Recorded.Read(r), Recorded.Read(r));
    }

    /// <summary>The frames are those the set's Frame_Cuts.csv gives for these walk and run.</summary>
    public static void Bake(string folder, string to)
    {
        Recorded Stride(string name, int first, int last)
        {
            using var text = File.OpenText(Path.Combine(folder, name));
            return Recorded.Stride(Bvh.Parse(text), range: (first, last));
        }
        using var w = new BinaryWriter(File.Create(to));
        Stride("Proud_FW.bvh", 497, 6181).Write(w);
        Stride("SwingShoulders_FR.bvh", 438, 4238).Write(w);
    }
}
