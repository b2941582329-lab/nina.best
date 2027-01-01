using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Absf.Api;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace AbyssSL;

[HarmonyPatch(typeof(ApiCrypt), "EncryptBody")]
internal static class EncryptBodyPatch
{
    [HarmonyPrefix]
    private static void Prefix(Il2CppStructArray<byte> __0)
    {
        Plugin.EncryptBodyPrefix(__0);
    }
}

/// <summary>
/// Abyss SL probe plugin.
/// - Detects stage result request bodies (stage_results / drop_items) before encryption.
/// - Watches live enemy count through Project.Ingame.CharacterGroup.CountOfAliveEnemies().
/// - Optionally kills the process before the result request is sent when no target id is present.
/// </summary>
[BepInPlugin("abyss.sl", "Abyss SL", "1.9.171")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static string Dir;
    internal static string LogPath;
    internal static bool Enabled = true;
    internal static bool KillEnabled;
    internal static bool NormalSlEnabled = true;
    internal static bool EliteSlEnabled = true;
    internal static bool DumpBody = true;
    internal static bool ExploreProbe;
    internal static bool ExploreSl;
    internal static int ExploreSlMaxAttempts = 30;
    internal static bool KeepGameBehind;
    internal static bool HideGameDuringBoot;
    internal static float AutoClickDelay = 1.0f;
    internal static float ClickDelayTitle = 1.0f;
    internal static float ClickDelayFloor = 1.0f;
    internal static float ClickDelayResume = 1.0f;
    internal static float ClickDelayPopup = 1.0f;
    internal static float ClickDelayResult = 1.0f;
    internal static float ClickDelayNetwork = 1.0f;
    internal static float ClickDelayExplore = 1.0f;
    internal static float FirstClickDelayTitle = 1.0f;
    internal static float FirstClickDelayFloor = 1.0f;
    internal static float FirstClickDelayResume = 1.0f;
    internal static float FirstClickDelayPopup = 1.0f;
    internal static float FirstClickDelayResult = 1.0f;
    internal static float FirstClickDelayNetwork = 1.0f;
    internal static float FirstClickDelayExplore = 1.0f;
    private static readonly Dictionary<string, float> _autoClickLast = new Dictionary<string, float>();
    private static readonly Dictionary<string, float> _autoClickFirstSeen = new Dictionary<string, float>();
    private static float _lastAnyAutoClick = -999f;
    internal static bool CaptureErrorPopups;
    internal static float PollInterval = 0.5f;
    internal static bool AutoClimb = true;
    internal static bool AutoBurnTickets = true;
    internal static bool AutoAbyssSkip;
    internal static bool AutoAbyssCodeNormal = true;
    internal static bool AutoAbyssCodeDebuff = true;
    internal static bool AutoEnterAbyss = true;
    internal static bool AutoEnterOldAbyss = true;
    internal static bool AutoEnterNewAbyss = true;
    internal static bool AvoidSecretTreasure = true;
    internal static bool PreferStrongEnemyRoute;
    internal static bool AutoNavigateAbyssEntry = true;
    internal static bool AutoNetherPartyChallenge = true;
    internal static bool AutoClickEnabled = true;
    internal static int NewAbyssDifficulty = 1;
    internal static int NewAbyssFloorsPerRun = 10;
    internal static bool NewAbyssFloorCapEnabled = true;
    internal static int OldAbyssFloorsPerRun = 10;
    internal static bool OldAbyssFloorCapEnabled = true;
    internal static bool AutoUseLostSignal = true;
    internal static bool AutoResumeBattle = true;
    internal static bool AutoTitleStart;
    internal static bool AutoSkipTitleMovie = true;
    internal static bool AutoRelaunch = true;
    internal static bool AutoNetworkRetry = true;
    internal static float NetworkRetryDelay = 15f;
    internal static float TitleLoadTimeout = 90f;
    internal static float SoundCautionKillTimeout = 30f;
    internal static float TitleFocusNudgeSeconds = 20f;
    internal static volatile bool NetworkErrorSignal;
    internal static volatile string NetworkErrorSignalText;
    internal static volatile bool PopupRetryPending;
    internal static volatile float PopupRetryAt;
    internal static volatile string PopupRetryText;
    internal static volatile int PopupRetrySerial;
    internal static string DmmPlayUrl = "dmmgameplayer://play/ACL/dotabyss_x_cl/cl/win";
    internal static bool InRunSl;
    internal static float SlDelay = 1.0f;
    internal static bool InNetherRun;
    internal static Project.Master.NetherType CurrentNetherType;
    internal static bool CurrentNetherTypeKnown;
    internal static int CurrentTreasureKey;
    internal static bool CurrentFloorIsElite;
    internal static bool EventSpecialBattleActive;
    internal static bool EventDamageTestActive;
    internal static bool SoftRebootPending;
    internal static bool WaitingForResumedBattle;
    internal static bool IsGameStopRequested()
    {
        try { return File.Exists(Path.Combine(Dir, "game_stop.flag")); }
        catch { return false; }
    }
    internal static readonly HashSet<long> TargetIds = new();
    internal static readonly HashSet<long> NormalTargetIds = new();
    internal static readonly HashSet<long> EliteTargetIds = new();
    internal static readonly HashSet<long> ExploreTargetIds = new();
    internal static bool IsTargetContent(long contentId)
    {
        HashSet<long> set = (CurrentFloorIsElite || EventSpecialBattleActive) ? EliteTargetIds : NormalTargetIds;
        return set.Contains(contentId);
    }

    internal static bool IsCurrentSlEnabled()
    {
        if (EventDamageTestActive) return false;
        return (CurrentFloorIsElite || EventSpecialBattleActive)
            ? EliteSlEnabled
            : NormalSlEnabled;
    }
    internal static readonly object LogLock = new();
    internal static readonly Dictionary<long, DropRecord> DropMap = new();
    internal static readonly object DropLock = new();
    private static DateTime _configLastWriteUtc;
    private static long _configLength;
    private static int _instanceCheckRunning;
    internal static bool TargetGainedThisBattle;
    internal static bool BattleCompletePending;
    internal static float BattleCompleteAt;
    internal static bool BattleResultRecorded;

    // 鉴定透镜「装备」 + 浸食ナゾの袋ランク5 弓/銃/杖 的金(3)/红(4)品质
    private static readonly long[] DefaultTargets = { 110001, 210324, 210334, 210325, 210335, 210326, 210336 };

    public override void Load()
    {
        Logger = Log;
        Dir = Path.Combine(Paths.PluginPath, "AbyssSL");
        Directory.CreateDirectory(Dir);
        LogPath = Path.Combine(Dir, "sl_log.txt");
        KillOlderGameClients();
        LoadConfig();
        NoteConfigFileState();
        DropStatsTracker.Initialize(Dir);
        BepConsoleBridge.Initialize();
        try
        {
            UnityEngine.Application.runInBackground = true;
            WriteLog("RUN_IN_BACKGROUND set=true");
        }
        catch (Exception e)
        {
            Logger.LogWarning("runInBackground: " + e.Message);
        }
        WindowRearranger.Begin(KeepGameBehind);
        if (HideGameDuringBoot && !AutoPilot.IsTitleUiVisible())
            WindowRearranger.StartBootCloak();

        Logger.LogInfo($"AbyssSL 1.9.171 loaded; dir={Dir}; enabled={Enabled}; kill={KillEnabled}; normalSl={NormalSlEnabled}; eliteSl={EliteSlEnabled}; autoClimb={AutoClimb}; autoResumeBattle={AutoResumeBattle}; autoTitleStart={AutoTitleStart}; autoRelaunch={AutoRelaunch}; autoNetworkRetry={AutoNetworkRetry}; networkRetryDelay={NetworkRetryDelay:F1}; titleLoadTimeout={TitleLoadTimeout:F0}; difficulty={NewAbyssDifficulty}; route={(PreferStrongEnemyRoute ? "strong" : "combat")}; dmmPlayUrl={DmmPlayUrl}; targets={string.Join(",", TargetIds)}");
        if (!Enabled) return;

        try
        {
            BepInEx.Logging.Logger.Listeners.Add(new NetworkErrorLogListener());
            Logger.LogInfo("network-error log listener attached");
        }
        catch (Exception e) { Logger.LogWarning("network-error listener: " + e.Message); }

        var h = new Harmony("abyss.sl");

        try
        {
            var target = typeof(Absf.Api.ApiCrypt).GetMethod("EncryptBody", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
            if (target != null)
            {
                var prefix = typeof(EncryptBodyPatch).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
                h.Patch(target, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("patched Absf.Api.ApiCrypt.EncryptBody");
            }
            else Logger.LogError("EncryptBody method not found");
        }
        catch (Exception e) { Logger.LogError("patch EncryptBody: " + e); }

        try
        {
            var dropTarget = typeof(Project.Ingame.DropItemSpawner).GetMethod("InstantiateDropItem", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (dropTarget != null)
            {
                var prefix = typeof(SpawnDropPatch).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
                h.Patch(dropTarget, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("patched DropItemSpawner.InstantiateDropItem");
            }
            else Logger.LogError("InstantiateDropItem not found");
        }
        catch (Exception e) { Logger.LogError("patch InstantiateDropItem: " + e); }

        try
        {
            var gainTarget = typeof(Project.Ingame.DropContentLogListView).GetMethod("OnGainContent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (gainTarget != null)
            {
                var prefix = typeof(GainMessagePatch).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
                h.Patch(gainTarget, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("patched DropContentLogListView.OnGainContent");
            }
            else Logger.LogError("OnGainContent not found");
        }
        catch (Exception e) { Logger.LogError("patch OnGainContent: " + e); }

        try
        {
            var topRight = typeof(Project.Ingame.TopRightView);
            foreach (var methodName in new[] { "_InitializeWithDeferredPopups_b__29_4", "_InitializeWithDeferredPopups_b__29_6" })
            {
                var m = topRight.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (m != null)
                {
                    var prefixType = methodName.EndsWith("_4") ? typeof(GainMessageTopRight4Patch) : typeof(GainMessageTopRight6Patch);
                    var prefix = prefixType.GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
                    h.Patch(m, prefix: new HarmonyMethod(prefix));
                    Logger.LogInfo("patched TopRightView." + methodName);
                }
            }
        }
        catch (Exception e) { Logger.LogWarning("patch TopRightView: " + e.Message); }

        try
        {
            var completePrefix = typeof(BattleCompletePatch).GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static);
            TryPatchBattleComplete(h, typeof(Project.Ingame.Exploration.AreaState.SimpleBattleArea), "Behaviour", "OnCompleteBattle", completePrefix);
            TryPatchBattleComplete(h, typeof(Project.Ingame.Exploration.AreaState.BossBattleArea), "RunningBehaviour", "OnCompleteBattle", completePrefix);
        }
        catch (Exception e) { Logger.LogWarning("patch battle complete: " + e.Message); }

        if (!CaptureErrorPopups)
        {
            Logger.LogInfo("error popup capture hooks disabled");
        }
        else
        try
        {
            var prefix = typeof(ErrorPopupCapturePatch).GetMethod("Prefix", BindingFlags.Public | BindingFlags.Static);
            var asyncTarget = AccessTools.Method(typeof(Project.ExceptionService), "Project_IExceptionService_RequestErrorPopupAsync");
            if (asyncTarget != null)
            {
                h.Patch(asyncTarget, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("patched error popup capture async");
            }
            else Logger.LogWarning("error popup async method not found");
            var syncTarget = AccessTools.Method(typeof(Project.ExceptionService), "Project_IExceptionService_RequestErrorPopup");
            if (syncTarget != null)
            {
                h.Patch(syncTarget, prefix: new HarmonyMethod(prefix));
                Logger.LogInfo("patched error popup capture sync");
            }
            else Logger.LogWarning("error popup sync method not found");
            var timeoutPrefix = typeof(ErrorPopupCapturePatch).GetMethod("TimeoutPrefix", BindingFlags.Public | BindingFlags.Static);
            var timeoutTarget = AccessTools.Method(typeof(Project.ExceptionService), "ShowApiClientTimeoutRetryOnlyPopupAsync");
            if (timeoutTarget != null)
            {
                h.Patch(timeoutTarget, prefix: new HarmonyMethod(timeoutPrefix));
                Logger.LogInfo("patched api client timeout popup capture");
            }
            else Logger.LogWarning("api client timeout popup method not found");
        }
        catch (Exception e) { Logger.LogError("patch error popup capture: " + e); }

        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<BattleMonitorBehaviour>();
            var go = new UnityEngine.GameObject("AbyssSL_BattleMonitor");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<BattleMonitorBehaviour>();
            Logger.LogInfo("battle monitor attached");
        }
        catch (Exception e) { Logger.LogError("monitor attach: " + e); }

        NinaDesktopPet.Start(Dir, Logger);

        WriteLog("=== AbyssSL 1.9.171 start, autoClimb=" + AutoClimb + ", autoResumeBattle=" + AutoResumeBattle + ", autoTitleStart=" + AutoTitleStart + ", autoRelaunch=" + AutoRelaunch + ", autoNetworkRetry=" + AutoNetworkRetry + ", networkRetryDelay=" + NetworkRetryDelay.ToString("F1") + ", titleLoadTimeout=" + TitleLoadTimeout.ToString("F0") + ", difficulty=" + NewAbyssDifficulty + ", route=" + (PreferStrongEnemyRoute ? "strong" : "combat") + ", normalSl=" + NormalSlEnabled + ", eliteSl=" + EliteSlEnabled + ", targets=" + string.Join(",", TargetIds) + " ===");
    }

    private static void LoadConfig()
    {
        var p = Path.Combine(Dir, "config.json");
        if (!File.Exists(p))
        {
            File.WriteAllText(p, "{\n  \"enabled\": true,\n  \"kill\": false,\n  \"autoClimb\": true,\n  \"autoBurnTickets\": true,\n  \"autoAbyssSkip\": false,\n  \"autoAbyssCodeNormal\": true,\n  \"autoAbyssCodeDebuff\": true,\n  \"autoEnterAbyss\": true,\n  \"autoEnterOldAbyss\": true,\n  \"autoEnterNewAbyss\": true,\n  \"avoidSecretTreasure\": true,\n  \"autoNavigateAbyssEntry\": true,\n  \"autoNetherPartyChallenge\": true,\n  \"autoClickEnabled\": true,\n  \"newAbyssDifficulty\": 1,\n  \"newAbyssFloorsPerRun\": 10,\n  \"autoResumeBattle\": true,\n  \"autoTitleStart\": false,\n  \"autoSkipTitleMovie\": true,\n  \"autoRelaunch\": true,\n  \"autoNetworkRetry\": true,\n  \"networkRetryDelaySeconds\": 15.0,\n  \"titleLoadTimeoutSeconds\": 90.0,\n  \"titleFocusNudgeSeconds\": 20.0,\n  \"dmmPlayUrl\": \"dmmgameplayer://play/ACL/dotabyss_x_cl/cl/win\",\n  \"showNinaPet\": true,\n  \"ninaCloseWithGame\": false,\n  \"ninaSummonHotkey\": \"Ctrl+Alt+P\",\n  \"ninaScale\": 1.0,\n  \"inRunSl\": false,\n  \"slDelaySeconds\": 1.0,\n  \"targetContentIds\": [110001, 210324, 210334, 210325, 210335, 210326, 210336],\n  \"targetId\": 110001,\n  \"targetIds\": [],\n  \"exploreTargetContentIds\": [],\n  \"dumpBody\": false,\n  \"exploreProbe\": false,\n  \"exploreSl\": false,\n  \"exploreSlMaxAttempts\": 30,\n  \"keepGameBehind\": false,\n  \"hideGameDuringBoot\": false,\n  \"autoClickDelaySeconds\": 1.0,\n  \"clickDelayTitleSeconds\": 1.0,\n  \"clickDelayFloorSeconds\": 1.0,\n  \"clickDelayResumeSeconds\": 1.0,\n  \"clickDelayPopupSeconds\": 1.0,\n  \"clickDelayResultSeconds\": 1.0,\n  \"clickDelayNetworkSeconds\": 1.0,\n  \"clickDelayExploreSeconds\": 1.0,\n  \"firstClickDelayTitleSeconds\": 1.0,\n  \"firstClickDelayFloorSeconds\": 1.0,\n  \"firstClickDelayResumeSeconds\": 1.0,\n  \"firstClickDelayPopupSeconds\": 1.0,\n  \"firstClickDelayResultSeconds\": 1.0,\n  \"firstClickDelayNetworkSeconds\": 1.0,\n  \"firstClickDelayExploreSeconds\": 1.0,\n  \"captureErrorPopups\": false,\n  \"pollInterval\": 0.5\n}");
            foreach (var id in DefaultTargets) TargetIds.Add(id);
            NormalTargetIds.Clear();
            EliteTargetIds.Clear();
            foreach (var id in DefaultTargets)
            {
                NormalTargetIds.Add(id);
                EliteTargetIds.Add(id);
            }
            KillEnabled = false;
            NormalSlEnabled = true;
            EliteSlEnabled = true;
            DumpBody = false;
            Enabled = true;
            return;
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(p));
            var root = doc.RootElement;
            TargetIds.Clear();
            NormalTargetIds.Clear();
            EliteTargetIds.Clear();
            ExploreTargetIds.Clear();
            NormalSlEnabled = true;
            EliteSlEnabled = true;
            PreferStrongEnemyRoute = false;
            if (root.TryGetProperty("enabled", out var en) && (en.ValueKind == JsonValueKind.True || en.ValueKind == JsonValueKind.False))
                Enabled = en.GetBoolean();
            if (root.TryGetProperty("kill", out var k) && (k.ValueKind == JsonValueKind.True || k.ValueKind == JsonValueKind.False))
                KillEnabled = k.GetBoolean();
            if (root.TryGetProperty("normalSlEnabled", out var nsle) && (nsle.ValueKind == JsonValueKind.True || nsle.ValueKind == JsonValueKind.False))
                NormalSlEnabled = nsle.GetBoolean();
            if (root.TryGetProperty("eliteSlEnabled", out var esle) && (esle.ValueKind == JsonValueKind.True || esle.ValueKind == JsonValueKind.False))
                EliteSlEnabled = esle.GetBoolean();
            if (root.TryGetProperty("dumpBody", out var db) && (db.ValueKind == JsonValueKind.True || db.ValueKind == JsonValueKind.False))
                DumpBody = db.GetBoolean();
            if (root.TryGetProperty("exploreProbe", out var ep) && (ep.ValueKind == JsonValueKind.True || ep.ValueKind == JsonValueKind.False))
                ExploreProbe = ep.GetBoolean();
            if (root.TryGetProperty("exploreSl", out var es) && (es.ValueKind == JsonValueKind.True || es.ValueKind == JsonValueKind.False))
                ExploreSl = es.GetBoolean();
            if (root.TryGetProperty("exploreSlMaxAttempts", out var esma) && esma.TryGetInt32(out var esmai))
                ExploreSlMaxAttempts = Math.Max(1, esmai);
            if (root.TryGetProperty("keepGameBehind", out var kgb) && (kgb.ValueKind == JsonValueKind.True || kgb.ValueKind == JsonValueKind.False))
                KeepGameBehind = kgb.GetBoolean();
            if (root.TryGetProperty("hideGameDuringBoot", out var hgb) && (hgb.ValueKind == JsonValueKind.True || hgb.ValueKind == JsonValueKind.False))
                HideGameDuringBoot = hgb.GetBoolean();
            if (root.TryGetProperty("autoClickDelaySeconds", out var acd) && acd.TryGetDouble(out var acdd))
                AutoClickDelay = (float)Math.Max(0.1, acdd);
            ClickDelayTitle = AutoClickDelay;
            ClickDelayFloor = AutoClickDelay;
            ClickDelayResume = AutoClickDelay;
            ClickDelayPopup = AutoClickDelay;
            ClickDelayResult = AutoClickDelay;
            ClickDelayNetwork = AutoClickDelay;
            ClickDelayExplore = AutoClickDelay;
            if (root.TryGetProperty("clickDelayTitleSeconds", out var cdt) && cdt.TryGetDouble(out var cdtd))
                ClickDelayTitle = (float)Math.Max(0.1, cdtd);
            if (root.TryGetProperty("clickDelayFloorSeconds", out var cdf) && cdf.TryGetDouble(out var cdfd))
                ClickDelayFloor = (float)Math.Max(0.1, cdfd);
            if (root.TryGetProperty("clickDelayResumeSeconds", out var cdr) && cdr.TryGetDouble(out var cdrd))
                ClickDelayResume = (float)Math.Max(0.1, cdrd);
            if (root.TryGetProperty("clickDelayPopupSeconds", out var cdp) && cdp.TryGetDouble(out var cdpd))
                ClickDelayPopup = (float)Math.Max(0.1, cdpd);
            if (root.TryGetProperty("clickDelayResultSeconds", out var cdres) && cdres.TryGetDouble(out var cdresd))
                ClickDelayResult = (float)Math.Max(0.1, cdresd);
            if (root.TryGetProperty("clickDelayNetworkSeconds", out var cdn) && cdn.TryGetDouble(out var cdnd))
                ClickDelayNetwork = (float)Math.Max(0.1, cdnd);
            if (root.TryGetProperty("clickDelayExploreSeconds", out var cde) && cde.TryGetDouble(out var cded))
                ClickDelayExplore = (float)Math.Max(0.1, cded);
            if (root.TryGetProperty("firstClickDelayTitleSeconds", out var fdt) && fdt.TryGetDouble(out var fdtd))
                FirstClickDelayTitle = (float)Math.Max(0.0, fdtd);
            if (root.TryGetProperty("firstClickDelayFloorSeconds", out var fdf) && fdf.TryGetDouble(out var fdfd))
                FirstClickDelayFloor = (float)Math.Max(0.0, fdfd);
            if (root.TryGetProperty("firstClickDelayResumeSeconds", out var fdr) && fdr.TryGetDouble(out var fdrd))
                FirstClickDelayResume = (float)Math.Max(0.0, fdrd);
            if (root.TryGetProperty("firstClickDelayPopupSeconds", out var fdp) && fdp.TryGetDouble(out var fdpd))
                FirstClickDelayPopup = (float)Math.Max(0.0, fdpd);
            if (root.TryGetProperty("firstClickDelayResultSeconds", out var fdres) && fdres.TryGetDouble(out var fdresd))
                FirstClickDelayResult = (float)Math.Max(0.0, fdresd);
            if (root.TryGetProperty("firstClickDelayNetworkSeconds", out var fdn) && fdn.TryGetDouble(out var fdnd))
                FirstClickDelayNetwork = (float)Math.Max(0.0, fdnd);
            if (root.TryGetProperty("firstClickDelayExploreSeconds", out var fde) && fde.TryGetDouble(out var fded))
                FirstClickDelayExplore = (float)Math.Max(0.0, fded);
            if (root.TryGetProperty("captureErrorPopups", out var cep) && (cep.ValueKind == JsonValueKind.True || cep.ValueKind == JsonValueKind.False))
                CaptureErrorPopups = cep.GetBoolean();
            if (root.TryGetProperty("autoClimb", out var ac) && (ac.ValueKind == JsonValueKind.True || ac.ValueKind == JsonValueKind.False))
                AutoClimb = ac.GetBoolean();
            if (root.TryGetProperty("autoBurnTickets", out var abt) && (abt.ValueKind == JsonValueKind.True || abt.ValueKind == JsonValueKind.False))
                AutoBurnTickets = abt.GetBoolean();
            if (root.TryGetProperty("autoAbyssSkip", out var aas) && (aas.ValueKind == JsonValueKind.True || aas.ValueKind == JsonValueKind.False))
                AutoAbyssSkip = aas.GetBoolean();
            if (root.TryGetProperty("autoAbyssCodeNormal", out var aacn) && (aacn.ValueKind == JsonValueKind.True || aacn.ValueKind == JsonValueKind.False))
                AutoAbyssCodeNormal = aacn.GetBoolean();
            if (root.TryGetProperty("autoAbyssCodeDebuff", out var aacd) && (aacd.ValueKind == JsonValueKind.True || aacd.ValueKind == JsonValueKind.False))
                AutoAbyssCodeDebuff = aacd.GetBoolean();
            if (root.TryGetProperty("autoEnterAbyss", out var aea) && (aea.ValueKind == JsonValueKind.True || aea.ValueKind == JsonValueKind.False))
            {
                AutoEnterAbyss = aea.GetBoolean();
                AutoEnterOldAbyss = AutoEnterAbyss;
                AutoEnterNewAbyss = AutoEnterAbyss;
            }
            if (root.TryGetProperty("autoEnterOldAbyss", out var aeoa) && (aeoa.ValueKind == JsonValueKind.True || aeoa.ValueKind == JsonValueKind.False))
                AutoEnterOldAbyss = aeoa.GetBoolean();
            if (root.TryGetProperty("autoEnterNewAbyss", out var aena) && (aena.ValueKind == JsonValueKind.True || aena.ValueKind == JsonValueKind.False))
                AutoEnterNewAbyss = aena.GetBoolean();
            if (root.TryGetProperty("avoidSecretTreasure", out var ast) && (ast.ValueKind == JsonValueKind.True || ast.ValueKind == JsonValueKind.False))
                AvoidSecretTreasure = ast.GetBoolean();
            if (root.TryGetProperty("preferStrongEnemyRoute", out var pser) && (pser.ValueKind == JsonValueKind.True || pser.ValueKind == JsonValueKind.False))
                PreferStrongEnemyRoute = pser.GetBoolean();
            if (root.TryGetProperty("autoNavigateAbyssEntry", out var anae) && (anae.ValueKind == JsonValueKind.True || anae.ValueKind == JsonValueKind.False))
                AutoNavigateAbyssEntry = anae.GetBoolean();
            if (root.TryGetProperty("autoNetherPartyChallenge", out var anpc) && (anpc.ValueKind == JsonValueKind.True || anpc.ValueKind == JsonValueKind.False))
                AutoNetherPartyChallenge = anpc.GetBoolean();
            if (root.TryGetProperty("autoClickEnabled", out var ace) && (ace.ValueKind == JsonValueKind.True || ace.ValueKind == JsonValueKind.False))
                AutoClickEnabled = ace.GetBoolean();
            if (root.TryGetProperty("newAbyssDifficulty", out var nad) && nad.TryGetInt32(out var nadi))
                NewAbyssDifficulty = nadi < 1 ? 1 : nadi;
            if (root.TryGetProperty("newAbyssFloorsPerRun", out var naf) && naf.TryGetInt32(out var nafi))
                NewAbyssFloorsPerRun = nafi < 0 ? 0 : nafi;
            if (root.TryGetProperty("newAbyssFloorCapEnabled", out var nfce)
                && (nfce.ValueKind == JsonValueKind.True || nfce.ValueKind == JsonValueKind.False))
                NewAbyssFloorCapEnabled = nfce.GetBoolean();
            if (root.TryGetProperty("oldAbyssFloorsPerRun", out var oaf) && oaf.TryGetInt32(out var oafi))
                OldAbyssFloorsPerRun = oafi < 0 ? 0 : oafi;
            if (root.TryGetProperty("oldAbyssFloorCapEnabled", out var oafce)
                && (oafce.ValueKind == JsonValueKind.True || oafce.ValueKind == JsonValueKind.False))
                OldAbyssFloorCapEnabled = oafce.GetBoolean();
            if (root.TryGetProperty("autoUseLostSignal", out var auls)
                && (auls.ValueKind == JsonValueKind.True || auls.ValueKind == JsonValueKind.False))
                AutoUseLostSignal = auls.GetBoolean();
            if (root.TryGetProperty("autoResumeBattle", out var ar) && (ar.ValueKind == JsonValueKind.True || ar.ValueKind == JsonValueKind.False))
                AutoResumeBattle = ar.GetBoolean();
            if (root.TryGetProperty("autoTitleStart", out var ats) && (ats.ValueKind == JsonValueKind.True || ats.ValueKind == JsonValueKind.False))
                AutoTitleStart = ats.GetBoolean();
            if (root.TryGetProperty("autoSkipTitleMovie", out var astm) && (astm.ValueKind == JsonValueKind.True || astm.ValueKind == JsonValueKind.False))
                AutoSkipTitleMovie = astm.GetBoolean();
            if (root.TryGetProperty("autoRelaunch", out var al) && (al.ValueKind == JsonValueKind.True || al.ValueKind == JsonValueKind.False))
                AutoRelaunch = al.GetBoolean();
            if (root.TryGetProperty("autoNetworkRetry", out var anr) && (anr.ValueKind == JsonValueKind.True || anr.ValueKind == JsonValueKind.False))
                AutoNetworkRetry = anr.GetBoolean();
            if (root.TryGetProperty("networkRetryDelaySeconds", out var nrd) && nrd.TryGetDouble(out var nrdd))
                NetworkRetryDelay = (float)Math.Max(1.0, nrdd);
            if (root.TryGetProperty("titleLoadTimeoutSeconds", out var tlt) && tlt.TryGetDouble(out var tltd))
                TitleLoadTimeout = (float)Math.Max(10.0, tltd);
            if (root.TryGetProperty("soundCautionKillTimeoutSeconds", out var sct) && sct.TryGetDouble(out var sctd))
                SoundCautionKillTimeout = (float)Math.Max(5.0, Math.Min(300.0, sctd));
            if (root.TryGetProperty("titleFocusNudgeSeconds", out var tfn) && tfn.TryGetDouble(out var tfnd))
                TitleFocusNudgeSeconds = (float)Math.Max(0.0, tfnd);
            if (root.TryGetProperty("dmmPlayUrl", out var du) && du.ValueKind == JsonValueKind.String)
            {
                var s = du.GetString();
                if (!string.IsNullOrWhiteSpace(s)) DmmPlayUrl = s;
            }
            if (root.TryGetProperty("inRunSl", out var sl) && (sl.ValueKind == JsonValueKind.True || sl.ValueKind == JsonValueKind.False))
                InRunSl = sl.GetBoolean();
            if (root.TryGetProperty("slDelaySeconds", out var sd) && sd.TryGetDouble(out var sdd))
                SlDelay = (float)Math.Max(0.1, sdd);
            if (root.TryGetProperty("pollInterval", out var pi) && pi.TryGetDouble(out var d))
                PollInterval = (float)Math.Max(0.1, d);
            if (root.TryGetProperty("targetContentIds", out var tcs) && tcs.ValueKind == JsonValueKind.Array)
                foreach (var x in tcs.EnumerateArray())
                    if (x.TryGetInt64(out var v)) TargetIds.Add(v);
            if (root.TryGetProperty("targetId", out var tid) && tid.TryGetInt64(out var t))
                TargetIds.Add(t);
            if (root.TryGetProperty("targetIds", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var x in arr.EnumerateArray())
                    if (x.TryGetInt64(out var v)) TargetIds.Add(v);
            bool hasNormalTargetKey = root.TryGetProperty("normalTargetContentIds", out var ntc)
                && ntc.ValueKind == JsonValueKind.Array;
            if (hasNormalTargetKey)
                foreach (var x in ntc.EnumerateArray())
                    if (x.TryGetInt64(out var v)) NormalTargetIds.Add(v);
            bool hasEliteTargetKey = root.TryGetProperty("eliteTargetContentIds", out var eitc)
                && eitc.ValueKind == JsonValueKind.Array;
            if (hasEliteTargetKey)
                foreach (var x in eitc.EnumerateArray())
                    if (x.TryGetInt64(out var v)) EliteTargetIds.Add(v);
            if (root.TryGetProperty("exploreTargetContentIds", out var etc) && etc.ValueKind == JsonValueKind.Array)
                foreach (var x in etc.EnumerateArray())
                    if (x.TryGetInt64(out var v)) ExploreTargetIds.Add(v);
            if (TargetIds.Count == 0) foreach (var id in DefaultTargets) TargetIds.Add(id);
            if (!hasNormalTargetKey) NormalTargetIds.UnionWith(TargetIds);
            if (!hasEliteTargetKey) EliteTargetIds.UnionWith(TargetIds);
            TargetIds.Clear();
            TargetIds.UnionWith(NormalTargetIds);
            TargetIds.UnionWith(EliteTargetIds);
        }
        catch (Exception e) { Logger.LogWarning("config: " + e.Message); }
    }

    private static void NoteConfigFileState()
    {
        try
        {
            var p = Path.Combine(Dir, "config.json");
            if (File.Exists(p))
            {
                var info = new FileInfo(p);
                _configLastWriteUtc = info.LastWriteTimeUtc;
                _configLength = info.Length;
            }
        }
        catch { }
    }

    internal static void MaybeReloadConfig()
    {
        try
        {
            var p = Path.Combine(Dir, "config.json");
            if (!File.Exists(p)) return;
            var info = new FileInfo(p);
            if (info.LastWriteTimeUtc == _configLastWriteUtc && info.Length == _configLength) return;

            string text = File.ReadAllText(p);
            using (JsonDocument.Parse(text)) { }
            LoadConfig();
            WindowRearranger.Begin(KeepGameBehind);
            _configLastWriteUtc = info.LastWriteTimeUtc;
            _configLength = info.Length;
            WriteLog("CONFIG_RELOADED targets=" + string.Join(",", TargetIds) + " autoClimb=" + AutoClimb
                    + " autoNetworkRetry=" + AutoNetworkRetry + " kill=" + KillEnabled
                    + " difficulty=" + NewAbyssDifficulty
                    + " route=" + (PreferStrongEnemyRoute ? "strong" : "combat")
                    + " normalSl=" + NormalSlEnabled + " eliteSl=" + EliteSlEnabled);
            Logger.LogInfo("CONFIG_RELOADED targets=" + string.Join(",", TargetIds));
        }
        catch (Exception e)
        {
            Logger.LogWarning("config reload: " + e.Message);
        }
    }

    public static void WriteLog(string line)
    {
        try
        {
            if (!AutoClickEnabled && line != null && line.StartsWith("AUTO_CLICK_WAIT"))
                return;
            string s = $"{DateTime.Now:HH:mm:ss.fff} {line}";
            lock (LogLock) File.AppendAllText(LogPath, s + Environment.NewLine);
            Logger.LogInfo(line);
        }
        catch { }
    }

    internal static bool TryAutoClick(string action = "popup", string appearKey = null, bool ignoreMasterSwitch = false)
    {
        if (!AutoClickEnabled && !ignoreMasterSwitch) return false;
        float delay;
        float firstDelay;
        switch (action)
        {
            case "title": delay = ClickDelayTitle; firstDelay = FirstClickDelayTitle; break;
            case "title_skip": delay = ClickDelayTitle; firstDelay = 0f; break;
            case "abyss": delay = 5f; firstDelay = 0f; break;
            case "abyss_entry": delay = 10f; firstDelay = 0f; break;
            case "abyss_home": delay = 15f; firstDelay = 0f; break;
            case "floor": delay = ClickDelayFloor; firstDelay = FirstClickDelayFloor; break;
            case "resume": delay = ClickDelayResume; firstDelay = FirstClickDelayResume; break;
            case "popup": delay = ClickDelayPopup; firstDelay = FirstClickDelayPopup; break;
            case "result": delay = ClickDelayResult; firstDelay = FirstClickDelayResult; break;
            case "network": delay = ClickDelayNetwork; firstDelay = FirstClickDelayNetwork; break;
            case "explore": delay = ClickDelayExplore; firstDelay = FirstClickDelayExplore; break;
            default: delay = AutoClickDelay; firstDelay = 0f; break;
        }
        // Keep every automatic button action at least three seconds apart.
        if (delay < 3f) delay = 3f;
        float now = UnityEngine.Time.unscaledTime;
        if (!string.IsNullOrEmpty(appearKey) && firstDelay > 0f)
        {
            string key = action + "|" + appearKey;
            float firstSeen;
            if (!_autoClickFirstSeen.TryGetValue(key, out firstSeen))
            {
                _autoClickFirstSeen[key] = now;
                return false;
            }
            if (now - firstSeen < firstDelay) return false;
        }
        float last;
        if (_autoClickLast.TryGetValue(action, out last) && now - last < delay) return false;
        float globalDelay = action == "abyss_home" ? 15f
            : action == "abyss_entry" ? 10f
            : action == "abyss" ? 5f : 3f;
        if (now - _lastAnyAutoClick < globalDelay) return false;
        _autoClickLast[action] = now;
        _lastAnyAutoClick = now;
        return true;
    }

    internal static void SignalNinaBattleStart()
    {
        try
        {
            File.WriteAllText(Path.Combine(Dir, "nina_battle.txt"), DateTime.UtcNow.Ticks.ToString());
        }
        catch { }
    }

    internal static void OnGameErrorPopup(object[] args)
    {
        try
        {
            object param = args != null && args.Length > 0 ? args[0] : null;
            if (param == null)
            {
                WriteLog("ERROR_POPUP no_param");
                return;
            }

            string code = ReadPopupField(param, "errorCode");
            string title = ReadPopupField(param, "title");
            string message = ReadPopupField(param, "message");
            string confirm = ReadPopupField(param, "confirmText");
            string retry = ReadPopupField(param, "retryOnConfirm");
            string hide = ReadPopupField(param, "hideAllButtons");
            string line = "ERROR_POPUP errorCode=" + code
                + " title=" + title
                + " message=" + message
                + " confirm=" + confirm
                + " retryOnConfirm=" + retry
                + " hideAllButtons=" + hide;
            if (line.Length > 1200) line = line.Substring(0, 1200) + "...";
            WriteLog(line);

            string all = (title + " " + message).ToLowerInvariant();
            bool network = code == "-101" || code == "101" || code == "310100"
                || all.Contains("通信") || all.Contains("接続") || all.Contains("タイムアウト")
                || all.Contains("混み合") || all.Contains("timeout") || all.Contains("network");
            bool retryable = retry.Equals("true", StringComparison.OrdinalIgnoreCase)
                || retry.Equals("1", StringComparison.OrdinalIgnoreCase);
            bool waf = code == "403" || all.Contains("403") || all.Contains("forbidden")
                || all.Contains("waf") || all.Contains("captcha") || all.Contains("キャプチャ");
            bool code16 = code == "16" || all.Contains("error code: 16") || all.Contains("error code 16");
            bool confirmOk = confirm.IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0
                || confirm.Contains("确认") || confirm.Contains("確定");

            if (waf)
            {
                WriteLog("ERROR_POPUP_CLASS waf_or_403");
            }
            else if (network || retryable || code16 || confirmOk)
            {
                NetworkErrorSignal = false;
                NetworkErrorSignalText = null;
                PopupRetryText = line;
                PopupRetryAt = UnityEngine.Time.unscaledTime;
                PopupRetrySerial++;
                PopupRetryPending = true;
                WriteLog("ERROR_POPUP_CLASS "
                    + (network ? "network" : retryable ? "retryable" : code16 ? "error16" : "other_ok")
                    + " retry_pending");
            }
            else
            {
                WriteLog("ERROR_POPUP_CLASS other");
            }
        }
        catch (Exception e)
        {
            Logger.LogWarning("error popup capture: " + e.Message);
        }
    }

    internal static void OnClientTimeoutPopup()
    {
        NetworkErrorSignal = false;
        NetworkErrorSignalText = null;
        PopupRetryText = "api_client_timeout";
        PopupRetryAt = UnityEngine.Time.unscaledTime;
        PopupRetrySerial++;
        PopupRetryPending = true;
        WriteLog("ERROR_POPUP_CLASS client_timeout retry_pending");
    }

    private static string ReadPopupField(object target, string name)
    {
        try
        {
            var prop = target.GetType().GetProperty(name);
            if (prop == null) return "";
            object value = prop.GetValue(target);
            return value == null ? "" : value.ToString().Replace("\r", " ").Replace("\n", " ");
        }
        catch { return ""; }
    }

    internal static void KillOlderGameClients()
    {
        try
        {
            int currentPid = Process.GetCurrentProcess().Id;
            DateTime currentStart;
            try { currentStart = Process.GetCurrentProcess().StartTime; }
            catch { return; }

            var others = new List<Process>();
            foreach (var p in Process.GetProcessesByName("ドットアビスX"))
            {
                if (p.Id == currentPid)
                {
                    try { p.Dispose(); } catch { }
                    continue;
                }
                others.Add(p);
            }

            foreach (var p in others.OrderBy(p =>
            {
                try { return p.StartTime; }
                catch { return DateTime.MaxValue; }
            }))
            {
                try
                {
                    DateTime started = p.StartTime;
                    if (started > currentStart
                        || (started == currentStart && p.Id > currentPid))
                    {
                        WriteLog("SINGLE_INSTANCE keep newer pid=" + p.Id);
                        continue;
                    }
                    p.Kill();
                    WriteLog("SINGLE_INSTANCE killed older pid=" + p.Id + " started=" + started.ToString("HH:mm:ss"));
                }
                catch (Exception e)
                {
                    WriteLog("SINGLE_INSTANCE kill failed pid=" + p.Id + ": " + e.Message);
                }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }
        catch (Exception e)
        {
            WriteLog("SINGLE_INSTANCE check failed: " + e.Message);
        }
    }

    internal static void CheckSingleInstanceAsync()
    {
        if (Interlocked.Exchange(ref _instanceCheckRunning, 1) != 0) return;
        ThreadPool.QueueUserWorkItem(CheckSingleInstanceWorker);
    }

    private static void CheckSingleInstanceWorker(object state)
    {
        try
        {
            KillOlderGameClients();
        }
        catch (Exception e)
        {
            WriteLog("SINGLE_INSTANCE async check failed: " + e.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _instanceCheckRunning, 0);
        }
    }

    internal static void ScheduleDmmRelaunch(string reason = "normal")
    {
        try
        {
            if (!AutoClickEnabled)
            {
                WriteLog("AUTO_RELAUNCH blocked automation master off");
                return;
            }
            if (!AutoRelaunch || string.IsNullOrWhiteSpace(DmmPlayUrl))
            {
                WriteLog("AUTO_RELAUNCH disabled");
                return;
            }
            if (IsGameStopRequested())
            {
                WriteLog("AUTO_RELAUNCH blocked game_stop.flag");
                return;
            }

            string scriptPath = Path.Combine(Dir, "relaunch_supervisor.ps1");
            if (!File.Exists(scriptPath))
            {
                WriteLog("AUTO_RELAUNCH failed: supervisor script missing");
                return;
            }

            string gameExe = "";
            try { gameExe = Process.GetCurrentProcess().MainModule.FileName; } catch { }
            if (string.IsNullOrEmpty(gameExe))
            {
                try { gameExe = Path.GetFullPath(Path.Combine(Dir, "..", "..", "..", "ドットアビスX.exe")); } catch { }
            }
            string statePath = Path.Combine(Dir, "relaunch_state.json");
            bool failure = !string.Equals(reason, "normal", StringComparison.OrdinalIgnoreCase);

            string powershell = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");
            if (!File.Exists(powershell)) powershell = "powershell.exe";

            int pid = Process.GetCurrentProcess().Id;
            var psi = new ProcessStartInfo
            {
                FileName = powershell,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-File");
            psi.ArgumentList.Add(scriptPath);
            psi.ArgumentList.Add("-WaitPid");
            psi.ArgumentList.Add(pid.ToString());
            psi.ArgumentList.Add("-Url");
            psi.ArgumentList.Add(DmmPlayUrl);
            psi.ArgumentList.Add("-GameExePath");
            psi.ArgumentList.Add(gameExe);
            psi.ArgumentList.Add("-StatePath");
            psi.ArgumentList.Add(statePath);
            psi.ArgumentList.Add("-Failure");
            psi.ArgumentList.Add(failure ? "1" : "0");
            psi.ArgumentList.Add("-Reason");
            psi.ArgumentList.Add(reason);

            var helper = Process.Start(psi);
            WriteLog($"AUTO_RELAUNCH scheduled helperPid={helper?.Id} reason={reason} failure={failure} url={DmmPlayUrl}");
        }
        catch (Exception e)
        {
            WriteLog("AUTO_RELAUNCH failed: " + e.Message);
        }
    }

    internal static void ResetRelaunchState()
    {
        try
        {
            string statePath = Path.Combine(Dir, "relaunch_state.json");
            File.WriteAllText(statePath, "{\"attempts\":0}", new UTF8Encoding(false));
            WriteLog("RELAUNCH_STATE_RESET");
        }
        catch (Exception e)
        {
            Logger.LogWarning("relaunch state reset: " + e.Message);
        }
    }

    private static void TryPatchBattleComplete(Harmony h, Type outer, string nestedName, string methodName, MethodInfo prefix)
    {
        try
        {
            var nested = outer.GetNestedType(nestedName, BindingFlags.Public | BindingFlags.NonPublic);
            if (nested == null)
            {
                Logger.LogWarning($"battle complete nested type not found: {outer.Name}.{nestedName}");
                return;
            }
            var method = nested.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (method == null)
            {
                Logger.LogWarning($"battle complete method not found: {outer.Name}.{nestedName}.{methodName}");
                return;
            }
            h.Patch(method, prefix: new HarmonyMethod(prefix));
            Logger.LogInfo($"patched battle-complete {outer.Name}.{nestedName}.{methodName}");
        }
        catch (Exception e)
        {
            Logger.LogWarning($"patch battle complete {outer.Name}.{nestedName}.{methodName}: {e.Message}");
        }
    }

    internal static void NotifyBattleComplete()
    {
        try
        {
            WaitingForResumedBattle = false;
            bool hasTarget = TargetGainedThisBattle;
            if (!KillEnabled || !AutoClickEnabled || !IsCurrentSlEnabled())
            {
                WriteLog($"BATTLE_COMPLETE target={hasTarget} pending kill=disabled");
            }
            else if (hasTarget)
            {
                WriteLog("BATTLE_COMPLETE target=True pending");
            }
            else
            {
                WriteLog("BATTLE_COMPLETE target=False pending result body");
            }
            if (!BattleResultRecorded && !BattleCompletePending)
            {
                BattleCompletePending = true;
                BattleCompleteAt = UnityEngine.Time.unscaledTime;
            }
        }
        catch (Exception e)
        {
            Logger.LogWarning("NotifyBattleComplete: " + e.Message);
        }
    }

    // 测试用软重启：不结束进程，重走 Boot/Title/Home，看是否触发“回归确认”。
    internal static void SoftRebootTest()
    {
        SoftReboot("F11_test");
    }

    internal static bool SoftReboot(string reason)
    {
        try
        {
            WriteLog($"SOFT_REBOOT requested reason={reason}");
            var appSceneManager = UnityEngine.Object.FindObjectOfType<Project.AppSceneManager>();
            if (appSceneManager != null)
            {
                WriteLog($"SOFT_REBOOT calling AppSceneManager.Reboot() reason={reason}");
                SoftRebootPending = true;
                appSceneManager.Reboot();
                return true;
            }
            var baseSceneManager = UnityEngine.Object.FindObjectOfType<Absf.SceneManagerBase>();
            if (baseSceneManager != null)
            {
                WriteLog($"SOFT_REBOOT calling SceneManagerBase.Reboot() reason={reason}");
                SoftRebootPending = true;
                baseSceneManager.Reboot();
                return true;
            }
            WriteLog($"SOFT_REBOOT scene manager not found reason={reason}");
            return false;
        }
        catch (Exception e)
        {
            Logger.LogWarning("SoftReboot: " + e.Message);
            return false;
        }
    }

    internal static void EncryptBodyPrefix(Il2CppStructArray<byte> __0)
    {
        try
        {
            if (__0 == null) return;
            byte[] body = new byte[__0.Length];
            for (int i = 0; i < body.Length; i++) body[i] = __0[i];
            if (body.Length == 0) return;

            string text = Encoding.UTF8.GetString(body);
            bool hasStageResults = text.Contains("\"stage_results\"");
            bool hasDropItems = text.Contains("\"drop_items\"");
            if (!hasStageResults && !hasDropItems) return;

            var ids = new HashSet<long>();
            using (var doc = JsonDocument.Parse(text)) CollectIds(doc.RootElement, ids);
            var sorted = ids.OrderBy(x => x).ToList();

            var mapped = new List<long>();
            var unknown = new List<long>();
            var matched = new List<string>();
            lock (DropLock)
            {
                foreach (var sid in sorted)
                {
                    if (DropMap.TryGetValue(sid, out var rec))
                    {
                        mapped.Add(rec.ContentId);
                        if (IsTargetContent(rec.ContentId))
                        {
                            string label = $"{rec.ContentId}";
                            if (!matched.Contains(label)) matched.Add(label);
                        }
                    }
                    else unknown.Add(sid);
                }
            }
            bool hasTarget = matched.Count > 0 || TargetGainedThisBattle;
            string line = $"DROP_BODY len={body.Length} stage_results={hasStageResults} drop_items={hasDropItems} ids={sorted.Count} mapped={mapped.Count} unknown={unknown.Count} target={hasTarget} gainTarget={TargetGainedThisBattle} matched=[{string.Join("|", matched.Take(10))}] list=[{string.Join(",", sorted.Take(50))}]";
            WriteLog(line);
            if (DumpBody)
                File.AppendAllText(Path.Combine(Dir, "last_body.json"), DateTime.Now.ToString("HH:mm:ss ") + text + Environment.NewLine);

            if (hasStageResults && hasDropItems)
            {
                bool willKill = !hasTarget && KillEnabled && AutoClickEnabled && IsCurrentSlEnabled();
                if (!BattleResultRecorded)
                {
                    DropStatsTracker.RecordBattleResult(hasTarget, willKill);
                    BattleResultRecorded = true;
                }
                else
                {
                    WriteLog("DROP_RESULT_SKIPPED duplicate_record");
                }
                BattleCompletePending = false;
                if (willKill)
                {
                    WriteLog("KILL no target drop -> kill before clear request");
                    ScheduleDmmRelaunch();
                    Process.GetCurrentProcess().Kill();
                }
            }
        }
        catch (Exception e) { Logger.LogWarning("EncryptBodyPrefix: " + e.Message); }
    }

    private static void CollectIds(JsonElement e, HashSet<long> ids)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Name == "drop_items" && p.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var x in p.Value.EnumerateArray())
                        {
                            if (x.ValueKind == JsonValueKind.Number && x.TryGetInt64(out var v)) ids.Add(v);
                            else if (x.ValueKind == JsonValueKind.String && long.TryParse(x.GetString(), out var vs)) ids.Add(vs);
                        }
                    }
                    CollectIds(p.Value, ids);
                }
                break;
            case JsonValueKind.Array:
                foreach (var i in e.EnumerateArray()) CollectIds(i, ids);
                break;
        }
    }

    internal static void RecordSpawnDrop(Project.Ingame.DropModel dm)
    {
        try
        {
            if (dm == null) return;
            var rec = new DropRecord
            {
                Sid = dm.sid,
                ContentType = (int)dm.contentType,
                ContentId = dm.contentId,
                Rarity = (int)dm.dropRarityLevel,
                IsRare = dm.isRareDrop,
                Amount = dm.amount,
                Name = ""
            };
            if (rec.Sid != 0) lock (DropLock) DropMap[rec.Sid] = rec;
            WriteLog($"SPAWN_ITEM sid={rec.Sid} content_type={rec.ContentType} content_id={rec.ContentId} rarity={rec.Rarity} rare={rec.IsRare} amount={rec.Amount}");
        }
        catch (Exception e) { Logger.LogWarning("RecordSpawnDrop: " + e.Message); }
    }

    internal static void ResetDropMap()
    {
        lock (DropLock)
        {
            int n = DropMap.Count;
            DropMap.Clear();
            TargetGainedThisBattle = false;
            BattleCompletePending = false;
            BattleCompleteAt = 0f;
            BattleResultRecorded = false;
            if (n > 0) WriteLog($"DROP_MAP_RESET cleared={n}");
        }
        DropStatsTracker.ResetBattle();
    }

    internal static void ResetBattleTarget(string reason)
    {
        if (!TargetGainedThisBattle) return;
        TargetGainedThisBattle = false;
        WriteLog("TARGET_STATE_RESET " + reason);
    }

    internal static bool TryLoadDropStatsRarities()
    {
        try
        {
            var map = new Dictionary<long, int>();
            string mapPath = Path.Combine(Dir, "item_rarities.json");
            if (File.Exists(mapPath))
            {
                try
                {
                    var loaded = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(mapPath));
                    if (loaded != null)
                    {
                        foreach (var kv in loaded)
                        {
                            if (long.TryParse(kv.Key, out var id))
                                map[id] = kv.Value;
                        }
                    }
                }
                catch (Exception e) { Logger.LogWarning("load item_rarities.json: " + e.Message); }
            }
            if (map.Count == 0)
            {
                var accessor = Project.Master.SimpleMasterDataAccessor.Instance();
                if (accessor == null) return false;
                var rows = accessor.GetCache<Project.Master.NoaMessagePack.MItems>();
                if (rows == null || rows.Length == 0) return false;
                for (int i = 0; i < rows.Length; i++)
                {
                    var item = rows[i];
                    if (item != null && item.id != 0)
                        map[item.id] = item.rarity;
                }
            }
            if (map.Count == 0) return false;
            DropStatsTracker.SetItemRarities(map);
            WriteLog($"DROP_STATS_RARITY loaded count={map.Count}");
            DropStatsTracker.Stats.Items.Values
                .Take(6)
                .ToList()
                .ForEach(s => WriteLog($"DROP_STATS_RARITY id={s.ContentId} rarity={s.Rarity}"));
            return true;
        }
        catch (Exception e)
        {
            Logger.LogWarning("load item rarities: " + e.Message);
            return false;
        }
    }

    internal static void RecordGain(Project.Ingame.ItemDropPubSub.GainMessage message, string source)
    {
        try
        {
            long contentId = message.ContentId;
            int contentType = (int)message.ContentType;
            int rarity = (int)message.DropRarityLevel;
            int amount = message.Amount;
            bool rare = message.IsRareDrop;
            bool isTarget = IsTargetContent(contentId);
            DropStatsTracker.RecordGain(source, contentType, contentId, rarity, amount, rare);
            if (isTarget && !TargetGainedThisBattle)
            {
                TargetGainedThisBattle = true;
                WriteLog($"TARGET_GAIN source={source} content_type={contentType} content_id={contentId} rarity={rarity} amount={amount}");
            }
        }
        catch (Exception e) { Logger.LogWarning("RecordGain: " + e.Message); }
    }

    internal static string FloorTypeName(Project.Master.NetherFloorType t)
    {
        switch (t)
        {
            case Project.Master.NetherFloorType.Battle: return "Battle(普通战斗)";
            case Project.Master.NetherFloorType.BattleBoss: return "BattleBoss(强敌/Boss)";
            case Project.Master.NetherFloorType.BattleMiniBoss: return "BattleMiniBoss(强敌)";
            case Project.Master.NetherFloorType.Event: return "Event(事件)";
            case Project.Master.NetherFloorType.Recovery: return "Recovery(治疗)";
            case Project.Master.NetherFloorType.Shop: return "Shop(商店)";
            case Project.Master.NetherFloorType.Treasure: return "Treasure(宝箱)";
            case Project.Master.NetherFloorType.Roulette: return "Roulette(轮盘)";
            case Project.Master.NetherFloorType.GreedAltar: return "GreedAltar(贪欲祭坛)";
            default: return t.ToString();
        }
    }
}

internal static class SpawnDropPatch
{
    [HarmonyPrefix]
    private static void Prefix(Project.Ingame.DropModel __0)
    {
        Plugin.RecordSpawnDrop(__0);
    }
}

internal static class GainMessagePatch
{
    [HarmonyPrefix]
    private static void Prefix(Project.Ingame.ItemDropPubSub.GainMessage __0)
    {
        Plugin.RecordGain(__0, "list");
    }
}

internal static class GainMessageTopRight4Patch
{
    [HarmonyPrefix]
    private static void Prefix(Project.Ingame.ItemDropPubSub.GainMessage __0)
    {
        Plugin.RecordGain(__0, "tr4");
    }
}

internal static class GainMessageTopRight6Patch
{
    [HarmonyPrefix]
    private static void Prefix(Project.Ingame.ItemDropPubSub.GainMessage __0)
    {
        Plugin.RecordGain(__0, "tr6");
    }
}

internal static class BattleCompletePatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        Plugin.NotifyBattleComplete();
    }
}

