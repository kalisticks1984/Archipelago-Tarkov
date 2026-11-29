using System.Reflection;
using ArchipelagoTarkov.Ap;
using ArchipelagoTarkov.Data;
using ArchipelagoTarkov.Game;
using ArchipelagoTarkov.Patches;
using ArchipelagoTarkov.State;
using SPTarkov.DI;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Servers;

namespace ArchipelagoTarkov.Session;

/// <summary>Owns every profile's <see cref="ApSession"/>, drives them from the SPT update loop and installs the patches.</summary>
[Injectable(InjectionType.Singleton, OnLoadOrder.PostLoad + 1)]
public class SessionManager(
    ISptLogger<SessionManager> logger,
    GameBridge game,
    ShopRandomizer shops,
    MerchantStock merchant,
    SPTarkov.Server.Core.Models.Spt.Tables.TradersTable traderTable,
    ItemHelper itemHelper,
    SPTarkov.Server.Core.Routers.EventOutputHolder eventOutputHolder,
    SPTarkov.Server.Core.Utils.HttpResponseUtil httpResponseUtil,
    SPTarkov.Server.Core.Utils.Cloners.ICloner cloner,
    SPTarkov.Server.Core.Models.Spt.Tables.HideoutTable hideoutTable,
    CoreConfig coreConfig,
    IReadOnlyList<DependencyInjectionContainer> registrations
) : IOnLoad, IOnUpdate
{
    public static SessionManager? Instance { get; private set; }

    private readonly Dictionary<string, ApSession> _sessions = new();
    private readonly object _lock = new();
    private TarkovData? _data;
    private StateStore? _store;
    private string _modDir = "";
    private bool _loaded;

    public TarkovData Data => _data ?? throw new InvalidOperationException("Archipelago data not loaded");
    public ShopRandomizer Shops => shops;
    public MerchantStock Merchant => merchant;
    public GameBridge Game => game;
    public SPTarkov.Server.Core.Models.Eft.Common.Tables.TraderBase? TraderBase(MongoId traderId) => traderTable.GetTrader(traderId)?.Base;

    /// <summary>
    /// Every hideout craft (not the continuous ones: water collector, bitcoin farm) finishes in a second. Kept up on
    /// every update, as other mods (SVM's production multiplier) may set the times after this one loaded.
    /// </summary>
    private void MakeCraftsInstant()
    {
        foreach (var recipe in hideoutTable.Production?.Recipes ?? [])
        {
            if (recipe.Continuous != true && recipe.ProductionTime is not 1)
            {
                recipe.ProductionTime = 1;
            }
        }
    }

    /// <summary>
    /// The hideout recipes for a linked profile with craft checks: those recipes list the check's Archipelago item as
    /// their product. Null when nothing changes (SPT answers as usual).
    /// </summary>
    public SPTarkov.Server.Core.Models.Spt.Servers.StreamedJsonBody? CraftRecipesFor(MongoId sessionId)
    {
        var session = Get(sessionId.ToString());
        var production = hideoutTable.Production;
        if (session is null || production?.Recipes is null || !LootStandIns.CraftsReady)
        {
            return null;
        }

        var changed = false;
        var recipes = new List<SPTarkov.Server.Core.Models.Eft.Hideout.HideoutProduction>(production.Recipes.Count);
        lock (session)
        {
            foreach (var recipe in production.Recipes)
            {
                if (session.CraftProductShown(recipe.Id.ToString()) is { } standIn)
                {
                    recipes.Add(recipe with { EndProduct = new MongoId(standIn), Count = 1 });
                    changed = true;
                }
                else
                {
                    recipes.Add(recipe);
                }
            }
        }

        return changed ? httpResponseUtil.GetStreamedBody(production with { Recipes = recipes }) : null;
    }

    /// <summary>A copy of a trader assort, to edit without touching SPT's own.</summary>
    public SPTarkov.Server.Core.Models.Eft.Common.Tables.TraderAssort CloneAssort(
        SPTarkov.Server.Core.Models.Eft.Common.Tables.TraderAssort assort) => cloner.Clone(assort)!;

    /// <summary>The response to an inventory action the mod refuses: the game shows the message as an error.</summary>
    public SPTarkov.Server.Core.Models.Eft.ItemEvent.ItemEventRouterResponse Refuse(MongoId sessionId, string message) =>
        httpResponseUtil.AppendErrorToOutput(eventOutputHolder.GetOutput(sessionId), message);

    public void AppendError(SPTarkov.Server.Core.Models.Eft.ItemEvent.ItemEventRouterResponse output, string message) =>
        httpResponseUtil.AppendErrorToOutput(output, message);

    /// <summary>An item template's display name (English locale).</summary>
    public string ItemName(string tpl)
    {
        try
        {
            return itemHelper.GetItemName(new MongoId(tpl));
        }
        catch
        {
            return "container";
        }
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            _modDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Directory.GetCurrentDirectory();
            _data = TarkovData.LoadEmbedded();
            _store = new StateStore(_modDir);

            EnableChatBot();
            PatchInstaller.InstallAll(Log, ResolveRuntimeTypes(PatchInstaller.PatchedTypes));

            lock (_lock)
            {
                foreach (var state in _store.LoadAll())
                {
                    _sessions[state.ProfileId] = CreateSession(state);
                    Contracts.Instance?.Build(state);
                }
            }

            Instance = this;
            _loaded = true;
            // Save everything when the server closes (Ctrl+C or the window being closed).
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();
            logger.Success($"Archipelago for Tarkov loaded ({_data.Quests.Count(q => q.Check)} quest checks, " +
                           $"{_sessions.Count} linked profile{(_sessions.Count == 1 ? "" : "s")}). " +
                           "Message the Archipelago contact in game to connect.");
        }
        catch (Exception ex)
        {
            logger.Error($"Archipelago for Tarkov failed to load: {ex}");
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The classes the DI container really hands out for these SPT types. Another mod can replace an SPT class by
    /// registering a subclass of it; SPT registers types in TypePriority order and the last registration of a
    /// type wins. SPT publishes that registration list, so nothing has to be created to find out.
    /// </summary>
    private Dictionary<Type, Type> ResolveRuntimeTypes(IEnumerable<Type> baseTypes)
    {
        var map = new Dictionary<Type, Type>();
        try
        {
            foreach (var baseType in baseTypes)
            {
                var winner = registrations.LastOrDefault(r => r.Type == baseType)?.ParentType;
                if (winner != null && winner != baseType && baseType.IsAssignableFrom(winner))
                {
                    map[baseType] = winner;
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[Archipelago] could not check for replaced SPT classes: {ex.Message}");
        }

        return map;
    }

    private void EnableChatBot()
    {
        coreConfig.Features.ChatbotFeatures.EnabledBots[GameBridge.ChatBotId] = true;
    }

    // Each profile gets its own name book: two profiles may be linked to different multiworlds.
    private ApSession CreateSession(ProfileState state) =>
        new(state, Data, game, _store!, new NameBook(Path.Combine(_modDir, "cache")), Log);

    private void Log(string message) => logger.Info(message);

    public void LogError(string message) => logger.Error($"[Archipelago] {message}");

    public Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        if (!_loaded)
        {
            return Task.FromResult(true);
        }

        // Another mod may switch insurance off for every trader after this one loaded (SVM does).
        Contracts.Instance?.EnsureServices();
        MakeCraftsInstant();

        List<ApSession> sessions;
        lock (_lock)
        {
            sessions = _sessions.Values.ToList();
        }

        foreach (var session in sessions)
        {
            lock (session)
            {
                try
                {
                    session.Update();
                }
                catch (Exception ex)
                {
                    logger.Error($"[Archipelago] update failed for {session.ProfileId}: {ex}");
                }
            }
        }

        return Task.FromResult(true);
    }

    // ------------------------------------------------------------------ lookups used by patches / chat / router
    public ApSession? Get(string profileId)
    {
        lock (_lock)
        {
            return _sessions.GetValueOrDefault(profileId);
        }
    }

    public ApSession GetOrCreate(string profileId)
    {
        lock (_lock)
        {
            if (!_sessions.TryGetValue(profileId, out var session))
            {
                session = CreateSession(new ProfileState { ProfileId = profileId });
                _sessions[profileId] = session;
            }

            return session;
        }
    }

    public void Remove(string profileId)
    {
        lock (_lock)
        {
            Contracts.Instance?.Remove(profileId);
            if (_sessions.Remove(profileId, out var session))
            {
                lock (session)
                {
                    session.Shutdown();
                }
            }

            _store?.Delete(profileId);
        }
    }

    public string? MapKeyFor(string? locationId)
    {
        if (string.IsNullOrEmpty(locationId) || _data is null)
        {
            return null;
        }

        return _data.MapKeyByLocationId.GetValueOrDefault(locationId);
    }

    /// <summary>Map keys locked for this profile, or null when the profile is not in an Archipelago game.</summary>
    public HashSet<string>? LockedMaps(string profileId)
    {
        var session = Get(profileId);
        if (session is null || _data is null)
        {
            return null;
        }

        lock (session)
        {
            if (!session.Active)
            {
                return null;
            }

            return _data.Maps.Where(m => !session.IsMapUnlocked(m.Key)).Select(m => m.Key).ToHashSet();
        }
    }

    public bool BlocksTraderUnlock(string profileId, string traderId)
    {
        var session = Get(profileId);
        if (session is null || _data is null || traderId == Contracts.TraderId)
        {
            return false;
        }

        if (!_data.TradersById.TryGetValue(traderId, out var trader))
        {
            // Fence, Lightkeeper, Ref, the BTR driver: locked only with Archipelago contracts.
            lock (session)
            {
                return session.Active && session.ContractsMode;
            }
        }

        lock (session)
        {
            return session.Active && (session.ContractsMode || !session.IsTraderUnlocked(trader.Key));
        }
    }

    private int _shutDown;

    public void Shutdown()
    {
        if (Interlocked.Exchange(ref _shutDown, 1) == 1)
        {
            return;
        }

        List<ApSession> sessions;
        lock (_lock)
        {
            sessions = _sessions.Values.ToList();
        }

        foreach (var session in sessions)
        {
            // Never hang the server's exit on a busy session.
            if (!Monitor.TryEnter(session, TimeSpan.FromSeconds(1)))
            {
                continue;
            }

            try
            {
                session.Shutdown();
            }
            catch (Exception ex)
            {
                logger.Error($"[Archipelago] shutdown failed for {session.ProfileId}: {ex.Message}");
            }
            finally
            {
                Monitor.Exit(session);
            }
        }
    }
}
