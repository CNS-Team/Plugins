#nullable enable
using System;
using AurCore.API;

namespace AurCore.PigeonCityPolicy;

public sealed class PigeonCityPolicy : IPigeonCityPolicy
{
    public string Contract => "AurCore.PigeonCityPolicy/1";

    public CityPolicyDecision Decide(in CityPolicyInput input)
    {
        if (!input.CityRole || !input.Enabled || !input.Designated) return default;
        if (input.DaySeconds is < 0 or >= 54000) throw new ArgumentOutOfRangeException(nameof(input));
        return new(true, input.DaySeconds,
            input.RestrictInteractions && !(input.Current && input.MayEdit),
            !(input.Current && input.MayChangeSpawn), true, input.Current && input.MaySave);
    }

    public void Probe()
    {
        var guest = new CityPolicyInput(true, true, true, true, true, false, false);
        if (Decide(guest) != new CityPolicyDecision(true, 21600, true, true, true, false) ||
            Decide(guest with { Designated = false }) != default ||
            Decide(guest with { MayEdit = true }).BlockInteraction ||
            Decide(guest with { MaySave = true, Current = false }).AllowSave)
            throw new InvalidOperationException("City policy check failed.");
    }
}
