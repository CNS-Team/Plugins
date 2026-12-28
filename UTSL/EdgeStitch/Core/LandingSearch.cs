namespace EdgeStitch.Core;

internal static class LandingSearch
{
    internal static bool SpawnAccepted(bool cancelled, bool ssc, bool spawnObserved) =>
        !cancelled || (ssc && spawnObserved);

    // First controls can already include travel and gravity. Never accept a stale
    // position from the opposite edge, and never move the player to get an ACK.
    public static bool ArrivalMatches(float dx, float dy, float speed, long elapsedMs)
    {
        float ticks = Math.Clamp(elapsedMs, 0, 400) * .06f;
        float radius = Math.Clamp(32 + speed * Math.Max(8, ticks) + .15f * ticks * ticks, 32, 128);
        return dx * dx + dy * dy <= radius * radius;
    }

    // Y is in pixels. Floor candidates are whole tile tops under the player's feet.
    public static (int Inset, float Y) Choose(float sourceY, int height, int preferredInset,
        bool grounded, int range, Func<int, float, bool> clear, Func<int, float, bool> supported)
    {
        int first = Math.Clamp(preferredInset, 0, 1);
        int second = 1 - first;
        // An airborne player keeps exact pixel Y if either edge column is open.
        if (!grounded)
        {
            if (clear(first, sourceY)) return (first, sourceY);
            if (clear(second, sourceY)) return (second, sourceY);
        }
        int radius = Math.Clamp(range, 10, 20);
        float feet = (sourceY + height) / 16f;
        int above = (int)MathF.Floor(feet);
        int below = above + 1;
        (int Inset, float Y)? nearest = null;
        for (int i = 0; i <= 2 * radius; i++)
        {
            int floor = feet - above <= below - feet ? above-- : below++;
            if (MathF.Abs(feet - floor) > radius) break;
            float y = floor * 16f - height;
            for (int j = 0; j < 2; j++)
            {
                int inset = j == 0 ? first : second;
                if (!clear(inset, y)) continue;
                if (supported(inset, y)) return (inset, y);
                nearest ??= (inset, y);
            }
        }
        if (clear(first, sourceY)) return (first, sourceY);
        if (clear(second, sourceY)) return (second, sourceY);
        if (nearest.HasValue) return nearest.Value;
        // Fully blocked edge: preserve the original height and complete the transfer.
        return (first, sourceY);
    }
}
