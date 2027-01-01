namespace AntiCheatingTool;

internal static class CompatWorld
{
    internal static bool ContainsTile(int spawnX, int spawnY, int x, int y, Protection zone)
    {
        if (spawnX <= 0 || spawnY <= 0) return false;
        long distance = System.Math.Abs((long)x - spawnX);
        return y <= spawnY
            ? zone.SkyToSurface && distance <= zone.SpawnXRadius
            : (long)y - spawnY <= zone.UndergroundDepth && distance <= zone.UndergroundXRadius;
    }
}
