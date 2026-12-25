using System;

namespace LanternLane.Hunt.Core;

/// <summary>Something painted into a room that answers when a child pokes it. Only for fun: the hunt never notices.</summary>
/// <param name="X">Where a child stands to poke it, in room units.</param>
/// <param name="Y">Where it is painted, in room units above the floor line.</param>
/// <param name="Lines">What is said, one after the other. The last one is the surprise, with sparks and a chime.</param>
/// <param name="Sound">The material it is made of (<see cref="VillaSoundEngine.TouchKinds"/>).</param>
public sealed record ManorToy(int Room, double X, double Y, string Sound, string[] Lines);

public sealed partial class ManorSimulation
{
    public const double ToyShowSec = 3.6;
    /// <summary>The ordinary doll is the toy after the painted ones.</summary>
    public static readonly ManorToy[] Toys =
    [
        new(0, 20.8, 3.0, "wood", ["Der alte Garderobenständer wackelt.", "Daran hängen ein Schal, ein Hut und ein sehr kleines Nachthemd.", "Das Nachthemd flüstert: Nicht waschen, ich bin frisch verspukt!"]),
        new(0, 13.7, 6.5, "glass", ["Draußen baut jemand einen Schneemann.", "Der Schneemann hat eine Laterne.", "Jetzt hat er gewinkt. Schneemänner winken doch nicht!"]),
        new(1, 10.6, 9.0, "pans", ["Schepper! Alle Töpfe reden durcheinander.", "Die große Pfanne sagt: Ich war mal ein Ritterschild.", "Die Töpfe spielen ein Lied. Nur leider sehr schief."]),
        new(1, 12.6, 5.0, "glass", ["Ein Glas mit Keksen. Nur noch Krümel.", "Auf dem Etikett steht: Nicht für Geister!", "Im Glas klappert es: Ein Keks tanzt ganz allein."]),
        new(2, 15.0, 7.6, "cloth", ["Die Dame im Bild guckt streng.", "Sie sagt: Mein Vetter spukt in einem Schloss voller Zaubertüren. Angeber!", "Sie zwinkert. Bilder zwinkern hier öfter."]),
        new(2, 23.0, 7.2, "wood", ["Ur-Ur-Opa Geist, sehr würdevoll.", "Er hat nie eine Wand gesehen, durch die er nicht wollte.", "Außer einer. Die war unsichtbar. Autsch!"]),
        new(3, 13.8, 8.6, "book", ["Ein Buch: »Spuken für Anfänger«.", "Kapitel 2: Maus und Hase, so entkommt man ihnen.", "Kapitel 3 ist leer. Da hat der Geist wohl geschwänzt."]),
        new(3, 11.2, 1.6, "metal", ["Die Weltkugel dreht sich.", "Hier liegt Gruselland, gleich neben Bettenhausen.", "Sie dreht sich rückwärts weiter. Ganz von allein."]),
        new(4, 3.6, 8.2, "leaves", ["Die Pflanze kitzelt zurück.", "Hatschi! Wer hat hier geniest?", "Ein Glühwürmchen-Ball fliegt auf!"]),
        new(4, 17.0, 3.0, "glass", ["Tropf. Tropf. Das Glasdach ist undicht.", "Ein Frosch quakt: Ich bin ein verzauberter Klempner.", "Der Frosch gibt auf: Küssen hilft auch nicht gegen Tropfen."]),
        new(5, 4.6, 3.0, "cloth", ["Das Bett ist noch warm.", "Unter dem Kissen: eine Geistersocke. Ganz durchsichtig.", "Die Decke hüpft! Geister machen Kissenschlachten."]),
        new(5, 18.4, 7.2, "wood", ["Der Onkel im Rahmen räuspert sich.", "Er fragt: Habt ihr meinen Vetter gefunden, der hinter den Wänden jammert?", "Er lacht: Uhuhu! Entschuldigung, Berufskrankheit."]),
        new(6, 7.0, 7.8, "steam", ["Pfff! Der Kessel pfeift.", "Er pfeift ein Weihnachtslied.", "Eine Dampfwolke in Geisterform. Nur Dampf? Nur Dampf."]),
        new(6, 21.6, 7.8, "gears", ["Die Nadel zittert.", "Anzeige: sehr gruselig.", "Die Nadel zeigt jetzt auf »Kekse«. Zeit für eine Pause!"]),
        new(7, 3.0, 8.4, "gears", ["Die Zahnräder knarzen.", "Eines dreht in die falsche Richtung und ist stolz darauf.", "Alle Räder tanzen. Nicht der Uhrmacherin erzählen!"]),
        new(7, 14.0, 6.6, "metal", ["Tick. Tack. Tick.", "Die Uhr sagt: Kurz nach Gespenst.", "Die Zeiger drehen Pirouetten!"]),
        new(8, 6.8, 6.0, "metal", ["Dong! Ganz leise.", "Die Glocke brummt: Nicht so kitzeln.", "Ein Sternenregen rieselt aus der Glocke!"]),
        new(8, 23.4, 4.0, "wood", ["Tief unten schläft die Stadt.", "Im Kirchturm drüben brennt noch Licht.", "Von dort winkt jemand mit einer Zipfelmütze. Gute Nacht!"]),
    ];