internal sealed class NetworkErrorLogListener : BepInEx.Logging.ILogListener
{
    public BepInEx.Logging.LogLevel LogLevelFilter =>
        BepInEx.Logging.LogLevel.Warning | BepInEx.Logging.LogLevel.Error;

    public void Dispose() { }

    public void LogEvent(object sender, BepInEx.Logging.LogEventArgs eventArgs)
    {
        try
        {
            string line = eventArgs?.Data?.ToString();
            if (string.IsNullOrEmpty(line) || !line.Contains("[错误弹窗]")) return;
            bool network =
                line.Contains("errorCode=-101") ||
                line.Contains("errorCode=101") ||
                line.Contains("errorCode=310100") ||
                line.Contains("通信") ||
                line.Contains("タイムアウト") ||
                line.Contains("込み合") ||
                line.Contains("混み合");
            if (!network) return;
            Plugin.NetworkErrorSignalText = line;
            Plugin.NetworkErrorSignal = true;
        }
        catch { }
    }
}

internal static class ErrorPopupCapturePatch
{
    public static void Prefix(object[] __args)
    {
        Plugin.OnGameErrorPopup(__args);
    }

    public static void TimeoutPrefix()
    {
        Plugin.OnClientTimeoutPopup();
    }
}

internal sealed class DropRecord
{
    public long Sid;
    public int ContentType;
    public long ContentId;
    public int Rarity;
    public bool IsRare;
    public int Amount;
    public string Name;
}

