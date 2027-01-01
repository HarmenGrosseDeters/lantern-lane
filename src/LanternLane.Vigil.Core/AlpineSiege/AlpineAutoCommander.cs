using g3;

namespace LanternLane.Vigil.Core.AlpineSiege;

/// <summary>
/// Castellan-aware autonomous commander used both for interactive [A] Auto-Watch mode
/// and deterministic SiegeMeasure --mode alpine diversity verification.
/// </summary>
public sealed class AlpineAutoCommander
{
    private readonly AlpineSimulation sim;
    private double evalTimer = 0.4;

    public AlpineAutoCommander(AlpineSimulation sim)
    {
        this.sim = sim;
    }

    public void DoBetweenWaveShopping(AlpineEventLog? ev = null)
    {
        var b = sim.Build;
        if (b.EquippedItems.Count >= AlpineBuildState.MaxSlots) return;

        // Prioritize items matching the Castellan's signature tag
        AlpineTag pref = b.Castellan.Id switch
        {
            AlpineCastellanId.AvalancheWarden => AlpineTag.Avalanche,
            AlpineCastellanId.GlacierEngineer => AlpineTag.Hydraulic,
            AlpineCastellanId.CliffAlchemist => AlpineTag.Pyro,
            AlpineCastellanId.ViaductMarshal => AlpineTag.Abyss,
            _ => AlpineTag.Bastion
        };

        for (int pass = 0; pass < 2; pass++)
        {
            int bestIdx = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < b.Offers.Count; i++)
            {
                var o = b.Offers[i];
                if (o.Purchased || o.Item.Cost > b.Currency) continue;
                int score = (o.Item.PrimaryTag == pref ? 50 : 0)
                    + (o.Item.SecondaryTag == pref ? 25 : 0)
                    + (o.Item.Relic.HasValue ? 15 : 0)
                    + o.Item.BonusBallistas * 18
                    + o.Item.BonusDefenders * 14
                    + o.Item.BonusMillstones * 20;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                var item = b.Offers[bestIdx].Item;
                if (b.Buy(bestIdx))
                    ev?.Toasts.Add($"Auto-Shop: bought {item.Name}");
            }
            else if (pass == 0 && b.Currency >= b.CurrentRerollCost + 24)
            {
                b.Reroll();
            }
            else break;
        }
    }

    public void StepWave(double dt, AlpineEventLog? ev = null)
    {
        evalTimer -= dt;
        if (evalTimer > 0.0) return;
        evalTimer = 0.55;

        if (sim.AliveEnemies == 0) return;
        bool cleanup = sim.EnemiesRemainingToSpawn == 0 && sim.AliveEnemies <= 5;

        // 1. Drop viaduct bridges when enemies crowd a span
        if (sim.Build.Castellan.AllowBridgeDrops)
        {
            for (int s = 0; s < 2; s++)
            {
                var br = sim.Fortress.Bridges[s];
                if (!br.IsWalkable || br.Cooldown > 0.0) continue;
                int onSpan = sim.Enemies.Count(e => e.Alive && br.ContainsXY(e.Pos.x, e.Pos.y, pad: 1.5));
                if (onSpan >= (cleanup ? 1 : 3) || (onSpan >= 1 && sim.Enemies.Any(e => e.Alive && br.ContainsXY(e.Pos.x, e.Pos.y) && e.Kind is AlpineEnemyKind.BatteringRam or AlpineEnemyKind.BossColossus)))
                    sim.DropBridge(s, ev);
            }
        }

        // 2. Release rockslides onto clustered climbers under chutes
        if (sim.Build.Castellan.AllowRockslides)
        {
            for (int i = 0; i < sim.Terrain.RockslideChutes.Length; i++)
            {
                if (sim.RockslideCooldowns[i] > 0.0) continue;
                var a = sim.Terrain.RockslideChutes[i];
                var zone = a.Position.xy + a.FlowDir * 24.0;
                int count = sim.Enemies.Count(e => e.Alive && e.Pos.xy.Distance(zone) < 34.0 && e.Pos.z < a.Position.z + 8.0);
                if (count >= (cleanup ? 1 : 2) || (sim.WaveElapsed > 18.0 && count >= 1))
                    sim.TriggerRockslide(i, ev);
            }
        }

        // 3. Launch rolling millstones down occupied switchbacks
        if (sim.Build.Castellan.AllowMillstones)
        {
            for (int i = 0; i < sim.Terrain.MillstoneChutes.Length; i++)
            {
                if (sim.MillstoneCooldowns[i] > 0.0) continue;
                var a = sim.Terrain.MillstoneChutes[i];
                var zone = a.Position.xy + a.FlowDir * 32.0;
                if (sim.Enemies.Any(e => e.Alive && e.Pos.xy.Distance(zone) < 42.0))
                    sim.LaunchMillstone(i, ev);
            }
        }

        // 4. Pour downhill boiling pitch onto hairpin approaches (always before sluices for Alchemist!)
        if (sim.Build.Castellan.AllowPitch)
        {
            for (int i = 0; i < sim.Terrain.PitchCauldrons.Length; i++)
            {
                if (sim.PitchCooldowns[i] > 0.0) continue;
                var a = sim.Terrain.PitchCauldrons[i];
                int count = sim.Enemies.Count(e => e.Alive && e.Pos.xy.Distance(a.Position.xy) < 48.0 && Math.Abs(e.Pos.z - a.Position.z) < 34.0);
                if (count >= (cleanup ? 1 : 2) || (sim.WaveElapsed > 10.0 && count >= 1))
                    sim.PourPitch(i, ev);
            }
        }

        // 5. Open high alpine glacial sluices on active flanks (Alchemist only opens when burning pitch is present!)
        if (sim.Build.Castellan.AllowSluices)
        {
            bool isAlch = sim.Build.Castellan.Id == AlpineCastellanId.CliffAlchemist;
            for (int s = 0; s < 2; s++)
            {
                if (!sim.Fluids.CanOpenSluice(s)) continue;
                double sx = s == 0 ? -1.0 : 1.0;
                if (isAlch)
                {
                    bool hasBurningPitch = sim.Fluids.SampleFireTimer(sx * 72.0, 10.0) > 0.5 || sim.Fluids.SampleFireTimer(sx * 72.0, -68.0) > 0.5;
                    if (!hasBurningPitch) continue;
                }
                int onFlank = sim.Enemies.Count(e => e.Alive && (e.Pos.x * sx > -10.0) && e.Pos.y > -165.0 && e.Pos.y < 140.0);
                if (onFlank >= (cleanup ? 1 : 3))
                    sim.OpenSluice(s, ev);
            }

            if (!sim.Fluids.MainDamBreached && (sim.WaveNumber >= 5 && sim.AliveEnemies >= 8 || sim.KeepHp < 45.0))
                sim.BlowMainDam(ev);
        }
    }
}
