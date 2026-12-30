using System;
using AurCore.API;

namespace AurCore.EdgeStitch;

public sealed class EdgeStitchPlugin : IEdgeStitch
{
    public string Contract => "AurCore.EdgeStitch/1";

    public RouteEdge? Bounds(int tiles, int band, int? west, int? east)
    {
        if (tiles <= 80 || band < 0 || band >= tiles || west < 0 || east < 0 || west >= tiles || east >= tiles)
            return null;
        int left = Math.Max(40, west ?? band);
        int right = Math.Min(tiles - 40, east ?? tiles - band);
        return right - left >= 4 ? new(left, right) : null;
    }

    private static float Distance(in RouteMotion player, bool east, int edge)
        => east ? edge * 16f - player.X - player.Width : player.X - edge * 16f;

    public bool Hold(in RouteMotion player, bool east, int edge, bool denied)
    {
        float distance = Distance(player, east, edge);
        return distance <= 0 || denied && distance < 16 * 16 && (east ? player.Right : player.Left);
    }

    public RouteCrossing? Cross(ReadOnlySpan<RouteMap> chain, ReadOnlySpan<RouteEdge> edges, int index,
        in RouteMotion player, bool loop, bool outward, int inset, int search)
    {
        if (chain.Length < 2 || chain.Length != edges.Length || (uint)index >= chain.Length) return null;
        var source = chain[index];
        if (!source.Running || player.Width <= 0 || player.Height <= 0 ||
            !float.IsFinite(player.X) || !float.IsFinite(player.Y) || !float.IsFinite(player.Vx) || !float.IsFinite(player.Vy) ||
            player.X < 0 || player.X + player.Width > source.Width * 16f ||
            player.Y < 32 || player.Y + player.Height >= (source.Height - 2) * 16f) return null;
        var here = edges[index];
        bool east = Distance(player, true, here.East) <= 0 && (!outward || player.Right || player.Vx > .01f);
        if (!east && !(Distance(player, false, here.West) <= 0 && (!outward || player.Left || player.Vx < -.01f)))
            return null;
        int target = index + (east ? 1 : -1);
        if (loop) target = (target + chain.Length) % chain.Length;
        if ((uint)target >= chain.Length || !chain[target].Running || chain[target].Id == source.Id ||
            chain[target].Width != source.Width || chain[target].Height != source.Height) return null;
        float vx = player.Vx;
        if (Math.Abs(vx) <= .01f && player.AgeMilliseconds is >= 0 and <= 150 && float.IsFinite(player.PreviousVx) &&
            (east ? player.Right && player.PreviousVx > .01f : player.Left && player.PreviousVx < -.01f))
            vx = player.PreviousVx;
        return new(target, east, east ? here.East : here.West, east ? edges[target].West : edges[target].East,
            Math.Clamp(inset, 0, 1), Math.Clamp(search, 10, 20), vx);
    }

    public int Ocean(int index, float x, int tiles)
    {
        if (index is < 0 or > 2 || !float.IsFinite(x) || x < 0 || x >= tiles * 16f) return -1;
        return index == 0 || index == 1 && x < tiles * 8f ? 2 : 0;
    }

    public void Probe()
    {
        RouteMap[] chain = [new(1, "A", true, 600, 300), new(2, "B", true, 600, 300)];
        RouteEdge[] edges = [new(40, 560), new(41, 560)];
        RouteMotion motion = new(8940, 900, 20, 42, 0, 0, false, true, 4, 100);
        if (Bounds(600, 40, 0, 599) != edges[0] ||
            Cross(chain, edges, 0, motion, false, true, 1, 20) != new RouteCrossing(1, true, 560, 41, 1, 20, 4) ||
            Cross(chain, edges, 0, motion with { X = 8939 }, false, true, 1, 20) != null)
            throw new InvalidOperationException("换乘边界或方向不正确。");
    }
}
