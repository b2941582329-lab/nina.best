using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AbyssSL;

internal static class AutoClimbDriver
{
    internal static bool Busy;

    internal static void PickFloorAsync(
        Project.Nether.FloorSelection.SubViewController sub,
        Project.Nether.FloorSelection.NetherFloorModel target)
    {
        Busy = true;
        try
        {
            Plugin.WriteLog($"AUTO_FLOOR_CLICK L{target.FloorLevel}/I{target.FloorIndex} {Plugin.FloorTypeName(target.FloorType)}");
            var task = sub.OnFloorClickedEventAsync(target.FloorLevel, target.FloorIndex);
            var awaiter = task.GetAwaiter();
            awaiter.OnCompleted(() =>
            {
                try
                {
                    awaiter.GetResult();
                    Plugin.WriteLog($"AUTO_FLOOR_CLICK_DONE L{target.FloorLevel}/I{target.FloorIndex}");
                }
                catch (Exception e)
                {
                    Plugin.Logger.LogWarning("auto climb: " + e.Message);
                }
                finally
                {
                    Busy = false;
                }
            });
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("auto climb: " + e.Message);
            Busy = false;
        }
    }
}

internal static class AutoPilot
{
    private static int _lastPopupId = int.MinValue;
    private static float _lastPopupActionAt = -999f;
    private static int _lastResumePopupId = int.MinValue;
    private static float _lastResumeActionAt = -999f;
    private static int _lastResultViewId = int.MinValue;
    private static float _resultViewSeenAt;
    private static bool _resultAbyssCodeHandled;
    private static int _abyssCodePopupId = int.MinValue;
    private static bool _abyssCodeCardSelected;
    private static string _lastAbyssCodeBlock;
    private static bool _resultContinueClicked;
    private static int _lastTryoutResultId = int.MinValue;
    private static float _tryoutResultSeenAt;
    private static bool _tryoutResultClicked;
    private static int _lastUnknownPopupId = int.MinValue;
    private static int _lastTitleActionId = int.MinValue;
    private static float _lastTitleActionAt = -999f;
    private static float _titleReadySince = -1f;
    private static float _homeSceneEnteredAt = -1f;
    private static float _lastHomeGateLogAt = -999f;
    private static Project.Outgame.GlobalHeaderViewController _cachedHomeHeader;
    private static string _lastTitleState;
    private static int _titleStateTopViewId = int.MinValue;
    private static int _pendingEventConfirmId = int.MinValue;
    private static float _pendingEventConfirmAt = -999f;
    private static int _pendingRecoverConfirmId = int.MinValue;
    private static float _pendingRecoverConfirmAt = -999f;
    private static int _lastNetherResultId = int.MinValue;
    private static int _lastMapLogId = int.MinValue;
    private static int _treasurePopupId = int.MinValue;
    private static int _treasureOption;
    private static float _treasureOptionAt = -999f;
    private const int CombatScoreUnit = 1000;
    private const int StrongScoreUnit = 1000000;
    private static bool _netherResultSkipClicked;
    private static bool _netherResultNextClicked;
    private static int _lastFloorSelectId = int.MinValue;
    private static float _floorSelectModeAt = -999f;
    private static float _floorSelectLabelAt = -999f;
    private static bool _awaitingNetherParty;
    private static int _lastNewAbyssDiffId = int.MinValue;
    private static float _lastNewAbyssDiffLogAt = -999f;
    private static bool _abyssRetreatRequested;
    private static int _lastPartyChallengeDisabledId = int.MinValue;
    private static int _lastAbyssSkipBlockedId = int.MinValue;
    private static int _soundCautionId = int.MinValue;
    private static int _soundCautionClicks;
    private static float _soundCautionSince = -1f;
    internal static float LastTitleStateChangeAt;

    private static bool ShouldHandleResume(UnityEngine.Object popup)
    {
        int id = popup.GetInstanceID();
        float now = UnityEngine.Time.unscaledTime;
        if (id == _lastResumePopupId && now - _lastResumeActionAt < 2f) return false;
        _lastResumePopupId = id;
        _lastResumeActionAt = now;
        return true;
    }

    private static Project.PopupBase GetFrontMostPopup()
    {
        try
        {
            var popupService = UnityEngine.Object.FindObjectOfType<Project.PopupService>();
            if (popupService != null) return popupService.GetFrontMostPopup();
        }
        catch { }
        return null;
    }

    internal static bool HandleResumePopup()
    {
        try
        {
            bool popupServiceFound = false;
            Project.PopupBase frontMost = null;
            try
            {
                var popupService = UnityEngine.Object.FindObjectOfType<Project.PopupService>();
                if (popupService != null)
                {
                    popupServiceFound = true;
                    frontMost = popupService.GetFrontMostPopup();
                }
            }
            catch { }
            // No popup at all: this is the common Home state. Avoid scanning
            // every PopupBase twice per second just to find a resume prompt.
            if (popupServiceFound && frontMost == null)
            {
                // The user may have manually closed the resume prompt to do
                // something else on Home. Do not leave the resume gate stuck
                // just because the server still reports interrupted data.
                Plugin.WaitingForResumedBattle = false;
                return false;
            }
            var battleSession = UnityEngine.Object.FindObjectOfType<Project.Home.BattleSessionConfirmPopup>();
            if (battleSession != null)
            {
                Plugin.WaitingForResumedBattle = true;
                if (frontMost != null
                    && frontMost.GetInstanceID() != battleSession.GetInstanceID())
                    return false;
                if (!battleSession.IsClosing && ShouldHandleResume(battleSession))
                {
                    var confirmButton = battleSession.GetConfirmButton();
                    if (confirmButton != null)
                    {
                        if (Plugin.TryAutoClick("resume", battleSession.GetInstanceID().ToString()))
                        {
                            confirmButton.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP resume_battle type=BattleSessionConfirmPopup");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT resume_battle");
                        }
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_POPUP resume_battle no_confirm type=BattleSessionConfirmPopup");
                    }
                }
                return true;
            }

            var popups = UnityEngine.Object.FindObjectsOfType<Project.PopupBase>();
            if (popups == null || popups.Length == 0) return false;
            for (int i = 0; i < popups.Length; i++)
            {
                var popup = popups[i];
                if (popup == null || popup.IsClosing) continue;
                bool match = false;
                try
                {
                    var texts = popup.GetComponentsInChildren<TMPro.TMP_Text>(true);
                    if (texts != null)
                    {
                        for (int j = 0; j < texts.Length; j++)
                        {
                            var tx = texts[j];
                            if (tx == null) continue;
                            string s = tx.text;
                            if (string.IsNullOrEmpty(s)) continue;
                            if (s.Contains("回归确认") || s.Contains("復帰確認") || s.Contains("回帰確認")
                                || s.Contains("战斗中断数据") || s.Contains("バトルの中断データ") || s.Contains("中断データが残っています"))
                            {
                                match = true;
                                break;
                            }
                        }
                    }
                }
                catch { }
                if (!match) continue;
                Plugin.WaitingForResumedBattle = true;
                if (frontMost != null
                    && frontMost.GetInstanceID() != popup.GetInstanceID())
                    return false;

                if (!ShouldHandleResume(popup)) return true;

                var confirm = popup.GetConfirmButton();
                if (confirm != null)
                {
                    if (Plugin.TryAutoClick("resume", popup.GetInstanceID().ToString()))
                    {
                        confirm.onClick.Invoke();
                        Plugin.WriteLog($"AUTO_POPUP resume_battle type={popup.GetType().Name}");
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT resume_battle");
                    }
                }
                else
                {
                    Plugin.WriteLog($"AUTO_POPUP resume_battle no_confirm type={popup.GetType().Name}");
                }
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("resume popup: " + e.Message); }
        return false;
    }

    internal static bool IsBattleFloor(Project.Master.NetherFloorType t)
    {
        return t == Project.Master.NetherFloorType.Battle
            || t == Project.Master.NetherFloorType.BattleBoss
            || t == Project.Master.NetherFloorType.BattleMiniBoss;
    }

    internal static bool IsStrongEnemyFloor(Project.Master.NetherFloorType t)
    {
        return t == Project.Master.NetherFloorType.BattleMiniBoss
            || t == Project.Master.NetherFloorType.BattleBoss;
    }

    internal static int FloorPriority(Project.Master.NetherFloorType t)
    {
        switch (t)
        {
            case Project.Master.NetherFloorType.BattleBoss: return 0;
            case Project.Master.NetherFloorType.BattleMiniBoss: return 1;
            case Project.Master.NetherFloorType.Battle: return 2;
            case Project.Master.NetherFloorType.Recovery: return 3;
            case Project.Master.NetherFloorType.Event: return 4;
            case Project.Master.NetherFloorType.Shop: return 5;
            case Project.Master.NetherFloorType.Treasure: return 6;
            default: return -1;
        }
    }

    private static bool IsAbyssModeEnabled(Project.Master.NetherType type)
    {
        if (type == Project.Master.NetherType.Nether2) return Plugin.AutoEnterNewAbyss;
        return Plugin.AutoEnterOldAbyss;
    }

    private static int RecoverChoiceRank(Project.Nether.NetherRecoverPopup.NetherRecoverPanelType type)
    {
        switch (type)
        {
            case Project.Nether.NetherRecoverPopup.NetherRecoverPanelType.Cleanse: return 0;
            case Project.Nether.NetherRecoverPopup.NetherRecoverPanelType.Rest: return 1;
            case Project.Nether.NetherRecoverPopup.NetherRecoverPanelType.Change: return 2;
            default: return 9;
        }
    }

    private static string SafeText(TMPro.TMP_Text text)
    {
        try { return text != null && text.text != null ? text.text.Replace("\r", " ").Replace("\n", " ") : ""; }
        catch { return ""; }
    }

