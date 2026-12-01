namespace Greenhouse.Core;

/// <summary>How long the sprinkler runs over a pot: not at all in the rain, else long enough to fill it, within limits.</summary>
public static class Sprinkler
{
    public static int MinutesFor(Plant plant, double held, bool raining)
    {
        if (raining)
        {
            return 0;
        }
        double missing = plant.CapacityLitres - held;
        int minutes = (int)(missing * 4);
        if (minutes > 30)
        {
            minutes = 30;
        }
        else if (minutes < 2)
        {
            minutes = 2;
        }
        return minutes;
    }
}
