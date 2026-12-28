using Godot;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// Light that goes on from what it hits (docs/vigil/bounced-light-trial.md). Three small pictures say what shines where, and how much each place is in the way;
/// the graphics card then finds with Radiance Cascades how much light reaches every place from all sides, and from which side most of it comes.
/// Written from the idea in Sannikov's paper and arXiv 2505.02041; the mist whose thickness stands for depth is our own.
/// Without a RenderingDevice (simple graphics, no window) it stays off.
/// </summary>
public sealed partial class BouncedLight : Node
{
    // the picture and a good piece around it, so that a furnace just outside still glows into it; one point is four pixels of 1280 x 720
    private const int Wide = 416, High = 224, PointSize = 4, Mips = 4, Cascades = 4;
    /// <summary>Which part of the picture's plane is worked on, in pixels of 1280 x 720.</summary>
    public static readonly Rect2 Field = new(-192, -88, Wide * PointSize, High * PointSize);
    /// <summary>What is drawn in the picture, and what is also seen by the light.</summary>
    public const uint Usual = 1, Shines = 2;

    private SubViewport room = null!, bodies = null!, glow = null!;
    private Glow dots = null!;
    private readonly Texture2Drd light = new(), way = new();
    private RenderingDevice? card;
    private bool on, asked, measured;
    private float perMetre = 40;

    // only touched on the render thread
    private readonly List<Rid> mine = new();
    private Rid gather, halve, cascade, gatherPipe, halvePipe, cascadePipe, sampler, medium, lightMap, wayMap;
    private readonly Rid[] slices = new Rid[Mips], cones = new Rid[Cascades];
    private Rid gatherSet;
    private readonly Rid[] halveSets = new Rid[Mips], cascadeSets = new Rid[Cascades];
    private Rid[] seen = [];
    private bool ready, failed;
    private double computed;

    public Texture2D Light => light;
    public Texture2D Way => way;
    /// <summary>False when this computer or this way of drawing cannot do it.</summary>
    public bool Possible => card is not null && !failed;
    public bool On => on && Possible;

    private sealed partial class Glow : Node2D
    {
        public readonly List<(Vector2 At, float Size, Color Colour)> Dots = new();
        private Texture2D soft = null!;
        public override void _Ready()
        {
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            soft = new GradientTexture2D
            {
                Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
                Gradient = new Gradient { Offsets = [0, 1], Colors = [Colors.White, new Color(1, 1, 1, 0)] }
            };
        }
        public override void _Draw()
        {
            foreach (var (at, size, colour) in Dots) DrawTextureRect(soft, new Rect2(at - Vector2.One * size, Vector2.One * size * 2), false, colour);
        }
    }

    /// <param name="source">The layers of the room once more, as the light sees them.</param>
    public BouncedLight(Node2D source)
    {
        room = View();
        room.AddChild(source);
        bodies = View();
        glow = View();
        glow.TransparentBg = false;
        glow.AddChild(new ColorRect { Position = Field.Position, Size = Field.Size, Color = Colors.Black });
        glow.AddChild(dots = new Glow());
    }

    public BouncedLight() : this(new Node2D()) { }

    private static SubViewport View() => new()
    {
        Size = new Vector2I(Wide, High), Disable3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, RenderTargetClearMode = SubViewport.ClearMode.Always
    };

    public override void _Ready()
    {
        // the bodies are the ones of the fight itself, seen once more by a small picture that leaves out everything else
        bodies.World2D = GetViewport().World2D;
        bodies.CanvasCullMask = Shines;
        foreach (var v in new[] { room, bodies, glow })
        {
            AddChild(v);
            v.CanvasTransform = new Transform2D(0, Vector2.One / PointSize, 0, -Field.Position / PointSize);
        }
        card = DisplayServer.GetName() == "headless" ? null : RenderingServer.GetRenderingDevice();
        if (card is null) return;
        RenderingServer.CallOnRenderThread(Callable.From(Prepare));
    }

