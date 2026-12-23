// Turns the downloaded models into the game's furniture files: welded, cut down with geometry3Sharp, one part for each painted skin,
// the source's colours baked into the corners. See README.md.
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using g3;
using gs;

var here = args.Length > 2 ? args[2] : Path.Combine(AppContext.BaseDirectory, "../../..");
var (work, target) = (args[0], args[1]);
Directory.CreateDirectory(target);
var models = JsonSerializer.Deserialize<List<Model>>(File.ReadAllText(Path.Combine(here, "models.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
Console.WriteLine("| piece | source triangles | welded boundary edges | robust repair of the whole | kept triangles | farthest point from the source, mm | seconds |");
Console.WriteLine("| --- | --- | --- | --- | --- | --- | --- |");
foreach (var model in models)
{
    var clock = Stopwatch.StartNew();
    var folder = Path.Combine(work, model.Name);
    var parts = model.Source == "thingi10k" ? ReadStl(folder, model) : ReadGltf(folder, model);

    // the whole piece, welded: what MeshRobustRepair says about it
    var whole = new DMesh3();
    foreach (var p in parts.Values) MeshEditor.Append(whole, p.Mesh);
    new MergeCoincidentEdges(whole).Apply();
    int source = whole.TriangleCount, open = whole.BoundaryEdgeIndices().Count();
    var repair = new MeshRobustRepair(new DMesh3(whole));
    var repairClock = Stopwatch.StartNew();
    bool clean = repair.Apply();
    var repairText = $"{(clean ? "clean" : repair.ResultReason)}, {repair.ResultPath}, {repairClock.Elapsed.TotalSeconds:F1} s";
    // a closed scan takes the repaired mesh; furniture built of many open shells keeps its own, repair would fuse its parts
    if (model.Source == "thingi10k" && clean) parts.Values.First().Mesh = repair.Mesh;

    var bounds = AxisAlignedBox3d.Empty;
    foreach (var p in parts.Values) bounds.Contain(p.Mesh.CachedBounds);
    double scale = model.Height / bounds.Height;
    // on the floor in the middle, or hanging from the origin
    var origin = new Vector3d(bounds.Center.x, model.Hang ? bounds.Max.y : bounds.Min.y, bounds.Center.z);
    int total = parts.Values.Sum(p => p.Mesh.TriangleCount), kept = 0;
    double worst = 0;

    using var file = new BinaryWriter(File.Create(Path.Combine(target, model.Name + ".furn")));
    file.Write("FURN1"u8);
    file.Write(parts.Count);
    foreach (var (skin, part) in parts.OrderBy(p => p.Key, StringComparer.Ordinal))
    {
        var mesh = new DMesh3(part.Mesh, true);
        new MergeCoincidentEdges(mesh).Apply();
        int want = Math.Max(Math.Min(60, mesh.TriangleCount), (int)((long)model.Triangles * mesh.TriangleCount / total));
        if (mesh.TriangleCount > want)
        {
            var reducer = new Reducer(mesh);
            reducer.ReduceToTriangleCount(want);
        }
        kept += mesh.TriangleCount;
        var sourceTree = new DMeshAABBTree3(part.Original, true);
        foreach (int v in mesh.VertexIndices())
            worst = Math.Max(worst, Math.Sqrt(Math.Max(0, sourceTree.FindNearestTriangle(mesh.GetVertex(v)) is int t && t >= 0
                ? new DistPoint3Triangle3(mesh.GetVertex(v), Tri(part.Original, t)).GetSquared() : 0)) * scale);

        file.Write(skin);
        // a triangle without area has no normal; the shader would make NaN of it, which Forward+ spreads into a white spot
        var solid = mesh.TriangleIndices().Where(t => mesh.GetTriArea(t) * scale * scale > 1e-9).ToList();
        file.Write(solid.Count);
        foreach (int tid in solid)
        {
            var ids = mesh.GetTriangle(tid);
            var middle = mesh.GetTriCentroid(tid);
            var facet = mesh.GetTriNormal(tid);
            for (int k = 0; k < 3; k++)
            {
                var at = mesh.GetVertex(ids[k]);
                // smooth across edges below 40 degrees, hard across sharper ones
                var normal = Vector3d.Zero;
                foreach (int other in mesh.VtxTrianglesItr(ids[k]))
                {
                    var n = mesh.GetTriNormal(other);
                    if (n.Dot(facet) > 0.766) normal += n * mesh.GetTriArea(other);
                }
                normal = normal.LengthSquared > 0 ? normal.Normalized : facet;
                var colour = part.Colour(sourceTree, 0.75 * at + 0.25 * middle);
                if (model.Tint != null) for (int c = 0; c < 3; c++) colour[c] = (byte)Math.Clamp(colour[c] * model.Tint[c], 0, 255);
                var p = (at - origin) * scale;
                // nothing brighter than this in the source: a white dial would glow in the dark room
                if (model.Cap > 0) for (int c = 0; c < 3; c++) colour[c] = (byte)Math.Min(colour[c], model.Cap);
                file.Write((float)p.x); file.Write((float)p.y); file.Write((float)p.z);
                file.Write((float)normal.x); file.Write((float)normal.y); file.Write((float)normal.z);
                file.Write(colour[0]); file.Write(colour[1]); file.Write(colour[2]);
            }
        }
    }
    Console.WriteLine($"| {model.Name} | {source} | {open} | {repairText} | {kept} | {worst * 1000:F1} | {clock.Elapsed.TotalSeconds:F1} |");
}

static Triangle3d Tri(DMesh3 m, int t)
{
    Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
    m.GetTriVertices(t, ref a, ref b, ref c);
    return new Triangle3d(a, b, c);
}

static Dictionary<string, Part> ReadStl(string folder, Model model)
{
    var mesh = StandardMeshReader.ReadMesh(Path.Combine(folder, "model.stl")) ?? throw new InvalidDataException(model.Name);
    new MergeCoincidentEdges(mesh).Apply();
    // STL is z up, the files are y up
    foreach (int v in mesh.VertexIndices())
    {
        var p = mesh.GetVertex(v);
        mesh.SetVertex(v, new Vector3d(p.x, p.z, -p.y));
    }
    var part = new Part();
    part.Mesh = mesh;
    part.Original = new DMesh3(mesh);
    return new() { [model.Skins[""]] = part };
}

static Dictionary<string, Part> ReadGltf(string folder, Model model)
{
    var path = Path.Combine(folder, File.Exists(Path.Combine(folder, "model.glb")) ? "model.glb" : "model.gltf");
    var builder = new DMesh3Builder();
    var reader = new GLTFReader
    {
        ResolveUri = uri =>
        {
            var full = Path.GetFullPath(Path.Combine(folder, uri));
            if (!full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar)) throw new InvalidDataException(uri);
            return File.ReadAllBytes(full);
        }
    };
    using (var stream = File.OpenRead(path))
    {
        var result = reader.Read(stream, ReadOptions.Defaults, builder);
        if (result.code != IOCode.Ok) throw new InvalidDataException($"{model.Name}: {result.message}");
    }
    var materials = JsonSerializer.Deserialize<List<List<Material>>>(File.ReadAllText(Path.Combine(folder, "materials.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    if (materials.Count != builder.Meshes.Count) throw new InvalidDataException($"{model.Name}: {materials.Count} meshes listed, {builder.Meshes.Count} read");
    var parts = new Dictionary<string, Part>();
    var pictures = new Dictionary<string, Picture>();
    for (int m = 0; m < builder.Meshes.Count; m++)
    {
        var mesh = builder.Meshes[m];
        foreach (int tid in mesh.TriangleIndices())
        {
            var material = materials[m][mesh.HasTriangleGroups && materials[m].Count > 1 ? mesh.GetTriangleGroup(tid) : 0];
            if (model.Only != null && !Regex.IsMatch(material.Name, model.Only)) continue;
            var skin = model.Skins.First(s => s.Key == "" || material.Name.Contains(s.Key, StringComparison.OrdinalIgnoreCase)).Value;
            if (skin == "drop") continue;
            if (!parts.TryGetValue(skin, out var part)) parts[skin] = part = new Part();
            var ids = mesh.GetTriangle(tid);
            Picture? picture = null;
            if (material.Picture != null && !pictures.TryGetValue(material.Picture, out picture))
                pictures[material.Picture] = picture = Picture.Load(Path.Combine(folder, material.Picture));
            var uv = mesh.HasVertexUVs ? new[] { mesh.GetVertexUV(ids[0]), mesh.GetVertexUV(ids[1]), mesh.GetVertexUV(ids[2]) } : new Vector2f[3];
            // candle wax in the same material as the metal: a pale facet takes the soft skin
            if (model.WaxAbove > 0 && picture != null)
            {
                var middle = (uv[0] + uv[1] + uv[2]) * (1f / 3);
                var c = picture.At(middle.x, middle.y);
                if (c[0] + c[1] + c[2] > 3 * model.WaxAbove)
                {
                    skin = "plaster";
                    if (!parts.TryGetValue(skin, out part)) parts[skin] = part = new Part();
                }
            }
            var corner = new int[3];
            for (int k = 0; k < 3; k++) corner[k] = part.Mesh.AppendVertex(mesh.GetVertex(ids[k]));
            if (part.Mesh.AppendTriangle(corner[0], corner[1], corner[2]) < 0) continue;
            var copy = part.Original.AppendTriangle(part.Original.AppendVertex(mesh.GetVertex(ids[0])), part.Original.AppendVertex(mesh.GetVertex(ids[1])), part.Original.AppendVertex(mesh.GetVertex(ids[2])));
            part.Skinned[copy] = (picture, material.Factor, uv);
        }
    }
    return parts;
}

sealed record Model(string Name, string Source, double Height, int Triangles, Dictionary<string, string> Skins, string? Only = null, bool Hang = false, double[]? Tint = null, int WaxAbove = 0, int Cap = 0);

sealed record Material([property: System.Text.Json.Serialization.JsonPropertyName("material")] string Name, double[] Factor, string? Picture);

/// <summary>All triangles of a piece that get one painted skin.</summary>
sealed class Part
{
    public DMesh3 Mesh = new();
    public DMesh3 Original = new();
    public readonly Dictionary<int, (Picture? Picture, double[] Factor, Vector2f[] UV)> Skinned = new();

    /// <summary>The source's colour (as stored, 0 to 255) at the point of the source nearest to <paramref name="at"/>; mid grey without one.</summary>
    public byte[] Colour(DMeshAABBTree3 tree, Vector3d at)
    {
        int t = tree.FindNearestTriangle(at);
        if (t < 0 || !Skinned.TryGetValue(t, out var s)) return [150, 150, 150];
        var factor = s.Factor.Select(f => Math.Pow(f, 1 / 2.2)).ToArray();
        if (s.Picture == null) return factor.Select(f => (byte)Math.Clamp(f * 255, 0, 255)).ToArray();
        Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
        Original.GetTriVertices(t, ref a, ref b, ref c);
        var distance = new DistPoint3Triangle3(at, new Triangle3d(a, b, c));
        distance.GetSquared();
        var w = distance.TriangleBaryCoords;
        var uv = s.UV[0] * (float)w.x + s.UV[1] * (float)w.y + s.UV[2] * (float)w.z;
        var colour = s.Picture.At(uv.x, uv.y);
        return [(byte)(colour[0] * factor[0]), (byte)(colour[1] * factor[1]), (byte)(colour[2] * factor[2])];
    }
}

/// <summary>A binary PPM picture, repeated outside 0 to 1.</summary>
sealed record Picture(int Width, int Height, byte[] Pixels)
{
    public static Picture Load(string path)
    {
        var data = File.ReadAllBytes(path);
        int at = 0;
        string Word()
        {
            while (char.IsWhiteSpace((char)data[at])) at++;
            int from = at;
            while (!char.IsWhiteSpace((char)data[at])) at++;
            return System.Text.Encoding.ASCII.GetString(data, from, at - from);
        }
        if (Word() != "P6") throw new InvalidDataException(path);
        int w = int.Parse(Word()), h = int.Parse(Word());
        Word();
        return new(w, h, data[(at + 1)..]);
    }

    public byte[] At(double u, double v)
    {
        int x = (int)((u - Math.Floor(u)) * (Width - 1)), y = (int)((v - Math.Floor(v)) * (Height - 1)), k = 3 * (y * Width + x);
        return [Pixels[k], Pixels[k + 1], Pixels[k + 2]];
    }
}
