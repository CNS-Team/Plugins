using System;
using AurCore.API;

namespace AurCore.VeinMiner;

public sealed class VeinMinerPlugin : IVeinMiner
{
    public string Contract => "AurCore.VeinMiner/1";
    public VeinLimits Limits => new(64, 12, 4, 24, 24, 3000);

    public bool? Toggle(bool current, string argument) => argument.Trim().ToLowerInvariant() switch
    {
        "" => !current,
        "on" or "开启" => true,
        "off" or "关闭" => false,
        _ => null
    };

    public bool Ore(int type) => type is 6 or 7 or 8 or 9 or 22 or 37 or 58 or 107 or 108 or 111
        or 166 or 167 or 168 or 169 or 204 or 211 or 221 or 222 or 223;

    public bool Allows(in VeinCheck check)
    {
        if (check.OriginType != check.TileType || !Ore(check.TileType) || check.PickPower <= 0 ||
            check.PickDamage <= 0 || !check.Natural || !check.Unmodified || !check.SafeSupport || !check.CanBreak)
            return false;
        return check.TileType switch
        {
            107 or 108 or 111 or 221 or 222 or 223 => check.HardMode,
            211 => check.HardMode && check.MechanicalBosses,
            _ => true
        };
    }

    public void Probe()
    {
        var ore = new VeinCheck(6, 6, false, false, 35, 1, true, true, true, true);
        if (Toggle(false, "") != true || Toggle(true, "关闭") != false || !Allows(ore) ||
            Allows(ore with { TileType = 7 }) || Allows(ore with { PickDamage = 0 }) ||
            Allows(ore with { OriginType = 211, TileType = 211, HardMode = true }) ||
            Allows(ore with { Natural = false })) throw new InvalidOperationException("连锁挖矿规则自检失败。");
    }
}