public class BattleMonitorBehaviour : UnityEngine.MonoBehaviour
{
    public BattleMonitorBehaviour(IntPtr ptr) : base(ptr) { }

    private float _timer;
    private int _lastCount = -1;
    private bool _inBattle;
    private string _lastNetherSig;
    private string _lastSceneName;
    private float _netherSince;
    private float _netherSigSince;
    private bool _waitingForBattle;
    private bool _enemyZeroPending;
    private float _enemyZeroAt;
    private bool _slTriggered;
    private bool _networkRetryArmed;
    private float _networkRetryAt;
    private string _networkRetryScene;
    private float _titleNotReadySince = -1f;
    private float _seenTitleStateChangeAt = -1f;
    private bool _titleFocusNudgeDone;
    private bool _relaunchStateResetOnHome;
    private bool _ninaReadyMarkerWritten;
    private bool _dropStatsRarityLoaded;
    private int _lastObservedErrorPopupId;
    private int _lastErrorPopupNoTextId;
    private string _lastExploreSig;
    private float _lastExploreLogAt = -999f;
    private string _exploreSlState = "idle";
    private string _exploreSlStageSig;
    private float _exploreSlStateAt;
    private int _exploreSlAttempts;
    private bool _exploreSlSawEmpty;
    private float _lastInstanceCheckAt = -999f;

