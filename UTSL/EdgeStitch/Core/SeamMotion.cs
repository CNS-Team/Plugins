using Microsoft.Xna.Framework;

namespace EdgeStitch.Core;

public static class SeamMotion
{
    public const int TilePixels = 16;
    public const int NativeEdgeTiles = 40;
    public static bool Touches(float positionX, int bodyWidth, int edgeTile, bool east) =>
        east ? positionX + bodyWidth >= edgeTile * 16f : positionX <= edgeTile * 16f;
    public static Vector2 Position(bool east, int targetEdgeTile, int bodyWidth, float sourceY, int insetTiles) =>
        new(east ? (targetEdgeTile + Math.Clamp(insetTiles, 0, 1)) * 16f :
            (targetEdgeTile - Math.Clamp(insetTiles, 0, 1)) * 16f - bodyWidth, sourceY);
    public static Vector2 Velocity(Vector2 now, Vector2 previous, bool east, long ageMs, bool pushing)
    {
        if (!float.IsFinite(now.X) || !float.IsFinite(now.Y)) return Vector2.Zero;
        if (Math.Abs(now.X) > .01f || !pushing || ageMs is < 0 or > 150) return now;
        if (float.IsFinite(previous.X) && (east ? previous.X > .01f : previous.X < -.01f)) return new(previous.X, now.Y);
        return now;
    }
}
