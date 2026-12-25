using System.Reflection;
using System.Text.Json;
using MoreBotsServer;
using MoreBotsServer.Interop;
using MoreBotsServer.Models;
using MoreBotsServer.Services;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using Range = SemanticVersioning.Range;

namespace MuteBoss.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.louies.muteboss";
    public string Name { get; init; } = "MUTE Boss";
    public string Author { get; init; } = "Louies Development";
    public List<string>? Contributors { get; init; } = [];
    public SemanticVersioning.Version Version { get; init; } = new(1, 0, 0);
    public Range SptVersion { get; init; } = new("~4.1.6");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; } = new()
    {
        { "com.morebotsapi.tacticaltoaster", new Range("~2.1.1") },
        { "me.sol.sain", new Range("~4.5.0") },
        { "com.wtt.contentbackport", new Range("~2.0.4") },
        { "com.crackbone.artem-wtt", new Range(">=0.0.1") }
    };
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; } = false;
}

[Injectable(TypePriority = OnLoadOrder.Preload + 2)]
public sealed class MuteSain(SainInteropRegistration sain) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        sain.RegisterBotType(new MoreBotsSainBotTypeRegistration
        {
            WildSpawnType = 961051,
            BotDbKey = "bossMute",
            Name = "M.U.T.E.",
            Section = "MUTE",
            DifficultyModifier = 1.0f,
            BrainsToApply = ["PMC"],
            LayersToRemove = ["Request", "PmcBear", "PmcUsec", "StationaryWS"]
        });
        return Task.CompletedTask;
    }
}

[Injectable(InjectionType = InjectionType.Singleton, TypePriority = MoreBotsServer.MoreBotsLoadOrder.LoadBots)]
public sealed class MuteLoad(MoreBotsAPI moreBots, MoreBotsCustomBotTypeService types, LocaleTable localeTable) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await moreBots.LoadBots(Assembly.GetExecutingAssembly());

        foreach (var lazyLocale in localeTable.Global.Values)
        {
            lazyLocale.AddTransformer(data =>
            {
                if (data != null) data["ScavRole/MUTE"] = "MUTE";
                return data;
            });
        }
        types.AddCustomWildSpawnTypeNames(new Dictionary<int, string> { { 961051, "bossMute" } });
    }
}

// Runs late so WTT-ContentBackport's items already exist.
[Injectable(InjectionType = InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 100)]
public sealed class MuteSetup(
    BotTable bots,
    TemplateTable templates,
    LocationTable locations,
    ISptLogger<MuteSetup> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!bots.Types.TryGetValue("bossmute", out var bot) || bot is null)
        {
            logger.Error("[MUTE] bossMute.json did not load, no spawns added.");
            return Task.CompletedTask;
        }

        Equip(bot.BotInventory, "68947a4be4bf255d1b0ca746", "Siege-R rig (WTT-ContentBackport)");
        Equip(bot.BotInventory, "66326bfd46817c660d01514f", "C50 gas mask (WTT-Artem)");
        // A weapon part from a mod that isn't installed would break his gun, so name it here.
        foreach (var part in bot.BotInventory.Mods.Values.SelectMany(m => m.Values).SelectMany(v => v).Distinct())
        {
            if (!templates.Items.ContainsKey(part))
            {
                logger.Error($"[MUTE] Weapon part {part} is not loaded. Is its mod installed?");
            }
        }
        AddSpawns();
        return Task.CompletedTask;
    }

    private void Equip(SPTarkov.Server.Core.Models.Eft.Common.Tables.BotTypeInventory inventory,
        string id, string label)
    {
        if (!templates.Items.TryGetValue(new MongoId(id), out var item))
        {
            logger.Error($"[MUTE] {label} is not loaded. Is that mod installed?");
            return;
        }
        logger.Info($"[MUTE] {label}: OK");

        var mods = new Dictionary<string, HashSet<MongoId>>();
        foreach (var s in item.Properties?.Slots ?? [])
        {
            var filter = s.Properties?.Filters?.FirstOrDefault();
            if (s.Name is null || filter?.Filter is null || filter.Filter.Count == 0) continue;
            mods[s.Name] = [filter.Plate ?? filter.Filter.First()];
        }
        if (mods.Count > 0) inventory.Mods[item.Id] = mods;
    }

    private void AddSpawns()
    {
        var folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
        var chances = JsonSerializer.Deserialize<Dictionary<string, double>>(
            File.ReadAllText(Path.Combine(folder, "db", "spawns.json")))!;

        foreach (var (map, chance) in chances)
        {
            var location = locations.GetLocation(map)?.Base;
            var zones = string.Join(",", (location?.OpenZones ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(z => !z.Contains("snipe", StringComparison.OrdinalIgnoreCase)));

            if (location?.BossLocationSpawn is null || zones.Length == 0)
            {
                logger.Warning($"[MUTE] No spawn zones for '{map}', skipped.");
                continue;
            }

            location.BossLocationSpawn.Add(new BossLocationSpawn
            {
                SptId = "louies-mute",
                BossName = "bossMute",
                BossChance = chance,
                BossDifficulty = "normal",
                BossEscortAmount = "0",
                BossEscortDifficulty = "normal",
                BossEscortType = "followerBully",
                BossZone = zones,
                IsBossPlayer = false,
                IsRandomTimeSpawn = false,
                Time = -1,
                Delay = 0,
                TriggerId = "",
                TriggerName = "",
                Supports = null!,
                ForceSpawn = false,
                IgnoreMaxBots = true,
                SpawnMode = ["regular", "pve"]
            });
            logger.Info($"[MUTE] {map}: {chance}% spawn chance.");
        }
    }
}
