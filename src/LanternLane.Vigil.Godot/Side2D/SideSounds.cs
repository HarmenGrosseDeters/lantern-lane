using Godot;

namespace LanternLane.Vigil.Godot.Side2D;

/// <summary>The recordings of the fight rooms, played from a few voices.</summary>
public sealed partial class SideSounds : Node
{
    private readonly Dictionary<string, AudioStream[]> takes = new();
    private readonly AudioStreamPlayer[] voices = new AudioStreamPlayer[14];
    private readonly Random dice = new();
    private int next;

    /// <summary>Where the recordings are heard; a room with an echo has a bus of its own.</summary>
    public string Bus { get; init; } = "Master";

    public override void _Ready()
    {
        foreach (var (name, count) in new[] { ("steel", 6), ("clank", 5), ("cloth", 4), ("swish", 5), ("thump", 4), ("step", 4), ("glass", 3), ("bell", 1), ("rock", 4), ("plate", 4), ("latch", 2), ("door", 2) })
            takes[name] = Enumerable.Range(1, count).Select(i => GD.Load<AudioStream>($"res://Room3D/Sounds/{name}_{i}.wav")).ToArray();
        for (int i = 0; i < voices.Length; i++) AddChild(voices[i] = new AudioStreamPlayer { Bus = Bus });
    }

    public void Play(string name, float db = -6, float pitch = 1)
    {
        var v = voices[next = (next + 1) % voices.Length];
        var t = takes[name];
        v.Stream = t[dice.Next(t.Length)];
        v.VolumeDb = db;
        v.PitchScale = pitch * (0.94f + 0.12f * (float)dice.NextDouble());
        v.Play();
    }
}