    public override void _ExitTree()
    {
        if (card is null) return;
        (light.TextureRdRid, way.TextureRdRid) = (default, default);
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            ready = false;
            // what is built on something goes before it
            for (int i = mine.Count - 1; i >= 0; i--) card.FreeRid(mine[i]);
            mine.Clear();
        }));
    }

    /// <summary>The results can be read as soon as their pictures are there.</summary>
    private void Take()
    {
        if (asked || !ready) return;
        (light.TextureRdRid, way.TextureRdRid) = (lightMap, wayMap);
        asked = true;
    }

    public void Turn(bool yes)
    {
        on = yes;
        if (On) Take();
        foreach (var v in new[] { room, bodies, glow }) v.RenderTargetUpdateMode = On ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
    }

    /// <summary>For the reading of the time: the small pictures and the computing, in thousandths of a second on the graphics card.</summary>
    public double Cost => !On ? 0 : computed + new[] { room, bodies, glow }.Sum(v => RenderingServer.ViewportGetMeasuredRenderTimeGpu(v.GetViewportRid()));

    public void Measure(bool yes)
    {
        measured = yes;
        foreach (var v in new[] { room, bodies, glow }) RenderingServer.ViewportSetMeasureRenderTime(v.GetViewportRid(), yes);
    }

    /// <summary>What shines by itself in this picture, in pixels of 1280 x 720.</summary>
    public void Shine(IEnumerable<(Vector2 At, float Size, Color Colour)> what)
    {
        dots.Dots.Clear();
        dots.Dots.AddRange(what);
        dots.QueueRedraw();
    }

    /// <param name="metre">Pixels of the picture for one metre.</param>
    public void Pass(float metre)
    {
        if (!On) return;
        perMetre = metre / PointSize;
        Take();
        Rid[] from = [room.GetTexture().GetRid(), bodies.GetTexture().GetRid(), glow.GetTexture().GetRid()];
        RenderingServer.CallOnRenderThread(Callable.From(() => Compute(from)));
    }

    // ------------------------------------------------------------------ on the render thread

    private void Prepare()
    {
        var c = card!;
        Rid Program(string body, out Rid shader)
        {
            var spirv = c.ShaderCompileSpirVFromSource(new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = body });
            if (spirv.CompileErrorCompute != "") { GD.PushError(spirv.CompileErrorCompute); failed = true; shader = default; return default; }
            mine.Add(shader = c.ShaderCreateFromSpirV(spirv));
            var pipe = c.ComputePipelineCreate(shader);
            mine.Add(pipe);
            return pipe;
        }
        Rid Map(int wide, int high, int mips = 1)
        {
            var t = c.TextureCreate(new RDTextureFormat
            {
                Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat, Width = (uint)wide, Height = (uint)high, Mipmaps = (uint)mips,
                UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.CanCopyToBit
            }, new RDTextureView());
            c.TextureClear(t, new Color(0, 0, 0, 0), 0, (uint)mips, 0, 1);
            mine.Add(t);
            return t;
        }
        gatherPipe = Program(GatherCode, out gather);
        halvePipe = Program(HalveCode, out halve);
        cascadePipe = Program(CascadeCode, out cascade);
        if (failed) return;
        mine.Add(sampler = c.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear, MipFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge
        }));
        medium = Map(Wide, High, Mips);
        for (int i = 0; i < Mips; i++) mine.Add(slices[i] = c.TextureCreateSharedFromSlice(new RDTextureView(), medium, 0, (uint)i));
        for (int i = 1; i < Cascades; i++) cones[i] = Map(Wide, High);
        lightMap = Map(Wide / 2, High / 2);
        wayMap = Map(Wide / 2, High / 2);
        for (int i = 1; i < Mips; i++) mine.Add(halveSets[i] = c.UniformSetCreate([Read(0, slices[i - 1]), Write(1, slices[i])], halve, 0));
        for (int i = 0; i < Cascades; i++)
            // the last one has nothing further out, and the first one writes the result; what is not used still needs a place
            mine.Add(cascadeSets[i] = c.UniformSetCreate([Read(0, medium), Read(1, i + 1 < Cascades ? cones[i + 1] : slices[0]), Write(2, i > 0 ? cones[i] : lightMap), Write(3, wayMap)], cascade, 0));
        ready = true;
    }

    private RDUniform Read(int at, Rid what)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = at };
        u.AddId(sampler);
        u.AddId(what);
        return u;
    }

    private static RDUniform Write(int at, Rid what)
    {
        var u = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = at };
        u.AddId(what);
        return u;
    }

    private void Compute(Rid[] from)
    {
        if (!ready) return;
        var c = card!;
        var real = from.Select(r => RenderingServer.TextureGetRdTexture(r)).ToArray();
        if (real.Any(r => !r.IsValid)) return;
        if (!real.SequenceEqual(seen))
        {
            // the card frees a set by itself when one of its pictures goes
            if (gatherSet.IsValid && c.UniformSetIsValid(gatherSet)) c.FreeRid(gatherSet);
            gatherSet = c.UniformSetCreate([Read(0, real[0]), Read(1, real[1]), Read(2, real[2]), Write(3, slices[0])], gather, 0);
            seen = real;
        }
        if (measured)
        {
            ulong begin = 0, end = 0;
            for (uint i = 0; i < c.GetCapturedTimestampsCount(); i++)
            {
                string name = c.GetCapturedTimestampName(i);
                if (name == "bounce begins") begin = c.GetCapturedTimestampGpuTime(i);
                if (name == "bounce ends") end = c.GetCapturedTimestampGpuTime(i);
            }
            if (end > begin) computed = (end - begin) / 1e6;
            c.CaptureTimestamp("bounce begins");
        }
        Run(gatherPipe, gatherSet, 0, Wide, High);
        for (int i = 1; i < Mips; i++) Run(halvePipe, halveSets[i], i, Wide >> i, High >> i);
        // from far to near: every ring of rays asks the next one for what comes from further out
        for (int i = Cascades - 1; i >= 0; i--) Run(cascadePipe, cascadeSets[i], i, i > 0 ? Wide : Wide / 2, i > 0 ? High : High / 2);
        if (measured) c.CaptureTimestamp("bounce ends");

        void Run(Rid pipe, Rid set, int n, int wide, int high)
        {
            long list = c.ComputeListBegin();
            c.ComputeListBindComputePipeline(list, pipe);
            c.ComputeListBindUniformSet(list, set, 0);
            byte[] say = new byte[16];
            BitConverter.TryWriteBytes(say.AsSpan(0), n);
            BitConverter.TryWriteBytes(say.AsSpan(4), n == Cascades - 1 ? 1 : 0);
            BitConverter.TryWriteBytes(say.AsSpan(8), perMetre);
            c.ComputeListSetPushConstant(list, say, 16);
            c.ComputeListDispatch(list, (uint)(wide + 7) / 8, (uint)(high + 7) / 8, 1);
            c.ComputeListEnd();
        }
    }

    // ------------------------------------------------------------------ what the graphics card runs

    private const string Head = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;
        layout(push_constant, std430) uniform Say { int n; int last; float per_metre; float spare; } say;

        """;

    // The mist: how much light every point gives to a ray that crosses it, and how much it takes away
    private const string GatherCode = Head + """
        layout(set = 0, binding = 0) uniform sampler2D room;
        layout(set = 0, binding = 1) uniform sampler2D bodies;
        layout(set = 0, binding = 2) uniform sampler2D glow;
        layout(rgba16f, set = 0, binding = 3) uniform restrict writeonly image2D medium;
        const float THICKEST = 8.0, BODY = 4.0, GLOW = 60.0;
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy);
            vec4 r = texelFetch(room, p, 0), b = texelFetch(bodies, p, 0);
            vec3 shines = texelFetch(glow, p, 0).rgb;
            vec3 behind = pow(r.rgb, vec3(2.2)), body = pow(clamp(b.rgb / max(b.a, 0.01), 0.0, 1.0), vec3(2.2));
            float thick = r.a * THICKEST;
            vec3 gives = mix(behind * thick, body * BODY, b.a) + shines * shines * GLOW;
            imageStore(medium, p, vec4(gives, mix(thick, BODY, b.a)) / say.per_metre);
        }
        """;

    private const string HalveCode = Head + """
        layout(set = 0, binding = 0) uniform sampler2D fine;
        layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D coarse;
        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy), size = imageSize(coarse);
            if (any(greaterThanEqual(p, size))) return;
            imageStore(coarse, p, textureLod(fine, (vec2(p) + 0.5) / vec2(size), 0.0));
        }
        """;

    // Ring n: probes 2 << n points apart, 16 * 4^n rays each, which run from 4 (4^n - 1) / 3 on for 4 * 4^n points. Four neighbouring rays are kept as one.
    // All probes of one direction lie together, so the card's own filter mixes the four probes around a place.
    private const string CascadeCode = Head + """
        layout(set = 0, binding = 0) uniform sampler2D medium;
        layout(set = 0, binding = 1) uniform sampler2D further;
        layout(rgba16f, set = 0, binding = 2) uniform restrict writeonly image2D result;
        layout(rgba16f, set = 0, binding = 3) uniform restrict writeonly image2D side;
        const float TURN = 6.28318530718;

        vec4 walk(vec2 from, vec2 way, float start, float far, int steps, vec2 size) {
            float each = far / float(steps), open = 1.0;
            vec3 light = vec3(0.0);
            for (int i = 0; i < steps; i++) {
                vec2 at = (from + way * (start + (float(i) + 0.5) * each)) / size;
                if (any(lessThan(at, vec2(0.0))) || any(greaterThan(at, vec2(1.0)))) { open = 0.0; break; }
                vec4 m = textureLod(medium, at, float(say.n));
                float through = exp(-m.a * each);
                light += open * m.rgb * (m.a > 1e-5 ? (1.0 - through) / m.a : each);
                open *= through;
                if (open < 0.004) break;
            }
            return vec4(light, open);
        }

        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy), size = textureSize(medium, 0);
            int apart = 2 << say.n, rays = 16 << (2 * say.n), across = 2 << say.n;
            ivec2 probes = size / apart;
            ivec2 tile = p / probes, probe = p % probes;
            if (any(greaterThanEqual(p, say.n > 0 ? size : probes))) return;
            vec2 from = (vec2(probe) + 0.5) * float(apart);
            float four = float(1 << (2 * say.n)), start = 4.0 * (four - 1.0) / 3.0;
            int first = say.n > 0 ? (tile.y * across + tile.x) * 4 : 0, count = say.n > 0 ? 4 : 16;
            vec2 less = vec2(probes / 2), there = clamp(from / float(apart * 2), vec2(0.5), less - 0.5);
            vec3 all = vec3(0.0);
            vec2 most = vec2(0.0);
            float sum = 0.0;
            for (int i = 0; i < count; i++) {
                int ray = first + i;
                float angle = (float(ray) + 0.5) / float(rays) * TURN;
                vec2 way = vec2(cos(angle), sin(angle));
                vec4 l = walk(from, way, start, 4.0 * four, 4 << say.n, vec2(size));
                if (say.last == 0 && l.a > 0.0) {
                    vec2 other = vec2(ray % (across * 2), ray / (across * 2));
                    l.rgb += l.a * textureLod(further, (other * less + there) / vec2(size), 0.0).rgb;
                }
                all += l.rgb;
                float much = dot(l.rgb, vec3(0.3, 0.6, 0.1));
                most += way * much;
                sum += much;
            }
            imageStore(result, p, vec4(all / float(count), 1.0));
            if (say.n == 0) imageStore(side, p, vec4(most / max(sum, 1e-6), 0.0, 1.0));
        }
        """;
}
