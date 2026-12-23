namespace LanternLane.Vigil.Core.Duel;

/// <summary>How much the picture may cost. What counts in a fight (shadows, markings on the floor) is the same in all three.</summary>
public enum PictureLevel { Low, Medium, High }

public enum CardKind { Other, Integrated, Discrete, Virtual, Processor }

public static class PictureLevels
{
    public static PictureLevel? Read(string? name) => Enum.GetValues<PictureLevel>().Where(l => string.Equals(l.ToString(), name, StringComparison.OrdinalIgnoreCase)).Select(l => (PictureLevel?)l).FirstOrDefault();

    public static PictureLevel Next(this PictureLevel level) => level == PictureLevel.High ? PictureLevel.Low : level + 1;

    /// <summary>A first guess from what the card says about itself. The player can change it at any time.</summary>
    public static PictureLevel Suggest(CardKind kind, string card)
    {
        if (kind is CardKind.Integrated or CardKind.Processor) return PictureLevel.Low;
        if (kind is not CardKind.Discrete) return PictureLevel.Medium;
        // the smallest cards of their kind, and those from before 2018
        string[] small = { " MX", " GT ", " GTX 9", " GTX 10", " T400 ", " T500 ", " T550 ", " T600 ", " A400 ", " A500 ", " Quadro P", " Quadro M", " Arc A3" };
        return small.Any(s => (" " + card + " ").Contains(s, StringComparison.OrdinalIgnoreCase)) ? PictureLevel.Medium : PictureLevel.High;
    }
}
