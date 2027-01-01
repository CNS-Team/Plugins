using Terraria;
using Terraria.GameContent.Events;
using UnifiedServerProcess;

namespace PigeonCityPolicy;

public sealed partial class CityPolicy
{
    protected override void UpdateTime(On.Terraria.MainSystemContext.orig_UpdateTime orig, MainSystemContext self)
    {
        if (!IsCity(self.root))
        {
            orig(self);
            return;
        }

        // Keep the native time update for town NPCs and timers. A fixed morning prevents day/night event rolls and keeps daytime town NPC logic eligible.
        SetClearDay(self.root);
        orig(self);
        SetClearDay(self.root);
    }

    private static void SetClearDay(RootContext root)
    {
        var main = root.Main;
        var changed = !main.dayTime || main.bloodMoon || main.eclipse || main.raining || main.slimeRain ||
            main.maxRaining != 0 || main.windSpeedTarget != 0 || root.Sandstorm.Happening ||
            main.invasionType != 0;

        main.dayTime = true;
        main.time = 21600;
        main.fastForwardTimeToDawn = main.fastForwardTimeToDusk = false;
        main.bloodMoon = main.eclipse = false;
        main.raining = main.slimeRain = false;
        main.rainTime = main.coinRain = 0;
        main.slimeRainTime = 0;
        main.slimeWarningTime = main.slimeRainKillCount = 0;
        main.maxRaining = main.oldMaxRaining = 0;
        main.windSpeedCurrent = main.windSpeedTarget = 0;
        main.windCounter = 1800;
        main.extremeWindCounter = 20;
        root.Sandstorm.Happening = false;
        root.Sandstorm.TimeLeft = 0;
        root.Sandstorm.Severity = root.Sandstorm.IntendedSeverity = 0;
        root.WorldGen.spawnEye = root.WorldGen.spawnMeteor = false;
        root.WorldGen.spawnHardBoss = root.WorldGen.meteorShowerCount = 0;
        if (main.invasionType != 0)
        {
            main.invasionType = main.invasionSize = main.invasionDelay = main.invasionWarn = 0;
            main.invasionProgress = main.invasionProgressMax = main.invasionProgressDisplayLeft = 0;
            root.NetMessage.SendData(78, number: -1, number2: 1);
        }
        if (changed) root.NetMessage.SendData(7);
    }

    protected override void NaturalSpawn(On.Terraria.NPCSystemContext.orig_SpawnNPC orig, NPCSystemContext self)
    {
        if (!IsCity(self.root)) orig(self);
    }

    protected override void StartInvasion(On.Terraria.MainSystemContext.orig_StartInvasion orig, MainSystemContext self, int type)
    {
        if (!IsCity(self.root)) orig(self, type);
    }

    protected override void StartRain(On.Terraria.MainSystemContext.orig_StartRain orig, MainSystemContext self,
        bool instant, float? strengthOverride, bool guaranteeCoinRain)
    {
        if (!IsCity(self.root)) orig(self, instant, strengthOverride, guaranteeCoinRain);
    }

    protected override void StartSlimeRain(On.Terraria.MainSystemContext.orig_StartSlimeRain orig, MainSystemContext self, bool announce)
    {
        if (!IsCity(self.root)) orig(self, announce);
    }

    protected override void StartSandstorm(On.Terraria.GameContent.Events.SandstormSystemContext.orig_StartSandstorm orig,
        SandstormSystemContext self)
    {
        if (!IsCity(self.root)) orig(self);
    }

    protected override bool DropMeteor(On.Terraria.WorldGenSystemContext.orig_dropMeteor orig, WorldGenSystemContext self, bool underground)
        => !IsCity(self.root) && orig(self, underground);

    protected override void StartMeteorShower(On.Terraria.WorldGenSystemContext.orig_StartMeteorShower orig, WorldGenSystemContext self)
    {
        if (!IsCity(self.root)) orig(self);
    }

    protected override void UpdateCultistRitual(On.Terraria.GameContent.Events.CultistRitualSystemContext.orig_UpdateTime orig,
        CultistRitualSystemContext self)
    {
        if (!IsCity(self.root)) orig(self);
    }
}
