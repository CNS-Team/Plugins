using System;
using System.Collections.Generic;
using System.Linq;
#if !UTSL_LIVE_PART
using UnifierTSL.Plugins;
#endif

namespace UtslFeatures;

internal static class Feature
{
    internal const string Owner = "EdgeStitch";
    internal const string Version = "1.0.0";
    internal const string Contract = Owner + "/1";
    internal const string Description = "接缝世界链与落点自检";

    internal static Func<string[], bool, string, int, int, List<string>> Create() => (worlds, sync, reference, margin, inset) => {
        List<string> warnings = [];
        if (worlds.Length < 2 || worlds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != worlds.Length)
            warnings.Add("世界链不足或存在重复名称。");
        if (sync && (worlds.Length != 3 || !string.Equals(worlds[1], reference, StringComparison.OrdinalIgnoreCase)))
            warnings.Add("同步需要西、中、东三个世界，基准世界必须为世界链第二项。");
        if (margin != 0) warnings.Add("本版固定接触触发，旧提前触发余量不再应用。");
        if (inset is < 0 or > 1) warnings.Add("落点内缩限定为0–1格。");
        return warnings;
    };

#if !UTSL_LIVE_PART
    internal static readonly LiveFeature<Func<string[], bool, string, int, int, List<string>>> Slot =
        new(Description, Contract, Create, f => {
            if (f(["w","c","e"],true,"c",0,1).Count!=0 || f(["w","w"],false,"",0,1).Count==0)
                throw new InvalidOperationException(Description + " 自检失败");
        });
#endif
}
