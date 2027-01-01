using LanternLane.Vigil.Core.Siege;

namespace SiegeMeasure;

/// <summary>Balance settings tried from outside the game. All defaults leave the game as it is.</summary>
public sealed record Settings
{
    public string Name { get; init; } = "base";
    public SiegeMode Mode { get; init; } = SiegeMode.Citadel;
    public double Reload { get; init; }              // seconds between trebuchet shots (game: none)
    public double? StartStone { get; init; }         // game: 80
    public double Income { get; init; } = 1.0;       // factor on every stone gain
    public double? BlockCost { get; init; }          // game: 20
    public double EnemyHp { get; init; } = 1.0;
    public double EnemyCount { get; init; } = 1.0;   // share of non-boss enemies kept (<= 1)
    public double KeepDamage { get; init; } = 1.0;
    public double LandingSeconds { get; init; }      // >0: tower damage when it lands, at TowerReach (game: at the shot, 9.5 m)
    public double TowerReach { get; init; } = 9.5;
    public double TowerRadius { get; init; } = 15.0;
    public double NotchRadius { get; init; }        // >0: a shot at an own tower reaches under it (game: 4.6 m, from outside)
    public double SplashRadius { get; init; } = 1.0; // factor on the splash radius (game: 22 m and more)
    public double SplashDamage { get; init; } = 1.0; // factor on the splash damage (game: 260 and more)
    public double AimError { get; init; }             // the players: standard deviation of their aim in metres
    public double CitadelCapture { get; init; } = 1.0; // factor on how fast enemies take the citadel district (it ends the game)
    public double GuardCost { get; init; } = 25;     // game: 25
    public double? CounterCost { get; init; }         // game: 45 (less with an upgrade), brings 4 guards
    public double Batter { get; init; }               // >0: an enemy that has not moved for 8 s cuts the wall in front of it, with this radius (game: never)
    public bool FreeStone { get; init; }             // broken on purpose
    public bool Harmless { get; init; }              // broken on purpose
    public double Think { get; init; } = 1.0;        // the players: seconds between moves
    public double React { get; init; } = 0.7;        // and how old the picture is that they act on
    public bool FastRubble { get; init; }            // opt-in: skip Voronoi rubble fracture on non-Commander modes (changes salvage/rubble positions)
    public bool FastBalance { get; init; }           // opt-in: approximate wall breaches with volume/HP math for rapid balance tuning (never used for final exact verification)
}
