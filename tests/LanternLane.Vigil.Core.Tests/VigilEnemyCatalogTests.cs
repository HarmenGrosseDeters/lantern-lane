using g3;
using LanternLane.Vigil.Core.Combat;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilEnemyCatalogTests
{
    [Fact]
    public void BuiltinEnemies_MatchLegacyStatsAndAttackPatternsBitForBit()
    {
        var stalker = new GhostEntity(1, "Laternen-Schleicher", GhostArchetype.LanternStalker, new Vector2d(10, 10));
        Assert.Equal("lantern_stalker", stalker.EnemyId);
        Assert.Equal(0.56, stalker.Radius);
        Assert.Equal(4.6, stalker.MoveSpeed);
        Assert.Equal(11.5, stalker.AggroRange);
        Assert.Equal(70, stalker.MaxHp);
        Assert.Equal(55.0, stalker.MaxPosture);
        Assert.False(stalker.HasArmorShell);
        Assert.NotNull(stalker.SoftBlob);
        Assert.Null(stalker.CageDeformer);
        Assert.Equal(new GhostAttackPattern("Klauenhieb", 0.36, 0.16, 0.14, 0.36, 14, 18, 2.0, 115, 2.8, false, false, false), stalker.PickNextAttack(2.0));
        Assert.Equal(new GhostAttackPattern("Schatten-Sprung", 0.42, 0.18, 0.16, 0.42, 16, 20, 2.3, 85, 8.5, true, false, false), stalker.PickNextAttack(2.0));

        var warden = new GhostEntity(2, "Ketten-Wächter", GhostArchetype.ChainWarden, new Vector2d(10, 10));
        Assert.Equal("chain_warden", warden.EnemyId);
        Assert.Equal(0.78, warden.Radius);
        Assert.Equal(3.2, warden.MoveSpeed);
        Assert.Equal(12.0, warden.AggroRange);
        Assert.Equal(135, warden.MaxHp);
        Assert.Equal(90.0, warden.MaxPosture);
        Assert.True(warden.HasArmorShell);
        Assert.NotNull(warden.ArmorShellLocalPolygon);
        Assert.NotNull(warden.CageDeformer);
        Assert.Equal(new GhostAttackPattern("Schwerer Schwinger", 0.56, 0.20, 0.18, 0.54, 22, 30, 2.9, 140, 2.4, false, false, true), warden.PickNextAttack(2.5));
        Assert.Equal(new GhostAttackPattern("Ketten-Ansturm", 0.62, 0.22, 0.20, 0.65, 26, 36, 3.2, 80, 10.5, true, false, true), warden.PickNextAttack(4.0));
        // Seq index 3 -> % 3 == 0 triggers Ketten-Ansturm even at close range
        Assert.Equal(new GhostAttackPattern("Ketten-Ansturm", 0.62, 0.22, 0.20, 0.65, 26, 36, 3.2, 80, 10.5, true, false, true), warden.PickNextAttack(1.5));

        var wraith = new GhostEntity(3, "Spiegel-Schemen", GhostArchetype.MirrorWraith, new Vector2d(10, 10));
        Assert.Equal("mirror_wraith", wraith.EnemyId);
        Assert.Equal(0.60, wraith.Radius);
        Assert.Equal(3.8, wraith.MoveSpeed);
        Assert.Equal(13.5, wraith.AggroRange);
        Assert.Equal(85, wraith.MaxHp);
        Assert.Equal(60.0, wraith.MaxPosture);
        Assert.False(wraith.HasArmorShell);
        Assert.Equal(new GhostAttackPattern("Spiegel-Schnitt", 0.44, 0.18, 0.15, 0.48, 16, 20, 2.3, 120, 1.5, false, false, false), wraith.PickNextAttack(2.0));
        Assert.Equal(new GhostAttackPattern("Äther-Speer", 0.58, 0.20, 0.15, 0.65, 18, 22, 11.0, 25, 0.0, true, true, false), wraith.PickNextAttack(5.0));

        var boss = new GhostEntity(4, "Der Küster von St. Grauen", GhostArchetype.SextonBoss, new Vector2d(10, 10));
        Assert.Equal("sexton_boss", boss.EnemyId);
        Assert.True(boss.IsBoss);
        Assert.Equal(1.05, boss.Radius);
        Assert.Equal(3.6, boss.MoveSpeed);
        Assert.Equal(15.5, boss.AggroRange);
        Assert.Equal(320, boss.MaxHp);
        Assert.Equal(130.0, boss.MaxPosture);
        Assert.True(boss.HasArmorShell);
        Assert.NotNull(boss.ArmorShellLocalPolygon);
        Assert.Equal(new GhostAttackPattern("Küster-Stoß", 0.64, 0.22, 0.18, 0.60, 25, 32, 3.5, 85, 9.2, true, false, true), boss.PickNextAttack(3.0));
        Assert.Equal(new GhostAttackPattern("Weihrauch-Schwung", 0.58, 0.22, 0.20, 0.58, 22, 28, 3.3, 155, 3.2, false, false, true), boss.PickNextAttack(3.0));

        boss.BossPhase2 = true;
        boss.AttackSeqIndex = 0;
        Assert.Equal(new GhostAttackPattern("Glocken-Sturz", 0.54, 0.22, 0.20, 0.55, 28, 38, 3.8, 95, 11.5, true, false, true), boss.PickNextAttack(3.0));
        Assert.Equal(new GhostAttackPattern("Spiegel-Salve", 0.56, 0.20, 0.16, 0.52, 20, 24, 12.0, 30, 0.0, true, true, false), boss.PickNextAttack(3.0));
        Assert.Equal(new GhostAttackPattern("Weihrauch-Bogen", 0.50, 0.20, 0.20, 0.45, 26, 34, 3.6, 175, 4.0, false, false, true), boss.PickNextAttack(3.0));
    }

    [Fact]
    public void CustomEnemy_CanBeAuthoredPurelyFromJson()
    {
        const string json = """
        {
          "version": 1,
          "enemies": [
            {
              "id": "ash_shade",
              "displayName": "Aschen-Geist",
              "archetype": "LanternStalker",
              "health": 95,
              "posture": 62,
              "speed": 5.1,
              "radius": 0.58,
              "senses": { "aggroRange": 14.0 },
              "armour": { "hasShell": true, "shellShape": "ghost_warden_shell" },
              "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [
                {
                  "name": "Asche-Hieb",
                  "windupSec": 0.40,
                  "parryFlashLeadSec": 0.18,
                  "hitSec": 0.15,
                  "recoverySec": 0.38,
                  "damage": 19,
                  "postureDamage": 24,
                  "range": 2.4,
                  "arcDeg": 100,
                  "lungeSpeed": 4.0,
                  "isThrust": false,
                  "firesProjectile": false,
                  "breaksBrittle": false
                },
                {
                  "name": "Glut-Stoß",
                  "windupSec": 0.52,
                  "parryFlashLeadSec": 0.20,
                  "hitSec": 0.18,
                  "recoverySec": 0.44,
                  "damage": 24,
                  "postureDamage": 30,
                  "range": 3.0,
                  "arcDeg": 70,
                  "lungeSpeed": 9.0,
                  "isThrust": true,
                  "firesProjectile": false,
                  "breaksBrittle": true
                }
              ]
            }
          ]
        }
        """;

        var catalog = EnemyCatalog.FromJson(json);
        var def = catalog.GetById("ash_shade");
        var ghost = new GhostEntity(99, null, def, new Vector2d(5, 5));

        Assert.Equal("Aschen-Geist", ghost.Name);
        Assert.Equal(95, ghost.MaxHp);
        Assert.Equal(5.1, ghost.MoveSpeed);
        Assert.Equal(14.0, ghost.AggroRange);
        Assert.True(ghost.HasArmorShell);
        Assert.NotNull(ghost.ArmorShellLocalPolygon);
        Assert.Equal("Asche-Hieb", ghost.PickNextAttack(2.0).Name);
        Assert.Equal("Glut-Stoß", ghost.PickNextAttack(2.0).Name);
        Assert.Equal("Asche-Hieb", ghost.PickNextAttack(2.0).Name);
    }

    [Fact]
    public void StrictEnemyJson_RejectsMisspeltField_MissingHealth_BadVersion_DuplicateId_AndNegativeRanges()
    {
        // 1. Misspelt field ('healt') must fail naming the file and field
        const string misspeltJson = """
        {
          "version": 1,
          "enemies": [
            {
              "id": "bad_spell",
              "displayName": "Bad",
              "archetype": "LanternStalker",
              "health": 70,
              "healt": 70,
              "posture": 50,
              "speed": 4.0,
              "radius": 0.5,
              "senses": { "aggroRange": 10.0 },
              "armour": { "hasShell": false },
              "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [{ "name": "Hit", "windupSec": 0.4, "parryFlashLeadSec": 0.15, "hitSec": 0.15, "recoverySec": 0.4, "damage": 12, "postureDamage": 15, "range": 2.0, "arcDeg": 90, "lungeSpeed": 2.0 }]
            }
          ]
        }
        """;
        var ex1 = Assert.Throws<InvalidDataException>(() => EnemyCatalog.FromJson(misspeltJson, "custom_enemies.json"));
        Assert.Contains("custom_enemies.json", ex1.Message);
        Assert.Contains("healt", ex1.Message);

        // 2. Missing required 'health' must NOT silently default to 70
        const string missingHealthJson = """
        {
          "version": 1,
          "enemies": [
            {
              "id": "no_hp",
              "displayName": "NoHP",
              "archetype": "LanternStalker",
              "posture": 50,
              "speed": 4.0,
              "radius": 0.5,
              "senses": { "aggroRange": 10.0 },
              "armour": { "hasShell": false },
              "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [{ "name": "Hit", "windupSec": 0.4, "parryFlashLeadSec": 0.15, "hitSec": 0.15, "recoverySec": 0.4, "damage": 12, "postureDamage": 15, "range": 2.0, "arcDeg": 90, "lungeSpeed": 2.0 }]
            }
          ]
        }
        """;
        var ex2 = Assert.Throws<InvalidDataException>(() => EnemyCatalog.FromJson(missingHealthJson, "missing_hp.json"));
        Assert.Contains("missing_hp.json", ex2.Message);
        Assert.Contains("health", ex2.Message, StringComparison.OrdinalIgnoreCase);

        // 3. Unknown version rejected
        const string badVersionJson = """{ "version": 99, "enemies": [] }""";
        var ex3 = Assert.Throws<InvalidDataException>(() => EnemyCatalog.FromJson(badVersionJson, "v99_enemies.json"));
        Assert.Contains("v99_enemies.json", ex3.Message);
        Assert.Contains("version", ex3.Message, StringComparison.OrdinalIgnoreCase);

        // 4. Duplicate enemy id rejected
        const string dupIdJson = """
        {
          "version": 1,
          "enemies": [
            {
              "id": "dup_ghost", "displayName": "A", "archetype": "LanternStalker", "health": 70, "posture": 50, "speed": 4.0, "radius": 0.5,
              "senses": { "aggroRange": 10.0 }, "armour": { "hasShell": false }, "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [{ "name": "Hit", "windupSec": 0.4, "parryFlashLeadSec": 0.15, "hitSec": 0.15, "recoverySec": 0.4, "damage": 12, "postureDamage": 15, "range": 2.0, "arcDeg": 90, "lungeSpeed": 2.0 }]
            },
            {
              "id": "dup_ghost", "displayName": "B", "archetype": "LanternStalker", "health": 80, "posture": 50, "speed": 4.0, "radius": 0.5,
              "senses": { "aggroRange": 10.0 }, "armour": { "hasShell": false }, "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [{ "name": "Hit", "windupSec": 0.4, "parryFlashLeadSec": 0.15, "hitSec": 0.15, "recoverySec": 0.4, "damage": 12, "postureDamage": 15, "range": 2.0, "arcDeg": 90, "lungeSpeed": 2.0 }]
            }
          ]
        }
        """;
        var ex4 = Assert.Throws<InvalidDataException>(() => EnemyCatalog.FromJson(dupIdJson, "dup_enemies.json"));
        Assert.Contains("dup_enemies.json", ex4.Message);
        Assert.Contains("dup_ghost", ex4.Message);

        // 5. Negative damage / windup rejected
        const string negAttackJson = """
        {
          "version": 1,
          "enemies": [
            {
              "id": "neg_ghost", "displayName": "Neg", "archetype": "LanternStalker", "health": 70, "posture": 50, "speed": 4.0, "radius": 0.5,
              "senses": { "aggroRange": 10.0 }, "armour": { "hasShell": false }, "visual": { "bodyShape": "ghost_stalker", "deformer": "SoftBlob" },
              "attacks": [{ "name": "Hit", "windupSec": -0.2, "parryFlashLeadSec": 0.0, "hitSec": 0.15, "recoverySec": 0.4, "damage": -5, "postureDamage": 15, "range": 2.0, "arcDeg": 90, "lungeSpeed": 2.0 }]
            }
          ]
        }
        """;
        var ex5 = Assert.Throws<InvalidDataException>(() => EnemyCatalog.FromJson(negAttackJson, "neg_enemies.json"));
        Assert.Contains("neg_enemies.json", ex5.Message);
        Assert.Contains("windupSec", ex5.Message);
    }
}
