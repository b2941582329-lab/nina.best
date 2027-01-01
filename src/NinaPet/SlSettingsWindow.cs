using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NinaPet
{
    internal sealed class SlSettingsWindow : Window
    {
        private static readonly SolidColorBrush Bg = new SolidColorBrush(Color.FromRgb(30, 30, 30));
        private static readonly SolidColorBrush Panel = new SolidColorBrush(Color.FromRgb(45, 45, 48));
        private static readonly SolidColorBrush InputBg = new SolidColorBrush(Color.FromRgb(37, 37, 40));
        private static readonly SolidColorBrush Fg = new SolidColorBrush(Color.FromRgb(240, 240, 240));
        private static readonly SolidColorBrush Muted = new SolidColorBrush(Color.FromRgb(170, 170, 170));
        private static readonly SolidColorBrush Accent = new SolidColorBrush(Color.FromRgb(76, 175, 80));
        private static readonly SolidColorBrush Warning = new SolidColorBrush(Color.FromRgb(255, 152, 0));
        private static readonly SolidColorBrush Red = new SolidColorBrush(Color.FromRgb(255, 82, 82));

        private readonly string _configPath;
        private DateTime _loadedConfigWriteUtc;
        private readonly string _itemsDir;
        private readonly string _ninaDir;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Dictionary<string, string> _itemNames = new Dictionary<string, string>();
        private readonly List<TargetRow> _rows = new List<TargetRow>();
        private readonly List<TargetRow> _eliteRows = new List<TargetRow>();
        private readonly List<TargetRow> _exploreRows = new List<TargetRow>();
        private readonly List<BagCategory> _bagCategories = new List<BagCategory>();
        private readonly List<BagCheck> _bagChecks = new List<BagCheck>();
        private readonly HashSet<long> _bagIds = new HashSet<long>();
        private readonly List<BagCheck> _eliteBagChecks = new List<BagCheck>();
        private readonly HashSet<long> _eliteBagIds = new HashSet<long>();
        private readonly List<ExploreCategory> _exploreCategories = new List<ExploreCategory>();
        private readonly Dictionary<long, CheckBox> _exploreChecks = new Dictionary<long, CheckBox>();
        private readonly HashSet<long> _exploreCatalogIds = new HashSet<long>();
        private StackPanel _bagHost;
        private CheckBox _lensCheck;
        private StackPanel _eliteBagHost;
        private CheckBox _eliteLensCheck;
        private StackPanel _exploreCatalogHost;
        private StackPanel _targetList;
        private StackPanel _eliteTargetList;
        private StackPanel _exploreTargetList;
        private TextBox _targetInput;
        private TextBox _eliteTargetInput;
        private TextBox _exploreTargetInput;
        private readonly List<ScrollViewer> _tabScrolls = new List<ScrollViewer>();
        private Border _ninaBackgroundLayer;
        private CheckBox _autoClimb;
        private CheckBox _autoAbyssSkip;
        private CheckBox _autoAbyssCodeNormal;
        private CheckBox _autoAbyssCodeDebuff;
        private CheckBox _slNormal;
        private CheckBox _slElite;
        private CheckBox _routeCombatMax;
        private CheckBox _routeStrongMax;
        private bool _loadingRouteMode;
        private CheckBox _autoBurnTickets;
        private CheckBox _autoEnterOldAbyss;
        private CheckBox _autoEnterNewAbyss;
        private CheckBox _autoNavigateAbyssEntry;
        private CheckBox _autoNetherPartyChallenge;
        private CheckBox _autoClickEnabled;
        private TextBox _newAbyssDifficulty;
        private TextBox _newAbyssFloorsPerRun;
        private CheckBox _newAbyssFloorCapEnabled;
        private TextBox _oldAbyssFloorsPerRun;
        private CheckBox _oldAbyssFloorCapEnabled;
        private CheckBox _autoUseLostSignal;
        private CheckBox _autoResumeBattle;
        private CheckBox _autoTitleStart;
        private CheckBox _autoSkipTitleMovie;
        private CheckBox _autoRelaunch;
        private CheckBox _autoNetworkRetry;
        private CheckBox _kill;
        private CheckBox _showNinaPet;
        private CheckBox _ninaCloseWithGame;
        private TextBox _ninaSummonHotkey;
        private CheckBox _exploreSl;
        private CheckBox _keepGameBehind;
        private CheckBox _hideGameDuringBoot;
        private Slider _ninaScaleSlider;
        private TextBlock _ninaScaleLabel;
        private TextBox _retryDelay;
        private TextBox _titleTimeout;
        private TextBox _titleFocusNudge;
        private TextBox _clickTitle;
        private TextBox _clickFloor;
        private TextBox _clickResume;
        private TextBox _clickPopup;
        private TextBox _clickResult;
        private TextBox _clickNetwork;
        private TextBox _clickExplore;
        private TextBox _firstTitle;
        private TextBox _firstFloor;
        private TextBox _firstResume;
        private TextBox _firstPopup;
        private TextBox _firstResult;
        private TextBox _firstNetwork;
        private TextBox _firstExplore;
        private TextBlock _status;

        public SlSettingsWindow(string configPath)
        {
            _configPath = configPath;
            _itemsDir = Path.Combine(Path.GetDirectoryName(configPath), "items");
            _ninaDir = Path.Combine(Path.GetDirectoryName(configPath), "nina");
            Title = "Abyss SL 设置";
            Width = 720;
            Height = 640;
            MinWidth = 640;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Bg;
            Foreground = Fg;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;
            Topmost = true;
            Content = BuildUi();
            Loaded += delegate { LoadConfig(); };
        }

        private sealed class TargetRow
        {
            public Grid Root;
            public Image Icon;
            public TextBlock Placeholder;
            public TextBlock Name;
            public TextBox IdBox;
        }

        public sealed class BagCategory
        {
            public string name;
            public string icon;
            public List<BagQuality> qualities;
        }

        public sealed class BagQuality
        {
            public string name;
            public string color;
            public string icon;
            public List<long> ids;
        }

        private sealed class BagCheck
        {
            public long Id;
            public CheckBox Box;
        }

        private sealed class ExploreCategory
        {
            public string name;
            public List<ExploreRankGroup> groups;
        }

        private sealed class ExploreRankGroup
        {
            public string name;
            public List<long> ids;
        }

        private UIElement BuildUi()
        {
            var root = new DockPanel();
            root.Margin = new Thickness(18);

            var header = new StackPanel();
            header.Children.Add(new TextBlock
            {
                Text = "Abyss SL 设置",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = Fg,
            });
            header.Children.Add(new TextBlock
            {
                Text = "修改后点保存。游戏运行中插件会自动重载；不需要打开记事本。",
                Foreground = Muted,
                Margin = new Thickness(0, 4, 0, 8),
                TextWrapping = TextWrapping.Wrap,
            });
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var footer = new StackPanel();
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            buttons.Children.Add(MakeButton("保存", delegate { SaveConfig(); }));
            buttons.Children.Add(MakeButton("重新读取", delegate { LoadConfig(); }));
            buttons.Children.Add(MakeButton("关闭", delegate { Close(); }));
            footer.Children.Add(buttons);
            _status = new TextBlock
            {
                Foreground = Muted,
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            };
            footer.Children.Add(_status);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var tabs = CreateTabControl();
            var automationBody = AddTab(tabs, "自动化");
            var abyssTabs = CreateTabControl();
            tabs.Items.Add(new TabItem { Header = "深渊", Content = abyssTabs });
            var abyssBody = AddTab(abyssTabs, "深渊设置");
            var abyssSlTabs = CreateTabControl();
            abyssTabs.Items.Add(new TabItem { Header = "深渊 SL", Content = abyssSlTabs });
            var targetBody = AddTab(abyssSlTabs, "通用目标");
            var oldAbyssBody = AddTab(abyssSlTabs, "老深渊");
            var newAbyssBody = AddTab(abyssSlTabs, "新深渊");
            var codeBody = AddTab(abyssTabs, "深渊代码");
            var exploreBody = AddTab(tabs, "探索");
            var timingBody = AddTab(tabs, "点击与网络");
            var body = AddTab(tabs, "妮娜");
            body.Children.Add(Section("妮娜 Pet"));
            var ninaPanel = new WrapPanel();
            _showNinaPet = MakeCheck("启用妮娜 Pet（关闭后保留设置窗口和快捷键）", ninaPanel);
            _ninaCloseWithGame = MakeCheck("游戏关闭时关闭妮娜 Pet", ninaPanel);
            body.Children.Add(ninaPanel);
            var ninaScaleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 6),
            };
            ninaScaleRow.Children.Add(new TextBlock
            {
                Text = "妮娜大小",
                Width = 78,
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
            });
            _ninaScaleSlider = new Slider
            {
                Minimum = 0.25,
                Maximum = 2.5,
                Value = 1.0,
                Width = 220,
                TickFrequency = 0.05,
                SmallChange = 0.05,
                LargeChange = 0.1,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _ninaScaleLabel = new TextBlock
            {
                Text = "100%",
                Width = 64,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            };
            _ninaScaleSlider.ValueChanged += delegate
            {
                _ninaScaleLabel.Text = Math.Round(_ninaScaleSlider.Value * 100) + "%";
            };
            ninaScaleRow.Children.Add(_ninaScaleSlider);
            ninaScaleRow.Children.Add(_ninaScaleLabel);
            body.Children.Add(ninaScaleRow);
            _ninaSummonHotkey = MakeNumberRow(body, "唤出妮娜快捷键", HotkeyUtil.DefaultSummonHotkey);
            body.Children.Add(new TextBlock
            {
                Text = "格式如 Ctrl+Alt+P；至少包含一个修饰键，不能与 Ctrl+Alt+N、Ctrl+Alt+M 冲突。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            var abyssExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "深渊 SL",
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                },
                IsExpanded = true,
                Foreground = Fg,
                Margin = new Thickness(0, 12, 0, 6),
                Padding = new Thickness(4),
            };
            var abyssPanel = new StackPanel();
            abyssExpander.Content = abyssPanel;
            targetBody.Children.Add(abyssExpander);
            abyssPanel.Children.Add(Section("普通战斗目标（Battle）"));
            abyssPanel.Children.Add(new TextBlock
            {
                Text = "袋子按品质勾选，勾选即加入 SL 目标；其他物品在下方单独维护。名称和图标读取本地 items 缓存。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            _bagHost = new StackPanel();
            abyssPanel.Children.Add(_bagHost);
            abyssPanel.Children.Add(Section("其他目标"));
            _targetList = new StackPanel();
            abyssPanel.Children.Add(_targetList);
            var addRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };
            _targetInput = new TextBox
            {
                Width = 160,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14,
                Background = InputBg,
                Foreground = Fg,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 90)),
                Padding = new Thickness(6, 3, 6, 3),
            };
            addRow.Children.Add(_targetInput);
            addRow.Children.Add(MakeButton("添加", delegate { AddTargetFromInput(); }));
            abyssPanel.Children.Add(addRow);

            abyssPanel.Children.Add(Section("强敌目标（BattleMiniBoss + BattleBoss）"));
            abyssPanel.Children.Add(new TextBlock
            {
                Text = "普通战斗和强敌各自维护一套目标物品；没出本楼层类型对应目标时，仍由同一个 kill 开关控制是否退游戏。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            _eliteBagHost = new StackPanel();
            abyssPanel.Children.Add(_eliteBagHost);
            abyssPanel.Children.Add(Section("其他强敌目标"));
            _eliteTargetList = new StackPanel();
            abyssPanel.Children.Add(_eliteTargetList);
            var eliteAddRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };
            _eliteTargetInput = new TextBox
            {
                Width = 160,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14,
                Background = InputBg,
                Foreground = Fg,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 90)),
                Padding = new Thickness(6, 3, 6, 3),
            };
            eliteAddRow.Children.Add(_eliteTargetInput);
            eliteAddRow.Children.Add(MakeButton("添加", delegate { AddEliteTargetFromInput(); }));
            abyssPanel.Children.Add(eliteAddRow);

            abyssBody.Children.Add(Section("选层路线"));
            abyssBody.Children.Add(new TextBlock
            {
                Text = "两个选项只能勾一个。强敌 = BattleMiniBoss + BattleBoss；强敌数量相同时再比较总战斗数，最后才避开宝箱。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            var routePanel = new WrapPanel();
            _routeCombatMax = MakeCheck("战斗最多", routePanel);
            _routeStrongMax = MakeCheck("强敌最多", routePanel);
            _routeCombatMax.ToolTip = "优先总战斗次数；战斗数相同时优先宝箱更少的路线。";
            _routeStrongMax.ToolTip = "优先 BattleMiniBoss + BattleBoss 数量；强敌数相同时再比较总战斗次数。";
            _routeCombatMax.Checked += delegate
            {
                if (!_loadingRouteMode) _routeStrongMax.IsChecked = false;
            };
            _routeStrongMax.Checked += delegate
            {
                if (!_loadingRouteMode) _routeCombatMax.IsChecked = false;
            };
            _routeCombatMax.Unchecked += delegate
            {
                if (!_loadingRouteMode && _routeStrongMax.IsChecked != true)
                    _routeCombatMax.IsChecked = true;
            };
            _routeStrongMax.Unchecked += delegate
            {
                if (!_loadingRouteMode && _routeCombatMax.IsChecked != true)
                    _routeStrongMax.IsChecked = true;
            };
            abyssBody.Children.Add(routePanel);

            var autoExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "自动化开关",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                },
                IsExpanded = true,
                Foreground = Fg,
                Margin = new Thickness(0, 8, 0, 4),
                Padding = new Thickness(4),
            };
            var autoPanel = new WrapPanel();
            var abyssAutoPanel = new WrapPanel();
            var slPanel = new WrapPanel();
            var otherPanel = new WrapPanel();
            _autoClickEnabled = MakeCheck("自动点击总开关（关闭后所有自动按钮都不点）", autoPanel);
            _autoClimb = MakeCheck("自动爬塔", autoPanel);
            _autoResumeBattle = MakeCheck("自动恢复战斗", autoPanel);
            _autoTitleStart = MakeCheck("自动标题开始", autoPanel);
            _autoRelaunch = MakeCheck("自动重启", autoPanel);
            _autoNetworkRetry = MakeCheck("自动网络重试", autoPanel);
            _autoBurnTickets = MakeCheck("自动烧票（门之钥继续）", abyssAutoPanel);
            _autoAbyssSkip = MakeCheck("允许使用深渊跳过券（默认关闭）", abyssAutoPanel);
            _autoEnterOldAbyss = MakeCheck("自动进老深渊（入口/电梯/结算返回）", abyssAutoPanel);
            _autoEnterNewAbyss = MakeCheck("自动进新深渊（禁踏领域）", abyssAutoPanel);
            _autoNavigateAbyssEntry = MakeCheck("自动前往深渊入口（主界面→任务→深渊）", abyssAutoPanel);
            _autoNetherPartyChallenge = MakeCheck("自动确认编队挑战（倍数界面）", abyssAutoPanel);
            _autoUseLostSignal = MakeCheck("失败时使用失落信号", abyssAutoPanel);
            _kill = MakeCheck("启用 SL（无目标掉落时重开战斗）", slPanel);
            _slNormal = MakeCheck("普通战斗 SL（关闭后普通关不出目标也不杀进程）", slPanel);
            _slElite = MakeCheck("强敌 SL（关闭后强敌/事件特殊战斗不杀进程）", slPanel);
            autoExpander.Content = autoPanel;
            automationBody.Children.Add(autoExpander);
            abyssBody.Children.Add(Section("深渊自动化"));
            abyssBody.Children.Add(abyssAutoPanel);
            abyssBody.Children.Add(new TextBlock
            {
                Text = "深渊跳过券独立于奖励弹窗 Skip；关闭时自动取消，找不到取消按钮则停留等待手动处理。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
            targetBody.Children.Insert(0, slPanel);
            targetBody.Children.Insert(0, Section("SL 开关"));
            _autoSkipTitleMovie = MakeCheck("开局跳过主界面动画", otherPanel);
            _keepGameBehind = MakeCheck("游戏 / DMM 永久置底（始终压在窗口下方）", otherPanel);
            _hideGameDuringBoot = MakeCheck("启动白屏时把游戏移出屏幕", otherPanel);
            var otherExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "其它",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                },
                IsExpanded = true,
                Foreground = Fg,
                Margin = new Thickness(0, 8, 0, 4),
                Padding = new Thickness(4),
            };
            otherExpander.Content = otherPanel;
            automationBody.Children.Add(otherExpander);

            codeBody.Children.Add(Section("普通深渊代码"));
            var normalCodePanel = new WrapPanel();
            _autoAbyssCodeNormal = MakeCheck("自动选择战斗力提升最大的代码", normalCodePanel);
            codeBody.Children.Add(normalCodePanel);
            codeBody.Children.Add(new TextBlock
            {
                Text = "读取每张代码卡显示的战力数值并选择最高项；关闭此选项时，普通代码弹窗会优先拒绝。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });
            codeBody.Children.Add(Section("Debuff 深渊代码"));
            var debuffCodePanel = new WrapPanel();
            _autoAbyssCodeDebuff = MakeCheck("自动选择自身 Debuff，避开怪物增益", debuffCodePanel);
            codeBody.Children.Add(debuffCodePanel);
            codeBody.Children.Add(new TextBlock
            {
                Text = "排除明确强化敌方或怪物的卡片，优先自身侵蚀和其他自身 Debuff；没有可识别卡片时停止自动领取。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });

            newAbyssBody.Children.Add(Section("新深渊（禁踏领域）"));
            _newAbyssDifficulty = MakeNumberRow(newAbyssBody, "难度（填游戏提供的整数）", "1");
            _newAbyssFloorCapEnabled = MakeCheck("启用连打层数上限", newAbyssBody);
            _newAbyssFloorsPerRun = MakeNumberRow(newAbyssBody, "连打层数（0=不限制）", "10");
            newAbyssBody.Children.Add(new TextBlock
            {
                Text = "新深渊没有电梯：开始后先选难度，再编队出击。启用连打层数上限时，到达层数后会点返回重新开局；关闭后忽略该上限。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            });

            oldAbyssBody.Children.Add(Section("老深渊（旧模式）"));
            _oldAbyssFloorCapEnabled = MakeCheck("启用老深渊连打层数上限", oldAbyssBody);
            _oldAbyssFloorsPerRun = MakeNumberRow(oldAbyssBody, "老深渊连打层数（相对起始层）", "10");
            oldAbyssBody.Children.Add(new TextBlock
            {
                Text = "老深渊按选中的 checkpoint 起始层计算，到 Boss/checkpoint 续行点后返回；关闭后忽略该上限。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            });

            timingBody.Children.Add(Section("点击间隔（秒）"));
            _clickTitle = MakeNumberRow(timingBody, "自动标题开始", "1");
            _clickFloor = MakeNumberRow(timingBody, "自动爬层 / 选层", "1");
            _clickResume = MakeNumberRow(timingBody, "自动恢复战斗", "1");
            _clickPopup = MakeNumberRow(timingBody, "自动弹窗 / 事件", "1");
            _clickResult = MakeNumberRow(timingBody, "自动结果继续", "1");
            _clickNetwork = MakeNumberRow(timingBody, "网络错误弹窗", "1");
            timingBody.Children.Add(new TextBlock
            {
                Text = "每个动作独立计时，最小值 0.1 秒。自动标题开始、自动爬层、恢复战斗、弹窗/事件、结果继续和网络弹窗分别使用上述间隔。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            });
            timingBody.Children.Add(Section("首次出现等待（秒）"));
            _firstTitle = MakeNumberRow(timingBody, "自动标题开始首次等待", "1");
            _firstFloor = MakeNumberRow(timingBody, "自动爬层 / 选层首次等待", "1");
            _firstResume = MakeNumberRow(timingBody, "自动恢复战斗首次等待", "1");
            _firstPopup = MakeNumberRow(timingBody, "自动弹窗 / 事件首次等待", "1");
            _firstResult = MakeNumberRow(timingBody, "自动结果继续首次等待", "1");
            _firstNetwork = MakeNumberRow(timingBody, "网络错误弹窗首次等待", "1");
            timingBody.Children.Add(new TextBlock
            {
                Text = "按钮第一次出现后先等待该时间再点击；0 表示出现即按，只受点击间隔限制。",
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            });

            var exploreExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "探索关卡 SL",
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                },
                IsExpanded = true,
                Foreground = Fg,
                Margin = new Thickness(0, 6, 0, 6),
                Padding = new Thickness(4),
            };
            var exploreContent = new StackPanel();
            exploreExpander.Content = exploreContent;
            exploreBody.Children.Add(exploreExpander);
            var exploreTogglePanel = new WrapPanel();
            _exploreSl = MakeCheck("启用探索关卡 SL（无目标就撤退重开）", exploreTogglePanel);
            exploreContent.Children.Add(exploreTogglePanel);
            _clickExplore = MakeNumberRow(exploreContent, "探索重试点击间隔（秒）", "1");
            _firstExplore = MakeNumberRow(exploreContent, "探索重试首次等待（秒）", "1");
            exploreContent.Children.Add(new TextBlock
            {
                Text = "探索目标（红色品质，仅用于探索关卡）",
                Foreground = Fg,
                Margin = new Thickness(0, 4, 0, 4),
            });
            _exploreCatalogHost = new StackPanel();
            exploreContent.Children.Add(_exploreCatalogHost);
            exploreContent.Children.Add(new TextBlock
            {
                Text = "其他探索目标（手动输入 ContentId）",
                Foreground = Muted,
                Margin = new Thickness(0, 6, 0, 4),
            });
            _exploreTargetList = new StackPanel();
            exploreContent.Children.Add(_exploreTargetList);
            var exploreAddRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
            };
            _exploreTargetInput = new TextBox
            {
                Width = 160,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14,
                Background = InputBg,
                Foreground = Fg,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 90)),
                Padding = new Thickness(6, 3, 6, 3),
            };
            exploreAddRow.Children.Add(_exploreTargetInput);
            exploreAddRow.Children.Add(MakeButton("添加到探索目标", delegate { AddExploreTargetFromInput(); }));
            exploreContent.Children.Add(exploreAddRow);
            exploreContent.Children.Add(new TextBlock
            {
                Text = "红色品质装备已按衣服/武器、RANK5/RANK4 列出；可鉴定版本（任务奖励/深渊袋产物）已排除。探索目标与深渊目标互不影响，开启开关前至少选择一个探索目标。",
                Foreground = Warning,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
            });

            timingBody.Children.Add(Section("网络与超时"));
            _retryDelay = MakeNumberRow(timingBody, "网络错误重试延迟（秒）", "15");
            _titleTimeout = MakeNumberRow(timingBody, "标题 / loading 超时（秒）", "90");
            _titleFocusNudge = MakeNumberRow(timingBody, "卡 loading 自动点击游戏（秒）", "20");
            timingBody.Children.Add(new TextBlock
            {
                Text = "最小值：重试延迟 1 秒，超时 10 秒；自动点击为 0 表示关闭。修改网络项后立即生效。",
                Foreground = Muted,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });

            root.Children.Add(tabs);
            return WrapWithNinaBackground(root);
        }

        private UIElement WrapWithNinaBackground(UIElement content)
        {
            var layer = new Grid();
            ImageSource background = LoadNinaBackground();
            if (background != null)
            {
                _ninaBackgroundLayer = new Border
                {
                    Background = new ImageBrush(background)
                    {
                        Stretch = Stretch.Uniform,
                        AlignmentX = AlignmentX.Right,
                        AlignmentY = AlignmentY.Top,
                        Opacity = 0.92,
                    },
                    IsHitTestVisible = false,
                };
                layer.Children.Add(_ninaBackgroundLayer);
            }
            layer.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(150, 30, 30, 30)),
                IsHitTestVisible = false,
            });
            layer.Children.Add(content);
            return layer;
        }

        private ImageSource LoadNinaBackground()
        {
            string path = Path.Combine(_ninaDir, "nina_stand.png");
            if (!File.Exists(path))
                path = Path.Combine(_ninaDir, "wait", "unity_wait_00.png");
            if (!File.Exists(path))
                path = Path.Combine(_ninaDir, "down", "unity_down_00.png");
            if (!File.Exists(path)) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.DecodePixelWidth = 720;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        private void ApplyBackgroundVisibility()
        {
            if (_ninaBackgroundLayer != null)
                _ninaBackgroundLayer.Visibility = _showNinaPet.IsChecked == true
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        private static TabControl CreateTabControl()
        {
            var tabs = new TabControl
            {
                Background = Bg,
                BorderBrush = Panel,
            };
            var tabStyle = new Style(typeof(TabItem));
            tabStyle.Setters.Add(new Setter(TabItem.BackgroundProperty, Panel));
            tabStyle.Setters.Add(new Setter(TabItem.ForegroundProperty, Fg));
            var selectedTab = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selectedTab.Setters.Add(new Setter(TabItem.BackgroundProperty, Brushes.White));
            selectedTab.Setters.Add(new Setter(TabItem.ForegroundProperty, Bg));
            tabStyle.Triggers.Add(selectedTab);
            tabs.Resources.Add(typeof(TabItem), tabStyle);
            return tabs;
        }

        private StackPanel AddTab(TabControl tabs, string header)
        {
            var body = new StackPanel();
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(0, 4, 10, 0),
                Content = body,
            };
            _tabScrolls.Add(scroll);
            tabs.Items.Add(new TabItem
            {
                Header = header,
                Content = scroll,
            });
            return body;
        }

        private TextBox MakeNumberRow(Panel parent, string label, string defaultValue)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(new TextBlock
            {
                Text = label,
                Width = 240,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Fg,
            });
            var box = new TextBox
            {
                Text = defaultValue,
                Width = 120,
                Background = InputBg,
                Foreground = Fg,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 90)),
                Padding = new Thickness(6, 3, 6, 3),
            };
            row.Children.Add(box);
            parent.Children.Add(row);
            return box;
        }

        private bool TryReadClickDelay(TextBox box, string label, out double value)
        {
            value = 0;
            if (!double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) || value < 0.1)
            {
                SetStatus(label + "间隔必须是不小于 0.1 的数字。", Warning);
                return false;
            }
            return true;
        }

        private bool TryReadFirstDelay(TextBox box, string label, out double value)
        {
            value = 0;
            if (!double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) || value < 0.0)
            {
                SetStatus(label + "首次出现等待必须是不小于 0 的数字。", Warning);
                return false;
            }
            return true;
        }

        private static TextBlock Section(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = Fg,
                Margin = new Thickness(0, 16, 0, 6),
            };
        }

        private CheckBox MakeCheck(string text, Panel parent)
        {
            var check = new CheckBox
            {
                Content = text,
                Foreground = Fg,
                Margin = new Thickness(0, 0, 24, 8),
            };
            parent.Children.Add(check);
            return check;
        }

        private Button MakeButton(string text, RoutedEventHandler handler)
        {
            var button = new Button
            {
                Content = text,
                MinWidth = 78,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(10, 5, 10, 5),
                Background = Panel,
                Foreground = Fg,
                BorderThickness = new Thickness(0),
            };
            button.Click += handler;
            return button;
        }

        private void SetStatus(string text, Brush color)
        {
            _status.Text = text;
            _status.Foreground = color;
        }

        private Dictionary<string, object> ReadConfigObject()
        {
            if (!File.Exists(_configPath))
                throw new FileNotFoundException("找不到 config.json", _configPath);
            object raw = _json.DeserializeObject(File.ReadAllText(_configPath, Encoding.UTF8));
            var dict = raw as Dictionary<string, object>;
            if (dict == null)
                throw new InvalidDataException("config.json 根节点不是对象");
            return dict;
        }

        public void ReloadFromConfigIfChanged()
        {
            try
            {
                if (!File.Exists(_configPath)) return;
                if (File.GetLastWriteTimeUtc(_configPath) == _loadedConfigWriteUtc) return;
            }
            catch { }
            LoadConfig();
        }

        private void LoadConfig()
        {
            try
            {
                var dict = ReadConfigObject();
                try { _loadedConfigWriteUtc = File.GetLastWriteTimeUtc(_configPath); } catch { }
                var ids = ExtractTargets(dict, "normalTargetContentIds");
                var eliteIds = ExtractTargets(dict, "eliteTargetContentIds");
                var exploreIds = ExtractExploreTargets(dict);
                LoadItemCatalog();
                LoadBagCategories();
                BuildBagCategories(_bagHost, _bagChecks, _bagIds, ids);
                BuildBagCategories(_eliteBagHost, _eliteBagChecks, _eliteBagIds, eliteIds);
                LoadExploreCatalog();
                BuildExploreCategories(exploreIds);
                PopulateTargets(_targetList, _rows, _bagIds, ids, out _lensCheck);
                PopulateTargets(_eliteTargetList, _eliteRows, _eliteBagIds, eliteIds, out _eliteLensCheck);
                PopulateExploreTargets(exploreIds);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    foreach (ScrollViewer scroll in _tabScrolls) scroll.ScrollToTop();
                }), System.Windows.Threading.DispatcherPriority.Loaded);
                _autoClimb.IsChecked = GetBool(dict, "autoClimb", true);
                _autoBurnTickets.IsChecked = GetBool(dict, "autoBurnTickets", true);
                _autoAbyssSkip.IsChecked = GetBool(dict, "autoAbyssSkip", false);
                _autoAbyssCodeNormal.IsChecked = GetBool(dict, "autoAbyssCodeNormal", true);
                _autoAbyssCodeDebuff.IsChecked = GetBool(dict, "autoAbyssCodeDebuff", true);
                bool legacyEnterAbyss = GetBool(dict, "autoEnterAbyss", true);
                _autoEnterOldAbyss.IsChecked = GetBool(dict, "autoEnterOldAbyss", legacyEnterAbyss);
                _autoEnterNewAbyss.IsChecked = GetBool(dict, "autoEnterNewAbyss", legacyEnterAbyss);
                _autoNavigateAbyssEntry.IsChecked = GetBool(dict, "autoNavigateAbyssEntry", true);
                _autoNetherPartyChallenge.IsChecked = GetBool(dict, "autoNetherPartyChallenge", true);
                _autoClickEnabled.IsChecked = GetBool(dict, "autoClickEnabled", true);
                _newAbyssDifficulty.Text = GetDouble(dict, "newAbyssDifficulty", 1.0).ToString("0", CultureInfo.InvariantCulture);
                _newAbyssFloorsPerRun.Text = GetDouble(dict, "newAbyssFloorsPerRun", 10.0).ToString("0", CultureInfo.InvariantCulture);
                _newAbyssFloorCapEnabled.IsChecked = GetBool(dict, "newAbyssFloorCapEnabled", true);
                _oldAbyssFloorsPerRun.Text = GetDouble(dict, "oldAbyssFloorsPerRun", 10.0).ToString("0", CultureInfo.InvariantCulture);
                _oldAbyssFloorCapEnabled.IsChecked = GetBool(dict, "oldAbyssFloorCapEnabled", true);
                _autoUseLostSignal.IsChecked = GetBool(dict, "autoUseLostSignal", true);
                _autoResumeBattle.IsChecked = GetBool(dict, "autoResumeBattle", true);
                _autoTitleStart.IsChecked = GetBool(dict, "autoTitleStart", false);
                _autoSkipTitleMovie.IsChecked = GetBool(dict, "autoSkipTitleMovie", true);
                _autoRelaunch.IsChecked = GetBool(dict, "autoRelaunch", true);
                _autoNetworkRetry.IsChecked = GetBool(dict, "autoNetworkRetry", true);
                _kill.IsChecked = GetBool(dict, "kill", false);
                _slNormal.IsChecked = GetBool(dict, "normalSlEnabled", true);
                _slElite.IsChecked = GetBool(dict, "eliteSlEnabled", true);
                _loadingRouteMode = true;
                bool preferStrong = GetBool(dict, "preferStrongEnemyRoute", false);
                _routeCombatMax.IsChecked = !preferStrong;
                _routeStrongMax.IsChecked = preferStrong;
                _loadingRouteMode = false;
                _showNinaPet.IsChecked = GetBool(dict, "showNinaPet", true);
                _ninaCloseWithGame.IsChecked = GetBool(dict, "ninaCloseWithGame", false);
                _ninaSummonHotkey.Text = GetString(dict, "ninaSummonHotkey", HotkeyUtil.DefaultSummonHotkey);
                _exploreSl.IsChecked = GetBool(dict, "exploreSl", false);
                _keepGameBehind.IsChecked = GetBool(dict, "keepGameBehind", false);
                _hideGameDuringBoot.IsChecked = GetBool(dict, "hideGameDuringBoot", false);
                double ninaScale = GetDouble(dict, "ninaScale", 1.0);
                if (ninaScale < 0.25) ninaScale = 0.25;
                if (ninaScale > 2.5) ninaScale = 2.5;
                _ninaScaleSlider.Value = ninaScale;
                _ninaScaleLabel.Text = Math.Round(ninaScale * 100) + "%";
                ApplyBackgroundVisibility();
                _retryDelay.Text = GetDouble(dict, "networkRetryDelaySeconds", 15.0).ToString("0.##", CultureInfo.InvariantCulture);
                _titleTimeout.Text = GetDouble(dict, "titleLoadTimeoutSeconds", 90.0).ToString("0.##", CultureInfo.InvariantCulture);
                _titleFocusNudge.Text = GetDouble(dict, "titleFocusNudgeSeconds", 20.0).ToString("0.##", CultureInfo.InvariantCulture);
                double clickDefault = GetDouble(dict, "autoClickDelaySeconds", 1.0);
                _clickTitle.Text = GetDouble(dict, "clickDelayTitleSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickFloor.Text = GetDouble(dict, "clickDelayFloorSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickResume.Text = GetDouble(dict, "clickDelayResumeSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickPopup.Text = GetDouble(dict, "clickDelayPopupSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickResult.Text = GetDouble(dict, "clickDelayResultSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickNetwork.Text = GetDouble(dict, "clickDelayNetworkSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _clickExplore.Text = GetDouble(dict, "clickDelayExploreSeconds", clickDefault).ToString("0.##", CultureInfo.InvariantCulture);
                _firstTitle.Text = GetDouble(dict, "firstClickDelayTitleSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstFloor.Text = GetDouble(dict, "firstClickDelayFloorSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstResume.Text = GetDouble(dict, "firstClickDelayResumeSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstPopup.Text = GetDouble(dict, "firstClickDelayPopupSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstResult.Text = GetDouble(dict, "firstClickDelayResultSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstNetwork.Text = GetDouble(dict, "firstClickDelayNetworkSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                _firstExplore.Text = GetDouble(dict, "firstClickDelayExploreSeconds", 1.0).ToString("0.##", CultureInfo.InvariantCulture);
                SetStatus("已读取配置。", Accent);
            }
            catch (Exception e)
            {
                SetStatus("读取失败：" + e.Message, Warning);
            }
        }

        private void SaveConfig()
        {
            try
            {
                var ids = CollectTargetIds();
                var eliteIds = CollectEliteTargetIds();
                var exploreIds = CollectExploreTargetIds();
                if (_slNormal.IsChecked == true && ids.Count == 0)
                {
                    SetStatus("启用普通战斗 SL 时，至少填写一个普通战斗目标 ContentId；不 SL 普通关请关闭“普通战斗 SL”。", Warning);
                    return;
                }
                if (_slElite.IsChecked == true && eliteIds.Count == 0)
                {
                    SetStatus("启用强敌 SL 时，至少填写一个强敌目标 ContentId；不 SL 强敌请关闭“强敌 SL”。", Warning);
                    return;
                }
                if (_exploreSl.IsChecked == true && exploreIds.Count == 0)
                {
                    SetStatus("启用探索关卡 SL 前，请先添加至少一个探索目标 ContentId。", Warning);
                    return;
                }
                uint summonHotkeyModifiers;
                uint summonHotkeyVirtualKey;
                string summonHotkey;
                if (!HotkeyUtil.TryParse(_ninaSummonHotkey.Text.Trim(), out summonHotkeyModifiers, out summonHotkeyVirtualKey, out summonHotkey)
                    || summonHotkey == "Ctrl+Alt+N"
                    || summonHotkey == "Ctrl+Alt+M")
                {
                    SetStatus("唤出妮娜快捷键格式无效，或与 Ctrl+Alt+N / Ctrl+Alt+M 冲突。", Warning);
                    return;
                }

                double retryDelay;
                if (!double.TryParse(_retryDelay.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out retryDelay) || retryDelay < 1.0)
                {
                    SetStatus("网络重试延迟必须是不小于 1 的数字。", Warning);
                    return;
                }
                double titleTimeout;
                if (!double.TryParse(_titleTimeout.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out titleTimeout) || titleTimeout < 10.0)
                {
                    SetStatus("标题 / loading 超时必须是不小于 10 的数字。", Warning);
                    return;
                }
                double titleFocusNudge;
                if (!double.TryParse(_titleFocusNudge.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out titleFocusNudge) || titleFocusNudge < 0.0)
                {
                    SetStatus("卡 loading 自动点击必须是不小于 0 的数字。", Warning);
                    return;
                }
                double newAbyssDifficulty;
                if (!double.TryParse(_newAbyssDifficulty.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out newAbyssDifficulty)
                    || newAbyssDifficulty < 1.0
                    || Math.Abs(newAbyssDifficulty - Math.Round(newAbyssDifficulty)) > 0.0001)
                {
                    SetStatus("新深渊难度必须是正整数；实际可选难度以游戏界面为准。", Warning);
                    return;
                }
                double newAbyssFloorsPerRun;
                if (!double.TryParse(_newAbyssFloorsPerRun.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out newAbyssFloorsPerRun)
                    || newAbyssFloorsPerRun < 0.0)
                {
                    SetStatus("新深渊连打层数必须是不小于 0 的数字。", Warning);
                    return;
                }
                double oldAbyssFloorsPerRun;
                if (!double.TryParse(_oldAbyssFloorsPerRun.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out oldAbyssFloorsPerRun)
                    || oldAbyssFloorsPerRun < 0.0)
                {
                    SetStatus("老深渊连打层数必须是不小于 0 的数字。", Warning);
                    return;
                }
                double clickTitle;
                if (!TryReadClickDelay(_clickTitle, "自动标题开始", out clickTitle)) return;
                double clickFloor;
                if (!TryReadClickDelay(_clickFloor, "自动爬层 / 选层", out clickFloor)) return;
                double clickResume;
                if (!TryReadClickDelay(_clickResume, "自动恢复战斗", out clickResume)) return;
                double clickPopup;
                if (!TryReadClickDelay(_clickPopup, "自动弹窗 / 事件", out clickPopup)) return;
                double clickResult;
                if (!TryReadClickDelay(_clickResult, "自动结果继续", out clickResult)) return;
                double clickNetwork;
                if (!TryReadClickDelay(_clickNetwork, "网络错误弹窗", out clickNetwork)) return;
                double clickExplore;
                if (!TryReadClickDelay(_clickExplore, "探索重试", out clickExplore)) return;
                double firstTitle;
                if (!TryReadFirstDelay(_firstTitle, "自动标题开始", out firstTitle)) return;
                double firstFloor;
                if (!TryReadFirstDelay(_firstFloor, "自动爬层 / 选层", out firstFloor)) return;
                double firstResume;
                if (!TryReadFirstDelay(_firstResume, "自动恢复战斗", out firstResume)) return;
                double firstPopup;
                if (!TryReadFirstDelay(_firstPopup, "自动弹窗 / 事件", out firstPopup)) return;
                double firstResult;
                if (!TryReadFirstDelay(_firstResult, "自动结果继续", out firstResult)) return;
                double firstNetwork;
                if (!TryReadFirstDelay(_firstNetwork, "网络错误弹窗", out firstNetwork)) return;
                double firstExplore;
                if (!TryReadFirstDelay(_firstExplore, "探索重试", out firstExplore)) return;

                Dictionary<string, object> dict;
                try { dict = ReadConfigObject(); }
                catch { dict = new Dictionary<string, object>(); }
                dict["autoClimb"] = _autoClimb.IsChecked == true;
                dict["autoBurnTickets"] = _autoBurnTickets.IsChecked == true;
                dict["autoAbyssSkip"] = _autoAbyssSkip.IsChecked == true;
                dict["autoAbyssCodeNormal"] = _autoAbyssCodeNormal.IsChecked == true;
                dict["autoAbyssCodeDebuff"] = _autoAbyssCodeDebuff.IsChecked == true;
                dict["autoEnterOldAbyss"] = _autoEnterOldAbyss.IsChecked == true;
                dict["autoEnterNewAbyss"] = _autoEnterNewAbyss.IsChecked == true;
                dict["autoNavigateAbyssEntry"] = _autoNavigateAbyssEntry.IsChecked == true;
                dict["autoNetherPartyChallenge"] = _autoNetherPartyChallenge.IsChecked == true;
                dict["autoClickEnabled"] = _autoClickEnabled.IsChecked == true;
                dict["newAbyssDifficulty"] = (int)Math.Round(newAbyssDifficulty);
                dict["newAbyssFloorsPerRun"] = (int)Math.Round(newAbyssFloorsPerRun);
                dict["newAbyssFloorCapEnabled"] = _newAbyssFloorCapEnabled.IsChecked == true;
                dict["oldAbyssFloorsPerRun"] = (int)Math.Round(oldAbyssFloorsPerRun);
                dict["oldAbyssFloorCapEnabled"] = _oldAbyssFloorCapEnabled.IsChecked == true;
                dict["autoUseLostSignal"] = _autoUseLostSignal.IsChecked == true;
                dict["autoResumeBattle"] = _autoResumeBattle.IsChecked == true;
                dict["autoTitleStart"] = _autoTitleStart.IsChecked == true;
                dict["autoSkipTitleMovie"] = _autoSkipTitleMovie.IsChecked == true;
                dict["autoRelaunch"] = _autoRelaunch.IsChecked == true;
                dict["autoNetworkRetry"] = _autoNetworkRetry.IsChecked == true;
                dict["kill"] = _kill.IsChecked == true;
                dict["normalSlEnabled"] = _slNormal.IsChecked == true;
                dict["eliteSlEnabled"] = _slElite.IsChecked == true;
                if (_routeCombatMax.IsChecked != true && _routeStrongMax.IsChecked != true)
                    _routeCombatMax.IsChecked = true;
                dict["preferStrongEnemyRoute"] = _routeStrongMax.IsChecked == true;
                dict["showNinaPet"] = _showNinaPet.IsChecked == true;
                dict["ninaCloseWithGame"] = _ninaCloseWithGame.IsChecked == true;
                dict["ninaSummonHotkey"] = summonHotkey;
                dict["exploreSl"] = _exploreSl.IsChecked == true;
                dict["keepGameBehind"] = _keepGameBehind.IsChecked == true;
                dict["hideGameDuringBoot"] = _hideGameDuringBoot.IsChecked == true;
                dict["ninaScale"] = Math.Round(_ninaScaleSlider.Value, 2);
                dict["networkRetryDelaySeconds"] = retryDelay;
                dict["titleLoadTimeoutSeconds"] = titleTimeout;
                dict["titleFocusNudgeSeconds"] = titleFocusNudge;
                dict["autoClickDelaySeconds"] = clickPopup;
                dict["clickDelayTitleSeconds"] = clickTitle;
                dict["clickDelayFloorSeconds"] = clickFloor;
                dict["clickDelayResumeSeconds"] = clickResume;
                dict["clickDelayPopupSeconds"] = clickPopup;
                dict["clickDelayResultSeconds"] = clickResult;
                dict["clickDelayNetworkSeconds"] = clickNetwork;
                dict["clickDelayExploreSeconds"] = clickExplore;
                dict["firstClickDelayTitleSeconds"] = firstTitle;
                dict["firstClickDelayFloorSeconds"] = firstFloor;
                dict["firstClickDelayResumeSeconds"] = firstResume;
                dict["firstClickDelayPopupSeconds"] = firstPopup;
                dict["firstClickDelayResultSeconds"] = firstResult;
                dict["firstClickDelayNetworkSeconds"] = firstNetwork;
                dict["firstClickDelayExploreSeconds"] = firstExplore;
                    var allTargets = new List<long>(ids);
                    foreach (long id in eliteIds)
                        if (!allTargets.Contains(id)) allTargets.Add(id);
                    dict["targetContentIds"] = allTargets;
                    dict["normalTargetContentIds"] = ids;
                    dict["eliteTargetContentIds"] = eliteIds;
                    dict["exploreTargetContentIds"] = exploreIds;
                dict.Remove("targetId");
                dict.Remove("targetIds");

                string json = _json.Serialize(dict);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath))
                    File.Replace(tmp, _configPath, null);
                else
                    File.Move(tmp, _configPath);
                try { _loadedConfigWriteUtc = File.GetLastWriteTimeUtc(_configPath); } catch { }
                foreach (TargetRow row in _rows) RefreshTargetRow(row);
                foreach (TargetRow row in _eliteRows) RefreshTargetRow(row);
                foreach (TargetRow row in _exploreRows) RefreshTargetRow(row);
                ApplyBackgroundVisibility();
                SetStatus("已保存。游戏运行中插件会自动重载。", Accent);
            }
            catch (Exception e)
            {
                SetStatus("保存失败：" + e.Message, Warning);
            }
        }

        private static List<long> ExtractTargets(Dictionary<string, object> dict, string key)
        {
            var ids = new List<long>();
            object value;
            if (dict.TryGetValue(key, out value))
            {
                AddIds(ids, value);
                return ids;
            }
            if (dict.TryGetValue("targetContentIds", out value))
                AddIds(ids, value);
            if (ids.Count == 0 && dict.TryGetValue("targetId", out value))
                AddId(ids, value);
            if (ids.Count == 0 && dict.TryGetValue("targetIds", out value))
                AddIds(ids, value);
            return ids;
        }

        private static List<long> ExtractExploreTargets(Dictionary<string, object> dict)
        {
            var ids = new List<long>();
            object value;
            if (dict.TryGetValue("exploreTargetContentIds", out value))
                AddIds(ids, value);
            return ids;
        }

        private void LoadItemCatalog()
        {
            _itemNames.Clear();
            string path = Path.Combine(_itemsDir, "index.json");
            if (!File.Exists(path)) return;
            try
            {
                var map = _json.Deserialize<Dictionary<string, string>>(File.ReadAllText(path, Encoding.UTF8));
                if (map == null) return;
                foreach (KeyValuePair<string, string> pair in map)
                    _itemNames[pair.Key] = pair.Value;
            }
            catch { }
        }

        private void LoadBagCategories()
        {
            _bagCategories.Clear();
            string path = Path.Combine(_itemsDir, "bags.json");
            if (!File.Exists(path)) return;
            try
            {
                var list = _json.Deserialize<List<BagCategory>>(File.ReadAllText(path, Encoding.UTF8));
                if (list != null) _bagCategories.AddRange(list);
            }
            catch { }
        }

        private void LoadExploreCatalog()
        {
            _exploreCategories.Clear();
            string path = Path.Combine(_itemsDir, "explore.json");
            if (!File.Exists(path)) return;
            try
            {
                var list = _json.Deserialize<List<ExploreCategory>>(File.ReadAllText(path, Encoding.UTF8));
                if (list != null) _exploreCategories.AddRange(list);
            }
            catch { }
        }

        private void BuildExploreCategories(List<long> selected)
        {
            _exploreCatalogHost.Children.Clear();
            _exploreChecks.Clear();
            _exploreCatalogIds.Clear();
            var selectedSet = new HashSet<long>(selected);
            foreach (ExploreCategory category in _exploreCategories)
            {
                if (category == null || category.groups == null) continue;
                int categoryCount = 0;
                foreach (ExploreRankGroup group in category.groups)
                    if (group != null && group.ids != null) categoryCount += group.ids.Count;
                var expander = new Expander
                {
                    IsExpanded = true,
                    Foreground = Fg,
                    Margin = new Thickness(0, 0, 0, 8),
                };
                expander.Header = new TextBlock
                {
                    Text = category.name + "（" + categoryCount + "）",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                };
                var content = new StackPanel { Margin = new Thickness(10, 2, 0, 2) };
                foreach (ExploreRankGroup group in category.groups)
                {
                    if (group == null || group.ids == null) continue;
                    var inner = new Expander
                    {
                        IsExpanded = false,
                        Foreground = Fg,
                        Margin = new Thickness(0, 0, 0, 6),
                    };
                    inner.Header = new TextBlock
                    {
                        Text = group.name + "（" + group.ids.Count + "）",
                        FontSize = 13,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Red,
                    };
                    var groupContent = new StackPanel { Margin = new Thickness(10, 2, 0, 2) };
                    foreach (long id in group.ids)
                    {
                        if (!_exploreCatalogIds.Add(id)) continue;
                        string key = id.ToString(CultureInfo.InvariantCulture);
                        string name;
                        if (!_itemNames.TryGetValue(key, out name) || string.IsNullOrEmpty(name))
                            name = "未收录名称";
                        var row = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Margin = new Thickness(0, 1, 0, 1),
                        };
                        var iconBorder = new Border
                        {
                            Width = 32,
                            Height = 32,
                            Background = InputBg,
                            BorderBrush = Red,
                            BorderThickness = new Thickness(2),
                            CornerRadius = new CornerRadius(3),
                            Margin = new Thickness(0, 0, 7, 0),
                        };
                        ImageSource icon = LoadItemIcon(id);
                        if (icon != null)
                        {
                            iconBorder.Child = new Image
                            {
                                Source = icon,
                                Width = 27,
                                Height = 27,
                                Stretch = Stretch.Uniform,
                            };
                        }
                        row.Children.Add(iconBorder);
                        var check = new CheckBox
                        {
                            Content = name,
                            IsChecked = selectedSet.Contains(id),
                            Foreground = Red,
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = "ContentId " + key + " | " + group.name + " | 红色品质",
                        };
                        row.Children.Add(check);
                        row.Children.Add(new TextBlock
                        {
                            Text = "#" + key,
                            Foreground = Muted,
                            FontSize = 11,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(6, 0, 0, 0),
                        });
                        groupContent.Children.Add(row);
                        _exploreChecks[id] = check;
                    }
                    inner.Content = groupContent;
                    content.Children.Add(inner);
                }
                expander.Content = content;
                _exploreCatalogHost.Children.Add(expander);
            }
        }

        private void BuildBagCategories(StackPanel host, List<BagCheck> checks, HashSet<long> ids, List<long> selected)
        {
            host.Children.Clear();
            checks.Clear();
            ids.Clear();
            foreach (BagCategory category in _bagCategories)
            {
                if (category == null || category.qualities == null) continue;
                ImageSource categoryIcon = LoadIconFile(category.icon);
                var expander = new Expander
                {
                    IsExpanded = false,
                    Foreground = Fg,
                    Margin = new Thickness(0, 0, 0, 8),
                };
                var header = new StackPanel { Orientation = Orientation.Horizontal };
                if (categoryIcon != null)
                {
                    header.Children.Add(new Image
                    {
                        Source = categoryIcon,
                        Width = 28,
                        Height = 28,
                        Stretch = Stretch.Uniform,
                        Margin = new Thickness(0, 0, 6, 0),
                    });
                }
                header.Children.Add(new TextBlock
                {
                    Text = category.name,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Fg,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                expander.Header = header;

                var content = new StackPanel { Margin = new Thickness(10, 2, 0, 2) };
                foreach (BagQuality quality in category.qualities)
                {
                    if (quality == null || quality.ids == null) continue;
                    Brush qualityBrush = ParseBrush(quality.color, Fg);
                    ImageSource qualityIcon = LoadIconFile(quality.icon);
                    if (qualityIcon == null) qualityIcon = categoryIcon;
                    content.Children.Add(new TextBlock
                    {
                        Text = quality.name,
                        Foreground = qualityBrush,
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, 6, 0, 3),
                    });
                    foreach (long id in quality.ids)
                    {
                        string key = id.ToString(CultureInfo.InvariantCulture);
                        string name;
                        if (!_itemNames.TryGetValue(key, out name) || string.IsNullOrEmpty(name))
                            name = "未收录名称";
                        var row = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Margin = new Thickness(0, 1, 0, 1),
                        };
                        var iconBorder = new Border
                        {
                            Width = 32,
                            Height = 32,
                            Background = InputBg,
                            BorderBrush = qualityBrush,
                            BorderThickness = new Thickness(2),
                            CornerRadius = new CornerRadius(3),
                            Margin = new Thickness(0, 0, 7, 0),
                        };
                        if (qualityIcon != null)
                        {
                            iconBorder.Child = new Image
                            {
                                Source = qualityIcon,
                                Width = 27,
                                Height = 27,
                                Stretch = Stretch.Uniform,
                            };
                        }
                        row.Children.Add(iconBorder);
                        var check = new CheckBox
                        {
                            Content = name,
                            IsChecked = selected.Contains(id),
                            Foreground = qualityBrush,
                            VerticalAlignment = VerticalAlignment.Center,
                        };
                        row.Children.Add(check);
                        content.Children.Add(row);
                        checks.Add(new BagCheck { Id = id, Box = check });
                        ids.Add(id);
                    }
                }
                expander.Content = content;
                host.Children.Add(expander);
            }
        }

        private void PopulateTargets(StackPanel list, List<TargetRow> rows, HashSet<long> bagIds, List<long> ids, out CheckBox lensCheck)
        {
            list.Children.Clear();
            rows.Clear();
            lensCheck = AddLensTargetRow(list, ids.Contains(110001L));
            foreach (long id in ids)
            {
                if (id != 110001L && !bagIds.Contains(id)) AddTargetRowCore(id, list, rows);
            }
        }

        private void PopulateExploreTargets(List<long> ids)
        {
            _exploreTargetList.Children.Clear();
            _exploreRows.Clear();
            foreach (long id in ids)
                if (!_exploreCatalogIds.Contains(id)) AddExploreTargetRow(id);
        }

        private void AddTargetRow(long id)
        {
            AddTargetRowCore(id, _targetList, _rows);
        }

        private CheckBox AddLensTargetRow(StackPanel list, bool selected)
        {
            const long lensId = 110001L;
            string key = lensId.ToString(CultureInfo.InvariantCulture);
            string name;
            if (!_itemNames.TryGetValue(key, out name) || string.IsNullOrEmpty(name))
                name = "鉴定透镜「装备」";
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 5), MinHeight = 56 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

            var iconBox = new Border
            {
                Width = 48,
                Height = 48,
                Background = InputBg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(230, 193, 90)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 4, 6, 4),
            };
            ImageSource icon = LoadItemIcon(lensId);
            if (icon != null)
            {
                iconBox.Child = new Image
                {
                    Source = icon,
                    Width = 46,
                    Height = 46,
                    Stretch = Stretch.Uniform,
                };
            }
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            var lensCheck = new CheckBox
            {
                Content = name,
                IsChecked = selected,
                Foreground = Fg,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "ContentId " + key + " | 透镜",
            };
            Grid.SetColumn(lensCheck, 1);
            grid.Children.Add(lensCheck);

            grid.Children.Add(new TextBlock
            {
                Text = "#" + key,
                Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
            });
            Grid.SetColumn(grid.Children[grid.Children.Count - 1], 2);
            list.Children.Add(grid);
            return lensCheck;
        }

        private void AddExploreTargetRow(long id)
        {
            AddTargetRowCore(id, _exploreTargetList, _exploreRows);
        }

        private void AddTargetRowCore(long id, StackPanel host, List<TargetRow> rows)
        {
            var row = new TargetRow();
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 5), MinHeight = 56 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

            var iconBox = new Border
            {
                Width = 48,
                Height = 48,
                Background = InputBg,
                BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 75)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 4, 6, 4),
            };
            var iconGrid = new Grid();
            row.Placeholder = new TextBlock
            {
                Text = "?",
                FontSize = 20,
                Foreground = Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            row.Icon = new Image
            {
                Width = 46,
                Height = 46,
                Stretch = Stretch.Uniform,
            };
            iconGrid.Children.Add(row.Placeholder);
            iconGrid.Children.Add(row.Icon);
            iconBox.Child = iconGrid;
            Grid.SetColumn(iconBox, 0);
            grid.Children.Add(iconBox);

            row.Name = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Fg,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(2, 0, 8, 0),
            };
            Grid.SetColumn(row.Name, 1);
            grid.Children.Add(row.Name);

            row.IdBox = new TextBox
            {
                Text = id.ToString(CultureInfo.InvariantCulture),
                VerticalAlignment = VerticalAlignment.Center,
                Background = InputBg,
                Foreground = Fg,
                CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(85, 85, 90)),
                Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 6, 0),
            };
            row.IdBox.LostFocus += delegate { RefreshTargetRow(row); };
            Grid.SetColumn(row.IdBox, 2);
            grid.Children.Add(row.IdBox);

            var remove = MakeButton("删除", delegate
            {
                host.Children.Remove(row.Root);
                rows.Remove(row);
                SetStatus("已删除目标；保存后生效。", Muted);
            });
            remove.MinWidth = 54;
            remove.Margin = new Thickness(0);
            remove.Padding = new Thickness(6, 4, 6, 4);
            Grid.SetColumn(remove, 3);
            grid.Children.Add(remove);

            row.Root = grid;
            rows.Add(row);
            host.Children.Add(grid);
            RefreshTargetRow(row);
        }

        private void AddTargetFromInput()
        {
            AddTargetFromInput(_targetInput, _targetList, _rows, _bagChecks, _bagIds, _lensCheck);
        }

        private void AddEliteTargetFromInput()
        {
            AddTargetFromInput(_eliteTargetInput, _eliteTargetList, _eliteRows, _eliteBagChecks, _eliteBagIds, _eliteLensCheck);
        }

        private void AddTargetFromInput(
            TextBox input,
            StackPanel list,
            List<TargetRow> rows,
            List<BagCheck> bagChecks,
            HashSet<long> bagIds,
            CheckBox lensCheck)
        {
            long id;
            if (!long.TryParse(input.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
            {
                SetStatus("请输入有效的目标物品 ContentId。", Warning);
                return;
            }
            if (bagIds.Contains(id))
            {
                foreach (BagCheck check in bagChecks)
                {
                    if (check.Id == id)
                    {
                        check.Box.IsChecked = true;
                        input.Text = "";
                        SetStatus("已勾选袋子；保存后生效。", Accent);
                        return;
                    }
                }
            }
            if (id == 110001L)
            {
                if (lensCheck != null) lensCheck.IsChecked = true;
                input.Text = "";
                SetStatus("已勾选透镜；保存后生效。", Accent);
                return;
            }
            foreach (TargetRow row in rows)
            {
                long other;
                if (long.TryParse(row.IdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out other) && other == id)
                {
                    SetStatus("这个 ContentId 已经在目标列表里。", Warning);
                    return;
                }
            }
            AddTargetRowCore(id, list, rows);
            input.Text = "";
            SetStatus("已添加目标；保存后生效。", Muted);
        }

        private void AddExploreTargetFromInput()
        {
            long id;
            if (!long.TryParse(_exploreTargetInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
            {
                SetStatus("请输入有效的探索目标 ContentId。", Warning);
                return;
            }
            if (_exploreCatalogIds.Contains(id))
            {
                CheckBox box;
                if (_exploreChecks.TryGetValue(id, out box))
                {
                    box.IsChecked = true;
                    _exploreTargetInput.Text = "";
                    SetStatus("已勾选探索目标；保存后生效。", Accent);
                    return;
                }
            }
            foreach (TargetRow row in _exploreRows)
            {
                long other;
                if (long.TryParse(row.IdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out other) && other == id)
                {
                    SetStatus("这个 ContentId 已经在探索目标列表里。", Warning);
                    return;
                }
            }
            AddExploreTargetRow(id);
            _exploreTargetInput.Text = "";
            SetStatus("已添加探索目标；保存后生效。", Muted);
        }

        private List<long> CollectTargetIds()
        {
            return CollectTargetIds(_lensCheck, _bagChecks, _rows, "普通战斗目标");
        }

        private List<long> CollectEliteTargetIds()
        {
            return CollectTargetIds(_eliteLensCheck, _eliteBagChecks, _eliteRows, "强敌目标");
        }

        private List<long> CollectTargetIds(
            CheckBox lensCheck,
            List<BagCheck> bagChecks,
            List<TargetRow> rows,
            string label)
        {
            var ids = new List<long>();
            if (lensCheck != null && lensCheck.IsChecked == true)
                ids.Add(110001L);
            foreach (BagCheck check in bagChecks)
            {
                if (check.Box.IsChecked == true) ids.Add(check.Id);
            }
            int index = 0;
            foreach (TargetRow row in rows)
            {
                index++;
                long id;
                if (!long.TryParse(row.IdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
                    throw new FormatException(label + "第 " + index + " 个 ContentId 无效。");
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        private List<long> CollectExploreTargetIds()
        {
            var ids = new List<long>();
            foreach (KeyValuePair<long, CheckBox> pair in _exploreChecks)
                if (pair.Value.IsChecked == true) ids.Add(pair.Key);
            int index = 0;
            foreach (TargetRow row in _exploreRows)
            {
                index++;
                long id;
                if (!long.TryParse(row.IdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
                    throw new FormatException("第 " + index + " 个探索目标 ContentId 无效。");
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        private void RefreshTargetRow(TargetRow row)
        {
            long id;
            if (!long.TryParse(row.IdBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || id <= 0)
            {
                row.Name.Text = "无效 ContentId";
                row.Icon.Source = null;
                row.Icon.Visibility = Visibility.Collapsed;
                row.Placeholder.Visibility = Visibility.Visible;
                return;
            }
            string key = id.ToString(CultureInfo.InvariantCulture);
            string name;
            row.Name.Text = _itemNames.TryGetValue(key, out name) && !string.IsNullOrEmpty(name)
                ? name
                : "未收录名称";
            ImageSource icon = LoadItemIcon(id);
            row.Icon.Source = icon;
            row.Icon.Visibility = icon == null ? Visibility.Collapsed : Visibility.Visible;
            row.Placeholder.Visibility = icon == null ? Visibility.Visible : Visibility.Collapsed;
        }

        private ImageSource LoadItemIcon(long id)
        {
            return LoadIconFile(id.ToString(CultureInfo.InvariantCulture) + ".png");
        }

        private ImageSource LoadIconFile(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            string path = Path.Combine(_itemsDir, fileName);
            if (!File.Exists(path)) return null;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.DecodePixelWidth = 64;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        private static Brush ParseBrush(string value, Brush fallback)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            try
            {
                object color = ColorConverter.ConvertFromString(value);
                if (color is Color) return new SolidColorBrush((Color)color);
            }
            catch { }
            return fallback;
        }

        private static void AddIds(List<long> ids, object value)
        {
            var arr = value as object[];
            if (arr == null) return;
            foreach (object x in arr) AddId(ids, x);
        }

        private static void AddId(List<long> ids, object value)
        {
            if (value == null) return;
            try
            {
                long id = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                if (id > 0 && !ids.Contains(id)) ids.Add(id);
            }
            catch { }
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool defaultValue)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return defaultValue;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
        }

        private static double GetDouble(Dictionary<string, object> dict, string key, double defaultValue)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return defaultValue;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
        }

        private static string GetString(Dictionary<string, object> dict, string key, string defaultValue)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null) return defaultValue;
            try { return Convert.ToString(value, CultureInfo.InvariantCulture); }
            catch { return defaultValue; }
        }
    }
}
