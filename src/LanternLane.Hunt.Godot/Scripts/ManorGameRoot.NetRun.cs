using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Two games on one machine without hands: <c>--net-host</c> and <c>--net-join=IP[:port]</c> click the menu,
/// <c>--net-bot</c> plays, <c>--net-shots=dir</c> writes a line of the state each second and a picture every five.
/// </summary>
public sealed partial class ManorGameRoot
{
    private bool netBot, netAutoHost;
    private string? netAutoJoin, netShotDir;
    private double netRunSec, netRunLogged = -1;
    private bool netRunStarted;

    private void StepNetRun(double delta)
    {
        netRunSec += delta;
        if (!netRunStarted && netRunSec > 0.5)
        {
            netRunStarted = true;
            if (netAutoHost)
            {
                showTitle = false;
                StartHosting();
                SetPaused(false);
            }
            else if (netAutoJoin != null && NetFinder.ParseAddress(netAutoJoin) is { } address) Join(address);
        }
        if (netShotDir == null || Math.Floor(netRunSec) <= netRunLogged) return;
        netRunLogged = Math.Floor(netRunSec);
        Directory.CreateDirectory(netShotDir);
        string line = string.Create(CultureInfo.InvariantCulture,
            $"t={netRunLogged} local={LocalPlayer} guest={(netGuest?.State.ToString() ?? "-")} hostGuest={netHost?.HasGuest} night={sim.CurrentNight.NightNumber} tick={sim.Tick} p1={sim.Player1.RoomId}:{sim.Player1.X:F2} p2={sim.Player2.RoomId}:{sim.Player2.X:F2} p2on={sim.Player2Active} ghost={sim.GhostPhase}@{sim.GhostRoomId} traps={sim.Spots.Count(s => s.HasTrap)} outcome={sim.Outcome} frights={sim.FrightCount} paused={paused}\n");
        File.AppendAllText(Path.Combine(netShotDir, "log.txt"), line);
        if ((int)netRunLogged % 5 == 0 && DisplayServer.GetName() != "headless")
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(netShotDir, $"shot_{(int)netRunLogged:D4}.png"));
    }

    /// <summary>The second player of the unattended run: searches the rooms and shines at the ghost when it can.</summary>
    private NetIntent BotIntent()
    {
        if (netGuest is not { HasState: true }) return new NetIntent();
        var move = SecondPlayer();
        bool sees = sim.Player2.RoomId == sim.GhostRoomId && sim.GhostRevealFlashTimer > 0;
        return new NetIntent(
            MoveX: move.MoveX, Up: move.UpPressed && sim.Tick % 20 == 0, Down: move.DownPressed && sim.Tick % 20 == 0,
            Use: move.UsePressed && sim.Tick % 20 == 0, Instrument: move.InstrumentHeld,
            Beam: sees, HasAim: sees, AimX: sim.GhostX, AimY: sim.GhostY);
    }
}
