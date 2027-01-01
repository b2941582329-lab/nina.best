# Changelog

## Unreleased

- 修复通用奖励弹窗 Skip 误点深渊开局跳过券的问题；新增默认关闭的 `autoAbyssSkip`，深渊跳过独立处理，关闭时取消或阻塞确认；
- 普通深渊代码自动选择战力提升最大的卡片，Debuff 代码优先自身 Debuff 并排除怪物增益；
- 设置窗口增加功能标签页，深渊页内嵌深渊设置、深渊 SL、深渊代码三个子标签；深渊 SL 下再分通用目标、老深渊、新深渊；
- 将“无目标时退游戏”统一改名为“启用 SL”，并将 SL 开关置于通用目标页顶部；
- 配置热重载时同步主插件窗口置底状态。

## 1.9.171

- 修复通用 `PopupBase` 跳过误点深渊烧票确认：已知弹窗不再走通用跳过，`NetherSkipPopup` 只点“行わない”；
- 未知弹窗只有在只有一个跳过按钮、且没有取消按钮和票/钥匙消耗提示时才会点跳过；
- 恢复弹窗和首页冒险按钮增加最顶层弹窗保护，避免点到被覆盖的下层按钮；
- Home 保护等待和首页冒险按钮间隔从 30 秒改为 15 秒；
- 恢复弹窗轮询先查 `PopupService.GetFrontMostPopup()`，没有弹窗时不再全量扫描；
- 手动关闭恢复弹窗后清除等待状态，不再因残留恢复数据永久挡住首页导航；游戏再次弹窗时仍会处理。

## 1.9.170

- 通用跳过增加烧票/取消确认保护；
- 恢复弹窗增加最顶层弹窗判断；
- 未知弹窗只有在只有一个跳过按钮、且没有取消按钮和票/钥匙消耗提示时才会点跳过。

## 1.9.169

- 修复战斗移动时的掉帧：战斗场景（场景名包含 `Battle`）不再每 0.5 秒执行 AutoPilot 弹窗、导航、标题、结果页扫描；
- `autoClickEnabled=false` 时不再执行整套自动扫描；
- 战斗监控、怪物数量、掉落统计、目标判定和 SL 逻辑保持不变；
- 新深渊 `Nether` 场景的选层、事件、宝箱、恢复和结果流程不受影响；
- without-BepInEx 包的根目录结构修正为直接包含 `AbyssSL` 文件夹。

## 1.9.168

- 单实例检查改到后台线程，仍然每 5 秒检查一次；
- Home 页恢复战斗检查缓存 `GlobalHeaderViewController`；
- 去掉无弹窗时额外的 `FindObjectsOfType<PopupBase>()` 全量扫描；
- `keepGameBehind` 开启时，窗口置底检查先应用轮询间隔再查 NinaPet 进程。

## 1.9.167

- 修复“启动浏览器查看公告”确认弹窗：检测到该弹窗时点击“关闭”，不会点击“移动”打开浏览器；
- 旧版 1.9.166 Release 保留，但浏览器确认弹窗未修复，建议使用 1.9.167。

## 1.9.166

本版合并 1.9.147 之后的功能更新：

- 普通战斗与强敌目标掉落拆分为 `normalTargetContentIds` / `eliteTargetContentIds`；事件特殊战斗按强敌目标处理；
- 新增 `normalSlEnabled` / `eliteSlEnabled`，普通战斗和强敌 SL 可独立关闭；关闭后目标列表可以为空；
- 新增“选层路线”二选一：战斗最多 / 强敌最多（`preferStrongEnemyRoute`）；
- 新深渊难度按配置精确匹配，不再自动退选更低难度；
- 主界面自动冒险点击间隔改为 30 秒，并增加恢复战斗的 30 秒等待与待恢复会话双重保护；
- 单实例清理增加启动时间相同按 PID 决胜，以及每 5 秒周期检查；
- 通用奖励弹窗补充 `PopupBase` 的 SKIP 处理；
- 打桩事件默认选择挑战；打桩战斗不参与 SL，结果页继续由 `NetherTryoutQuestBattleResultViewController` 自动处理（按截图适配，待实际样本验证）。

## 1.9.147

- 掉落统计拆分：
  - 新深渊：`drop_stats_new.json`
  - 老深渊：`drop_stats_old.json`
  - 旧混合数据归档：`drop_stats_legacy.json`