    private static readonly ManorToy DollGallery = new(2, 20.4, 2.0, "cloth",
        ["Eine alte Puppe im Sessel.", "Saß die vorhin nicht andersherum?", "Sie hat geblinzelt. Ganz bestimmt."]);
    private static readonly ManorToy DollBedroom = DollGallery with { Room = 5, X = 20.9 };

    public int ToyCount => Toys.Length + 1;
    /// <summary>The toy that is answering right now, or -1.</summary>
    public int ActiveToy { get; private set; } = -1;
    public double ToyAge { get; private set; }
    /// <summary>Which of its lines it says.</summary>
    public int ToyLine { get; private set; }
    private readonly int[] toyPokes = new int[Toys.Length + 1];

    /// <summary>Before her own night (the sixth) an ordinary doll sits in one chair of the house.</summary>
    public ManorToy? OrdinaryDoll => GhostIsDoll || FreeRoam ? null : CurrentNight.NightNumber % 2 == 1 ? DollGallery : DollBedroom;

    public ManorToy? Toy(int id) => id < 0 || id > Toys.Length ? null : id == Toys.Length ? OrdinaryDoll : Toys[id];

    /// <summary>The toy a child standing here would poke, or -1.</summary>
    public int ToyAt(int roomId, double x)
    {
        int best = -1;
        double bestD = 1.2;
        for (int i = 0; i < ToyCount; i++)
            if (Toy(i) is { } toy && toy.Room == roomId && Math.Abs(toy.X - x) <= bestD) (best, bestD) = (i, Math.Abs(toy.X - x));
        return best;
    }

    /// <summary>The toy that "use" means here: an open way out that is at least as near goes first.</summary>
    private int ToyFor(ManorChildState c, ManorLinkState? near)
    {
        int id = ToyAt(c.RoomId, c.X);
        if (id >= 0 && near is { IsOpen: true, IsUnlocked: true } && Math.Abs(near.EndpointX(c.RoomId) - c.X) <= Math.Abs(Toy(id)!.X - c.X)) return -1;
        return id;
    }

    /// <summary>A lamp within reach, unless the child stands right at something to poke.</summary>
    private bool LampInReach(ManorChildState c, ManorLampState lamp, int toy) =>
        Math.Abs(c.X - lamp.X) <= Settings.InteractRange && (toy < 0 || Math.Abs(c.X - Toy(toy)!.X) > 0.6 || Math.Abs(c.X - lamp.X) < Math.Abs(c.X - Toy(toy)!.X));

    private void PokeToy(ManorChildState c)
    {
        int id = ToyAt(c.RoomId, c.X);
        if (id < 0 || id == ActiveToy && ToyAge < 0.6) return;
        var toy = Toy(id)!;
        ActiveToy = id;
        ToyAge = 0;
        ToyLine = toyPokes[id]++ % toy.Lines.Length;
        EmitAudioEvent(VillaSoundEngine.EventGhostTouch, toy.Room, toy.X, toy.Y, Math.Max(0, TouchKindIndex(toy.Sound)));
        if (ToyLine == toy.Lines.Length - 1) EmitAudioEvent(VillaSoundEngine.EventStar, toy.Room, toy.X, toy.Y);
    }

    private static int TouchKindIndex(string kind)
    {
        for (int i = 0; i < VillaSoundEngine.TouchKinds.Count; i++)
            if (VillaSoundEngine.TouchKinds[i] == kind) return i;
        return 0;
    }

    private void StepToys(double dt)
    {
        if (ActiveToy >= 0 && (ToyAge += dt) > ToyShowSec) ActiveToy = -1;
    }

    // ---------------------------------------------------------------- glimpses of the ghosts to come

    public const double TeaserSec = 2.2;
    /// <summary>Seconds since a ghost of a later night showed itself, or -1.</summary>
    public double TeaserAge { get; private set; } = -1;
    private double teaserWait = 25;
    private int teaserCount;

    /// <summary>The ghost of the next night. The witch is kept secret, so the fifth night shows nobody.</summary>
    public string? TeaserGhostKey => CurrentNight.NightNumber < 5 ? Layout.Nights[CurrentNight.NightNumber].GhostKey : null;

    /// <summary>Only a picture: it takes nothing from the game's random numbers, and nothing in the game reacts to it.</summary>
    private void StepTeaser(double dt)
    {
        if (TeaserAge >= 0)
        {
            if ((TeaserAge += dt) > TeaserSec) TeaserAge = -1;
            return;
        }
        if (TeaserGhostKey == null || FreeRoam || GhostPhase != VillaGhostPhase.Calm || Outcome != VillaRoundOutcome.InProgress) return;
        if ((teaserWait -= dt) > 0) return;
        TeaserAge = 0;
        teaserWait = 40 + (++teaserCount * 17) % 30;
    }

    private void ResetToys()
    {
        ActiveToy = -1;
        Array.Clear(toyPokes);
        TeaserAge = -1;
        teaserWait = 25;
        teaserCount = 0;
    }
}
