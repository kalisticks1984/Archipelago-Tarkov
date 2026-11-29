using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ArchipelagoTarkov.Client
{
    /// <summary>
    /// The game keeps a trader's stock until that trader's restock time. When an Archipelago unlock changes the
    /// Archipelago trader's stock in between, the server says so in the poll, and this reloads it the way the shop's own
    /// refresh button does (EFT.Trading.Trader.RefreshAssortment(createIfNotExists: true, ignoreTimeout: true)), so the
    /// shop shows the new stock without a game restart. The game's Trader objects are recorded as the game refreshes
    /// them; found by name, so a game update that renames them only switches this off.
    /// </summary>
    internal static class TraderRefresh
    {
        private static readonly Dictionary<string, object> Traders = new Dictionary<string, object>();
        private static MethodInfo _refresh;
        private static PropertyInfo _id;
        private static BepInEx.Logging.ManualLogSource _log;

        internal static void Hook(Harmony harmony, BepInEx.Logging.ManualLogSource log)
        {
            _log = log;
            try
            {
                var trader = AccessTools.TypeByName("EFT.Trading.Trader");
                _refresh = trader == null ? null : AccessTools.Method(trader, "RefreshAssortment", new[] { typeof(bool), typeof(bool) });
                _id = trader == null ? null : AccessTools.Property(trader, "Id");
                if (_refresh == null || _id == null)
                {
                    log.LogWarning("Archipelago: the game's trader class was not found; the Archipelago trader's new stock shows after a restock or restart.");
                    return;
                }

                harmony.Patch(_refresh, prefix: new HarmonyMethod(typeof(TraderRefresh), nameof(Seen)));
            }
            catch (Exception ex)
            {
                log.LogWarning($"Archipelago: could not hook trader refreshes ({ex.Message}).");
            }
        }

        private static void Seen(object __instance)
        {
            try
            {
                if (_id?.GetValue(__instance, null) is string id)
                {
                    Traders[id] = __instance;
                }
            }
            catch
            {
                // only bookkeeping
            }
        }

        internal static void Refresh(string traderId)
        {
            if (_refresh == null || !Traders.TryGetValue(traderId, out var trader))
            {
                return; // not loaded yet: the game loads it fresh when the shop opens
            }

            try
            {
                _refresh.Invoke(trader, new object[] { true, true });
            }
            catch (Exception ex)
            {
                _log?.LogWarning($"Archipelago: could not refresh the trader's stock ({ex.Message}).");
            }
        }
    }
}
