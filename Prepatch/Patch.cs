using System.Collections.Generic;
using BepInEx;
using Mono.Cecil;
using MoreBotsAPI;

namespace MuteBoss.Prepatch;

public static class MuteTypePatch
{
    public static IEnumerable<string> TargetDLLs { get; } = new[] { "Assembly-CSharp.dll" };

    public static void Patch(ref AssemblyDefinition assembly)
    {
        const int raiderBrain = 9; // pmcBot
        var mute = new CustomWildSpawnType(961051, "bossMute", "MUTE", raiderBrain,
            isBoss: true, isFollower: false, isHostileToEverybody: false);
        mute.SetCountAsBossForStatistics(true);
        mute.SetShouldUseFenceNoBossAttack(false, false);
        mute.SetExcludedDifficulties(new List<int> { 0, 2, 3 });
        mute.SetSAINSettings(new SAINSettings(mute.WildSpawnTypeValue)
        {
            Name = "M.U.T.E.",
            Description = "M.U.T.E. boss.",
            Section = "MUTE",
            BaseBrain = "PMC",
            BrainsToApply = new List<string> { "PMC" },
        });
        CustomWildSpawnTypeManager.RegisterWildSpawnType(mute, assembly);
    }
}

[BepInDependency("com.morebotsapiprepatch.tacticaltoaster", BepInDependency.DependencyFlags.HardDependency)]
[BepInPlugin("com.louies.muteboss", "MUTE Boss", "1.0.0")]
public sealed class Plugin : BaseUnityPlugin { }
