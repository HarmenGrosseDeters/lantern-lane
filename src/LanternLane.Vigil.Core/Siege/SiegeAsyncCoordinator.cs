using g3;

namespace LanternLane.Vigil.Core.Siege;

public sealed record CutSpec(
    Vector3d Target,
    double Radius,
    int Seed,
    bool IsPlayerShot,
    bool IsSweptTunnel = false,
    Vector3d SweepStart = default,
    Vector3d SweepEnd = default,
    double HalfWidth = 2.4,
    double HalfHeight = 2.6);

public sealed record InFlightCut(CutSpec Spec, int Generation, Task<WallImpactResult> Task);

/// <summary>
/// Single-flight background runner that keeps only the newest queued input when multiple requests
/// arrive while a calculation is already running, and discards completions from prior generations.
/// </summary>
public sealed class LatestAsyncRunner<TInput, TResult>
{
    private readonly Func<TInput, TResult> compute;
    private int generation;
    private (int Gen, Task<TResult> Task)? running;
    private (int Gen, TInput Input)? queued;

    public LatestAsyncRunner(Func<TInput, TResult> compute)
    {
        this.compute = compute;
    }

    public bool IsBusy => running is { Task.IsCompleted: false } || queued != null;

    public void Request(TInput input)
    {
        int gen = generation;
        if (running == null)
        {
            Start(gen, input);
        }
        else
        {
            queued = (gen, input);
        }
    }

    public bool TryTakeCompleted(out TResult result)
    {
        result = default!;
        if (running is not { } current || !current.Task.IsCompleted)
            return false;

        running = null;
        int doneGen = current.Gen;

        if (queued is { } next)
        {
            queued = null;
            if (next.Gen == generation)
                Start(next.Gen, next.Input);
        }

        if (doneGen != generation)
            return false;

        result = current.Task.GetAwaiter().GetResult();
        return true;
    }

    public void CancelAll()
    {
        generation++;
        queued = null;
        // Intentionally do not block on the running task; its result will be dropped on completion.
    }

    public void WaitForIdle(Action<TResult> onCompleted)
    {
        while (running is { } current)
        {
            try
            {
                current.Task.Wait();
            }
            catch
            {
                // Handled inside TryTakeCompleted (ignored for canceled generations, rethrown for current).
            }
            if (TryTakeCompleted(out var res))
                onCompleted(res);
        }
    }

    private void Start(int gen, TInput input)
    {
        running = (gen, Task.Run(() => compute(input)));
    }
}

/// <summary>
/// Coordinates precomputed in-flight projectile wall cuts, landing commits/retries, immediate
/// non-projectile cuts (ram hits, wall hacks), and generation-guarded resets so no stale result
/// from an old valley can ever commit into a new one.
/// </summary>
public sealed class SiegeAsyncCoordinator
{
    private int generation;
    private readonly Queue<CutSpec> pendingRetries = new();
    private readonly List<InFlightCut> landingCuts = new();
    private InFlightCut? activeRetry;

    public int Generation => generation;

    public bool HasPendingRetryOrLandingCuts =>
        pendingRetries.Count > 0
        || landingCuts.Count > 0
        || activeRetry != null;

    public InFlightCut BeginShotCut(SiegeWall wall, SiegeTerrain terrain, Vector3d target, double radius, int seed, bool isPlayerShot)
    {
        var spec = new CutSpec(target, radius, seed, isPlayerShot);
        var heights = terrain.SnapshotHeights();
        int gen = generation;
        var task = Task.Run(() => wall.ComputeImpact(spec.Target, spec.Radius, spec.Seed, heights, spec.IsPlayerShot));
        return new InFlightCut(spec, gen, task);
    }

    public WallImpactResult? CompleteOrQueueLandingCut(InFlightCut cut, SiegeWall wall)
    {
        if (cut.Generation != generation)
            return null;

        if (cut.Task.IsCompleted)
        {
            if (cut.Task.IsFaulted)
            {
                pendingRetries.Enqueue(cut.Spec);
                return null;
            }
            var res = cut.Task.GetAwaiter().GetResult();
            if (wall.TryCommitImpact(res))
                return res;
            pendingRetries.Enqueue(cut.Spec);
            return null;
        }

        // Still running when the boulder landed: keep waiting on it without discarding the work.
        landingCuts.Add(cut);
        return null;
    }

    public void EnqueueImmediateCut(Vector3d target, double radius, int seed, bool isPlayerShot)
    {
        pendingRetries.Enqueue(new CutSpec(target, radius, seed, isPlayerShot));
    }

    public void EnqueueImmediateSweptCut(Vector3d start, Vector3d end, double halfWidth, double halfHeight, int seed, bool isPlayerShot)
    {
        var mid = 0.5 * (start + end);
        pendingRetries.Enqueue(new CutSpec(mid, Math.Max(halfWidth, halfHeight), seed, isPlayerShot, IsSweptTunnel: true, SweepStart: start, SweepEnd: end, HalfWidth: halfWidth, HalfHeight: halfHeight));
    }

    public List<WallImpactResult> PumpCuts(SiegeWall wall, SiegeTerrain terrain)
    {
        var committed = new List<WallImpactResult>();

        for (int i = landingCuts.Count - 1; i >= 0; i--)
        {
            var lc = landingCuts[i];
            if (lc.Generation != generation)
            {
                landingCuts.RemoveAt(i);
                continue;
            }
            if (!lc.Task.IsCompleted)
                continue;

            landingCuts.RemoveAt(i);
            if (lc.Task.IsFaulted)
            {
                pendingRetries.Enqueue(lc.Spec);
                continue;
            }
            var res = lc.Task.GetAwaiter().GetResult();
            if (wall.TryCommitImpact(res))
                committed.Add(res);
            else
                pendingRetries.Enqueue(lc.Spec);
        }

        if (activeRetry != null)
        {
            if (activeRetry.Generation != generation)
            {
                activeRetry = null;
            }
            else if (activeRetry.Task.IsCompleted)
            {
                var finished = activeRetry;
                activeRetry = null;
                if (!finished.Task.IsFaulted)
                {
                    var res = finished.Task.GetAwaiter().GetResult();
                    if (wall.TryCommitImpact(res))
                        committed.Add(res);
                    else
                        pendingRetries.Enqueue(finished.Spec);
                }
            }
        }

        if (activeRetry == null && pendingRetries.Count > 0)
        {
            var next = pendingRetries.Dequeue();
            var heights = terrain.SnapshotHeights();
            int gen = generation;
            var task = Task.Run(() => next.IsSweptTunnel
                ? wall.ComputeSweptImpact(next.SweepStart, next.SweepEnd, next.HalfWidth, next.HalfHeight, next.Seed, heights, next.IsPlayerShot)
                : wall.ComputeImpact(next.Target, next.Radius, next.Seed, heights, next.IsPlayerShot));
            activeRetry = new InFlightCut(next, gen, task);
        }

        return committed;
    }

    public void Reset()
    {
        generation++;
        pendingRetries.Clear();
        landingCuts.Clear();
        activeRetry = null;
    }
}
