using System.Reflection;
using ArchipelagoTarkov.Game;
using ArchipelagoTarkov.Session;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.InRaid;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Health;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.Insurance;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.Models.Spt.Servers;

namespace ArchipelagoTarkov.Patches;

/// <summary>Option insurance off: insuring is refused (the screen still works, with the Archipelago trader).</summary>
public class InsurePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        PatchInstaller.Target(typeof(InsuranceController), nameof(InsuranceController.Insure));

    [PatchPrefix]
    public static bool Prefix(MongoId __2, ref ItemEventRouterResponse __result)
    {
        var manager = SessionManager.Instance;
        var session = manager?.Get(__2.ToString());
        if (manager is null || session is null)
        {
            return true;
        }

        lock (session)
        {
            if (session.InsuranceOn)
            {
                return true;
            }
        }

        __result = manager.Refuse(__2, "Insurance is switched off in this Archipelago game (YAML option insurance).");
        return false;
    }
}

/// <summary>Option insurance_price: scales every insurance price for a linked profile.</summary>
public class InsurancePricePatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        PatchInstaller.Target(typeof(InsuranceService), nameof(InsuranceService.GetRoublePriceToInsureItemWithTrader));

    [PatchPostfix]
    public static void Postfix(PmcData? __0, ref double __result)
    {
        if (__0?.Id is not { } id || SessionManager.Instance?.Get(id.ToString()) is not { } session)
        {
            return;
        }

        double factor;
        lock (session)
        {
            factor = session.InsurancePriceFactor;
        }

        if (factor != 1.0)
        {
            __result = Math.Ceiling(__result * factor);
        }
    }
}

/// <summary>Option post_raid_healing off: trader healing (treatment screen, Services) is refused.</summary>
public class HealPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        PatchInstaller.Target(typeof(HealthController), nameof(HealthController.HealthTreatment));

    [PatchPrefix]
    public static bool Prefix(MongoId __2, ref ItemEventRouterResponse __result)
    {
        var manager = SessionManager.Instance;
        var session = manager?.Get(__2.ToString());
        if (manager is null || session is null)
        {
            return true;
        }

        lock (session)
        {
            if (session.HealingOn)
            {
                return true;
            }
        }

        __result = manager.Refuse(__2, "Trader healing is switched off in this Archipelago game (YAML option post_raid_healing).");
        return false;
    }
}

/// <summary>
/// Kit grace raids: SPT removes the equipment of a PMC that died; skipped once when the raid end said so (see
/// <see cref="ApSession.UseKitGrace"/>).
/// </summary>
public class KeepGearPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        PatchInstaller.Target(typeof(InRaidHelper), nameof(InRaidHelper.DeleteInventory));

    [PatchPrefix]
    public static bool Prefix(MongoId __1)
    {
        if (SessionManager.Instance?.Get(__1.ToString()) is not { } session)
        {
            return true;
        }

        lock (session)
        {
            if (!session.KeepGearOnce)
            {
                return true;
            }

            session.KeepGearOnce = false;
            return false;
        }
    }
}

/// <summary>
/// client/hideout/production/recipes: for a linked profile, a recipe that is still a craft check lists the check's
/// Archipelago item (named after what it sends, with the Archipelago icon) as its product.
/// </summary>
public class CraftRecipesPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() =>
        PatchInstaller.Target(typeof(DataCallbacks), nameof(DataCallbacks.GetHideoutProduction));

    [PatchPrefix]
    public static bool Prefix(MongoId __2, ref ValueTask<StreamedJsonBody> __result)
    {
        try
        {
            if (SessionManager.Instance?.CraftRecipesFor(__2) is { } body)
            {
                __result = new ValueTask<StreamedJsonBody>(body);
                return false;
            }
        }
        catch (Exception ex)
        {
            SessionManager.Instance?.LogError($"hideout recipes: {ex}");
        }

        return true;
    }
}
