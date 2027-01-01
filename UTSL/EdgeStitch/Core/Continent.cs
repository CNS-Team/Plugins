namespace EdgeStitch.Core;

internal static class Continent
{
    // Preserve vanilla's left-edge X and midpoint tie break, across three equal slices.
    internal static int OppositeOcean(int index, float x, int tiles)
    {
        if (index is < 0 or > 2 || !float.IsFinite(x) || x < 0 || x >= tiles * 16f) return -1;
        return index == 0 || (index == 1 && x < tiles * 8f) ? 2 : 0;
    }
}
