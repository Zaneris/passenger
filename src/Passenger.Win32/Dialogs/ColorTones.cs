namespace Passenger.Win32;

/// <summary>A color as its hue, saturation and light, each of 240 steps as Windows counts them, in whole numbers and rounded as Windows rounds.</summary>
internal readonly record struct ColorTones(int Hue, int Saturation, int Light)
{
    /// <summary>The steps of each, the most a red, green or blue has, and the hue a gray is given.</summary>
    public const int Steps = 240, MostOfOne = 255, HueOfGray = 160;

    public static ColorTones Of(int red, int green, int blue)
    {
        const int Third = Steps / 3, Sixth = Steps / 6;
        int most = Math.Max(red, Math.Max(green, blue)), least = Math.Min(red, Math.Min(green, blue)), sum = most + least, apart = most - least;
        int light = ((sum * Steps) + MostOfOne) / (2 * MostOfOne);
        if (apart == 0)
        {
            return new ColorTones(HueOfGray, 0, light);
        }
        int of = light <= Steps / 2 ? sum : (2 * MostOfOne) - sum;
        int saturation = ((apart * Steps) + (of / 2)) / of;
        int fromRed = From(red), fromGreen = From(green), fromBlue = From(blue);
        int hue = red == most ? fromBlue - fromGreen : green == most ? Third + fromRed - fromBlue : (2 * Third) + fromGreen - fromRed;
        return new ColorTones(hue < 0 ? hue + Steps : hue > Steps ? hue - Steps : hue, saturation, light);

        int From(int one) => (((most - one) * Sixth) + (apart / 2)) / apart;
    }

    public (int Red, int Green, int Blue) Mixed()
    {
        const int Third = Steps / 3;
        if (Saturation == 0)
        {
            int gray = Light * MostOfOne / Steps;
            return (gray, gray, gray);
        }
        int high = Light <= Steps / 2 ? ((Light * (Steps + Saturation)) + (Steps / 2)) / Steps : Light + Saturation - (((Light * Saturation) + (Steps / 2)) / Steps);
        int low = (2 * Light) - high;
        return (One(Hue + Third), One(Hue), One(Hue - Third));

        int One(int at)
        {
            const int Sixth = Steps / 6;
            at = at < 0 ? at + Steps : at > Steps ? at - Steps : at;
            int toned = at < Sixth ? low + ((((high - low) * at) + (Sixth / 2)) / Sixth) : at < Steps / 2 ? high : at < 2 * Third ? low + ((((high - low) * ((2 * Third) - at)) + (Sixth / 2)) / Sixth) : low;
            return ((toned * MostOfOne) + (Steps / 2)) / Steps;
        }
    }
}
