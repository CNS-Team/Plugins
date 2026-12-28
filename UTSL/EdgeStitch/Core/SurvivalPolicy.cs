namespace EdgeStitch.Core;

// Indexes are the explicitly configured west/middle/east order, never launcher order.
internal readonly record struct SurvivalPolicy(bool Split)
{
    public const int Wall = 36;
    public const int Eclipse = 37;
    // Expose public NPC/event IDs, never private bit positions or live world objects.
    private static readonly (int Bit, int Npc)[] Bosses = [
        (3, 50), (0, 4), (34, 13), (35, 266), (4, 222), (5, 668), (2, 35), (Wall, 113),
        (14, 657), (6, 134), (8, 127), (7, 125), (10, 262), (11, 245), (12, 370),
        (13, 636), (15, 439), (16, 398)
    ];
    private static readonly (int Bit, int Id)[] Events = [
        (23, 0), (24, 2), (Eclipse, 4), (22, 3), (19, 8), (17, 9)
    ];
    public static (int[] Bosses, int[] Events) Query(ulong earned) => (
        Bosses.Where(b => (earned & (1UL << b.Bit)) != 0).Select(b => b.Npc).ToArray(),
        Events.Where(e => (earned & (1UL << e.Bit)) != 0).Select(e => e.Id).ToArray());

    public const ulong NativeMask = (1UL << 34) - 1;
    private const ulong EarlyFlags = 63UL | (1UL << 23) | (1UL << 31);
    public bool Protected(int index) => Split && index == 1;
    public static bool CountsWall(bool requireRpg, int index) =>
        index is >= 0 and <= 2 && (!requireRpg || index == 1);
    public static bool InferWall(bool requireRpg, bool hardMode) => !requireRpg && hardMode;
    public bool AllowConversion(int index) => index is >= 0 and <= 2 && !Protected(index);
    public ulong NativeProgress(int index, ulong flags) => index is < 0 or > 2 ? 0 :
        flags & (Protected(index) ? EarlyFlags : NativeMask);

    // Terraria 1.4.6.2. Keep the Wall and pre-hardmode bosses, including their parts.
    public bool BlockBoss(int index, int type) => Protected(index) && type is
        >= 125 and <= 131 or >= 134 and <= 136 or >= 245 and <= 249 or >= 262 and <= 264 or
        325 or 327 or 328 or >= 344 and <= 346 or 370 or >= 392 and <= 398 or 400 or 401 or
        422 or 439 or 440 or 493 or 507 or 517 or 551 or 576 or 577 or 636 or 657;
}
