using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The furniture files of the game: whole, within their triangle budget, and each named in the credits (CC BY asks for it).</summary>
public class FurnishingsTests
{
    private static string Folder()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at != null && !File.Exists(Path.Combine(at.FullName, "LanternLane.sln"))) at = at.Parent;
        return Path.Combine(at!.FullName, "src", "LanternLane.Vigil.Godot", "Furnishings");
    }

    [Fact]
    public void EveryPieceReadsToItsEndAndStaysSmall()
    {
        var files = Directory.GetFiles(Folder(), "*.furn");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var reader = new BinaryReader(File.OpenRead(file));
            Assert.Equal("FURN1", new string(reader.ReadChars(5)));
            int parts = reader.ReadInt32(), triangles = 0;
            for (int i = 0; i < parts; i++)
            {
                Assert.NotEmpty(reader.ReadString());
                int count = reader.ReadInt32();
                triangles += count;
                for (int c = 0; c < count * 3; c++)
                {
                    for (int k = 0; k < 3; k++) Assert.True(float.IsFinite(reader.ReadSingle()), file);
                    float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                    // a normal of no length turns into NaN in the shader, and Forward+ spreads that into a white spot
                    Assert.InRange(x * x + y * y + z * z, 0.99f, 1.01f);
                    Assert.Equal(3, reader.ReadBytes(3).Length);
                }
            }
            Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);
            Assert.InRange(triangles, 1, 6000);
        }
    }

    [Fact]
    public void EveryPieceIsInTheCredits()
    {
        var credits = File.ReadAllText(Path.Combine(Folder(), "CREDITS.md"));
        foreach (var file in Directory.GetFiles(Folder(), "*.furn"))
            Assert.Contains($"| `{Path.GetFileName(file)}` |", credits);
    }
}