    private static bool ContainsAny(string text, params string[] needles)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < needles.Length; i++)
            if (!string.IsNullOrEmpty(needles[i]) && text.Contains(needles[i])) return true;
        return false;
    }

    private static bool IsRedText(TMPro.TMP_Text text)
    {
        try
        {
            if (text == null) return false;
            UnityEngine.Color c = text.color;
            return c.r > 0.55f && c.r > c.g * 1.25f && c.r > c.b * 1.25f;
        }
        catch { return false; }
    }

    private static int EventChoiceRank(
        Project.Nether.NetherEventPopup.NetherEventPanelView view,
        string title,
        string effect)
    {
        string all = (title + " " + effect).ToLowerInvariant();
        bool red = IsRedText(view.TitleText) || IsRedText(view.EffectText);
        // Golden altar event in the new abyss: spend all abyss coins by default.
        if (ContainsAny(title, "【全投資】", "【全投资】", "全投資", "全投资"))
            return -10;
        // Damage-test ("打桩") event: prefer the challenge option by default.
        if (IsDamageTestBattleChoice(title, effect))
            return -5;
        bool erosion = ContainsAny(all, "浸食", "侵食", "侵蚀", "浸蝕")
            && ContainsAny(all, "上昇", "増加", "アップ", "增加", "上升", "提高", "上がる", "増える", "増やす", "増え", "+", "＋");
        if (erosion) return 90;

        // The "start special battle" result is a fixed white summary text.
        if (IsEventSpecialBattle(title, effect))
            return 0;

        bool hpMention = ContainsAny(all, "hp", "体力", "生命", "ダメージ", "伤害", "負傷", "受伤");
        bool hpLoss = hpMention && ContainsAny(all, "減少", "减少", "消費", "消耗", "ダメージ", "伤害", "失う", "低下", "マイナス", "減る", "減ら", "下がる", "下げる", "-", "−", "ダウン");
        bool coin = ContainsAny(all, "アビスコイン", "深淵幣", "深渊币", "深渊硬币", "深淵硬币", "abyss coin")
            && ContainsAny(all, "消費", "消费", "消耗", "使用", "支払", "支付", "扣", "減少", "减少", "失う", "使う", "-");
        bool otherNegative = ContainsAny(all,
            "ダメージ", "伤害", "負傷", "受伤", "呪い", "诅咒", "弱体", "虚弱", "デバフ", "debuff",
            "状態異常", "状态异常", "罠", "陷阱", "ペナルティ", "惩罚", "リスク", "风险");
        bool positive = ContainsAny(all,
            "回復", "回复", "獲得", "获得", "上昇", "上升", "アップ", "強化", "强化",
            "増加", "增加", "治癒", "治愈", "利益", "お得", "入手", "+", "＋");

        if (!red && !hpLoss && !otherNegative)
        {
            if (!coin) return 1;
            if (positive) return 2;
            return 3;
        }
        if (coin) return 3;
        if (hpLoss) return 4;
        if (otherNegative) return 5;
        return 6;
    }

    private static bool IsEventSpecialBattle(string title, string effect)
    {
        return ContainsAny(effect,
            "特殊なバトル開始", "开始特殊战斗", "開始特殊戰鬥",
            "开始特殊戰鬥", "開始特殊战斗");
    }

    private static bool IsDamageTestBattleChoice(string title, string effect)
    {
        string all = ((title ?? "") + " " + (effect ?? "")).Trim();
        return ContainsAny(all, "【挑戦】", "【挑战】", "【挑戰】", "挑戦", "挑战", "挑戰")
            && ContainsAny(all, "手合わせ", "手合せ", "切磋", "比试", "較量", "较量");
    }

    private static bool IsRouletteRetreatResultText(string effect)
    {
        if (string.IsNullOrEmpty(effect)) return false;
        string s = effect.Trim();
        s = s.Replace("\r", "").Replace("\n", "").Trim();
        return s == "离开了轮盘台。" || s == "離開了輪盤台。"
            || s == "ルーレット台を後にした。";
    }

    private static bool IsRouletteRetreatChoice(string title, string effect)
    {
        if (IsRouletteRetreatResultText(effect)) return true;
        string all = ((title ?? "") + " " + (effect ?? "")).Trim();
        return ContainsAny(all,
            "【脱离】", "【離開】", "【离开】", "【離脱】", "【撤退】",
            "脱离轮盘", "離開了輪盤台", "离开了轮盘台",
            "ルーレット台を後にした", "離脱する");
    }

    private static bool IsPlaceholderEventChoice(string title, string effect)
    {
        string all = ((title ?? "") + " " + (effect ?? "")).Trim();
        return ContainsAny(all,
            "行动行动", "行動行動", "行动 行动", "行動 行動",
            "效果说明", "効果説明", "效果說明");
    }

    internal static Project.Nether.FloorSelection.NetherFloorModel ChooseNextFloor(
        Project.Nether.FloorSelection.NetherFloorModel current)
    {
        if (current == null) return null;
        var list = current.NextFloorModelList;
        if (list == null) return null;
        Project.Nether.FloorSelection.NetherFloorModel best = null;
        for (int pass = 0; pass < (Plugin.AvoidSecretTreasure ? 2 : 1); pass++)
        {
            bool avoidSecret = Plugin.AvoidSecretTreasure && pass == 0;
            Project.Nether.FloorSelection.NetherFloorModel passBest = null;
            int bestPriority = int.MaxValue;
            int bestCombat = int.MinValue;
            var memo = new Dictionary<long, int>();
            var active = new HashSet<long>();
            bool preferStrong = Plugin.PreferStrongEnemyRoute;
            for (int i = 0; i < list.Count; i++)
            {
                var n = list[i];
                if (n == null || !n.IsUnlocked) continue;
                if (n.FloorLevel == current.FloorLevel && n.FloorIndex == current.FloorIndex) continue;
                if (avoidSecret && IsSecretTreasure(n)) continue;
                int combat = BestCombatPath(n, memo, active, avoidSecret, preferStrong);
                int p = FloorPriority(n.FloorType);
                if (p < 0) continue;
                if (combat > bestCombat || (combat == bestCombat && p < bestPriority))
                {
                    bestCombat = combat;
                    bestPriority = p;
                    passBest = n;
                }
            }
            if (passBest != null)
            {
                best = passBest;
                break;
            }
        }
        return best;
    }

    private static bool IsSecretTreasure(
        Project.Nether.FloorSelection.NetherFloorModel node)
    {
        return node != null
            && node.IsSecretFloor
            && node.FloorType == Project.Master.NetherFloorType.Treasure;
    }

    private static long FloorKey(Project.Nether.FloorSelection.NetherFloorModel node)
    {
        return ((long)node.FloorLevel << 32) ^ (uint)node.FloorIndex;
    }

    private static int BestCombatPath(
        Project.Nether.FloorSelection.NetherFloorModel node,
        Dictionary<long, int> memo,
        HashSet<long> active)
    {
        return BestCombatPath(node, memo, active, Plugin.AvoidSecretTreasure, Plugin.PreferStrongEnemyRoute);
    }

    private static int BestCombatPath(
        Project.Nether.FloorSelection.NetherFloorModel node,
        Dictionary<long, int> memo,
        HashSet<long> active,
        bool avoidSecret)
    {
        return BestCombatPath(node, memo, active, avoidSecret, Plugin.PreferStrongEnemyRoute);
    }

    private static int BestCombatPath(
        Project.Nether.FloorSelection.NetherFloorModel node,
        Dictionary<long, int> memo,
        HashSet<long> active,
        bool avoidSecret,
        bool preferStrong)
    {
        if (node == null) return 0;
        if (avoidSecret && IsSecretTreasure(node)) return 0;
        long key = FloorKey(node);
        int cached;
        if (memo.TryGetValue(key, out cached)) return cached;
        if (!active.Add(key)) return 0;
        int self = IsBattleFloor(node.FloorType) ? CombatScoreUnit : 0;
        if (preferStrong && IsStrongEnemyFloor(node.FloorType)) self += StrongScoreUnit;
        int bestNext = 0;
        var next = node.NextFloorModelList;
        if (next != null)
        {
            for (int i = 0; i < next.Count; i++)
            {
                var n = next[i];
                if (n == null) continue;
                if (!n.IsUnlocked) continue;
                if (n.FloorLevel < node.FloorLevel) continue;
                if (n.FloorLevel == node.FloorLevel && n.FloorIndex == node.FloorIndex) continue;
                if (avoidSecret && IsSecretTreasure(n)) continue;
                int value = BestCombatPath(n, memo, active, avoidSecret, preferStrong);
                if (value > bestNext) bestNext = value;
            }
        }
        active.Remove(key);
        int result = self + bestNext;
        // With equal primary scores, prefer the path containing fewer treasure
        // nodes. StrongScoreUnit outranks CombatScoreUnit, and total combat
        // count is the secondary score when strong-enemy routing is enabled.
        if (node.FloorType == Project.Master.NetherFloorType.Treasure) result -= 1;
        memo[key] = result;
        return result;
    }

    private static string DescribeBestPath(
        Project.Nether.FloorSelection.NetherFloorModel start,
        Dictionary<long, int> memo)
    {
        var sb = new System.Text.StringBuilder();
        var node = start;
        int guard = 0;
        while (node != null && guard++ < 500)
        {
            if (sb.Length > 0) sb.Append(" > ");
            sb.Append("L").Append(node.FloorLevel).Append("/I").Append(node.FloorIndex)
                .Append(" ").Append(Plugin.FloorTypeName(node.FloorType));
            if (sb.Length > 3500) break;
            Project.Nether.FloorSelection.NetherFloorModel bestNext = null;
            int bestScore = int.MinValue;
            int bestPriority = int.MaxValue;
            var nexts = node.NextFloorModelList;
            if (nexts != null)
            {
                for (int i = 0; i < nexts.Count; i++)
                {
                    var next = nexts[i];
                    if (next == null || !next.IsUnlocked) continue;
                    if (Plugin.AvoidSecretTreasure && IsSecretTreasure(next)) continue;
                    int score = BestCombatPath(next, memo, new HashSet<long>());
                    int priority = FloorPriority(next.FloorType);
                    if (score > bestScore || (score == bestScore && priority < bestPriority))
                    {
                        bestScore = score;
                        bestPriority = priority;
                        bestNext = next;
                    }
                }
            }
            node = bestNext;
        }
        return sb.ToString();
    }

    internal static void LogNetherMap(
        Project.Nether.FloorSelection.NetherMapModel map,
        Project.Nether.FloorSelection.NetherFloorModel current)
    {
        if (map == null) return;
        int id = map.GetHashCode();
        if (id == _lastMapLogId) return;
        _lastMapLogId = id;
        try
        {
            int best = -1;
            string bestPath = "";
            if (current != null)
            {
                var memo = new Dictionary<long, int>();
                best = BestCombatPath(current, memo, new HashSet<long>());
                bestPath = DescribeBestPath(current, memo);
            }
            int levels = 0;
            int nodes = 0;
            int locked = 0;
            int battle = 0;
            int mini = 0;
            int boss = 0;
            int junk = 0;
            var samples = new System.Text.StringBuilder();
            var graph = new System.Text.StringBuilder();
            var dict = map.FloorModelListPerFloorLevel;
            if (dict != null)
            {
                foreach (var pair in dict)
                {
                    levels++;
                    var list = pair.Value;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var node = list[i];
                        if (node == null) continue;
                        nodes++;
                        if (!node.IsUnlocked) locked++;
                        switch (node.FloorType)
                        {
                            case Project.Master.NetherFloorType.Battle: battle++; break;
                            case Project.Master.NetherFloorType.BattleMiniBoss: mini++; break;
                            case Project.Master.NetherFloorType.BattleBoss: boss++; break;
                            default: junk++; break;
                        }
                        if (!node.IsUnlocked && samples.Length < 400)
                        {
                            samples.Append(" L").Append(node.FloorLevel).Append("/I").Append(node.FloorIndex)
                                .Append(" ").Append(Plugin.FloorTypeName(node.FloorType))
                                .Append(" next=").Append(node.NextFloorModelList != null ? node.NextFloorModelList.Count : -1);
                        }
                        if (graph.Length < 6000)
                        {
                            graph.Append(" L").Append(node.FloorLevel).Append("/I").Append(node.FloorIndex)
                                .Append(" ").Append(Plugin.FloorTypeName(node.FloorType))
                                .Append(node.IsSecretFloor ? " secret" : "")
                                .Append(node.IsUnlocked ? "" : " locked")
                                .Append(" ->");
                            var nexts = node.NextFloorModelList;
                            if (nexts == null) graph.Append(" null");
                            else if (nexts.Count == 0) graph.Append(" end");
                            else
                            {
                                for (int j = 0; j < nexts.Count; j++)
                                {
                                    var next = nexts[j];
                                    if (next != null)
                                        graph.Append(" L").Append(next.FloorLevel).Append("/I").Append(next.FloorIndex);
                                }
                            }
                        }
                    }
                }
            }
            Plugin.WriteLog($"NETHER_MAP id={id} best={best} route={(Plugin.PreferStrongEnemyRoute ? "strong" : "combat")} levels={levels} nodes={nodes} locked={locked} battle={battle} mini={mini} boss={boss} junk={junk} max={map.MaxTotalFloorSize} start={map.StartFloorLevel}");
            Plugin.WriteLog("NETHER_PATH " + bestPath);
            Plugin.WriteLog("NETHER_GRAPH" + graph);
            Plugin.WriteLog("NETHER_LOCKED_SAMPLE" + samples);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("nether map log: " + e.Message); }
    }

    private static bool ShouldHandlePopup(UnityEngine.Object popup)
    {
        int id = popup.GetInstanceID();
        float now = UnityEngine.Time.unscaledTime;
        if (id == _lastPopupId && now - _lastPopupActionAt < 2f) return false;
        _lastPopupId = id;
        _lastPopupActionAt = now;
        return true;
    }

    private static bool HasPendingResumeBattle()
    {
        try
        {
            var header = _cachedHomeHeader;
            if (header == null)
            {
                header = UnityEngine.Object.FindObjectOfType<Project.Outgame.GlobalHeaderViewController>();
                _cachedHomeHeader = header;
            }
            if (header == null || header._userData == null) return false;
            var store = header._userData.ResumeBattleSessionDataStore;
            if (store == null) return false;
            var session = store.Get();
            return session != null
                && session.Status == Project.Api.BattleSessionStatusType.HasData;
        }
        catch
        {
            return false;
        }
    }

    internal static bool HandleAbyssNavigation()
    {
        try
        {
            if (_awaitingNetherParty)
            {
                string partyScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (HandleNetherPartyFormation()) return true;
                if (partyScene == "Home" || partyScene == "Title" || partyScene == "NetherTop")
                {
                    _awaitingNetherParty = false;
                }
                else
                {
                    return true;
                }
            }

            var result = UnityEngine.Object.FindObjectOfType<Project.NetherTop.Result.SubViewController>();
            if (result != null)
                return HandleNetherRunResult(result);

            var floorSelect = UnityEngine.Object.FindObjectOfType<Project.Nether.Party.FloorLevelSelect.SubViewController>();
            if (floorSelect != null)
                return HandleNetherStartFloorSelection(floorSelect);

            var top1 = UnityEngine.Object.FindObjectOfType<Project.NetherTop.Top.SubViewController>();
            if (top1 != null && top1.gameObject.activeInHierarchy)
            {
                if (!Plugin.AutoEnterOldAbyss)
                {
                    if (Plugin.AutoEnterNewAbyss
                        && top1._switchToNetherTop2Button != null
                        && top1._switchToNetherTop2Button.gameObject.activeInHierarchy
                        && top1._switchToNetherTop2Button.interactable)
                    {
                        if (!Plugin.TryAutoClick("abyss_entry", "switch_old_to_new"))
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT abyss_switch_new");
                            return true;
                        }
                        top1._switchToNetherTop2Button.onClick.Invoke();
                        Plugin.WriteLog("AUTO_ABYSS_MODE_SWITCH old_to_new");
                    }
                    return true;
                }
                if (top1._startButton != null && top1._startButton.gameObject.activeInHierarchy
                    && top1._startButton.interactable)
                {
                    if (!Plugin.TryAutoClick("abyss_entry", "nether_top1:" + top1.GetInstanceID()))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT nether_start");
                        return true;
                    }
                    top1._startButton.onClick.Invoke();
                    Plugin.WriteLog("AUTO_NETHER_START mode=Nether1");
                    return true;
                }
                return true;
            }
            var top2 = UnityEngine.Object.FindObjectOfType<Project.NetherTop.Top2.SubViewController>();
            if (top2 != null && top2.gameObject.activeInHierarchy)
            {
                if (!Plugin.AutoEnterNewAbyss)
                {
                    if (Plugin.AutoEnterOldAbyss
                        && top2._switchToNetherTop1Button != null
                        && top2._switchToNetherTop1Button.gameObject.activeInHierarchy
                        && top2._switchToNetherTop1Button.interactable)
                    {
                        if (!Plugin.TryAutoClick("abyss_entry", "switch_new_to_old"))
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT abyss_switch_old");
                            return true;
                        }
                        top2._switchToNetherTop1Button.onClick.Invoke();
                        Plugin.WriteLog("AUTO_ABYSS_MODE_SWITCH new_to_old");
                    }
                    return true;
                }
                if (top2._startButton != null && top2._startButton.gameObject.activeInHierarchy
                    && top2._startButton.interactable)
                {
                    if (!Plugin.TryAutoClick("abyss_entry", "nether_top2:" + top2.GetInstanceID()))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT nether_start");
                        return true;
                    }
                    top2._startButton.onClick.Invoke();
                    Plugin.WriteLog("AUTO_NETHER_START mode=Nether2");
                    return true;
                }
                return true;
            }

            // 主界面 -> 任务 -> 深渊入口的导航点击单独开关控制。
            // 关闭后仍可在深渊入口自动选老/新深渊、开始、选层和结算返回。
            if (!Plugin.AutoNavigateAbyssEntry) return false;

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != "Home")
            {
                _homeSceneEnteredAt = -1f;
                _cachedHomeHeader = null;
            }
            else if (Plugin.AutoResumeBattle)
            {
                float homeNow = UnityEngine.Time.unscaledTime;
                if (_homeSceneEnteredAt < 0f) _homeSceneEnteredAt = homeNow;
                if (Plugin.WaitingForResumedBattle)
                {
                    if (homeNow - _lastHomeGateLogAt >= 5f)
                    {
                        _lastHomeGateLogAt = homeNow;
                        Plugin.WriteLog("AUTO_BLOCK home_resume_pending");
                    }
                    return true;
                }
                if (homeNow - _homeSceneEnteredAt < 15f)
                {
                    if (homeNow - _lastHomeGateLogAt >= 5f)
                    {
                        _lastHomeGateLogAt = homeNow;
                        Plugin.WriteLog("AUTO_BLOCK home_resume_grace remaining="
                            + (15f - (homeNow - _homeSceneEnteredAt)).ToString("F1"));
                    }
                    return true;
                }
            }
            if (scene == "Home")
            {
                // Never click the Home quest button underneath another popup.
                if (GetFrontMostPopup() != null) return true;
                var footer = UnityEngine.Object.FindObjectOfType<Project.Outgame.GlobalFooterViewController>();
                if (footer != null && footer._questButton != null
                    && footer._questButton.Button != null
                    && footer._questButton.Button.gameObject.activeInHierarchy
                    && footer._questButton.Button.interactable)
                {
                    if (!Plugin.TryAutoClick("abyss_home", "home_quest"))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT home_quest");
                        return true;
                    }
                    footer._questButton.Button.onClick.Invoke();
                    Plugin.WriteLog("AUTO_ABYSS_NAV home_quest");
                    return true;
                }
            }

            var quest = UnityEngine.Object.FindObjectOfType<Project.QuestSelect.Top.SubViewController>();
            if (quest != null && quest._netherButton != null
                && quest._netherButton.LockableButton != null)
            {
                var netherButton = quest._netherButton.LockableButton._normalButton;
                if (netherButton != null && netherButton.gameObject.activeInHierarchy
                    && netherButton.interactable)
                {
                    if (!Plugin.TryAutoClick("abyss_entry", "quest_nether"))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT quest_nether");
                        return true;
                    }
                    netherButton.onClick.Invoke();
                    Plugin.WriteLog("AUTO_ABYSS_NAV quest_nether");
                    return true;
                }
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("abyss navigation: " + e.Message); }
        return false;
    }

    private static bool HandleNetherPartyFormation()
    {
        try
        {
            var party = UnityEngine.Object.FindObjectOfType<Project.Party.Top.SubViewController>();
            if (party == null || !party.gameObject.activeInHierarchy || party._buttonView == null)
                return false;
            var confirm = party._buttonView._confirm;
            if (confirm == null || !confirm.gameObject.activeInHierarchy || !confirm.interactable)
                return false;
            if (!Plugin.TryAutoClick("abyss", "nether_party_confirm"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT nether_party_confirm");
                return true;
            }
            confirm.onClick.Invoke();
            _awaitingNetherParty = false;
            Plugin.WriteLog("AUTO_NETHER_PARTY_CONFIRM");
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("nether party confirm: " + e.Message); }
        return false;
    }

    private static bool HandleNetherRunResult(Project.NetherTop.Result.SubViewController result)
    {
        if (!IsAbyssModeEnabled(result._netherType)) return true;
        int id = result.GetInstanceID();
        if (id != _lastNetherResultId)
        {
            _lastNetherResultId = id;
            _netherResultSkipClicked = false;
            _netherResultNextClicked = false;
        }
        if (_netherResultNextClicked) return true;
        var next = result._nextButton;
        var skip = result._skipAllButton;
        if (!_netherResultSkipClicked && skip != null
            && skip.gameObject.activeInHierarchy && skip.interactable)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":skip"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT nether_result_skip");
                return true;
            }
            skip.onClick.Invoke();
            _netherResultSkipClicked = true;
            Plugin.WriteLog("AUTO_NETHER_RESULT_SKIP");
            return true;
        }
        if (next != null && next.gameObject.activeInHierarchy && next.interactable)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":next"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT nether_result_next");
                return true;
            }
            next.onClick.Invoke();
            _netherResultNextClicked = true;
            Plugin.WriteLog("AUTO_NETHER_RESULT_NEXT");
            return true;
        }
        return true;
    }

    private static bool HandleNetherStartFloorSelection(Project.Nether.Party.FloorLevelSelect.SubViewController select)
    {
        if (!IsAbyssModeEnabled(select._netherType)) return true;
        if (select._netherType == Project.Master.NetherType.Nether2)
            return HandleNewAbyssDifficultySelection(select);
        int id = select.GetInstanceID();
        if (id != _lastFloorSelectId)
        {
            _lastFloorSelectId = id;
            _floorSelectModeAt = -999f;
            _floorSelectLabelAt = -999f;
        }
        float now = UnityEngine.Time.unscaledTime;
        var levels = select._checkPointFloorLevels;
        if (levels == null || levels.Length == 0)
        {
            Plugin.WriteLog("AUTO_NETHER_START_FLOOR no_checkpoints");
            return true;
        }
        int maxIndex = 0;
        int maxFloor = levels[0];
        for (int i = 1; i < levels.Length; i++)
        {
            if (levels[i] > maxFloor)
            {
                maxFloor = levels[i];
                maxIndex = i;
            }
        }
        var checkpoint = select._checkPointSelectableView;
        bool checkpointSelected = checkpoint == null || checkpoint.IsSelected;
        if (!checkpointSelected)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":checkpoint_mode"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT checkpoint_mode");
                return true;
            }
            bool clicked = false;
            try
            {
                var root = checkpoint._viewObject != null ? checkpoint._viewObject : checkpoint.gameObject;
                var button = root.GetComponentInChildren<Project.AppButton>();
                if (button != null && button.interactable)
                {
                    button.onClick.Invoke();
                    clicked = true;
                }
            }
            catch { }
            if (!clicked) checkpoint.IsSelected = true;
            _floorSelectModeAt = now;
            Plugin.WriteLog("AUTO_NETHER_CHECKPOINT_MODE clicked=" + clicked);
            return true;
        }
        int selectedFloor = 0;
        try { selectedFloor = select.GetSelectedFloorLevel(); } catch { }
        if (selectedFloor != maxFloor)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":checkpoint_floor:" + maxFloor))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT checkpoint_floor");
                return true;
            }
            bool clicked = ClickFloorLabel(maxFloor);
            if (!clicked) SetCheckpointIndex(select, maxIndex);
            _floorSelectLabelAt = now;
            Plugin.WriteLog($"AUTO_NETHER_CHECKPOINT_FLOOR target={maxFloor} clicked={clicked}");
            return true;
        }
        if (now - _floorSelectModeAt < 0.3f || now - _floorSelectLabelAt < 0.3f)
            return true;
        var confirm = select._confirmButton;
        if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":confirm_floor"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT start_floor_confirm");
                return true;
            }
            confirm.onClick.Invoke();
            _awaitingNetherParty = true;
            Plugin.WriteLog("AUTO_NETHER_CONFIRM_START_FLOOR floor=" + maxFloor);
        }
        return true;
    }

    private static Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView FindDifficultyPanelView(
        UnityEngine.GameObject go)
    {
        if (go == null) return null;
        var view = go.GetComponent<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView>();
        if (view != null) return view;
        view = go.GetComponentInChildren<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView>(true);
        if (view != null) return view;
        return go.GetComponentInParent<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView>();
    }

    private static bool HandleNewAbyssDifficultySelection(
        Project.Nether.Party.FloorLevelSelect.SubViewController select)
    {
        int id = select.GetInstanceID();
        if (id != _lastNewAbyssDiffId)
        {
            _lastNewAbyssDiffId = id;
        }
        var views = select._difficultyViews;
        if (views == null || views.Length == 0)
        {
            Plugin.WriteLog("AUTO_NEW_ABYSS_DIFFICULTY no_views");
            return true;
        }
        int desired = Math.Max(1, Plugin.NewAbyssDifficulty);
        // _difficultyViews does not always contain every visible difficulty
        // panel. Always merge in the full child scan before choosing a level,
        // otherwise the first (level 1) panel can win and the fallback scan is
        // never reached.
        var candidates = new List<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView>();
        var seenViews = new HashSet<int>();
        for (int i = 0; i < views.Length; i++)
            AddDifficultyCandidate(views[i], candidates, seenViews);
        var allViews = select.GetComponentsInChildren<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView>(true);
        if (allViews != null)
        {
            for (int i = 0; i < allViews.Length; i++)
                AddDifficultyCandidate(allViews[i] != null ? allViews[i].gameObject : null, candidates, seenViews);
        }
        if (candidates.Count == 0)
        {
            Plugin.WriteLog("AUTO_NEW_ABYSS_DIFFICULTY no_candidates desired=" + desired
                + " views=" + views.Length + " all=" + (allViews != null ? allViews.Length : 0));
            return true;
        }
        Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView target = null;
        int targetLevel = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            var view = candidates[i];
            if (view == null || view._button == null
                || !view._button.gameObject.activeInHierarchy || !view._button.interactable)
                continue;
            int level = ParseFirstInt(view._difficultyLevelText != null ? view._difficultyLevelText.text : "");
            if (level <= 0) level = i + 1;
            if (level == desired)
            {
                targetLevel = level;
                target = view;
                break;
            }
        }
        if (target == null)
        {
            int componentCount = 0, activeButtonCount = 0, interactableButtonCount = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                var view = candidates[i];
                if (view == null) continue;
                componentCount++;
                if (view._button != null && view._button.gameObject.activeInHierarchy) activeButtonCount++;
                if (view._button != null && view._button.interactable) interactableButtonCount++;
            }
            float now = UnityEngine.Time.unscaledTime;
            if (now - _lastNewAbyssDiffLogAt >= 2f)
            {
                _lastNewAbyssDiffLogAt = now;
                var state = new System.Text.StringBuilder();
                for (int i = 0; i < candidates.Count && i < 8; i++)
                {
                    var v = candidates[i];
                    if (v == null) continue;
                    int lv = ParseFirstInt(v._difficultyLevelText != null ? v._difficultyLevelText.text : "");
                    bool active = v._button != null && v._button.gameObject.activeInHierarchy;
                    bool interactable = v._button != null && v._button.interactable;
                    if (state.Length > 0) state.Append(';');
                    state.Append(i).Append(':').Append(lv)
                        .Append(active ? "a" : "-").Append(interactable ? "i" : "-");
                }
                Plugin.WriteLog("AUTO_NEW_ABYSS_DIFFICULTY not_found desired=" + desired
                    + " views=" + views.Length + " candidates=" + candidates.Count + " components=" + componentCount
                    + " active=" + activeButtonCount + " interactable=" + interactableButtonCount
                    + " selected=" + select._selectedDifficultyIndex + " states=" + state);
            }
            return true;
        }
        if (select._selectedDifficultyIndex != targetLevel - 1)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":difficulty:" + targetLevel))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT new_abyss_difficulty");
                return true;
            }
            target._button.onClick.Invoke();
            Plugin.WriteLog($"AUTO_NEW_ABYSS_DIFFICULTY level={targetLevel} desired={desired}");
            return true;
        }
        var confirm = select._confirmButton;
        if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
        {
            if (!Plugin.TryAutoClick("abyss", id + ":difficulty_confirm"))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT new_abyss_difficulty_confirm");
                return true;
            }
            confirm.onClick.Invoke();
            _awaitingNetherParty = true;
            Plugin.WriteLog("AUTO_NEW_ABYSS_DIFFICULTY_CONFIRM level=" + targetLevel + " desired=" + desired);
        }
        return true;
    }

    private static void AddDifficultyCandidate(
        UnityEngine.GameObject go,
        List<Project.Nether.Party.FloorLevelSelect.NetherDifficultyPanelView> candidates,
        HashSet<int> seen)
    {
        if (go == null) return;
        var view = FindDifficultyPanelView(go);
        if (view == null) return;
        if (seen.Add(view.GetInstanceID())) candidates.Add(view);
    }

    private static int ParseFirstInt(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        int value = 0;
        bool seen = false;
        foreach (char c in text)
        {
            if (c >= '0' && c <= '9')
            {
                value = value * 10 + (c - '0');
                seen = true;
            }
            else if (seen) break;
        }
        return value;
    }

    internal static bool IsNewAbyss(Project.Master.NetherType type)
    {
        return type == Project.Master.NetherType.Nether2;
    }

    internal static bool IsOldAbyss(Project.Master.NetherType type)
    {
        return type == Project.Master.NetherType.Nether1;
    }

    internal static bool HandleAbyssFloorCap(
        Project.Nether.FloorSelection.SubViewController sub,
        Project.Nether.FloorSelection.NetherModel nm,
        Project.Nether.FloorSelection.NetherFloorModel current)
    {
        if (nm == null || current == null
            || (!IsNewAbyss(nm.NetherType) && !IsOldAbyss(nm.NetherType)))
        {
            _abyssRetreatRequested = false;
            return false;
        }
        bool isNew = IsNewAbyss(nm.NetherType);
        int cap = isNew ? Plugin.NewAbyssFloorsPerRun : Plugin.OldAbyssFloorsPerRun;
        bool enabled = isNew ? Plugin.NewAbyssFloorCapEnabled : Plugin.OldAbyssFloorCapEnabled;
        if (!enabled || cap <= 0)
        {
            _abyssRetreatRequested = false;
            return false;
        }
        int startFloor = 0;
        try
        {
            if (nm.MapModel != null) startFloor = nm.MapModel.StartFloorLevel;
        }
        catch { }
        int targetFloor = isNew ? cap : startFloor + cap;

        if (current.FloorLevel < targetFloor)
        {
            _abyssRetreatRequested = false;
            return false;
        }
        // 老深渊只在 Boss / checkpoint 续行点触发；中间楼层继续走，
        // 否则没有 NetherContinueConfirmPopup，会被上限状态卡死。
        if (!isNew && current.FloorType != Project.Master.NetherFloorType.BattleBoss)
        {
            if (_abyssRetreatRequested) return true;
            return false;
        }
        if (_abyssRetreatRequested) return true;
        _abyssRetreatRequested = true;
        if (isNew)
        {
            Plugin.WriteLog("AUTO_NEW_ABYSS_CAP_REACHED floor=" + current.FloorLevel
                + " -> wait NetherContinueConfirmPopup return");
        }
        else
        {
            Plugin.WriteLog("AUTO_OLD_ABYSS_CAP_REACHED start=" + startFloor
                + " target=" + targetFloor + " floor=" + current.FloorLevel
                + " -> wait NetherContinueConfirmPopup return");
        }
        return true;
    }

    private static bool ClickFloorLabel(int floor)
    {
        try
        {
            var labels = UnityEngine.Object.FindObjectsOfType<Project.Nether.Party.FloorLevelSelect.NetherFloorLevelLabelView>();
            if (labels == null) return false;
            for (int i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                if (label == null || label._button == null || label._text == null) continue;
                string text = label._text.text;
                if (string.IsNullOrEmpty(text)) continue;
                int textFloor = 0;
                foreach (char c in text)
                {
                    if (c >= '0' && c <= '9') textFloor = textFloor * 10 + (c - '0');
                    else if (textFloor > 0) break;
                }
                if (textFloor != floor) continue;
                if (!label._button.interactable) continue;
                label._button.onClick.Invoke();
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("checkpoint label: " + e.Message); }
        return false;
    }

    private static void SetCheckpointIndex(Project.Nether.Party.FloorLevelSelect.SubViewController select, int index)
    {
        try
        {
            var list = select._checkPointFloorLevelLabelSelectableViewListViewController;
            if (list == null) return;
            var prop = list.GetType().GetProperty("CurrentLabelIndexRP");
            if (prop == null) return;
            var rp = prop.GetValue(list, null);
            if (rp == null) return;
            var valueProp = rp.GetType().GetProperty("Value");
            if (valueProp == null) return;
            valueProp.SetValue(rp, index, null);
            Plugin.WriteLog("AUTO_NETHER_CHECKPOINT_INDEX index=" + index);
        }
        catch (Exception e) { Plugin.Logger.LogWarning("checkpoint index: " + e.Message); }
    }

    private static void HandleLoginBonusSkip(Project.LoginAnnouncement.LoginBonusPopup loginBonus)
    {
        try
        {
            if (loginBonus == null || loginBonus.IsClosing) return;
            var skipButton = loginBonus._skipButton;
            if (skipButton != null && skipButton.gameObject.activeInHierarchy && skipButton.interactable)
            {
                if (Plugin.TryAutoClick("popup", loginBonus.GetInstanceID() + ":login_bonus_skip"))
                {
                    skipButton.onClick.Invoke();
                    Plugin.WriteLog("AUTO_POPUP login_bonus_skip");
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT login_bonus_skip");
                }
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT login_bonus_skip_unavailable");
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("login bonus skip: " + e.Message); }
    }

    private static bool TryHandleBrowserLaunchConfirm(Project.PopupBase popup)
    {
        try
        {
            if (popup == null || popup.IsClosing) return false;
            if (!PopupContainsAny(popup,
                "启动浏览器", "啟動瀏覽器", "启动浏览器查看公告", "啟動瀏覽器查看公告",
                "ブラウザを起動", "ブラウザでお知らせ", "ブラウザで告知", "ブラウザを開",
                "ブラウザーを起動", "Browser"))
                return false;

            if (TryClickPopupBaseButtonByLabel(popup, "browser_cancel",
                "关闭", "關閉", "閉じる", "Close", "取消", "キャンセル", "Cancel"))
            {
                Plugin.WriteLog("AUTO_POPUP browser_launch_cancel");
                return true;
            }
            if (TryClickPopupButtonByLabels(popup, "browser_cancel",
                "关闭", "關閉", "閉じる", "Close", "取消", "キャンセル", "Cancel"))
            {
                Plugin.WriteLog("AUTO_POPUP browser_launch_cancel");
                return true;
            }
            Plugin.WriteLog("AUTO_BLOCK browser_launch_cancel_missing type=" + popup.GetType().Name);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("browser launch confirm: " + e.Message);
            return true;
        }
    }

    private static bool IsAbyssSkipPopup(Project.PopupBase popup)
    {
        try
        {
            if (popup == null || popup.IsClosing || popup.GetType() != typeof(Project.PopupBase))
                return false;
            var party = UnityEngine.Object.FindObjectOfType<Project.Party.Top.SubViewController>();
            if (party == null || !party.gameObject.activeInHierarchy) return false;
            return PopupContainsAny(popup, "跳过", "跳過", "スキップ", "Skip");
        }
        catch { return false; }
    }

    private static bool DeclineAbyssSkipPopup(Project.PopupBase popup)
    {
        try
        {
            int id = popup.GetInstanceID();
            var cancel = popup.GetCancelButton();
            if (cancel != null && cancel.gameObject.activeInHierarchy && cancel.interactable)
            {
                if (Plugin.TryAutoClick("popup", id + ":abyss_skip_decline"))
                {
                    cancel.onClick.Invoke();
                    Plugin.WriteLog("AUTO_POPUP abyss_skip_decline");
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT abyss_skip_decline");
                }
            }
            else if (_lastAbyssSkipBlockedId != id)
            {
                _lastAbyssSkipBlockedId = id;
                Plugin.WriteLog("AUTO_BLOCK abyss_skip_ticket");
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("abyss skip guard: " + e.Message); }
        return true;
    }

    private static bool TryClickPopupSkip(Project.PopupBase popup)
    {
        try
        {
            if (popup == null || popup.IsClosing) return false;
            bool abyssSkip = IsAbyssSkipPopup(popup);
            if (abyssSkip && !Plugin.AutoAbyssSkip)
                return DeclineAbyssSkipPopup(popup);
            if (!abyssSkip && PopupContainsAny(popup,
                "スキップ確認", "チケットを消費", "ゲートキーの消費",
                "レアスキップ", "行わない", "跳过确认", "消耗票"))
            {
                Plugin.WriteLog("AUTO_BLOCK generic_skip_ticket_confirm type=" + popup.GetType().Name);
                return false;
            }
            var buttons = popup.GetComponentsInChildren<Project.AppButton>(true);
            if (buttons == null) return false;
            Project.AppButton skipButton = null;
            string skipLabel = null;
            bool hasCancel = false;
            int skipCount = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null || !button.gameObject.activeInHierarchy || !button.interactable) continue;
                string label = button.gameObject != null ? button.gameObject.name : "";
                var tmpTexts = button.GetComponentsInChildren<TMPro.TMP_Text>(true);
                if (tmpTexts != null)
                {
                    for (int j = 0; j < tmpTexts.Length; j++)
                    {
                        var text = tmpTexts[j];
                        if (text != null) { label += " " + text.text; break; }
                    }
                }
                var uiTexts = button.GetComponentsInChildren<UnityEngine.UI.Text>(true);
                if (uiTexts != null)
                {
                    for (int j = 0; j < uiTexts.Length; j++)
                    {
                        var text = uiTexts[j];
                        if (text != null) { label += " " + text.text; break; }
                    }
                }
                bool isSkip = label.IndexOf("跳过", StringComparison.Ordinal) >= 0
                    || label.IndexOf("跳過", StringComparison.Ordinal) >= 0
                    || label.IndexOf("スキップ", StringComparison.Ordinal) >= 0
                    || label.IndexOf("Skip", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isCancel = label.IndexOf("行わない", StringComparison.Ordinal) >= 0
                    || label.IndexOf("キャンセル", StringComparison.OrdinalIgnoreCase) >= 0
                    || label.IndexOf("閉じる", StringComparison.Ordinal) >= 0
                    || label.IndexOf("やめる", StringComparison.Ordinal) >= 0
                    || label.IndexOf("取消", StringComparison.Ordinal) >= 0
                    || label.IndexOf("关闭", StringComparison.Ordinal) >= 0
                    || label.IndexOf("Cancel", StringComparison.OrdinalIgnoreCase) >= 0
                    || label.IndexOf("Close", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isCancel) hasCancel = true;
                if (!isSkip) continue;
                skipCount++;
                if (skipButton == null)
                {
                    skipButton = button;
                    skipLabel = label.Trim();
                }
            }
            if (skipButton == null) return false;
            if (!abyssSkip && (skipCount != 1 || hasCancel))
            {
                Plugin.WriteLog("AUTO_BLOCK generic_skip_ambiguous type=" + popup.GetType().Name
                    + " skips=" + skipCount + " cancel=" + hasCancel);
                return false;
            }
            if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":front_skip:" + skipButton.GetInstanceID()))
            {
                skipButton.onClick.Invoke();
                Plugin.WriteLog("AUTO_POPUP front_skip type=" + popup.GetType().Name + " label=" + skipLabel);
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT front_skip type=" + popup.GetType().Name);
            }
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("front popup skip: " + e.Message); }
        return false;
    }

    private static string GetButtonLabel(UnityEngine.UI.Button button)
    {
        if (button == null) return "";
        string label = button.gameObject != null ? button.gameObject.name : "";
        var tmpTexts = button.GetComponentsInChildren<TMPro.TMP_Text>(true);
        if (tmpTexts != null)
        {
            for (int j = 0; j < tmpTexts.Length; j++)
            {
                var text = tmpTexts[j];
                if (text != null) { label += " " + text.text; break; }
            }
        }
        var uiTexts = button.GetComponentsInChildren<UnityEngine.UI.Text>(true);
        if (uiTexts != null)
        {
            for (int j = 0; j < uiTexts.Length; j++)
            {
                var text = uiTexts[j];
                if (text != null) { label += " " + text.text; break; }
            }
        }
        return label;
    }

    private static bool TryClickPopupButtonByLabels(
        Project.PopupBase popup, string action, params string[] labels)
    {
        try
        {
            if (popup == null || popup.IsClosing || labels == null) return false;
            var buttons = popup.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            if (buttons == null) return false;
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null || !button.gameObject.activeInHierarchy || !button.interactable) continue;
                string label = GetButtonLabel(button);
                bool match = false;
                for (int j = 0; j < labels.Length; j++)
                {
                    if (!string.IsNullOrEmpty(labels[j])
                        && label.IndexOf(labels[j], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = true;
                        break;
                    }
                }
                if (!match) continue;
                if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":" + action + ":" + button.GetInstanceID()))
                {
                    button.onClick.Invoke();
                    Plugin.WriteLog("AUTO_POPUP " + action + "_labeled label=" + label.Trim());
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + action + "_labeled");
                }
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("popup labeled button: " + e.Message); }
        return false;
    }

    private static bool TryClickBaseButton(
        UnityEngine.UI.Button button, TMPro.TMP_Text labelText,
        string action, params string[] labels)
    {
        try
        {
            if (button == null || !button.gameObject.activeInHierarchy || !button.interactable) return false;
            string label = GetButtonLabel(button);
            if (labelText != null) label += " " + labelText.text;
            bool match = false;
            if (labels != null)
            {
                for (int i = 0; i < labels.Length; i++)
                {
                    if (!string.IsNullOrEmpty(labels[i])
                        && label.IndexOf(labels[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = true;
                        break;
                    }
                }
            }
            if (!match) return false;
            if (Plugin.TryAutoClick("popup", button.GetInstanceID() + ":" + action))
            {
                button.onClick.Invoke();
                Plugin.WriteLog("AUTO_POPUP " + action + "_base_label label=" + label.Trim());
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT " + action + "_base_label");
            }
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("base button label: " + e.Message); }
        return false;
    }

    private static bool TryClickPopupBaseButtonByLabel(
        Project.PopupBase popup, string action, params string[] labels)
    {
        try
        {
            if (popup == null || popup.IsClosing) return false;
            var group = popup._baseButtonGroup;
            if (group == null) return false;
            UnityEngine.UI.Button button = null;
            if (group._confirmButton != null) button = group._confirmButton.GetAppButton();
            if (TryClickBaseButton(button, group._confirmButtonText, action, labels)) return true;
            button = group._cancelButton != null ? group._cancelButton.GetAppButton() : null;
            if (TryClickBaseButton(button, group._cancelButtonText, action, labels)) return true;
            button = group._closeButton != null ? group._closeButton.GetAppButton() : null;
            if (TryClickBaseButton(button, null, action, labels)) return true;
            button = group._outerAreaButton != null ? group._outerAreaButton.GetAppButton() : null;
            if (TryClickBaseButton(button, null, action, labels)) return true;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("base group label: " + e.Message); }
        return false;
    }

    private static bool TryClickSceneButtonByLabels(string action, params string[] labels)
    {
        try
        {
            if (labels == null) return false;
            var buttons = UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Button>();
            if (buttons == null) return false;
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null || !button.gameObject.activeInHierarchy || !button.interactable) continue;
                string label = GetButtonLabel(button);
                bool match = false;
                for (int j = 0; j < labels.Length; j++)
                {
                    if (!string.IsNullOrEmpty(labels[j])
                        && label.IndexOf(labels[j], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = true;
                        break;
                    }
                }
                if (!match) continue;
                if (Plugin.TryAutoClick("popup", "scene:" + action + ":" + button.GetInstanceID()))
                {
                    button.onClick.Invoke();
                    Plugin.WriteLog("AUTO_POPUP " + action + "_scene_label label=" + label.Trim());
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + action + "_scene_label");
                }
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("scene label button: " + e.Message); }
        return false;
    }

    private static bool IsKnownPopupType(Project.PopupBase popup)
    {
        if (popup == null) return true;
        return popup is Project.LoginAnnouncement.LoginBonusPopup
            || popup is Project.Notice.SoundCautionPopup
            || popup is Project.Nether.NetherContentAcquiredPopup.NetherContentAcquiredPopup
            || popup is Project.NetherSkipPopup.NetherSkipPopup
            || popup is Project.Nether.NetherBoostConfirmPopup.NetherBoostConfirmPopup
            || popup is Project.NetherSkipFloorPopup.NetherSkipFloorPopup
            || popup is Project.Nether.NetherReturnItemSelectionPopup.NetherReturnItemSelectionPopup
            || popup is Project.NetherSkipRewardsPopup.NetherSkipRewardsPopup
            || popup is Project.Nether.AbyssCodeSelectPopup.AbyssCodeSelectPopup
            || popup is Project.Nether.NetherInsuranceApplicationConfirmPopup.NetherInsuranceApplicationConfirmPopup
            || popup is Project.Nether.NetherGameOverPopup.NetherGameOverPopup
            || popup is Project.Ingame.RetreatPopup
            || popup is Project.ConfirmButtonTwoPopup
            || popup is Project.Nether.NetherEventPopup.NetherEventPopup
            || popup is Project.Nether.NetherRecoverPopup.NetherRecoverPopup
            || popup is Project.Nether.NetherShopPopup.NetherShopPopup
            || popup is Project.Nether.NetherTreasurePopup.NetherTreasurePopup
            || popup is Project.Nether.Party.PartyConfirmPopup
            || popup is Project.Nether.NetherContinueConfirmPopup.NetherContinueConfirmPopup
            || popup is Project.Home.BattleSessionConfirmPopup;
    }

    private static bool TryTapDismissPopup(Project.PopupBase popup, string action)
    {
        try
        {
            if (popup == null || popup.IsClosing || !popup.IsBackgroundTapDismissEnabled) return false;
            if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":" + action + ":out_tap"))
            {
                popup.OnOutTap();
                Plugin.WriteLog("AUTO_POPUP " + action + "_out_tap type=" + popup.GetType().Name);
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT " + action + "_out_tap");
            }
            return true;
        }
        catch (Exception e) { Plugin.Logger.LogWarning("popup out tap: " + e.Message); }
        return false;
    }

    private static bool TryHandleReturnConfirmPopup()
    {
        try
        {
            var popups = UnityEngine.Object.FindObjectsOfType<Project.PopupBase>();
            if (popups == null) return false;
            for (int i = 0; i < popups.Length; i++)
            {
                var popup = popups[i];
                if (popup == null || popup.IsClosing || !popup.gameObject.activeInHierarchy) continue;
                if (!PopupContainsAny(popup, "真的要返回吗", "本当に戻りますか", "真的要返回"))
                    continue;
                if (TryClickPopupButtonByLabels(popup, "return_confirm",
                    "返回", "戻る", "Return"))
                    return true;
                if (TryClickPopupBaseButtonByLabel(popup, "return_confirm",
                    "返回", "戻る", "Return"))
                    return true;
                var confirm = popup.GetConfirmButton();
                if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
                {
                    if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":return_confirm"))
                    {
                        confirm.onClick.Invoke();
                        Plugin.WriteLog("AUTO_POPUP return_confirm");
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT return_confirm");
                    }
                }
                return true;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("return confirm popup: " + e.Message); }
        return false;
    }

    private static bool TryHandleFloatingPopupClose(Project.PopupBase popup)
    {
        try
        {
            if (popup == null || popup.IsClosing) return false;
            if (popup is Project.Outgame.ImageBannerPopup)
            {
                var banner = (Project.Outgame.ImageBannerPopup)popup;
                var closeObject = banner._closeButtonObject;
                if (closeObject != null && closeObject.activeInHierarchy)
                {
                    UnityEngine.UI.Button button = closeObject.GetComponent<Project.AppButton>();
                    if (button == null) button = closeObject.GetComponentInChildren<Project.AppButton>(true);
                    if (button == null) button = closeObject.GetComponent<UnityEngine.UI.Button>();
                    if (button == null) button = closeObject.GetComponentInChildren<UnityEngine.UI.Button>(true);
                    if (button != null && button.gameObject.activeInHierarchy && button.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":image_banner_close"))
                        {
                            button.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP image_banner_close");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT image_banner_close");
                        }
                        return true;
                    }
                }
                Plugin.WriteLog("AUTO_CLICK_WAIT image_banner_close_unavailable");
                return true;
            }
            if (popup is Project.TextNoticePopup)
            {
                var confirm = popup.GetConfirmButton();
                if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
                {
                    if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":text_notice_confirm"))
                    {
                        confirm.onClick.Invoke();
                        Plugin.WriteLog("AUTO_POPUP text_notice_confirm");
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT text_notice_confirm");
                    }
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT text_notice_confirm_unavailable");
                }
                return true;
            }
            try
            {
                var group = popup._baseButtonGroup;
                if (group != null && group._closeButton != null)
                {
                    var closeButton = group._closeButton.GetAppButton();
                    if (closeButton != null && closeButton.gameObject.activeInHierarchy && closeButton.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", popup.GetInstanceID() + ":front_close"))
                        {
                            closeButton.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP front_close type=" + popup.GetType().Name);
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT front_close type=" + popup.GetType().Name);
                        }
                        return true;
                    }
                }
            }
            catch { }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("floating popup close: " + e.Message); }
        return false;
    }

    private static void RefreshNetherContext()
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
        }
        catch { }
    }

    private static bool TryFindTreasureButton(
        UnityEngine.Transform root,
        string path,
        out Project.AppButton appButton,
        out UnityEngine.UI.Button uguiButton)
    {
        appButton = null;
        uguiButton = null;
        try
        {
            if (root == null) return false;
            var t = root.Find(path);
            if (t == null || !t.gameObject.activeInHierarchy) return false;
            appButton = t.GetComponent<Project.AppButton>();
            if (appButton == null) appButton = t.GetComponentInChildren<Project.AppButton>(true);
            if (appButton != null) return true;
            uguiButton = t.GetComponent<UnityEngine.UI.Button>();
            if (uguiButton == null) uguiButton = t.GetComponentInChildren<UnityEngine.UI.Button>(true);
            return uguiButton != null;
        }
        catch
        {
            return false;
        }
    }

    private static bool ClickTreasureButton(
        UnityEngine.Transform root,
        string path,
        string actionKey,
        string label)
    {
        bool clicked;
        return ClickTreasureButton(root, path, actionKey, label, out clicked);
    }

    private static bool ClickTreasureButton(
        UnityEngine.Transform root,
        string path,
        string actionKey,
        string label,
        out bool clicked)
    {
        clicked = false;
        try
        {
            Project.AppButton app;
            UnityEngine.UI.Button btn;
            if (!TryFindTreasureButton(root, path, out app, out btn)) return false;
            if (app != null)
            {
                if (!app.interactable)
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + label + " not_interactable");
                    return true;
                }
                if (Plugin.TryAutoClick("popup", actionKey))
                {
                    app.onClick.Invoke();
                    clicked = true;
                    Plugin.WriteLog("AUTO_POPUP " + label);
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + label);
                }
                return true;
            }
            if (btn != null)
            {
                if (!btn.interactable)
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + label + " not_interactable");
                    return true;
                }
                if (Plugin.TryAutoClick("popup", actionKey))
                {
                    btn.onClick.Invoke();
                    clicked = true;
                    Plugin.WriteLog("AUTO_POPUP " + label);
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT " + label);
                }
                return true;
            }
        }
        catch { }
        return false;
    }

    private static bool AnyTreasureOptionVisible(UnityEngine.Transform root)
    {
        try
        {
            string[] paths =
            {
                "Anim/Contnet/Select/Key/Button",
                "Anim/Contnet/Select/Hp/Button",
                "Anim/Contnet/Select/Abyss/Button",
            };
            for (int i = 0; i < paths.Length; i++)
            {
                var t = root.Find(paths[i]);
                if (t != null && t.gameObject.activeInHierarchy) return true;
            }
        }
        catch { }
        return false;
    }

    private static float ClickableArea(UnityEngine.Component component)
    {
        try
        {
            var rt = component.GetComponent<UnityEngine.RectTransform>();
            if (rt == null) return 0f;
            return Math.Max(0f, rt.rect.width) * Math.Max(0f, rt.rect.height);
        }
        catch { return 0f; }
    }

    private static bool ClickAbyssCodeCard(
        UnityEngine.Transform root,
        int popupId,
        int cardIndex,
        string strategy,
        out bool clicked)
    {
        clicked = false;
        try
        {
            var card = root.Find("Anim/List/Code_" + (cardIndex + 1));
            if (card == null) return false;
            Project.AppButton bestApp = null;
            UnityEngine.UI.Button bestButton = null;
            float bestArea = -1f;
            string bestName = "";
            var apps = card.GetComponentsInChildren<Project.AppButton>(true);
            for (int i = 0; i < apps.Length; i++)
            {
                var app = apps[i];
                if (app == null || !app.gameObject.activeInHierarchy) continue;
                float area = ClickableArea(app);
                if (area > bestArea)
                {
                    bestArea = area;
                    bestApp = app;
                    bestButton = null;
                    bestName = app.gameObject.name;
                }
            }
            var buttons = card.GetComponentsInChildren<UnityEngine.UI.Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null || !button.gameObject.activeInHierarchy) continue;
                float area = ClickableArea(button);
                if (area > bestArea)
                {
                    bestArea = area;
                    bestApp = null;
                    bestButton = button;
                    bestName = button.gameObject.name;
                }
            }
            if (bestApp == null && bestButton == null) return false;
            if (bestApp != null)
            {
                if (!bestApp.interactable)
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_select not_interactable target=" + bestName);
                    return true;
                }
                if (Plugin.TryAutoClick("popup", popupId + ":abyss_code_" + cardIndex))
                {
                    bestApp.onClick.Invoke();
                    clicked = true;
                    Plugin.WriteLog("AUTO_POPUP abyss_code_select index=" + (cardIndex + 1) + " strategy=" + strategy + " target=" + bestName + " area=" + bestArea.ToString("F0"));
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_select");
                }
                return true;
            }
            if (!bestButton.interactable)
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_select not_interactable target=" + bestName);
                return true;
            }
            if (Plugin.TryAutoClick("popup", popupId + ":abyss_code_" + cardIndex))
            {
                bestButton.onClick.Invoke();
                clicked = true;
                Plugin.WriteLog("AUTO_POPUP abyss_code_select index=" + (cardIndex + 1) + " strategy=" + strategy + " target=" + bestName + " area=" + bestArea.ToString("F0"));
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_select");
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryReadAbyssCodePower(string text, out int power)
    {
        power = 0;
        if (string.IsNullOrEmpty(text)) return false;
        var matches = Regex.Matches(text, @"[-+−]?\s*\d[\d,]*");
        if (matches.Count == 0) return false;
        string value = matches[matches.Count - 1].Value
            .Replace("−", "-").Replace(" ", "").Replace(",", "");
        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out power);
    }

    private static int AbyssCodeSelfDebuffScore(string description)
    {
        string normalized = description != null ? description.ToLowerInvariant() : "";
        if (ContainsAny(normalized,
            "敌", "敵", "怪物", "怪獸", "モンスター", "enemy", "enemies", "foe"))
            return -1;
        int score = 0;
        if (ContainsAny(normalized,
            "自身", "自己", "自分", "己方", "我方", "味方", "パーティ", "パーティー",
            "プレイヤー", "调查团", "調查団", "調査団", "self", "party", "ally", "allies"))
            score += 50;
        if (ContainsAny(normalized, "侵蝕", "浸蝕", "侵蚀", "浸食", "erosion"))
            score += 80;
        if (ContainsAny(normalized,
            "デバフ", "debuff", "弱化", "弱体", "虚弱", "下降", "降低", "低下", "減少", "减少",
            "下がる", "減る", "ダウン", "マイナス", "ペナルティ", "惩罚"))
            score += 20;
        return score;
    }

    private static int ChooseAbyssCodeCard(
        Project.Nether.AbyssCodeSelectPopup.AbyssCodeSelectPopup popup,
        out bool happening,
        out string strategy)
    {
        happening = popup._declineButton == null || !popup._declineButton.interactable;
        strategy = "";
        try
        {
            var views = popup._abyssCodeDetailViews;
            if (views == null || views.Length == 0)
            {
                strategy = "cards_missing";
                return -1;
            }

            int bestIndex = -1;
            int bestValue = int.MinValue;
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i];
                if (view == null || view._root != null && !view._root.activeInHierarchy) continue;
                if (!happening)
                {
                    int power;
                    if (view._powerText == null || !TryReadAbyssCodePower(view._powerText.text, out power))
                        continue;
                    if (power > bestValue)
                    {
                        bestValue = power;
                        bestIndex = i;
                        strategy = "power=" + power;
                    }
                    continue;
                }

                string description = view._abyssCodeDetailView != null
                    && view._abyssCodeDetailView._description != null
                    ? view._abyssCodeDetailView._description.text : "";
                if (string.IsNullOrWhiteSpace(description)) continue;
                int score = AbyssCodeSelfDebuffScore(description);
                if (score <= 0) continue;
                if (score > bestValue)
                {
                    bestValue = score;
                    bestIndex = i;
                    strategy = "self_debuff_score=" + score;
                }
            }
            if (bestIndex < 0) strategy = happening ? "no_self_debuff" : "power_unavailable";
            return bestIndex;
        }
        catch (Exception e)
        {
            strategy = "view_error=" + e.Message;
            return -1;
        }
    }

    private static void LogAbyssCodeBlock(int popupId, string reason)
    {
        string key = popupId + ":" + reason;
        if (_lastAbyssCodeBlock == key) return;
        _lastAbyssCodeBlock = key;
        Plugin.WriteLog("AUTO_BLOCK abyss_code " + reason);
    }

    private static bool TryDeclineAbyssCode(
        Project.Nether.AbyssCodeSelectPopup.AbyssCodeSelectPopup popup,
        int popupId)
    {
        var decline = popup._declineButton;
        if (decline == null || !decline.interactable) return false;
        if (Plugin.TryAutoClick("popup", popupId + ":abyss_code_decline"))
        {
            decline.onClick.Invoke();
            _resultAbyssCodeHandled = true;
            _abyssCodeCardSelected = false;
            Plugin.WriteLog("AUTO_POPUP abyss_code_decline");
        }
        else
        {
            Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_decline");
        }
        return true;
    }

    private static bool HandleAbyssCodePopup(Project.Nether.AbyssCodeSelectPopup.AbyssCodeSelectPopup popup)
    {
        if (popup.IsClosing)
        {
            _abyssCodeCardSelected = false;
            _lastAbyssCodeBlock = null;
            return true;
        }
        int popupId = popup.GetInstanceID();
        if (popupId != _abyssCodePopupId)
        {
            _abyssCodePopupId = popupId;
            _abyssCodeCardSelected = false;
            _lastAbyssCodeBlock = null;
        }
        if (!ShouldHandlePopup(popup)) return true;

        bool happening;
        string strategy;
        int cardIndex = ChooseAbyssCodeCard(popup, out happening, out strategy);
        bool enabled = happening ? Plugin.AutoAbyssCodeDebuff : Plugin.AutoAbyssCodeNormal;
        if (!enabled)
        {
            if (TryDeclineAbyssCode(popup, popupId)) return true;
            LogAbyssCodeBlock(popupId, happening ? "debuff_disabled" : "normal_disabled");
            return true;
        }
        if (cardIndex < 0)
        {
            LogAbyssCodeBlock(popupId, strategy);
            return true;
        }

        if (!_abyssCodeCardSelected)
        {
            bool clicked;
            if (!ClickAbyssCodeCard(popup.transform, popupId, cardIndex, strategy, out clicked))
                LogAbyssCodeBlock(popupId, "card_missing index=" + (cardIndex + 1));
            else if (clicked)
                _abyssCodeCardSelected = true;
            return true;
        }

        var receive = popup._receiveButton;
        if (receive != null && receive.interactable)
        {
            if (Plugin.TryAutoClick("popup", popupId + ":abyss_code_receive"))
            {
                receive.onClick.Invoke();
                _resultAbyssCodeHandled = true;
                _abyssCodeCardSelected = false;
                Plugin.WriteLog("AUTO_POPUP abyss_code_receive index=" + (cardIndex + 1) + " strategy=" + strategy);
            }
            else
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT abyss_code_receive");
            }
        }
        else
        {
            LogAbyssCodeBlock(popupId, "receive_unavailable");
        }
        return true;
    }

    private static bool HandleTreasurePopup(
        Project.Nether.NetherTreasurePopup.NetherTreasurePopup treasure)
    {
        if (treasure == null) return false;
        try
        {
            if (treasure.IsClosing)
            {
                _treasureOption = 0;
                return true;
            }

            int id = treasure.GetInstanceID();
            if (id != _treasurePopupId)
            {
                _treasurePopupId = id;
                _treasureOption = 0;
                _treasureOptionAt = -999f;
            }

            RefreshNetherContext();
            var root = treasure.transform;

            if (AnyTreasureOptionVisible(root))
            {
                if (_treasureOption == 0)
                {
                    if (!Plugin.CurrentNetherTypeKnown)
                    {
                        Plugin.WriteLog("AUTO_BLOCK treasure_select type_unknown");
                        return true;
                    }
                    bool useKey = Plugin.CurrentTreasureKey > 0;
                    bool isNew = Plugin.CurrentNetherType == Project.Master.NetherType.Nether2;
                    string path = useKey
                        ? "Anim/Contnet/Select/Key/Button"
                        : (isNew ? "Anim/Contnet/Select/Abyss/Button" : "Anim/Contnet/Select/Hp/Button");
                    string label = useKey
                        ? "treasure_option_key"
                        : (isNew ? "treasure_option_abyss" : "treasure_option_hp");
                    int option = useKey ? 1 : (isNew ? 2 : 3);
                    bool clicked;
                    if (!ClickTreasureButton(root, path, label, label, out clicked))
                    {
                        Plugin.WriteLog("AUTO_BLOCK treasure_select missing_" + label);
                        return true;
                    }
                    if (clicked)
                    {
                        _treasureOption = option;
                        _treasureOptionAt = UnityEngine.Time.unscaledTime;
                    }
                    return true;
                }

                ClickTreasureButton(root, "Anim/ButtonSet/Button_Confirm", "treasure_confirm", "treasure_confirm");
                return true;
            }

            if (TryFindTreasureButton(root, "Box/Parent/Frame/Back/Next", out _, out _))
            {
                if (ClickTreasureButton(root, "Box/Parent/Frame/Back/Next", "treasure_next", "treasure_next"))
                {
                    _treasureOption = 0;
                }
                return true;
            }

            var skip = treasure._skipAndConfirmButton;
            if (skip != null && skip.interactable)
            {
                if (Plugin.TryAutoClick("popup", "treasure_skip"))
                {
                    skip.onClick.Invoke();
                    Plugin.WriteLog("AUTO_POPUP treasure_skip");
                }
                else
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT treasure_skip");
                }
            }
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("treasure popup: " + e.Message);
            return true;
        }
    }

    internal static bool HandleNetherPopups()
    {
        try
        {
            // PopupService knows which popup is actually on top. Handle the
            // front popup first so a Home/Abyss click can never run underneath it.
            Project.PopupBase frontMost = null;
            try
            {
                var popupService = UnityEngine.Object.FindObjectOfType<Project.PopupService>();
                if (popupService != null) frontMost = popupService.GetFrontMostPopup();
            }
            catch { }

            if (TryHandleBrowserLaunchConfirm(frontMost))
                return true;

            if (_abyssRetreatRequested && TryHandleReturnConfirmPopup())
                return true;

            if (frontMost != null)
            {
                if (frontMost is Project.LoginAnnouncement.LoginBonusPopup)
                {
                    HandleLoginBonusSkip((Project.LoginAnnouncement.LoginBonusPopup)frontMost);
                    return true;
                }
                if (frontMost is Project.Outgame.ImageBannerPopup
                    || frontMost is Project.TextNoticePopup)
                {
                    TryHandleFloatingPopupClose(frontMost);
                    return true;
                }
                // Generic reward popups can be plain PopupBase instances (no
                // dedicated subclass). They still expose a SKIP button; handle
                // that before falling through to the unknown-popup path.
                if (frontMost.GetType() == typeof(Project.PopupBase)
                    && !IsKnownPopupType(frontMost)
                    && TryClickPopupSkip(frontMost))
                    return true;
                if (!IsKnownPopupType(frontMost)
                    && frontMost.GetType() != typeof(Project.PopupBase))
                {
                    if (TryClickPopupSkip(frontMost)) return true;
                    if (TryHandleFloatingPopupClose(frontMost)) return true;
                    int frontId = frontMost.GetInstanceID();
                    if (frontId != _lastUnknownPopupId)
                    {
                        _lastUnknownPopupId = frontId;
                        Plugin.WriteLog("AUTO_BLOCK front_popup type=" + frontMost.GetType().Name);
                    }
                    return true;
                }
            }
            else
            {
                // Fallback for the rare case where PopupService is unavailable.
                var loginBonusPopups = UnityEngine.Object.FindObjectsOfType<Project.LoginAnnouncement.LoginBonusPopup>();
                if (loginBonusPopups != null)
                {
                    for (int i = 0; i < loginBonusPopups.Length; i++)
                    {
                        var loginBonus = loginBonusPopups[i];
                        if (loginBonus == null || loginBonus.IsClosing
                            || !loginBonus.gameObject.activeInHierarchy) continue;
                        HandleLoginBonusSkip(loginBonus);
                        return true;
                    }
                }
            }

            Project.Notice.SoundCautionPopup soundCaution = null;
            Project.AppButton soundCautionConfirm = null;
            var soundCautionPopups = UnityEngine.Object.FindObjectsOfType<Project.Notice.SoundCautionPopup>();
            if (soundCautionPopups != null)
            {
                for (int i = 0; i < soundCautionPopups.Length; i++)
                {
                    var candidate = soundCautionPopups[i];
                    if (candidate == null || candidate.IsClosing || !candidate.gameObject.activeInHierarchy) continue;
                    Project.AppButton candidateButton = null;
                    try { candidateButton = candidate.GetConfirmButton(); } catch { }
                    if (candidateButton == null || !candidateButton.gameObject.activeInHierarchy
                        || !candidateButton.interactable) continue;
                    soundCaution = candidate;
                    soundCautionConfirm = candidateButton;
                    break;
                }
            }
            if (soundCaution != null)
            {
                float soundNow = UnityEngine.Time.unscaledTime;
                int soundId = soundCaution.GetInstanceID();
                if (soundId != _soundCautionId || _soundCautionSince < 0f)
                {
                    _soundCautionId = soundId;
                    _soundCautionClicks = 0;
                    _soundCautionSince = soundNow;
                }
                if (Plugin.AutoClickEnabled && !Plugin.IsGameStopRequested()
                    && Plugin.SoundCautionKillTimeout > 0f
                    && soundNow - _soundCautionSince >= Plugin.SoundCautionKillTimeout)
                {
                    Plugin.WriteLog("SOUND_CAUTION_TIMEOUT id=" + soundId
                        + " waited=" + (soundNow - _soundCautionSince).ToString("F1")
                        + " -> kill process");
                    Plugin.ScheduleDmmRelaunch("sound_caution_timeout");
                    System.Diagnostics.Process.GetCurrentProcess().Kill();
                    return true;
                }
                if (!soundCaution.IsClosing && ShouldHandlePopup(soundCaution))
                {
                    if (soundCautionConfirm != null && soundCautionConfirm.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", soundCaution.GetInstanceID().ToString()))
                        {
                            int popupId = soundCaution.GetInstanceID();
                            if (popupId != _soundCautionId)
                            {
                                _soundCautionId = popupId;
                                _soundCautionClicks = 0;
                            }
                            soundCautionConfirm.onClick.Invoke();
                            _soundCautionClicks++;
                            Plugin.WriteLog("AUTO_POPUP sound_caution id=" + popupId
                                + " clicks=" + _soundCautionClicks);
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT sound_caution");
                        }
                    }
                }
                return true;
            }
            _soundCautionSince = -1f;

            var acquiredPopup = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherContentAcquiredPopup.NetherContentAcquiredPopup>();
            if (acquiredPopup != null)
            {
                if (!acquiredPopup.IsClosing)
                {
                    var confirm = acquiredPopup.GetConfirmButton();
                    if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", acquiredPopup.GetInstanceID() + ":confirm"))
                        {
                            confirm.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_reward_acquired_confirm");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_reward_acquired");
                        }
                    }
                    else
                    {
                        Project.AppButton outerButton = null;
                        try
                        {
                            var group = acquiredPopup._baseButtonGroup;
                            if (group != null && group._outerAreaButton != null)
                                outerButton = group._outerAreaButton.GetAppButton();
                        }
                        catch { }
                        if (outerButton != null && outerButton.gameObject.activeInHierarchy && outerButton.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", acquiredPopup.GetInstanceID() + ":outer"))
                            {
                                outerButton.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP nether_reward_acquired_outer");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT nether_reward_acquired_outer");
                            }
                        }
                        else if (Plugin.TryAutoClick("popup", acquiredPopup.GetInstanceID() + ":close"))
                        {
                            acquiredPopup.Close();
                            Plugin.WriteLog("AUTO_POPUP nether_reward_acquired_close");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_reward_acquired_close");
                        }
                    }
                }
                return true;
            }

            var skipPopup = UnityEngine.Object.FindObjectOfType<Project.NetherSkipPopup.NetherSkipPopup>();
            if (skipPopup != null)
            {
                if (!skipPopup.IsClosing)
                {
                    var decision = Plugin.AutoAbyssSkip ? skipPopup.GetConfirmButton() : skipPopup.GetCancelButton();
                    if (decision != null && decision.interactable)
                    {
                        string action = Plugin.AutoAbyssSkip ? "confirm" : "decline";
                        if (Plugin.TryAutoClick("popup", skipPopup.GetInstanceID() + ":" + action))
                        {
                            decision.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_skip_" + action);
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_skip_" + action);
                        }
                    }
                }
                return true;
            }

            var boostPopup = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherBoostConfirmPopup.NetherBoostConfirmPopup>();
            if (boostPopup != null)
            {
                if (!boostPopup.IsClosing && Plugin.AutoBurnTickets)
                {
                    var use = boostPopup.GetConfirmButton();
                    if (use != null && use.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", boostPopup.GetInstanceID() + ":use"))
                        {
                            use.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_boost_use");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_boost_use");
                        }
                    }
                }
                return true;
            }

            var skipFloorPopup = UnityEngine.Object.FindObjectOfType<Project.NetherSkipFloorPopup.NetherSkipFloorPopup>();
            if (skipFloorPopup != null)
            {
                if (!skipFloorPopup.IsClosing)
                {
                    var decision = Plugin.AutoAbyssSkip ? skipFloorPopup.GetConfirmButton() : skipFloorPopup.GetCancelButton();
                    if (decision != null && decision.interactable)
                    {
                        string action = Plugin.AutoAbyssSkip ? "confirm" : "cancel";
                        if (Plugin.TryAutoClick("popup", skipFloorPopup.GetInstanceID() + ":" + action))
                        {
                            decision.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_skip_floor_" + action);
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_skip_floor_" + action);
                        }
                    }
                }
                return true;
            }

            var returnItems = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherReturnItemSelectionPopup.NetherReturnItemSelectionPopup>();
            if (returnItems != null)
            {
                if (!returnItems.IsClosing)
                {
                    var decline = returnItems.GetCancelButton();
                    if (decline != null && decline.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", returnItems.GetInstanceID() + ":decline"))
                        {
                            decline.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_return_decline");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_return_decline");
                        }
                    }
                }
                return true;
            }

            var skipRewards = UnityEngine.Object.FindObjectOfType<Project.NetherSkipRewardsPopup.NetherSkipRewardsPopup>();
            if (skipRewards != null)
            {
                if (!skipRewards.IsClosing)
                {
                    var tap = skipRewards._tapButton;
                    if (tap != null && tap.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", skipRewards.GetInstanceID() + ":tap"))
                        {
                            tap.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_skip_rewards_tap");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_skip_rewards_tap");
                        }
                    }
                }
                return true;
            }

            var buff = UnityEngine.Object.FindObjectOfType<Project.Nether.AbyssCodeSelectPopup.AbyssCodeSelectPopup>();
            if (buff != null) return HandleAbyssCodePopup(buff);

            var ev = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherEventPopup.NetherEventPopup>();
            if (ev != null)
            {
                if (ev.IsClosing)
                {
                    _pendingEventConfirmId = int.MinValue;
                    return true;
                }
                int evId = ev.GetInstanceID();
                float now = UnityEngine.Time.unscaledTime;
                if (_pendingEventConfirmId != int.MinValue && _pendingEventConfirmId != evId)
                    _pendingEventConfirmId = int.MinValue;
                if (_pendingEventConfirmId == evId)
                {
                    if (now >= _pendingEventConfirmAt)
                    {
                        if (TryClickPopupBaseButtonByLabel(ev, "event_confirm",
                            "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                        {
                            _pendingEventConfirmId = int.MinValue;
                            return true;
                        }
                        if (TryClickPopupButtonByLabels(ev, "event_confirm",
                            "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                        {
                            _pendingEventConfirmId = int.MinValue;
                            return true;
                        }
                        if (TryClickSceneButtonByLabels("event_confirm",
                            "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                        {
                            _pendingEventConfirmId = int.MinValue;
                            return true;
                        }
                        var skipConfirm = ev._skipButton;
                        if (skipConfirm != null && skipConfirm.gameObject.activeInHierarchy && skipConfirm.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", evId + ":skip_confirm"))
                            {
                                skipConfirm.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP event_skip_confirm");
                                _pendingEventConfirmId = int.MinValue;
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT event_skip_confirm");
                            }
                            return true;
                        }
                        if (TryTapDismissPopup(ev, "event_confirm"))
                        {
                            _pendingEventConfirmId = int.MinValue;
                            return true;
                        }
                        var confirmButton = ev.GetConfirmButton();
                        if (confirmButton != null && confirmButton.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", evId + ":confirm"))
                            {
                                confirmButton.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP event_confirm");
                                _pendingEventConfirmId = int.MinValue;
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT event_confirm");
                            }
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_POPUP event_confirm wait");
                        }
                    }
                    return true;
                }
                if (ShouldHandlePopup(ev))
                {
                    var svs = ev.SelectableViews;
                    Project.Nether.NetherEventPopup.NetherEventPanelView bestView = null;
                    Project.AppButton bestButton = null;
                    int bestIndex = -1;
                    int bestRank = int.MaxValue;
                    bool bestSpecialBattle = false;
                    bool bestDamageTest = false;
                    var choiceLog = new System.Text.StringBuilder();
                    choiceLog.Append("AUTO_EVENT_CHOICES event=").Append(evId);
                    if (svs != null)
                    {
                        for (int i = 0; i < svs.Length; i++)
                        {
                            var sv = svs[i];
                            if (sv == null || !sv.gameObject.activeInHierarchy) continue;
                            Project.Nether.NetherEventPopup.NetherEventPanelView pv = null;
                            try { pv = sv.GetView<Project.Nether.NetherEventPopup.NetherEventPanelView>(); } catch { }
                            if (pv == null)
                            {
                                try { pv = sv.GetComponentInChildren<Project.Nether.NetherEventPopup.NetherEventPanelView>(); } catch { }
                            }
                            if (pv == null || !pv.gameObject.activeInHierarchy) continue;
                            var btn = pv.Button;
                            if (btn == null || !btn.gameObject.activeInHierarchy || !btn.interactable) continue;
                            string title = SafeText(pv.TitleText);
                            string effect = SafeText(pv.EffectText);
                            bool placeholder = IsPlaceholderEventChoice(title, effect);
                            if (placeholder)
                            {
                                if (choiceLog.Length < 1800)
                                    choiceLog.Append(" [").Append(i).Append(" placeholder=1 title=").Append(title).Append("]");
                                continue;
                            }
                            int rank = EventChoiceRank(pv, title, effect);
                            bool specialBattle = IsEventSpecialBattle(title, effect);
                            bool damageTest = IsDamageTestBattleChoice(title, effect);
                            if (IsRouletteRetreatChoice(title, effect)) rank = -1000;
                            bool red = IsRedText(pv.TitleText) || IsRedText(pv.EffectText);
                            if (choiceLog.Length < 1800)
                            {
                                choiceLog.Append(" [").Append(i)
                                    .Append(" rank=").Append(rank)
                                    .Append(" red=").Append(red ? "1" : "0")
                                    .Append(" title=").Append(title)
                                    .Append(" effect=").Append(effect)
                                    .Append("]");
                            }
                            if (rank < bestRank)
                            {
                                bestRank = rank;
                                bestIndex = i;
                                    bestView = pv;
                                    bestButton = btn;
                                    bestSpecialBattle = specialBattle;
                                    bestDamageTest = damageTest;
                            }
                        }
                    }
                    Plugin.WriteLog(choiceLog.ToString());
                    if (bestRank <= -500)
                    {
                        Plugin.WriteLog("AUTO_EVENT_ROULETTE_RETREAT event=" + evId);
                    }
                    if (bestButton == null)
                    {
                        Plugin.WriteLog("AUTO_POPUP event_choice no_selectable");
                    }
                    else if (!Plugin.TryAutoClick("popup", evId + ":choice:" + bestIndex))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT event_choice");
                    }
                    else
                    {
                        bestButton.onClick.Invoke();
                        Plugin.EventSpecialBattleActive = bestSpecialBattle || bestDamageTest;
                        Plugin.EventDamageTestActive = bestDamageTest;
                        Plugin.WriteLog($"AUTO_POPUP event_choice index={bestIndex} rank={bestRank}");
                        if (bestSpecialBattle)
                            Plugin.WriteLog("AUTO_EVENT_SPECIAL_BATTLE event=" + evId + " index=" + bestIndex);
                        if (bestDamageTest)
                            Plugin.WriteLog("AUTO_EVENT_DAMAGE_TEST_BATTLE event=" + evId + " index=" + bestIndex);
                        _pendingEventConfirmId = evId;
                        _pendingEventConfirmAt = now + Plugin.ClickDelayPopup;
                        Plugin.WriteLog("AUTO_POPUP event_confirm scheduled");
                    }
                }
                return true;
            }

            var rec = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherRecoverPopup.NetherRecoverPopup>();
            if (rec != null)
            {
                if (rec.IsClosing)
                {
                    _pendingRecoverConfirmId = int.MinValue;
                    return true;
                }
                int recId = rec.GetInstanceID();
                float now = UnityEngine.Time.unscaledTime;
                if (_pendingRecoverConfirmId != int.MinValue && _pendingRecoverConfirmId != recId)
                    _pendingRecoverConfirmId = int.MinValue;
                if (_pendingRecoverConfirmId == recId)
                {
                    if (now >= _pendingRecoverConfirmAt)
                    {
                        var confirm = rec.GetConfirmButton();
                        if (confirm != null && confirm.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", recId + ":confirm"))
                            {
                                confirm.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP recover_confirm");
                                _pendingRecoverConfirmId = int.MinValue;
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT recover_confirm");
                            }
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_POPUP recover_confirm wait");
                        }
                    }
                    return true;
                }
                if (ShouldHandlePopup(rec))
                {
                    var svs = rec.SelectableViews;
                    Project.Nether.NetherRecoverPopup.NetherRecoverPanelView bestView = null;
                    Project.AppButton bestButton = null;
                    int bestIndex = -1;
                    int bestRank = int.MaxValue;
                    if (svs != null)
                    {
                        for (int i = 0; i < svs.Length; i++)
                        {
                            var sv = svs[i];
                            if (sv == null) continue;
                            Project.Nether.NetherRecoverPopup.NetherRecoverPanelView pv = null;
                            try { pv = sv.GetView<Project.Nether.NetherRecoverPopup.NetherRecoverPanelView>(); } catch { }
                            if (pv == null)
                            {
                                try { pv = sv.GetComponentInChildren<Project.Nether.NetherRecoverPopup.NetherRecoverPanelView>(); } catch { }
                            }
                            if (pv == null) continue;
                            var btn = pv.Button;
                            if (btn == null || !btn.interactable) continue;
                            int rank = RecoverChoiceRank(pv.Type);
                            if (rank < bestRank)
                            {
                                bestRank = rank;
                                bestIndex = i;
                                bestView = pv;
                                bestButton = btn;
                            }
                        }
                    }
                    if (bestButton == null)
                    {
                        Plugin.WriteLog("AUTO_POPUP recover_rest not_found");
                    }
                    else if (!Plugin.TryAutoClick("popup", recId + ":recover:" + bestView.Type + ":" + bestIndex))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT recover_type");
                    }
                    else
                    {
                        bestButton.onClick.Invoke();
                        Plugin.WriteLog($"AUTO_POPUP recover_type={bestView.Type} index={bestIndex}");
                        _pendingRecoverConfirmId = recId;
                        _pendingRecoverConfirmAt = now + Plugin.ClickDelayPopup;
                        Plugin.WriteLog("AUTO_POPUP recover_confirm scheduled");
                    }
                }
                return true;
            }

            var shop = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherShopPopup.NetherShopPopup>();
            if (shop != null)
            {
                if (!shop.IsClosing && ShouldHandlePopup(shop))
                {
                    if (!Plugin.TryAutoClick("popup", shop.GetInstanceID().ToString()))
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT shop_close");
                        return true;
                    }
                    bool clicked = false;
                    try
                    {
                        var group = shop._baseButtonGroup;
                        if (group != null && group._closeButton != null)
                        {
                            var btn = group._closeButton.GetAppButton();
                            if (btn != null)
                            {
                                btn.onClick.Invoke();
                                clicked = true;
                            }
                        }
                    }
                    catch { }
                    if (!clicked)
                    {
                        try { shop.Close(); clicked = true; } catch { }
                    }
                    if (clicked) Plugin.WriteLog("AUTO_POPUP shop_close");
                }
                return true;
            }

            var treasure = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherTreasurePopup.NetherTreasurePopup>();
            if (treasure != null)
            {
                return HandleTreasurePopup(treasure);
            }

            var partyConfirm = UnityEngine.Object.FindObjectOfType<Project.Nether.Party.PartyConfirmPopup>();
            if (partyConfirm != null)
            {
                if (!Plugin.AutoNetherPartyChallenge)
                {
                    int partyId = partyConfirm.GetInstanceID();
                    if (!partyConfirm.IsClosing && _lastPartyChallengeDisabledId != partyId)
                    {
                        _lastPartyChallengeDisabledId = partyId;
                        Plugin.WriteLog("AUTO_POPUP nether_party_challenge disabled");
                    }
                    return true;
                }
                if (!partyConfirm.IsClosing)
                {
                    var challenge = partyConfirm.GetConfirmButton();
                    if (challenge != null && challenge.gameObject.activeInHierarchy && challenge.interactable)
                    {
                        if (Plugin.TryAutoClick("abyss", partyConfirm.GetInstanceID() + ":challenge"))
                        {
                            challenge.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_party_challenge");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_party_challenge");
                        }
                    }
                }
                return true;
            }

            var insurance = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherInsuranceApplicationConfirmPopup.NetherInsuranceApplicationConfirmPopup>();
            if (insurance != null)
            {
                if (!insurance.IsClosing)
                {
                    if (Plugin.AutoUseLostSignal
                        && TryClickPopupBaseButtonByLabel(insurance, "lost_signal_use",
                            "使用", "使用する", "Use"))
                        return true;
                    if (TryClickPopupBaseButtonByLabel(insurance, "lost_signal_abandon",
                        "放弃", "放棄", "諦める", "Give up", "Abandon"))
                        return true;
                    if (Plugin.AutoUseLostSignal)
                    {
                        var confirm = insurance.GetConfirmButton();
                        if (confirm != null && confirm.gameObject.activeInHierarchy && confirm.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", insurance.GetInstanceID() + ":use"))
                            {
                                confirm.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP lost_signal_use");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT lost_signal_use");
                            }
                        }
                    }
                    else
                    {
                        var cancel = insurance.GetCancelButton();
                        if (cancel != null && cancel.gameObject.activeInHierarchy && cancel.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", insurance.GetInstanceID() + ":abandon"))
                            {
                                cancel.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP lost_signal_abandon");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT lost_signal_abandon");
                            }
                        }
                    }
                }
                return true;
            }

            var retreatConfirm = UnityEngine.Object.FindObjectOfType<Project.Ingame.RetreatPopup>();
            if (retreatConfirm != null)
            {
                if (!retreatConfirm.IsClosing)
                {
                    if (TryClickPopupBaseButtonByLabel(retreatConfirm, "retreat_confirm_return",
                        "返回", "戻る", "Return"))
                        return true;
                    var returnConfirm = retreatConfirm.GetConfirmButton();
                    if (returnConfirm != null && returnConfirm.gameObject.activeInHierarchy
                        && returnConfirm.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", retreatConfirm.GetInstanceID() + ":return"))
                        {
                            returnConfirm.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP retreat_confirm_return");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT retreat_confirm_return");
                        }
                    }
                }
                return true;
            }

            var gameOver = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherGameOverPopup.NetherGameOverPopup>();
            if (gameOver != null)
            {
                if (!gameOver.IsClosing
                    && TryClickPopupBaseButtonByLabel(gameOver, "gameover_return",
                        "返回", "確認", "确认", "OK", "Close", "戻る", "タイトルへ"))
                    return true;
                var gameOverConfirm = gameOver.GetConfirmButton();
                if (gameOverConfirm != null && gameOverConfirm.gameObject.activeInHierarchy
                    && gameOverConfirm.interactable)
                {
                    if (Plugin.TryAutoClick("popup", gameOver.GetInstanceID() + ":return"))
                    {
                        gameOverConfirm.onClick.Invoke();
                        Plugin.WriteLog("AUTO_POPUP gameover_return");
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT gameover_return");
                    }
                }
                return true;
            }

            var confirmTwo = UnityEngine.Object.FindObjectOfType<Project.ConfirmButtonTwoPopup>();
            if (confirmTwo != null)
            {
                if (!confirmTwo.IsClosing && _abyssRetreatRequested)
                {
                    if (TryClickPopupBaseButtonByLabel(confirmTwo, "confirm_two_return",
                        "返回", "戻る", "Return"))
                        return true;
                    var confirmTwoButton = confirmTwo.GetConfirmButton();
                    if (confirmTwoButton != null && confirmTwoButton.gameObject.activeInHierarchy
                        && confirmTwoButton.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", confirmTwo.GetInstanceID() + ":return"))
                        {
                            confirmTwoButton.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP confirm_two_return");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT confirm_two_return");
                        }
                    }
                }
                return true;
            }

            var continuePopup = UnityEngine.Object.FindObjectOfType<Project.Nether.NetherContinueConfirmPopup.NetherContinueConfirmPopup>();
            if (continuePopup != null)
            {
                if (!continuePopup.IsClosing && _abyssRetreatRequested)
                {
                    var returnButton = continuePopup._returnButton;
                    if (returnButton != null && returnButton.gameObject.activeInHierarchy && returnButton.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", continuePopup.GetInstanceID() + ":return"))
                        {
                            returnButton.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_continue_return");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_continue_return");
                        }
                    }
                    else
                    {
                        Plugin.WriteLog("AUTO_CLICK_WAIT nether_continue_return_unavailable");
                    }
                }
                else if (!continuePopup.IsClosing && Plugin.AutoBurnTickets)
                {
                    var continueButton = continuePopup._continueButton;
                    if (continueButton != null && continueButton.interactable)
                    {
                        if (Plugin.TryAutoClick("popup", continuePopup.GetInstanceID() + ":continue"))
                        {
                            continueButton.onClick.Invoke();
                            Plugin.WriteLog("AUTO_POPUP nether_continue");
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_CLICK_WAIT nether_continue");
                        }
                    }
                }
                else if (!Plugin.AutoBurnTickets)
                {
                    Plugin.WriteLog("AUTO_POPUP nether_continue autoBurn=false wait");
                }
                return true;
            }

            // 不认识的弹窗不要跳过，也不要继续自动选层。
            var unknownPopup = UnityEngine.Object.FindObjectOfType<Project.PopupBase>();
            if (unknownPopup != null)
            {
                if (TryClickPopupBaseButtonByLabel(unknownPopup, "unknown_confirm",
                    "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                    return true;
                // Result/dialog popups often use a plain "确认并继续" button
                // that is not exposed through GetConfirmButton().
                if (TryClickPopupButtonByLabels(unknownPopup, "unknown_confirm",
                    "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                    return true;
                    if (TryClickSceneButtonByLabels("unknown_confirm",
                        "确认并继续", "確認して次へ", "確認並繼續", "Continue"))
                        return true;
                    if (TryClickPopupSkip(unknownPopup))
                        return true;
                    if (TryTapDismissPopup(unknownPopup, "unknown_confirm"))
                        return true;
                if (PopupContainsAny(unknownPopup, "ログインに失敗", "DMM GAMES PLAYER"))
                {
                    if (!unknownPopup.IsClosing && ShouldHandlePopup(unknownPopup))
                    {
                        var ok = unknownPopup.GetConfirmButton();
                        if (ok != null)
                        {
                            if (Plugin.TryAutoClick("popup", unknownPopup.GetInstanceID().ToString()))
                            {
                                ok.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP login_failed_ok");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT login_failed_ok");
                            }
                        }
                        else
                        {
                            Plugin.WriteLog("AUTO_POPUP login_failed_no_confirm");
                        }
                    }
                    return true;
                }
                if (PopupContainsAny(unknownPopup, "确认并继续", "確認して次へ", "確認並繼續"))
                {
                    if (!unknownPopup.IsClosing)
                    {
                        var ok = unknownPopup.GetConfirmButton();
                        if (ok != null && ok.gameObject.activeInHierarchy && ok.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", unknownPopup.GetInstanceID() + ":event_continue"))
                            {
                                ok.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP event_result_confirm");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT event_result_confirm");
                            }
                        }
                        else
                        {
                            int eventPopupId = unknownPopup.GetInstanceID();
                            if (eventPopupId != _lastUnknownPopupId)
                            {
                                _lastUnknownPopupId = eventPopupId;
                                Plugin.WriteLog("AUTO_BLOCK unknown_popup type=PopupBase event_continue_no_button");
                            }
                        }
                    }
                    return true;
                }
                if (PopupContainsAny(unknownPopup, "深淵調査を中断", "要中断深渊调查", "探索を中断"))
                {
                    if (!unknownPopup.IsClosing)
                    {
                        var ok = unknownPopup.GetConfirmButton();
                        if (ok != null && ok.gameObject.activeInHierarchy && ok.interactable)
                        {
                            if (Plugin.TryAutoClick("popup", unknownPopup.GetInstanceID() + ":retreat_confirm"))
                            {
                                ok.onClick.Invoke();
                                Plugin.WriteLog("AUTO_POPUP nether_retreat_confirm");
                            }
                            else
                            {
                                Plugin.WriteLog("AUTO_CLICK_WAIT nether_retreat_confirm");
                            }
                        }
                    }
                    return true;
                }
                int id = unknownPopup.GetInstanceID();
                if (id != _lastUnknownPopupId)
                {
                    _lastUnknownPopupId = id;
                    Plugin.WriteLog($"AUTO_BLOCK unknown_popup type={unknownPopup.GetType().Name}");
                }
                return true;
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning("autopilot popup: " + e.Message);
            return true;
        }
        return false;
    }

    private static bool PopupContainsAny(Project.PopupBase popup, params string[] needles)
    {
        try
        {
            var tmp = popup.GetComponentsInChildren<TMPro.TMP_Text>(true);
            if (tmp != null)
            {
                for (int i = 0; i < tmp.Length; i++)
                {
                    var s = tmp[i] != null ? tmp[i].text : null;
                    if (string.IsNullOrEmpty(s)) continue;
                    for (int n = 0; n < needles.Length; n++)
                        if (s.Contains(needles[n])) return true;
                }
            }
            var legacy = popup.GetComponentsInChildren<UnityEngine.UI.Text>(true);
            if (legacy != null)
            {
                for (int i = 0; i < legacy.Length; i++)
                {
                    var s = legacy[i] != null ? legacy[i].text : null;
                    if (string.IsNullOrEmpty(s)) continue;
                    for (int n = 0; n < needles.Length; n++)
                        if (s.Contains(needles[n])) return true;
                }
            }
        }
        catch { }
        return false;
    }

    internal static bool HandleNetherResultContinue()
    {
        try
        {
            var tryoutView = UnityEngine.Object.FindObjectOfType<Project.BattleResult.NetherTryoutQuestBattleResultViewController>();
            if (tryoutView != null)
            {
                int tryoutId = tryoutView.GetInstanceID();
                float tryoutNow = UnityEngine.Time.unscaledTime;
                if (tryoutId != _lastTryoutResultId)
                {
                    _lastTryoutResultId = tryoutId;
                    _tryoutResultSeenAt = tryoutNow;
                    _tryoutResultClicked = false;
                }
                if (_tryoutResultClicked) return true;
                var tryoutNext = tryoutView._nextButton;
                if (tryoutNext == null || !tryoutNext.gameObject.activeInHierarchy || !tryoutNext.interactable)
                    return true;
                if (tryoutNow - _tryoutResultSeenAt < 2f) return true;
                if (!Plugin.TryAutoClick("result", tryoutNext.GetInstanceID().ToString()))
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT tryout_result_continue");
                    return true;
                }
                tryoutNext.onClick.Invoke();
                _tryoutResultClicked = true;
                Plugin.WriteLog("AUTO_TRYOUT_RESULT_CONTINUE");
                return true;
            }

            var view = UnityEngine.Object.FindObjectOfType<Project.BattleResult.NetherQuestBattleResultViewController>();
            if (view == null)
            {
                _lastResultViewId = int.MinValue;
                return false;
            }
            int id = view.GetInstanceID();
            float now = UnityEngine.Time.unscaledTime;
            if (id != _lastResultViewId)
            {
                _lastResultViewId = id;
                _resultViewSeenAt = now;
                _resultAbyssCodeHandled = false;
                _resultContinueClicked = false;
            }
            if (_resultContinueClicked) return true;
            var btn = view._nextButton;
            if (btn == null || !btn.interactable) return true;
            if (!_resultAbyssCodeHandled && now - _resultViewSeenAt < 8f) return true;
            if (!Plugin.TryAutoClick("result", btn.GetInstanceID().ToString()))
            {
                Plugin.WriteLog("AUTO_CLICK_WAIT result_continue");
                return true;
            }
            btn.onClick.Invoke();
            _resultContinueClicked = true;
            Plugin.WriteLog($"AUTO_RESULT_CONTINUE waited={now - _resultViewSeenAt:F1}s abyssCodeHandled={_resultAbyssCodeHandled}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning("result continue: " + e.Message); }
        return true;
    }

    internal static bool IsTitleReady()
    {
        try
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Title") return false;
            var topView = UnityEngine.Object.FindObjectOfType<Project.Title.TopView>();
            if (topView == null) return false;
            var topScene = UnityEngine.Object.FindObjectOfType<Project.Title.TopScene>();
            if (topScene != null && topScene._isChangingToHomeScene) return false;
            if (topView._splashRoot != null && topView._splashRoot.activeInHierarchy) return false;
            if (!topView.MovieComplete) return false;
            if (TitleLoadingVisible()) return false;
            var start = topView._startButton;
            return start != null && start.gameObject.activeInHierarchy && start.interactable;
        }
        catch { return false; }
    }

    internal static bool IsTitleUiVisible()
    {
        try
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Title") return false;
            var topView = UnityEngine.Object.FindObjectOfType<Project.Title.TopView>();
            if (topView == null) return false;
            var topScene = UnityEngine.Object.FindObjectOfType<Project.Title.TopScene>();
            if (topScene != null && topScene._isChangingToHomeScene) return false;
            if (topView._splashRoot != null && topView._splashRoot.activeInHierarchy) return false;
            if (TitleLoadingVisible()) return false;
            return true;
        }
        catch { return false; }
    }

    internal static bool HandleTitleStart()
    {
        try
        {
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != "Title") return false;
            var topView = UnityEngine.Object.FindObjectOfType<Project.Title.TopView>();
            if (topView == null) return false;

            float now = UnityEngine.Time.unscaledTime;
            int id = topView.GetInstanceID();
            if (id != _titleStateTopViewId)
            {
                _titleStateTopViewId = id;
                _lastTitleState = null;
            }
            var start = topView._startButton;
            var skip = topView._movieSkipButton;
            var topScene = UnityEngine.Object.FindObjectOfType<Project.Title.TopScene>();
            bool changing = topScene != null && topScene._isChangingToHomeScene;
            bool splashActive = topView._splashRoot != null && topView._splashRoot.activeInHierarchy;
            bool loadingVisible = TitleLoadingVisible();
            string state = $"TITLE_STATE start={(start != null)} startActive={(start != null && start.gameObject.activeInHierarchy)} startInteractable={(start != null && start.interactable)} movieComplete={topView.MovieComplete} splashActive={splashActive} changing={changing} skipActive={(skip != null && skip.gameObject.activeInHierarchy)} skipInteractable={(skip != null && skip.interactable)} loadingText={loadingVisible}";
            if (state != _lastTitleState)
            {
                _lastTitleState = state;
                LastTitleStateChangeAt = now;
                Plugin.WriteLog(state);
            }
            if (loadingVisible || splashActive || changing) return false;
            if (!topView.MovieComplete && Plugin.AutoSkipTitleMovie
                && skip != null && skip.gameObject.activeInHierarchy && skip.interactable)
            {
                if (!Plugin.TryAutoClick("title_skip", id + ":skip"))
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT title_skip");
                    return false;
                }
                skip.onClick.Invoke();
                Plugin.WriteLog("AUTO_TITLE_SKIP");
                return true;
            }
            if (!topView.MovieComplete)
            {
                _titleReadySince = -1f;
                if (!Plugin.AutoTitleStart) return false;
                // The title movie is cosmetic; if the asset/stream stalls, the start
                // button can already be interactable. Start anyway after a short grace
                // period instead of sitting on the title screen until the watchdog kills us.
                if (now - LastTitleStateChangeAt < 8f) return false;
                if (start == null || !start.gameObject.activeInHierarchy || !start.interactable) return false;
                if (id == _lastTitleActionId && now - _lastTitleActionAt < 30f) return true;
                if (!Plugin.TryAutoClick("title", id.ToString()))
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT title_start");
                    return false;
                }
                _lastTitleActionId = id;
                _lastTitleActionAt = now;
                start.onClick.Invoke();
                Plugin.WriteLog($"AUTO_TITLE_START_NO_MOVIE movieWait={now - LastTitleStateChangeAt:F1}s");
                return true;
            }
            if (!Plugin.AutoTitleStart) return false;

            if (start != null && start.gameObject.activeInHierarchy && start.interactable)
            {
                if (_titleReadySince < 0f) _titleReadySince = now;
                if (now - _titleReadySince < 1.5f) return false;
                if (id == _lastTitleActionId && now - _lastTitleActionAt < 30f) return true;
                if (!Plugin.TryAutoClick("title", id.ToString()))
                {
                    Plugin.WriteLog("AUTO_CLICK_WAIT title_start");
                    return false;
                }
                _lastTitleActionId = id;
                _lastTitleActionAt = now;
                start.onClick.Invoke();
                Plugin.WriteLog("AUTO_TITLE_START");
                return true;
            }

            if (skip != null && skip.gameObject.activeInHierarchy && skip.interactable && !topView.MovieComplete)
            {
                return false;
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning("title start: " + e.Message); }
        return false;
    }

    private static bool TitleLoadingVisible()
    {
        try
        {
            var texts = UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>();
            if (texts != null)
            {
                for (int i = 0; i < texts.Length; i++)
                {
                    var tx = texts[i];
                    if (tx == null || !tx.gameObject.activeInHierarchy) continue;
                    string s = tx.text;
                    if (string.IsNullOrEmpty(s)) continue;
                    if (s.Contains("NOW LOADING") || s.Contains("Now Loading") || s.Contains("読み込み中") || s.Contains("加载中"))
                        return true;
                }
            }
            var legacyTexts = UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Text>();
            if (legacyTexts != null)
            {
                for (int i = 0; i < legacyTexts.Length; i++)
                {
                    var tx = legacyTexts[i];
                    if (tx == null || !tx.gameObject.activeInHierarchy) continue;
                    string s = tx.text;
                    if (string.IsNullOrEmpty(s)) continue;
                    if (s.Contains("NOW LOADING") || s.Contains("Now Loading") || s.Contains("読み込み中") || s.Contains("加载中"))
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    internal static bool IsLoadingOverlayVisible()
    {
        try
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(scene.name) && scene.name.Contains("Loading")) return true;
            return TitleLoadingVisible();
        }
        catch { return false; }
    }
}
