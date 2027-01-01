namespace EdgeStitch.Core;

internal static class ClockPolicy
{
    // The middle world pauses when empty. Lend the clock to an active side
    // while mirroring it back to the middle. With no players all three stay paused.
    public static int Source(int west, int middle, int east) =>
        middle > 0 ? 1 : west > 0 ? 0 : east > 0 ? 2 : 1;

    public static bool ShouldCorrect(bool day, double time, bool referenceDay, double referenceTime)
    {
        // A 250 ms sample can straddle a transition. Allow the trailing
        // world to finish that phase instead of skipping its native update.
        if (day == referenceDay) return true;
        return !((time >= (day ? 54000 : 32400) - 90 && referenceTime <= 90)
            || (referenceTime >= (referenceDay ? 54000 : 32400) - 90 && time <= 90));
    }
}