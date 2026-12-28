using System.Reflection;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;
using SPTarkov.Server.Core.Utils;

namespace Defibrillator.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.hazeofdream.defibrillator";
    public string Name { get; init; } = "Defibrillator";
    public string Author { get; init; } = "Haze_of_dream";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.2");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public bool HasPrepatcher { get; init; } = false;
    public string License { get; init; } = "MIT";
}

[Injectable(InjectionType.Singleton)]
public class DefibConfigStore
{
    public DefibConfig Config { get; set; } = new();
}

[Injectable(TypePriority = OnLoadOrder.Preload + 20)]
public class DefibMod(
    CustomItemService customItemService,
    TradersTable tradersTable,
    ModHelper modHelper,
    DefibConfigStore store,
    ISptLogger<DefibMod> logger) : IOnLoad
{
    // The client uses the same id.
    public static readonly MongoId Defibrillator = new("676e0c51d4f1a27b3c9e8d01");
    private static readonly MongoId TraderOffer = new("676e0c51d4f1a27b3c9e8d02");

    private static readonly MongoId Rangefinder = new("61605e13ffa6e502ac5e7eef");
    private static readonly MongoId RangefinderParent = new("61605ddea09d851a0a0c1bbc");
    private static readonly MongoId Roubles = new("5449016a4bdc2d6f028b456f");
    private const string SpecialEquipmentHandbook = "5b47574386f77428ca22b345";

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        store.Config = LoadConfig();
        if (CreateItem(store.Config))
        {
            AddToTrader(store.Config);
        }

        return Task.CompletedTask;
    }

    // config.json is written on first start rather than shipped, so updates keep the user's settings.
    private DefibConfig LoadConfig()
    {
        var folder = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        var path = System.IO.Path.Combine(folder, "config.json");
        try
        {
            if (File.Exists(path))
            {
                var config = modHelper.GetJsonDataFromFile<DefibConfig>(folder, "config.json") ?? new DefibConfig();
                return config with
                {
                    ChargeSeconds = Math.Clamp(config.ChargeSeconds, 0.1, 60),
                    ReviveRange = Math.Clamp(config.ReviveRange, 0.5, 10),
                    KillRange = Math.Clamp(config.KillRange, 0.5, 10),
                };
            }

            File.WriteAllText(path, JsonSerializer.Serialize(new DefibConfig(), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            logger.Warning($"[Defibrillator] Could not read config.json, using defaults: {ex.Message}");
        }

        return new DefibConfig();
    }

    private bool CreateItem(DefibConfig config)
    {
        var result = customItemService.CreateItemFromClone(new NewItemFromCloneDetails
        {
            ItemTplToClone = Rangefinder,
            ParentId = RangefinderParent,
            NewId = Defibrillator,
            NewItemName = "item_spec_defibrillator",
            OverrideProperties = new TemplateItemProperties
            {
                Width = 2,
                Height = 2,
                Weight = 1.4,
                Prefab = new Prefab { Path = "defibrillator/defibrillator_container.bundle", Rcid = "" },
                BackgroundColor = "blue",
                ExaminedByDefault = true,
            },
            Locales = new Dictionary<string, LocaleDetails>
            {
                ["en"] = new()
                {
                    Name = "Defibrillator",
                    ShortName = "Defibrillator",
                    Description = "A pair of defibrillator paddles that get a downed teammate back on their feet. " +
                                  "Hold fire to charge the paddles and let go to zap. Anyone still on their feet will not be for long."
                }
            },
            HandbookParentId = SpecialEquipmentHandbook,
            HandbookPriceRoubles = config.PriceRoubles,
            AddToHandbook = true,
            AddToFleaPriceDb = true,
            FleaPriceRoubles = config.PriceRoubles,
        });

        if (!result.Success)
        {
            logger.Error($"[Defibrillator] Could not create the item: {string.Join("; ", result.Errors ?? [])}");
        }

        return result.Success;
    }

    private void AddToTrader(DefibConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.TraderId))
        {
            return;
        }

        if (!MongoId.IsValidMongoId(config.TraderId) ||
            !tradersTable.TryGetValue(new MongoId(config.TraderId), out var trader) || trader.Assort is not { } assort)
        {
            logger.Warning($"[Defibrillator] Trader {config.TraderId} not found, the defibrillator will not be sold");
            return;
        }

        assort.Items ??= [];
        assort.BarterScheme ??= new();
        assort.LoyalLevelItems ??= new();
        assort.Items.Add(new Item
        {
            Id = TraderOffer,
            Template = Defibrillator,
            ParentId = "hideout",
            SlotId = "hideout",
            Upd = new Upd { UnlimitedCount = true, StackObjectsCount = 9999999 },
        });
        assort.BarterScheme[TraderOffer] = [[new BarterScheme { Count = Math.Max(1, config.PriceRoubles), Template = Roubles }]];
        assort.LoyalLevelItems[TraderOffer] = Math.Clamp(config.TraderLoyaltyLevel, 1, 4);
    }
}

/// <summary>Checks and describes the item a zap uses up. Runs once every mod has added its items, as it may be one of those.</summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad)]
public class ConsumedItem(
    TemplateTable templates,
    LocaleTable locales,
    DefibConfigStore store,
    ISptLogger<ConsumedItem> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (!store.Config.ConsumesItem)
        {
            return Task.CompletedTask;
        }

        var id = store.Config.ConsumedItemId;
        if (!MongoId.IsValidMongoId(id) || !templates.Items.TryGetValue(new MongoId(id), out var item) ||
            item.Properties?.StackMaxSize > 1)
        {
            logger.Warning($"[Defibrillator] ConsumedItemId {id} is unknown or stacks, using the rechargeable battery instead");
            id = new DefibConfig().ConsumedItemId;
            store.Config = store.Config with { ConsumedItemId = id };
        }

        foreach (var locale in locales.Global.Values)
        {
            locale.AddTransformer(texts =>
            {
                var key = $"{DefibMod.Defibrillator} Description";
                if (texts != null && texts.TryGetValue(key, out var description) && texts.TryGetValue($"{id} Name", out var name))
                {
                    texts[key] = $"{description} Every zap uses up one {name} from your gear.";
                }

                return texts;
            });
        }

        return Task.CompletedTask;
    }
}

[Injectable]
public class DefibRouter(JsonUtil jsonUtil, DefibConfigStore store) : StaticRouter(jsonUtil,
[
    new RouteAction<EmptyRequestData>("/defibrillator/config",
        (_, _, _, _, _) => new ValueTask<string>(jsonUtil.Serialize(store.Config, false) ?? "{}"))
]);
