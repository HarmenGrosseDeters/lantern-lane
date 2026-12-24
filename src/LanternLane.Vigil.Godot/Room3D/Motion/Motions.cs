namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The recordings kept with the game, Motions/100style-neutral.bin: one stride of a walk and one of a run out of 100STYLE (Mason,
/// Starke and Komura, CC BY 4.0; see Motions/CREDITS.md). To make the file from the downloaded set:
/// <c>-- --bake-motion=&lt;folder with Neutral_FW.bvh and Neutral_FR.bvh&gt;</c>.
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
            using var stream = typeof(Motions).Assembly.GetManifestResourceStream("motion.neutral");
            return stored = stream == null ? null : Read(stream);
        }
    }

    public static (Recorded Walk, Recorded Run) Read(Stream stream)
    {
        using var r = new BinaryReader(stream);
        return (Recorded.Read(r), Recorded.Read(r));
    }

    /// <summary>The frames are those the set's Frame_Cuts.csv gives for the neutral walk and run.</summary>
    public static void Bake(string folder, string to)
    {
        Recorded Stride(string name, int first, int last)
        {
            using var text = File.OpenText(Path.Combine(folder, name));
            return Recorded.Stride(Bvh.Parse(text), range: (first, last));
        }
        using var w = new BinaryWriter(File.Create(to));
        Stride("Neutral_FW.bvh", 327, 7445).Write(w);
        Stride("Neutral_FR.bvh", 357, 4227).Write(w);
    }
}