    public void Update()
    {
        WindowRearranger.Poll();
        _timer += UnityEngine.Time.unscaledDeltaTime;
        if (_timer < Plugin.PollInterval) return;
        _timer = 0f;
        try
        {
            if (!UnityEngine.Application.runInBackground)
            {
                UnityEngine.Application.runInBackground = true;
                Plugin.WriteLog("RUN_IN_BACKGROUND reasserted");
            }
        }
        catch { }
        Plugin.MaybeReloadConfig();
        float instanceNow = UnityEngine.Time.unscaledTime;
        if (instanceNow - _lastInstanceCheckAt >= 5f)
        {
            _lastInstanceCheckAt = instanceNow;
            Plugin.CheckSingleInstanceAsync();
        }
        DropStatsTracker.ProcessResetRequest();
        BepConsoleBridge.Poll();
        PollBattleCompleteFallback();
        try
        {
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (!_dropStatsRarityLoaded && (sceneName == "Title" || sceneName == "Home"))
                _dropStatsRarityLoaded = Plugin.TryLoadDropStatsRarities();
            if (!_ninaReadyMarkerWritten
                && ((sceneName == "Title" && AutoPilot.IsTitleReady()) || sceneName == "Home"))
            {
                try
                {
                    File.WriteAllText(Path.Combine(Plugin.Dir, "nina_game_ready.txt"),
                        Process.GetCurrentProcess().Id.ToString(),
                        new UTF8Encoding(false));
                    _ninaReadyMarkerWritten = true;
                    Plugin.WriteLog("NINA_GAME_READY pid=" + Process.GetCurrentProcess().Id);
                }
                catch { }
            }
            if (sceneName != _lastSceneName)
            {
                _lastSceneName = sceneName;
                _lastExploreSig = null;
                float sceneNow = UnityEngine.Time.unscaledTime;
                if (sceneName == "Nether")
                {
                    _netherSince = sceneNow;
                    Plugin.InNetherRun = true;
                    Plugin.SoftRebootPending = false;
                }
                if (sceneName == "Title")
                {
                    _titleNotReadySince = -1f;
                    _seenTitleStateChangeAt = -1f;
                }
                if (sceneName == "Home" && !_relaunchStateResetOnHome)
                {
                    _relaunchStateResetOnHome = true;
                    Plugin.ResetRelaunchState();
                }
                if (sceneName == "Home" || sceneName == "Title")
                    Plugin.WaitingForResumedBattle = false;
                if (sceneName != null && sceneName.Contains("Battle"))
                {
                    _waitingForBattle = false;
                    _inBattle = false;
                    _lastCount = -1;
                    _enemyZeroPending = false;
                    _slTriggered = false;
                    Plugin.SoftRebootPending = false;
                    Plugin.ResetBattleTarget("enter_battle");
                }
                else if ((sceneName == "Boot" || sceneName == "Title" || sceneName == "Home") && !Plugin.SoftRebootPending)
                {
                    Plugin.InNetherRun = false;
                }
            }
            PollErrorPopupObserver();
            HandleNetworkPopupRetry();
            HandleNetworkRetry(sceneName);
            HandleTitleLoadWatchdog(sceneName);
            HandleLoadingWatchdog(sceneName);
            if (Plugin.ExploreProbe) PollExplorationProbe(sceneName);
            PollExplorationSl(sceneName);
            if (sceneName != null && sceneName.StartsWith("Exploration")) return;
            // During a battle, only monitor the battle itself. Running the full
            // AutoPilot popup/navigation scans every 0.5s here is unnecessary and
            // causes visible frame-time spikes in battle scenes.
            bool inBattleScene = sceneName != null && sceneName.Contains("Battle");
            if (Plugin.AutoClickEnabled && !inBattleScene)
            {
                if (Plugin.AutoResumeBattle && AutoPilot.HandleResumePopup()) return;
                if (Plugin.AutoClimb && AutoPilot.HandleNetherPopups()) return;
                if (Plugin.AutoClimb && (Plugin.AutoEnterOldAbyss || Plugin.AutoEnterNewAbyss) && AutoPilot.HandleAbyssNavigation()) return;
                if ((Plugin.AutoClimb || Plugin.AutoSkipTitleMovie) && AutoPilot.HandleTitleStart()) return;
                if (Plugin.AutoClimb && sceneName != null && sceneName.Contains("NetherResult") && AutoPilot.HandleNetherResultContinue()) return;
            }
            if (sceneName == "Nether")
            {
                if (_inBattle)
                {
                    Plugin.WriteLog($"BATTLE_SCENE_EXIT scene={sceneName} last_alive={_lastCount}");
                    Plugin.ResetBattleTarget("battle_exit");
                    _inBattle = false;
                    _lastCount = -1;
                }
                PollNether();
                return;
            }
            _lastNetherSig = null;
            if (sceneName == null || !sceneName.Contains("Battle"))
            {
                if (_inBattle)
                {
                    Plugin.WriteLog($"BATTLE_SCENE_EXIT scene={sceneName} last_alive={_lastCount}");
                    Plugin.ResetBattleTarget("battle_exit");
                    _inBattle = false;
                    _lastCount = -1;
                }
                return;
            }
            Project.Ingame.CharacterGroup group = null;
            try { group = UnityEngine.Object.FindObjectOfType<Project.Ingame.CharacterGroup>(); } catch { }
            if (group == null)
            {
                if (_inBattle)
                {
                    Plugin.WriteLog($"BATTLE_GROUP_GONE last_alive={_lastCount}");
                    _inBattle = false;
                    _lastCount = -1;
                }
                return;
            }
            int count = group.CountOfAliveEnemies();
            if (count != _lastCount)
            {
                if (!_inBattle && count > 0)
                {
                    _inBattle = true;
                    _slTriggered = false;
                    Plugin.ResetDropMap();
                    Plugin.WriteLog($"BATTLE_START alive={count}");
                    Plugin.SignalNinaBattleStart();
                }
                Plugin.WriteLog($"MONSTER_COUNT alive={count} prev={_lastCount}");
                if (_inBattle && count == 0)
                {
                    Plugin.WriteLog("ENEMY_ZERO");
                    _enemyZeroPending = true;
                    _enemyZeroAt = UnityEngine.Time.unscaledTime;
                    if (Plugin.TargetGainedThisBattle)
                    {
                        Plugin.WriteLog("SL_TARGET_PRESENT");
                        _enemyZeroPending = false;
                    }
                }
                else if (count > 0 && _enemyZeroPending)
                {
                    _enemyZeroPending = false;
                    Plugin.WriteLog("ENEMY_ZERO_CANCEL_NEW_WAVE");
                }
                _lastCount = count;
            }

            if (_enemyZeroPending && count == 0)
            {
                if (Plugin.TargetGainedThisBattle)
                {
                    Plugin.WriteLog("SL_TARGET_PRESENT");
                    _enemyZeroPending = false;
                }
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("monitor: " + e.Message); }
    }

    private void PollBattleCompleteFallback()
    {
        try
        {
            if (!Plugin.BattleCompletePending) return;
            float now = UnityEngine.Time.unscaledTime;
            if (now - Plugin.BattleCompleteAt < 15f) return;
            Plugin.BattleCompletePending = false;
            bool hasTarget = Plugin.TargetGainedThisBattle;
            bool willKill = !hasTarget && Plugin.KillEnabled && Plugin.AutoClickEnabled && Plugin.IsCurrentSlEnabled();
            if (!Plugin.BattleResultRecorded)
            {
                DropStatsTracker.RecordBattleResult(hasTarget, willKill);
                Plugin.BattleResultRecorded = true;
            }
            Plugin.WriteLog($"BATTLE_COMPLETE_FALLBACK target={hasTarget} willKill={willKill}");
            if (willKill)
            {
                Plugin.WriteLog("KILL no result body -> fallback");
                Plugin.ScheduleDmmRelaunch();
                Process.GetCurrentProcess().Kill();
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("battle complete fallback: " + e.Message); }
    }

    private void HandleTitleLoadWatchdog(string sceneName)
    {
        try
        {
            if (!Plugin.AutoNetworkRetry || !Plugin.AutoRelaunch || !Plugin.AutoClickEnabled)
            {
                _titleNotReadySince = -1f;
                _titleFocusNudgeDone = false;
                return;
            }
            if (sceneName != "Title" || AutoPilot.IsTitleReady())
            {
                _titleNotReadySince = -1f;
                _titleFocusNudgeDone = false;
                return;
            }
            if (UnityEngine.Object.FindObjectOfType<Project.PopupBase>() != null)
            {
                _titleNotReadySince = -1f;
                _titleFocusNudgeDone = false;
                return;
            }

            float now = UnityEngine.Time.unscaledTime;
            float stateChangedAt = AutoPilot.LastTitleStateChangeAt;
            if (_seenTitleStateChangeAt != stateChangedAt)
            {
                _seenTitleStateChangeAt = stateChangedAt;
                _titleNotReadySince = now;
            }
            if (_titleNotReadySince < 0f)
            {
                _titleNotReadySince = now;
                Plugin.WriteLog($"TITLE_LOAD_WAIT timeout={Plugin.TitleLoadTimeout:F0}s");
                return;
            }
            if (Plugin.TitleFocusNudgeSeconds > 0f && !_titleFocusNudgeDone
                && !UnityEngine.Application.isFocused
                && now - _titleNotReadySince >= Plugin.TitleFocusNudgeSeconds)
            {
                _titleFocusNudgeDone = true;
                bool focused = WindowRearranger.FocusGameWindow();
                Plugin.WriteLog($"TITLE_FOCUS_NUDGE focused={focused} waited={now - _titleNotReadySince:F0}s");
            }
            if (now - _titleNotReadySince >= Plugin.TitleLoadTimeout)
            {
                _titleNotReadySince = -1f;
                Plugin.WriteLog($"TITLE_LOAD_TIMEOUT relaunch scene={sceneName}");
                Plugin.ScheduleDmmRelaunch("title_timeout");
                Process.GetCurrentProcess().Kill();
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("title load watchdog: " + e.Message); }
    }

    private string _loadWatchScene;
    private float _loadWatchSince = -1f;
    private int _popupRetryClickedId;
    private float _popupRetryClickedAt;
    private int _popupRetrySerialSeen;

    private void HandleLoadingWatchdog(string sceneName)
    {
        try
        {
            if (!Plugin.AutoNetworkRetry || !Plugin.AutoRelaunch || !Plugin.AutoClickEnabled)
            {
                _loadWatchSince = -1f;
                _loadWatchScene = null;
                return;
            }
            // Title has its own movie/state-aware watchdog.
            if (sceneName == "Title")
            {
                _loadWatchSince = -1f;
                _loadWatchScene = null;
                return;
            }
            bool loading = sceneName == "Boot" || sceneName == "Notice"
                || sceneName == "TitleLoading" || AutoPilot.IsLoadingOverlayVisible();
            if (!loading)
            {
                _loadWatchSince = -1f;
                _loadWatchScene = null;
                return;
            }
            if (UnityEngine.Object.FindObjectOfType<Project.PopupBase>() != null)
            {
                _loadWatchSince = -1f;
                return;
            }
            float now = UnityEngine.Time.unscaledTime;
            if (sceneName != _loadWatchScene)
            {
                _loadWatchScene = sceneName;
                _loadWatchSince = now;
                return;
            }
            if (_loadWatchSince < 0f)
            {
                _loadWatchSince = now;
                return;
            }
            if (now - _loadWatchSince >= Plugin.TitleLoadTimeout)
            {
                _loadWatchSince = -1f;
                _loadWatchScene = null;
                Plugin.WriteLog($"LOADING_TIMEOUT scene={sceneName}");
                Plugin.ScheduleDmmRelaunch("loading_timeout");
                Process.GetCurrentProcess().Kill();
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("loading watchdog: " + e.Message); }
    }

    private void HandleNetworkRetry(string sceneName)
    {
        try
        {
            if (Plugin.PopupRetryPending) return;
            if (Plugin.NetworkErrorSignal)
            {
                string errorText = Plugin.NetworkErrorSignalText;
                Plugin.NetworkErrorSignal = false;
                Plugin.NetworkErrorSignalText = null;

                bool retryScene = sceneName == "Boot" || sceneName == "Notice"
                    || sceneName == "Title" || sceneName == "TitleLoading";
                if (!Plugin.AutoNetworkRetry || !Plugin.AutoRelaunch || !Plugin.AutoClickEnabled || !retryScene)
                {
                    Plugin.WriteLog($"NETWORK_RETRY skipped scene={sceneName} auto={Plugin.AutoNetworkRetry} relaunch={Plugin.AutoRelaunch}");
                }
                else if (!_networkRetryArmed)
                {
                    _networkRetryArmed = true;
                    _networkRetryAt = UnityEngine.Time.unscaledTime;
                    _networkRetryScene = sceneName;
                    Plugin.WriteLog($"NETWORK_RETRY armed scene={sceneName} delay={Plugin.NetworkRetryDelay:F1}s error={errorText}");
                }
            }

            if (!_networkRetryArmed) return;

            if (sceneName != _networkRetryScene)
            {
                _networkRetryArmed = false;
                Plugin.WriteLog($"NETWORK_RETRY cancelled scene_changed={sceneName}");
                return;
            }

            if (AutoPilot.IsTitleReady())
            {
                _networkRetryArmed = false;
                Plugin.WriteLog("NETWORK_RETRY cancelled title_ready");
                return;
            }

            if (UnityEngine.Time.unscaledTime - _networkRetryAt >= Plugin.NetworkRetryDelay)
            {
                _networkRetryArmed = false;
                Plugin.WriteLog($"NETWORK_RETRY relaunch scene={sceneName}");
                Plugin.ScheduleDmmRelaunch("network_retry");
                Process.GetCurrentProcess().Kill();
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("network retry: " + e.Message); }
    }

    private void PollErrorPopupObserver()
    {
        try
        {
            var popup = UnityEngine.Object.FindObjectOfType<Project.ErrorPopup>();
            if (popup == null)
            {
                _lastObservedErrorPopupId = 0;
                _lastErrorPopupNoTextId = 0;
                return;
            }
            if (popup.IsClosing) return;
            int id = popup.GetInstanceID();
            if (id == _lastObservedErrorPopupId) return;
            string text = ReadErrorPopupText(popup);
            if (string.IsNullOrWhiteSpace(text))
            {
                if (id != _lastErrorPopupNoTextId)
                {
                    _lastErrorPopupNoTextId = id;
                    Plugin.WriteLog("ERROR_POPUP_OBSERVED no_text");
                }
                return;
            }
            _lastObservedErrorPopupId = id;
            if (text.Length > 1200) text = text.Substring(0, 1200) + "...";
            Plugin.WriteLog("ERROR_POPUP_OBSERVED text=" + text);
            string all = text.ToLowerInvariant();
            bool waf = all.Contains("403") || all.Contains("forbidden") || all.Contains("waf")
                || all.Contains("captcha") || all.Contains("キャプチャ")
                || all.Contains("access denied");
            bool network = all.Contains("通信") || all.Contains("接続") || all.Contains("タイムアウト")
                || all.Contains("混み合") || all.Contains("timeout") || all.Contains("network")
                || all.Contains("server") || all.Contains("connection")
                || all.Contains("网络") || all.Contains("连接") || all.Contains("服务器")
                || all.Contains("超时") || all.Contains("繁忙");
            bool code16 = all.Contains("error code: 16") || all.Contains("error code 16");
            bool confirmOk = all.Contains(" ok") || all.EndsWith("ok");
            if (waf)
            {
                Plugin.WriteLog("ERROR_POPUP_CLASS waf_or_403 observed");
            }
            else if (network || code16 || confirmOk)
            {
                Plugin.PopupRetryText = text;
                Plugin.PopupRetryAt = UnityEngine.Time.unscaledTime;
                Plugin.PopupRetrySerial++;
                Plugin.PopupRetryPending = true;
                Plugin.WriteLog("ERROR_POPUP_CLASS "
                    + (network ? "network" : code16 ? "error16" : "other_ok")
                    + " retry_pending observed");
            }
            else
            {
                Plugin.WriteLog("ERROR_POPUP_CLASS other observed");
            }
        }
        catch (Exception e)
        {
            Plugin.WriteLog("ERROR_POPUP_OBSERVER_ERR " + e.Message);
        }
    }

    private static string ReadErrorPopupText(Project.ErrorPopup popup)
    {
        var sb = new StringBuilder();
        try
        {
            var texts = popup.GetComponentsInChildren<TMPro.TMP_Text>(true);
            if (texts != null)
            {
                for (int i = 0; i < texts.Length; i++)
                {
                    var tx = texts[i];
                    if (tx == null || string.IsNullOrEmpty(tx.text)) continue;
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(tx.text);
                }
            }
        }
        catch { }
        try
        {
            var texts = popup.GetComponentsInChildren<UnityEngine.UI.Text>(true);
            if (texts != null)
            {
                for (int i = 0; i < texts.Length; i++)
                {
                    var tx = texts[i];
                    if (tx == null || string.IsNullOrEmpty(tx.text)) continue;
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(tx.text);
                }
            }
        }
        catch { }
        if (sb.Length == 0)
        {
            try
            {
                var prop = popup.GetType().GetProperty("Text");
                if (prop != null)
                {
                    object value = prop.GetValue(popup);
                    if (value is string s && !string.IsNullOrEmpty(s)) sb.Append(s);
                }
            }
            catch { }
        }
        return sb.ToString();
    }

    private void HandleNetworkPopupRetry()
    {
        try
        {
            if (!Plugin.PopupRetryPending)
            {
                _popupRetryClickedId = 0;
                return;
            }
            if (_popupRetrySerialSeen != Plugin.PopupRetrySerial)
            {
                _popupRetrySerialSeen = Plugin.PopupRetrySerial;
                _popupRetryClickedId = 0;
            }
            float now = UnityEngine.Time.unscaledTime;
            var popup = UnityEngine.Object.FindObjectOfType<Project.ErrorPopup>();
            if (popup == null)
            {
                if (_popupRetryClickedId != 0)
                {
                    if (now - _popupRetryClickedAt >= 1.5f)
                    {
                        _popupRetryClickedId = 0;
                        Plugin.PopupRetryPending = false;
                        Plugin.WriteLog("NETWORK_POPUP_RETRY accepted popup_closed");
                    }
                }
                else if (now - Plugin.PopupRetryAt >= 5f)
                {
                    FallbackNetworkPopupRetry("popup_not_found");
                }
                return;
            }
            if (popup.IsClosing) return;

            int id = popup.GetInstanceID();
            if (id != _popupRetryClickedId)
            {
                var confirm = popup.GetConfirmButton();
                if (confirm != null && confirm.interactable)
                {
                    if (Plugin.TryAutoClick("network", popup.GetInstanceID().ToString()))
                    {
                        confirm.onClick.Invoke();
                        _popupRetryClickedId = id;
                        _popupRetryClickedAt = now;
                        Plugin.WriteLog("AUTO_POPUP network_retry_clicked");
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT network_retry");
                    }
                }
                else if (now - Plugin.PopupRetryAt >= 5f)
                {
                    FallbackNetworkPopupRetry("no_confirm");
                }
            }
            else if (now - _popupRetryClickedAt >= 8f)
            {
                FallbackNetworkPopupRetry("popup_stuck_after_confirm");
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("network popup retry: " + e.Message); }
    }

    private void FallbackNetworkPopupRetry(string reason)
    {
        Plugin.PopupRetryPending = false;
        _popupRetryClickedId = 0;
        Plugin.NetworkErrorSignalText = Plugin.PopupRetryText;
        Plugin.NetworkErrorSignal = true;
        Plugin.WriteLog("NETWORK_POPUP_RETRY fallback reason=" + reason);
    }

        private void PollExplorationSl(string sceneName)
        {
            if (!Plugin.ExploreSl)
            {
                _exploreSlState = "idle";
                _exploreSlStageSig = null;
                _exploreSlAttempts = 0;
                return;
            }
            try
            {
                float now = UnityEngine.Time.unscaledTime;
                var resultView = UnityEngine.Object.FindObjectOfType<Project.BattleResult.OthersBattleResultViewController>();
                if (resultView != null)
                {
                    if (_exploreSlState != "waiting_result") return;
                    if (now - _exploreSlStateAt < 1.0f) return;
                    bool canRetry = false;
                    try { canRetry = resultView.CanShowRetryButton(true); } catch { }
                    if (!canRetry)
                    {
                        if (now - _exploreSlStateAt > 5.0f)
                        {
                            Plugin.WriteLog("EXPLORE_SL_STOP reason=retry_button_unavailable");
                            _exploreSlState = "stopped";
                        }
                        return;
                    }
                    if (!Plugin.TryAutoClick("explore", resultView.GetInstanceID().ToString() + ":" + _exploreSlAttempts, true))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT explore_retry");
                        return;
                    }
                    try { resultView.OnRetryButtonClicked(); }
                    catch
                    {
                        var btn = resultView._retryButton;
                        if (btn == null) throw;
                        btn.onClick.Invoke();
                    }
                    _exploreSlAttempts++;
                    _exploreSlState = "waiting_stage";
                    _exploreSlStateAt = now;
                    _exploreSlStageSig = null;
                    _exploreSlSawEmpty = false;
                    Plugin.WriteLog("EXPLORE_SL_RETRY attempt=" + _exploreSlAttempts);
                    return;
                }

                if (_exploreSlState == "waiting_result")
                {
                    if (now - _exploreSlStateAt > 5.0f)
                    {
                        Plugin.WriteLog("EXPLORE_SL_STOP reason=result_view_timeout");
                        _exploreSlState = "stopped";
                    }
                    return;
                }

                if (_exploreSlState == "retreat_pending")
                {
                    if (now - _exploreSlStateAt < 0.5f) return;
                    string reason;
                    if (!TriggerExploreRetire(out reason))
                    {
                        Plugin.WriteLog("EXPLORE_SL_STOP reason=retire_failed " + reason);
                        _exploreSlState = "stopped";
                        return;
                    }
                    _exploreSlState = "waiting_result";
                    _exploreSlStateAt = now;
                    Plugin.WriteLog("EXPLORE_SL_RETIRE attempt=" + _exploreSlAttempts + " " + reason);
                    return;
                }

                if (sceneName == null || !sceneName.StartsWith("Exploration")) return;
                var scene = UnityEngine.Object.FindObjectOfType<Project.Ingame.Exploration.ExplorationScene>();
                if (scene == null) return;
                var svc = scene._service;
                if (svc == null) return;
                var data = svc.StageDetailData;
                if (data == null || data.QuestId == 0)
                {
                    if (_exploreSlState == "waiting_stage") _exploreSlSawEmpty = true;
                    return;
                }
                var drops = data.CalcAllFloorsDropModels();
                if (drops == null || drops.Count == 0)
                {
                    if (_exploreSlState == "waiting_stage") _exploreSlSawEmpty = true;
                    return;
                }
                if (_exploreSlState == "waiting_stage" && !_exploreSlSawEmpty && now - _exploreSlStateAt < 3.0f)
                    return;

                bool targetHit = false;
                var sig = new StringBuilder();
                sig.Append(data.QuestId).Append('|').Append(data.QuestType).Append('|').Append(data.StageType);
                for (int i = 0; i < drops.Count; i++)
                {
                    var d = drops[i];
                    sig.Append('|').Append(d.content_type).Append(',').Append(d.content_id)
                       .Append(',').Append(d.amount);
                    if (Plugin.ExploreTargetIds.Contains(d.content_id)) targetHit = true;
                }
                string signature = sig.ToString();
                bool waitingNewStage = _exploreSlState == "waiting_stage";
                if (!waitingNewStage && _exploreSlState != "idle" && _exploreSlState != "target_present"
                    && _exploreSlState != "stopped")
                    return;
                if (_exploreSlState == "target_present" && !waitingNewStage && _exploreSlStageSig == signature)
                    return;
                if (_exploreSlState == "stopped") return;

                _exploreSlStageSig = signature;
                _exploreSlStateAt = now;
                if (targetHit)
                {
                    _exploreSlState = "target_present";
                    Plugin.WriteLog("EXPLORE_SL_TARGET_HIT attempt=" + _exploreSlAttempts
                        + " quest=" + data.QuestId + " drops=" + drops.Count);
                    return;
                }
                if (_exploreSlAttempts >= Plugin.ExploreSlMaxAttempts)
                {
                    _exploreSlState = "stopped";
                    Plugin.WriteLog("EXPLORE_SL_STOP reason=max_attempts attempts=" + _exploreSlAttempts);
                    return;
                }
                _exploreSlState = "retreat_pending";
                Plugin.WriteLog("EXPLORE_SL_NO_TARGET attempt=" + _exploreSlAttempts
                    + " quest=" + data.QuestId + " drops=" + drops.Count);
            }
            catch (Exception e)
            {
                Plugin.WriteLog("EXPLORE_SL_ERR " + e.Message);
            }
        }

        private bool TriggerExploreRetire(out string reason)
        {
            reason = "";
            var manager = UnityEngine.Object.FindObjectOfType<Project.Ingame.Exploration.AreaState.ExplorationAreaManager>();
            if (manager != null)
            {
                manager.ResultRetire();
                reason = "area_manager";
                return true;
            }
            var topRight = UnityEngine.Object.FindObjectOfType<Project.Ingame.TopRightView>();
            if (topRight != null)
            {
                try
                {
                    var method = typeof(Project.Ingame.TopRightView).GetMethod(
                        "OnConfirmRetire", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (method != null)
                    {
                        method.Invoke(topRight, null);
                        reason = "top_right_retire";
                        return true;
                    }
                }
                catch (Exception e)
                {
                    reason = "top_right_error=" + e.Message;
                    return false;
                }
            }
            reason = "manager_not_found";
            return false;
        }

        private void PollExplorationProbe(string sceneName)
        {
            try
            {
                var scene = UnityEngine.Object.FindObjectOfType<Project.Ingame.Exploration.ExplorationScene>();
                if (scene == null) return;
                var svc = scene._service;
                if (svc == null) return;
                var param = svc.ExplorationParam;
                var data = svc.StageDetailData;
                if (data == null) return;

                var drops = data.CalcAllFloorsDropModels();
                var rewards = data.CalcAllFloorsRewardDropModels();
                var floorParts = data.FloorParts;
                var enemies = data.AllEnemies;
                int floorCount = floorParts == null ? -1 : floorParts.Count;
                int enemyCount = enemies == null ? -1 : enemies.Count;
                int dropCount = drops == null ? -1 : drops.Count;
                int rewardCount = rewards == null ? -1 : rewards.Count;

                string paramType = param == null ? "null" : param.GetType().Name;
                long pQuest = param == null ? -1 : param.QuestId;
                long pDungeon = param == null ? -1 : param.DungeonId;
                int pTime = param == null ? -1 : param.TimeLimitSec;
                bool targetHit = false;
                var sig = new StringBuilder();
                sig.Append(sceneName).Append('|').Append(paramType).Append('|').Append(pQuest)
                   .Append('|').Append(data.QuestId).Append('|').Append(data.QuestType)
                   .Append('|').Append(data.StageType).Append('|').Append(floorCount);
                if (floorParts != null)
                {
                    for (int i = 0; i < floorParts.Count; i++)
                    {
                        var f = floorParts[i];
                        sig.Append("|F").Append(i).Append(':').Append(f.sid).Append(',').Append(f.asset_id)
                           .Append(',').Append(f.role).Append(',').Append(f.sub_role).Append(',')
                           .Append(f.clear_type).Append(',').Append(f.fork_group_no).Append(',')
                           .Append(f.battle_bt_id);
                    }
                }
                if (drops != null)
                {
                    for (int i = 0; i < drops.Count; i++)
                    {
                        var d = drops[i];
                        sig.Append("|D").Append(i).Append(':').Append(d.content_type).Append(',')
                           .Append(d.content_id).Append(',').Append(d.amount).Append(',')
                           .Append(d.rarity_level);
                        if (Plugin.ExploreTargetIds.Contains(d.content_id)) targetHit = true;
                    }
                }
                if (rewards != null)
                {
                    for (int i = 0; i < rewards.Count; i++)
                    {
                        var d = rewards[i];
                        sig.Append("|R").Append(i).Append(':').Append(d.content_type).Append(',')
                           .Append(d.content_id).Append(',').Append(d.amount).Append(',')
                           .Append(d.rarity_level);
                        if (Plugin.ExploreTargetIds.Contains(d.content_id)) targetHit = true;
                    }
                }
                string signature = sig.ToString();
                float now = UnityEngine.Time.unscaledTime;
                bool changed = signature != _lastExploreSig;
                if (!changed && now - _lastExploreLogAt < 2.0f) return;
                _lastExploreSig = signature;
                _lastExploreLogAt = now;
                Plugin.WriteLog("EXPLORE_PROBE scene=" + sceneName + " changed=" + changed
                    + " param=" + paramType + " pQuest=" + pQuest + " pDungeon=" + pDungeon
                    + " pTime=" + pTime
                    + " dataQuest=" + data.QuestId + " qtype=" + data.QuestType
                    + " stype=" + data.StageType + " floors=" + floorCount
                    + " enemies=" + enemyCount + " drops=" + dropCount
                    + " rewards=" + rewardCount + " targetHit=" + targetHit
                    + " sig=" + signature);
                if (!changed) return;

                if (floorParts != null)
                {
                    for (int i = 0; i < floorParts.Count; i++)
                    {
                        var f = floorParts[i];
                        Plugin.WriteLog("EXPLORE_FLOOR i=" + i + " sid=" + f.sid
                            + " asset=" + f.asset_id + " role=" + f.role
                            + " subrole=" + f.sub_role + " clear=" + f.clear_type
                            + " fork=" + f.fork_group_no + " bt=" + f.battle_bt_id
                            + " maxEnemy=" + f.max_enemy_entry + " destroyMax=" + f.destroy_enemy_max);
                    }
                }
                if (drops != null)
                {
                    for (int i = 0; i < drops.Count; i++)
                    {
                        var d = drops[i];
                        Plugin.WriteLog("EXPLORE_DROP i=" + i + " sid=" + d.sid
                            + " type=" + d.content_type + " id=" + d.content_id
                            + " amount=" + d.amount + " rarity=" + d.rarity_level
                            + " rare=" + d.is_rare_drop);
                    }
                }
                if (rewards != null)
                {
                    for (int i = 0; i < rewards.Count; i++)
                    {
                        var d = rewards[i];
                        Plugin.WriteLog("EXPLORE_REWARD_DROP i=" + i + " sid=" + d.sid
                            + " type=" + d.content_type + " id=" + d.content_id
                            + " amount=" + d.amount + " rarity=" + d.rarity_level
                            + " rare=" + d.is_rare_drop);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.WriteLog("EXPLORE_PROBE_ERR " + e.Message);
            }
        }

        private void PollNether()
    {
        try
        {
            var sub = UnityEngine.Object.FindObjectOfType<Project.Nether.FloorSelection.SubViewController>();
            if (sub == null) return;
            var nm = sub._netherModel;
            if (nm == null) return;
            Plugin.CurrentNetherType = nm.NetherType;
            Plugin.CurrentNetherTypeKnown = true;
            Plugin.CurrentTreasureKey = nm.TreasureKey;
            DropStatsTracker.SetActiveAbyss(nm.NetherType);
            var cur = nm.CurrentFloorModel;
            if (cur == null) return;
            Plugin.CurrentFloorIsElite = cur.FloorType == Project.Master.NetherFloorType.BattleMiniBoss
                || cur.FloorType == Project.Master.NetherFloorType.BattleBoss;
            AutoPilot.LogNetherMap(nm.MapModel, cur);

            var sb = new StringBuilder();
            sb.Append("NETHER_FLOORS current=L").Append(cur.FloorLevel).Append("/I").Append(cur.FloorIndex)
              .Append(" ").Append(Plugin.FloorTypeName(cur.FloorType)).Append(" next=[");
            var list = cur.NextFloorModelList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var n = list[i];
                    if (n == null) continue;
                    if (i > 0) sb.Append(" | ");
                    sb.Append("L").Append(n.FloorLevel).Append("/I").Append(n.FloorIndex).Append(" ")
                      .Append(Plugin.FloorTypeName(n.FloorType));
                    if (!n.IsUnlocked) sb.Append(" locked");
                    if (n.IsSecretFloor) sb.Append(" secret");
                }
            }
            sb.Append("]");
            string sig = sb.ToString();
            if (sig != _lastNetherSig)
            {
                _lastNetherSig = sig;
                _netherSigSince = UnityEngine.Time.unscaledTime;
                Plugin.WriteLog(sig);
            }

            if (!Plugin.AutoClimb) return;
            if (Plugin.WaitingForResumedBattle) { LogAutoBlock("resume_battle_active"); return; }
            if (AutoClimbDriver.Busy) { LogAutoBlock("busy"); return; }
            if (_waitingForBattle) { LogAutoBlock("waiting_battle"); return; }
            if (AutoPilot.IsLoadingOverlayVisible()) { LogAutoBlock("loading_overlay"); return; }
            if (AutoPilot.HandleAbyssFloorCap(sub, nm, cur)) return;
            float now = UnityEngine.Time.unscaledTime;
            if (now - _netherSince < 1.0f) return;
            if (now - _netherSigSince < 1.0f) return;
            var target = AutoPilot.ChooseNextFloor(cur);
            if (target == null) { LogAutoBlock("no_target"); return; }
            if (!Plugin.TryAutoClick("floor",
                cur.FloorLevel + ":" + cur.FloorIndex + ">" + target.FloorLevel + ":" + target.FloorIndex))
            {
                LogAutoBlock("floor_click_cooldown");
                return;
            }
            _lastAutoBlock = null;
            if (AutoPilot.IsBattleFloor(target.FloorType)) _waitingForBattle = true;
            Plugin.ResetBattleTarget("floor_pick");
            // 新深渊的战斗发生在 Nether 场景里，不经过 BattleMonitor 的 BATTLE_START；
            // 每次选层时主动重置，避免 BattleResultRecorded 一直保持 true 导致后续掉落统计全部 duplicate_record。
            Plugin.ResetDropMap();
            var choiceLog = new StringBuilder();
            choiceLog.Append("AUTO_FLOOR_CHOICES current=L").Append(cur.FloorLevel).Append("/I").Append(cur.FloorIndex);
            for (int i = 0; i < list.Count; i++)
            {
                var n = list[i];
                if (n == null) continue;
                choiceLog.Append(" [L").Append(n.FloorLevel).Append("/I").Append(n.FloorIndex)
                    .Append(" ").Append(Plugin.FloorTypeName(n.FloorType))
                    .Append(" prio=").Append(AutoPilot.FloorPriority(n.FloorType))
                    .Append(" unlocked=").Append(n.IsUnlocked)
                    .Append(" mapFloor=").Append(n.MNetherMapFloorId)
                    .Append("]");
            }
            choiceLog.Append(" -> L").Append(target.FloorLevel).Append("/I").Append(target.FloorIndex);
            Plugin.WriteLog(choiceLog.ToString());
            Plugin.WriteLog($"AUTO_FLOOR_PICK current=L{cur.FloorLevel}/I{cur.FloorIndex} -> L{target.FloorLevel}/I{target.FloorIndex} {Plugin.FloorTypeName(target.FloorType)}");
            AutoClimbDriver.PickFloorAsync(sub, target);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("nether monitor: " + e.Message); }
    }

    private string _lastAutoBlock;

    private void LogAutoBlock(string reason)
    {
        if (_lastAutoBlock == reason) return;
        _lastAutoBlock = reason;
        Plugin.WriteLog("AUTO_BLOCK " + reason);
    }
}

internal static class WindowRearranger
{
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint GwHwndNext = 0x0002;
    private const int DwmwaCloak = 13;
    private const int SwShowNoActivate = 4;
    private static readonly IntPtr HwndBottom = new IntPtr(1);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int valueSize);

    private static bool _enabled;
    private static DateTime _untilUtc = DateTime.MinValue;
    private static IntPtr _preferredUser;
    private static IntPtr _lastGame;
    private static IntPtr _lastUser;
    private static float _lastWindowPollAt = -999f;
    private static Thread _bootCloakThread;
    private static bool _bootCloakStarted;

    internal static void Begin(bool enabled)
    {
        _enabled = enabled;
        _untilUtc = DateTime.MaxValue;
        _lastGame = IntPtr.Zero;
        _lastUser = IntPtr.Zero;
        _lastWindowPollAt = -999f;
        if (!enabled)
        {
            Plugin.WriteLog("WINDOW_BACKGROUND disabled");
            return;
        }
        _preferredUser = LoadPreferredUser();
        Plugin.WriteLog("WINDOW_BACKGROUND enabled persistent");
    }

    internal static void StartBootCloak()
    {
        if (!Plugin.HideGameDuringBoot || _bootCloakStarted) return;
        _bootCloakStarted = true;
        _bootCloakThread = new Thread(BootCloakLoop)
        {
            IsBackground = true,
            Name = "AbyssSLBootCloak",
        };
        _bootCloakThread.Start();
    }

    private static void BootCloakLoop()
    {
        IntPtr cloaked = IntPtr.Zero;
        DateTime startedAt = DateTime.UtcNow;
        try
        {
            while (Plugin.HideGameDuringBoot)
            {
                if (BootMarkerMatchesCurrentProcess())
                {
                    Thread.Sleep(1000);
                    break;
                }
                if ((DateTime.UtcNow - startedAt).TotalSeconds >= 30.0) break;
                IntPtr game = FindGameWindow();
                if (game != IntPtr.Zero)
                {
                    if (cloaked != IntPtr.Zero && cloaked != game)
                    {
                        SetBootCloak(cloaked, false);
                        cloaked = IntPtr.Zero;
                    }
                    if (cloaked == IntPtr.Zero)
                    {
                        if (!SetBootCloak(game, true))
                        {
                            Plugin.WriteLog("GAME_CLOAK failed hwnd=0x" + game.ToInt64().ToString("X"));
                            break;
                        }
                        cloaked = game;
                        Plugin.WriteLog("GAME_CLOAK on hwnd=0x" + game.ToInt64().ToString("X"));
                    }
                }
                Thread.Sleep(10);
            }
        }
        catch (Exception e)
        {
            Plugin.WriteLog("GAME_CLOAK ERR " + e.Message);
        }
        finally
        {
            if (cloaked != IntPtr.Zero)
            {
                SetBootCloak(cloaked, false);
                Plugin.WriteLog("GAME_CLOAK off hwnd=0x" + cloaked.ToInt64().ToString("X"));
            }
        }
    }

    private static bool BootMarkerMatchesCurrentProcess()
    {
        try
        {
            string path = Path.Combine(Plugin.Dir, "nina_game_ready.txt");
            if (!File.Exists(path)) return false;
            int pid;
            return int.TryParse(File.ReadAllText(path).Trim(), out pid)
                && pid == Process.GetCurrentProcess().Id;
        }
        catch { return false; }
    }

    private static bool SetBootCloak(IntPtr h, bool on)
    {
        try
        {
            int value = on ? 1 : 0;
            int hr = DwmSetWindowAttribute(h, DwmwaCloak, ref value, sizeof(int));
            if (hr != 0)
            {
                Plugin.WriteLog("GAME_CLOAK hr=0x" + hr.ToString("X8") + " on=" + on);
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            Plugin.WriteLog("GAME_CLOAK ERR " + e.Message);
            return false;
        }
    }

    internal static void Poll()
    {
        if (!_enabled || DateTime.UtcNow > _untilUtc) return;
        float now = UnityEngine.Time.unscaledTime;
        if (now - _lastWindowPollAt < 0.1f) return;
        _lastWindowPollAt = now;
        try
        {
            if (Process.GetProcessesByName("NinaPet").Length > 0) return;
        }
        catch { }
        try
        {
            IntPtr game = FindGameWindow();
            if (game == IntPtr.Zero || IsIconic(game))
            {
                SendDmmToBottom();
                return;
            }

            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != game && !IsExcluded(foreground))
                SetPreferredUser(foreground);

            IntPtr user = _preferredUser;
            if (user == IntPtr.Zero || !IsWindow(user) || IsExcluded(user))
            {
                user = FindNextWindow(game);
                if (user != IntPtr.Zero) SetPreferredUser(user);
            }

            if (game != _lastGame || user != _lastUser)
            {
                Plugin.WriteLog("WINDOW_BACKGROUND game=0x" + game.ToInt64().ToString("X")
                    + " user=0x" + user.ToInt64().ToString("X") + " fg=0x" + foreground.ToInt64().ToString("X"));
                _lastGame = game;
                _lastUser = user;
            }

            SetWindowPos(game, HwndBottom, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
            SendDmmToBottom();
        }
        catch (Exception e)
        {
            Plugin.WriteLog("WINDOW_BACKGROUND_ERR " + e.Message);
        }
    }

    private static IntPtr FindGameWindow()
    {
        try
        {
            var p = Process.GetCurrentProcess();
            p.Refresh();
            IntPtr h = p.MainWindowHandle;
            if (h != IntPtr.Zero && IsWindowVisible(h)) return h;
        }
        catch { }

        uint currentPid = (uint)Process.GetCurrentProcess().Id;
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (!IsWindowVisible(h)) return true;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid != currentPid) return true;
            var cls = new StringBuilder(128);
            GetClassName(h, cls, cls.Capacity);
            var title = new StringBuilder(256);
            GetWindowText(h, title, title.Capacity);
            if (cls.ToString().IndexOf("Unity", StringComparison.OrdinalIgnoreCase) >= 0
                || title.Length > 0)
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void SendDmmToBottom(IntPtr except = default(IntPtr))
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("DMMGamePlayer"))
            {
                IntPtr h = p.MainWindowHandle;
                if (h == IntPtr.Zero || h == except || !IsWindowVisible(h) || !IsIconic(h)) continue;
                ShowWindow(h, SwShowNoActivate);
            }
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (h == except || !IsWindowVisible(h) || !IsDmmWindow(h)) return true;
                SetWindowPos(h, HwndBottom, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    private static bool IsDmmWindow(IntPtr h)
    {
        if (h == IntPtr.Zero) return false;
        try
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return false;
            string name = Process.GetProcessById((int)pid).ProcessName;
            return string.Equals(name, "DMMGamePlayer", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static IntPtr FindNextWindow(IntPtr game)
    {
        try
        {
            IntPtr h = GetWindow(game, GwHwndNext);
            int guard = 0;
            while (h != IntPtr.Zero && guard++ < 64)
            {
                if (IsWindowVisible(h) && !IsExcluded(h))
                {
                    var title = new StringBuilder(256);
                    GetWindowText(h, title, title.Capacity);
                    if (title.Length > 0) return h;
                }
                h = GetWindow(h, GwHwndNext);
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    private static bool IsExcluded(IntPtr h)
    {
        if (!IsWindow(h)) return true;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (pid == (uint)Process.GetCurrentProcess().Id) return true;
        try
        {
            string name = Process.GetProcessById((int)pid).ProcessName;
            if (string.Equals(name, "DMMGamePlayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "NinaPet", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch { }
        try
        {
            var cls = new StringBuilder(128);
            GetClassName(h, cls, cls.Capacity);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")
                return true;
        }
        catch { }
        return false;
    }

    private static void ForceForeground(IntPtr h)
    {
        try
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return;
            if (GetForegroundWindow() == h) return;
            uint fgPid;
            uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out fgPid);
            uint currentThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (fgThread != 0 && fgThread != currentThread)
                    attached = AttachThreadInput(currentThread, fgThread, true);
                SetForegroundWindow(h);
            }
            finally
            {
                if (attached) AttachThreadInput(currentThread, fgThread, false);
            }
        }
        catch { }
    }

    internal static bool FocusGameWindow()
    {
        try
        {
            IntPtr game = FindGameWindow();
            if (game == IntPtr.Zero) return false;
            if (IsIconic(game)) ShowWindow(game, 9);
            ForceForeground(game);
            return GetForegroundWindow() == game;
        }
        catch { return false; }
    }

    private static void SetPreferredUser(IntPtr h)
    {
        if (h == _preferredUser) return;
        _preferredUser = h;
        try
        {
            File.WriteAllText(Path.Combine(Plugin.Dir, "last_user_window.txt"), h.ToInt64().ToString());
        }
        catch { }
    }

    private static IntPtr LoadPreferredUser()
    {
        try
        {
            string path = Path.Combine(Plugin.Dir, "last_user_window.txt");
            if (!File.Exists(path)) return IntPtr.Zero;
            long value;
            if (long.TryParse(File.ReadAllText(path).Trim(), out value))
            {
                IntPtr h = new IntPtr(value);
                if (IsWindow(h) && !IsExcluded(h)) return h;
            }
        }
        catch { }
        return IntPtr.Zero;
    }
}