- 新老深渊统计由 `DropStatsTracker.SetActiveAbyss()` 按 `NetherType` 切换。
- 新增掉落统计窗口分页：新深渊 / 老深渊 / 旧数据。
- 每场战斗日志增加 `kind=new/old`。
- 发布包拆成两版：
  - `AbyssSL-1.9.147-with-BepInEx.zip`：BepInEx 6.0.0-be.785 + .NET 6 运行时（dotnet）+ 当前游戏 interop + AbyssSL 插件 + 妮娜桌宠；
  - `AbyssSL-1.9.147-without-BepInEx.zip`：仅 AbyssSL 插件 + 妮娜桌宠，需自行安装 BepInEx。

## 1.9.146

- 新增 `NetherTryoutQuestBattleResultViewController` 结果页处理，点击 `_nextButton`。
- 为难度 2 的 `ToDamageCheckBattle` 打桩事件结果页提供自动继续。

## 1.9.145

- 妮娜菜单中的“新深渊连打层数上限”“老深渊连打层数上限”移到“其它”。

## 1.9.144

- 老深渊连打限制：
  - 老深渊按 `MapModel.StartFloorLevel` 相对计算；
  - 只在 Boss / checkpoint 续行点触发；
  - 新增 `oldAbyssFloorsPerRun`、`oldAbyssFloorCapEnabled`。
- 明确区分 `Nether1` 老深渊与 `Nether2` 新深渊。
- 新老深渊共用 `NetherContinueConfirmPopup` / `ConfirmButtonTwoPopup` 返回链。

## 1.9.143

- 修复新深渊战斗掉落统计从某场之后一直 `duplicate_record` 的问题。
- 新深渊战斗在 `Nether` 场景，不经过 `BattleMonitor` 的 `BATTLE_START`；改为选层时主动 `ResetDropMap()`。

## 1.9.142

- 按真实 interop 类型精确处理“真的要返回吗”确认框：`Project.ConfirmButtonTwoPopup`。
- 不再只依赖 `RetreatPopup` 猜测。

## 1.9.141

- 增加“真的要返回吗”文本扫描兜底；
- 仅在新深渊达到层数上限时触发。

## 1.9.140

- 增加 `RetreatPopup` 处理与返回确认兜底（后续确认实际类型为 `ConfirmButtonTwoPopup`）。

## 1.9.139

- 新增失落信号确认弹窗处理：`NetherInsuranceApplicationConfirmPopup`。
- 默认使用失落信号；可在菜单中关闭。
- 新增 `NetherGameOverPopup` 返回处理。
- 新增配置：`autoUseLostSignal`。

## 1.9.138

- 新增新深渊连打层数上限独立开关：`newAbyssFloorCapEnabled`。
- 妮娜菜单与 SL 设置加入开关。

## 1.9.137

- 修复新深渊到达连打层数后点错楼层选择撤退按钮的问题。
- 到达上限后等待 `NetherContinueConfirmPopup`，点击 `_returnButton`。
- 未到上限且自动烧票开启时才点击 `_continueButton`。

## 1.9.136

- 处理“确认并继续”只是提示文字的情况：使用 `PopupBase.OnOutTap()` 背景点击关闭。

## 1.9.135

- 事件结果确认增加全场景 UI 按钮文字扫描与 `_skipButton` 兜底。

## 1.9.134

- 最优路线递归跳过锁定节点，避免锁定分支导致路线高估。

## 1.9.133

- 事件选项增加 `activeInHierarchy` 过滤，不再只看 `Button.interactable`。

## 1.9.132

- 过滤事件占位面板：标题“行动行动”、效果“效果说明”。

## 1.9.131

- 增加 `PopupBase._baseButtonGroup` 文本点击，用于“确认并继续 / 確認して次へ / Continue”。

## 1.9.130

- 已知声音提醒弹窗不再强制 `Close()`，改为点击确认 + 超时重启。

## 1.9.129

- 完善事件结果确认的文字扫描。

## 1.9.128

- 增加按按钮文字查找确认按钮。

## 1.9.127

- 修复 `PartyConfirmPopup` 被误识别为未知弹窗的问题。

## 1.9.126

- 处理 `NetherBoostConfirmPopup` 门之钥消耗确认。

## 1.9.125

- 增加轮盘脱离选项识别（优先脱离）。

## 1.9.124

- 增加登录 / 公告 / 顶层提示关闭处理。

## 1.9.123 及更早

- 自动标题、自动进深渊、自动爬层、网络重试、DMM 重启、妮娜桌宠、气泡、SL 设置、掉落统计等基础功能。
