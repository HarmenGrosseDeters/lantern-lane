using Xunit;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Core.Tests;

public class HunterFigureTests
{
    [Fact]
    public void The_stored_figure_is_what_the_code_makes()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "figure.bin"));
        var stored = HunterBody.Read(file);
        var made = HunterBody.Build();

        Assert.Equal(made.Select(p => (p.Name, p.Picture, p.Tint, p.Colour.r, p.Colour.g, p.Colour.b)), stored.Select(p => (p.Name, p.Picture, p.Tint, p.Colour.r, p.Colour.g, p.Colour.b)));
        foreach (var (a, b) in made.Zip(stored))
        {
            Assert.True(a.Mesh.IsClosed(), a.Name);
            Assert.Equal(a.Mesh.Triangles(), b.Mesh.Triangles());
            Assert.Equal(a.Mesh.VertexCount, b.Mesh.VertexCount);
            foreach (var (u, v) in a.Mesh.Vertices().Zip(b.Mesh.Vertices())) Assert.True(u.Distance(v) < 1e-5, $"{a.Name}: a vertex moved by {u.Distance(v)} m");
            Assert.Equal(a.Bone.Length, b.Bone.Length);
            // bones with next to no pull may swap places
            for (int i = 0; i < a.Weight.Length; i++)
            {
                Assert.Equal(a.Weight[i], b.Weight[i], 3f);
                if (a.Weight[i] > 0.002f) Assert.Equal(a.Bone[i], b.Bone[i]);
            }
        }
    }
}
