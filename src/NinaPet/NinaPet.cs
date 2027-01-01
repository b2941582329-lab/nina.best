using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NinaPet
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", null);
            bool createdNew;
            using (var mutex = new Mutex(true, "AbyssSL.NinaDesktopPet", out createdNew))
            {
                if (!createdNew) return;
                string dir = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nina");
                string stats = args.Length > 1 ? args[1] : Path.Combine(Path.GetDirectoryName(dir), "drop_stats.json");
                string battle = args.Length > 2 ? args[2] : Path.Combine(Path.GetDirectoryName(dir), "nina_battle.txt");
                string topmostReset = args.Length > 3 ? args[3] : Path.Combine(Path.GetDirectoryName(dir), "nina_topmost_reset.txt");
                int gamePid = 0;
                if (args.Length > 4) int.TryParse(args[4], out gamePid);
                try
                {
                    var app = new Application();
                    app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                    app.Run(new PetWindow(dir, stats, battle, topmostReset, gamePid));
                }
                catch (Exception e)
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nina_pet_error.log"),
                            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + e + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }
    }

    public class PetWindow : Window
    {
        private class DropStatsRoot
        {
            public Dictionary<string, DropItem> items { get; set; }
        }

        private class DropItem
        {
            public bool target { get; set; }
            public int events { get; set; }
            public long amountTotal { get; set; }
        }

        private readonly Image _image = new Image();
        private Border _bubble;
        private StackPanel _bubbleRoot;
        private StackPanel _bubbleItems;
        private Window _bubbleWindow;
        private bool _bubbleDragging;
        private Point _bubbleDragStart;
        private double _bubbleDragLeft;
        private double _bubbleDragTop;
        private double _bubbleOffsetX = 5.6;
        private double _bubbleOffsetY = -3.2;
        private double _bubbleCenterX = double.NaN;
        private double _bubbleCenterY = double.NaN;
        private DateTime _bubbleConfigStamp = DateTime.MinValue;
        private readonly List<long> _bubbleTargetIds = new List<long>();
        private readonly Dictionary<string, string> _bubbleItemNames = new Dictionary<string, string>();
        private readonly Dictionary<string, List<BitmapSource>> _states = new Dictionary<string, List<BitmapSource>>();
        private readonly DispatcherTimer _timer = new DispatcherTimer();
        private readonly DispatcherTimer _jumpTimer = new DispatcherTimer();
        private readonly DispatcherTimer _statsTimer = new DispatcherTimer();
        private readonly DispatcherTimer _windowTimer = new DispatcherTimer();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Dictionary<string, int> _targetEvents = new Dictionary<string, int>();
        private readonly string _statsPath;
        private readonly string _battlePath;
        private readonly int _ownPid = Process.GetCurrentProcess().Id;
        private readonly string _configPath;
        private readonly object _configSnapshotLock = new object();
        private Dictionary<string, object> _configSnapshot;
        private DateTime _configSnapshotWriteUtc;
        private long _configSnapshotLength = -1;
        private MenuItem _pinMenuItem;
        private SlSettingsWindow _settingsWindow;
        private DropStatsWindow _statsWindow;
        private MenuItem _bepConsoleMenuItem;
        private MenuItem _titleMovieMenuItem;
        private MenuItem _autoBurnMenuItem;
        private MenuItem _autoEnterOldAbyssMenuItem;
        private MenuItem _autoEnterNewAbyssMenuItem;
        private MenuItem _autoNavigateAbyssEntryMenuItem;
        private MenuItem _newAbyssFloorCapMenuItem;
        private MenuItem _oldAbyssFloorCapMenuItem;
        private MenuItem _autoUseLostSignalMenuItem;
        private MenuItem _autoNetherPartyChallengeMenuItem;
        private MenuItem _autoClickMenuItem;
        private MenuItem _autoClimbMenuItem;
        private MenuItem _autoResumeBattleMenuItem;
        private MenuItem _autoTitleStartMenuItem;
        private MenuItem _autoRelaunchMenuItem;
        private MenuItem _autoNetworkRetryMenuItem;
        private MenuItem _killMenuItem;
        private MenuItem _keepBehindMenuItem;
        private readonly Dictionary<long, MenuItem> _bubbleMenuItems = new Dictionary<long, MenuItem>();
        private MenuItem _bubbleEnabledMenuItem;
        private bool _bubbleEnabled = true;
        private List<BitmapSource> _frames;
        private int _frameIndex;
        private string _currentState = "down";
        private string _returnState = "down";
        private bool _cheerActive;
        private string _lastBattleSignal = "";
        private DateTime _cheerReturnAt = DateTime.MinValue;
        private bool _statsBaseline;
        private bool _jumpActive;
        private bool _hotkeyRegistered;
        private bool _settingsHotkeyRegistered;
        private bool _summonHotkeyRegistered;
        private string _summonHotkeyConfig = "";
        private string _summonHotkeyNormalized = "";
        private bool _showPet = true;
        private double _ninaScale = 1.0;
        private IntPtr _lastGameWindow;
        private bool _gameWasForeground;
        private readonly int _gamePid;
        private bool _shuttingDownForGame;
        private bool _holdForManualStart;
        private bool _bootHidden;
        private IntPtr _bootHiddenWindow;
        private int _bootHiddenPid;
        private RECT _bootHiddenRect;
        private DateTime _bootHiddenAtUtc = DateTime.MinValue;
        private int _bootHideTimedOutPid;
        private IntPtr _lastBottomForeground;
        private IntPtr _lastBottomGame;
        private bool _bottomInitialArrangeDone;
        private Thread _bootGuardThread;
        private volatile bool _bootGuardStop;
        private readonly JavaScriptSerializer _workerJson = new JavaScriptSerializer();
        private IntPtr _workerCloakedWindow;
        private int _workerCloakedPid;
        private int _workerCloakTimedOutPid;
        private DateTime _workerCloakedSinceUtc = DateTime.MinValue;
        private DateTime _lastCloakErrorAt = DateTime.MinValue;
        private bool _workerCloakUnsupported;
        private IntPtr _workerHiddenWindow;
        private int _workerHiddenPid;
        private RECT _workerHiddenRect;
        private bool _workerHidden;
        private bool _workerRegionApplied;
        private DateTime _workerHiddenSinceUtc = DateTime.MinValue;
        private int _workerHiddenTimedOutPid;
        private IntPtr _winEventHookShow;
        private IntPtr _winEventHookForeground;
        private IntPtr _winEventHookCreate;
        private WinEventDelegate _winEventDelegate;
        private double _jumpBaseTop;
        private DateTime _jumpStarted;

        private const int HotkeyId = 0x4E1A;
        private const int SettingsHotkeyId = 0x4E2B;
        private const int SummonHotkeyId = 0x4E2C;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModNoRepeat = 0x4000;
        private const uint VkKeyN = 0x4E;
        private const uint VkKeyM = 0x4D;
        private const int WmHotkey = 0x0312;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpNoOwnerZOrder = 0x0200;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpAsyncWindowPos = 0x4000;
        private const uint GwHwndPrev = 0x0003;
        private const uint EventSystemForeground = 0x0003;
        private const uint EventObjectCreate = 0x8000;
        private const uint EventObjectShow = 0x8002;
        private const uint WineventOutOfContext = 0x0000;
        private const uint GaRoot = 2;
        private const int DwmwaCloak = 13;
        private const double BootHideMaxSeconds = 30.0;
        private const double BaseSize = 320.0;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr BeginDeferWindowPos(int nNumWindows);

        [DllImport("user32.dll")]
        private static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int valueSize);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint command);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        public PetWindow(string dir, string statsPath, string battlePath, string topmostResetPath, int gamePid)
        {
            _statsPath = statsPath;
            _battlePath = battlePath;
            _gamePid = gamePid;
            _configPath = Path.Combine(Path.GetDirectoryName(statsPath), "config.json");
            _showPet = ReadShowPet();
            _ninaScale = ReadScale();
            try { _holdForManualStart = File.Exists(GameStopFlagPath()); } catch { }
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = ReadTopmostState();
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = BaseSize * _ninaScale;
            Height = BaseSize * _ninaScale;
            Opacity = _showPet ? 1.0 : 0.0;
            Title = "Nina";

            LoadState(dir, "down");
            LoadState(dir, "wait");
            LoadState(dir, "walk");
            LoadState(dir, "cheer");
            if (_states.Count == 0)
            {
                Close();
                return;
            }

            _image.Stretch = Stretch.Uniform;
            _image.Width = BaseSize * _ninaScale;
            _image.Height = BaseSize * _ninaScale;
            _image.HorizontalAlignment = HorizontalAlignment.Left;
            _image.VerticalAlignment = VerticalAlignment.Top;
            BuildBubble();
            Content = _image;

            Rect wa = SystemParameters.WorkArea;
            Left = wa.Left + 20;
            Top = wa.Bottom - Height - 20;

            MouseLeftButtonDown += OnLeftDown;

            _timer.Tick += OnFrameTick;

            _jumpTimer.Interval = TimeSpan.FromMilliseconds(16);
            _jumpTimer.Tick += OnJumpTick;

            var menu = new ContextMenu();
            ContextMenuService.SetPlacement(_image, PlacementMode.MousePoint);
            ContextMenuService.SetPlacementTarget(_image, _image);
            AddItem(menu, "SL 设置", delegate { ShowSettings(); });
            AddItem(menu, "查看掉落统计", delegate { ShowDropStats(); });
            _bepConsoleMenuItem = AddItem(menu, "BepInEx 控制台：关", delegate { ToggleBepConsole(); });
            var automationMenu = new MenuItem { Header = "自动化" };
            menu.Items.Add(automationMenu);
            _autoClickMenuItem = AddItem(automationMenu, "自动点击总开关：开", delegate { ToggleAutoClickEnabled(); });
            automationMenu.Items.Add(new Separator());
            _autoClimbMenuItem = AddItem(automationMenu, "自动爬塔：开", delegate { ToggleAutoClimb(); });
            _autoResumeBattleMenuItem = AddItem(automationMenu, "自动恢复战斗：开", delegate { ToggleAutoResumeBattle(); });
            _autoTitleStartMenuItem = AddItem(automationMenu, "自动标题开始：关", delegate { ToggleAutoTitleStart(); });
            _autoBurnMenuItem = AddItem(automationMenu, "自动烧票：开", delegate { ToggleAutoBurnTickets(); });
            _autoEnterOldAbyssMenuItem = AddItem(automationMenu, "自动进老深渊：开", delegate { ToggleAutoEnterOldAbyss(); });
            _autoEnterNewAbyssMenuItem = AddItem(automationMenu, "自动进新深渊：开", delegate { ToggleAutoEnterNewAbyss(); });
            _autoNavigateAbyssEntryMenuItem = AddItem(automationMenu, "自动前往深渊入口：开", delegate { ToggleAutoNavigateAbyssEntry(); });
            _autoUseLostSignalMenuItem = AddItem(automationMenu, "失败时使用失落信号：开", delegate { ToggleAutoUseLostSignal(); });
            _autoNetherPartyChallengeMenuItem = AddItem(automationMenu, "自动确认倍数界面：开", delegate { ToggleAutoNetherPartyChallenge(); });
            _autoRelaunchMenuItem = AddItem(automationMenu, "自动重启：开", delegate { ToggleAutoRelaunch(); });
            _autoNetworkRetryMenuItem = AddItem(automationMenu, "自动网络重试：开", delegate { ToggleAutoNetworkRetry(); });
            _killMenuItem = AddItem(automationMenu, "启用 SL：关", delegate { ToggleAutoKill(); });
            var otherMenu = new MenuItem { Header = "其它" };
            menu.Items.Add(otherMenu);
            _newAbyssFloorCapMenuItem = AddItem(otherMenu, "新深渊连打层数上限：开", delegate { ToggleNewAbyssFloorCap(); });
            _oldAbyssFloorCapMenuItem = AddItem(otherMenu, "老深渊连打层数上限：开", delegate { ToggleOldAbyssFloorCap(); });
            var bubbleMenu = new MenuItem { Header = "气泡" };
            menu.Items.Add(bubbleMenu);
            _bubbleEnabledMenuItem = AddItem(bubbleMenu, "显示气泡：开", delegate { ToggleBubbleEnabled(); });
            bubbleMenu.Items.Add(new Separator());
            AddBubbleMenuItem(bubbleMenu, "透镜", 110001L);
            AddBubbleMenuItem(bubbleMenu, "新深渊金袋", 510904011L);
            AddBubbleMenuItem(bubbleMenu, "新深渊红袋", 510904012L);
            AddBubbleMenuItem(bubbleMenu, "漆黑弓", 14060540L);
            AddBubbleMenuItem(bubbleMenu, "晓光杖", 16040540L);
            _titleMovieMenuItem = AddItem(otherMenu, "开场动画：关", delegate { ToggleTitleMovie(); });
            AddItem(menu, "启动游戏", delegate { StartGame(); });
            AddItem(menu, "关闭游戏并重置状态", delegate { StopGameAndHold(); });
            menu.Items.Add(new Separator());
            _pinMenuItem = AddItem(menu, "置顶：关", delegate { ToggleTopmost(); });
            _pinMenuItem.Header = Topmost ? "置顶：开" : "置顶：关";
            _keepBehindMenuItem = AddItem(otherMenu, "游戏置底：关", delegate { ToggleKeepGameBehind(); });
            AddItem(menu, "站起来", delegate { SetState("wait"); });
            AddItem(menu, "欢呼", delegate { SelectCheer(); });
            AddItem(menu, "散步", delegate { SetState("walk"); });
            AddItem(menu, "趴下", delegate { SetState("down"); });
            menu.Items.Add(new Separator());
            AddItem(menu, "关闭妮娜", delegate { Close(); });
            _image.ContextMenu = menu;
            menu.Opened += delegate { RefreshBepConsoleLabel(); RefreshTitleMovieLabel(); RefreshAutoBurnLabel(); RefreshAutoEnterOldLabel(); RefreshAutoEnterNewLabel(); RefreshAutoNavigateAbyssEntryLabel(); RefreshNewAbyssFloorCapLabel(); RefreshOldAbyssFloorCapLabel(); RefreshAutoUseLostSignalLabel(); RefreshAutoNetherPartyChallengeLabel(); RefreshAutoClickLabel(); RefreshAutoClimbLabel(); RefreshAutoResumeBattleLabel(); RefreshAutoTitleStartLabel(); RefreshAutoRelaunchLabel(); RefreshAutoNetworkRetryLabel(); RefreshAutoKillLabel(); RefreshKeepGameBehindLabel(); RefreshBubbleMenuChecks(); };
            RefreshBepConsoleLabel();
            RefreshTitleMovieLabel();
            RefreshAutoBurnLabel();
            RefreshAutoEnterOldLabel();
            RefreshAutoEnterNewLabel();
            RefreshAutoNavigateAbyssEntryLabel();
            RefreshNewAbyssFloorCapLabel();
            RefreshOldAbyssFloorCapLabel();
            RefreshAutoUseLostSignalLabel();
            RefreshAutoNetherPartyChallengeLabel();
            RefreshAutoClickLabel();
            RefreshAutoClimbLabel();
            RefreshAutoResumeBattleLabel();
            RefreshAutoTitleStartLabel();
            RefreshAutoRelaunchLabel();
            RefreshAutoNetworkRetryLabel();
            RefreshAutoKillLabel();
            RefreshKeepGameBehindLabel();
            RefreshBubbleMenuChecks();

            if (!SetState("down")) SetState("wait");

            _statsTimer.Interval = TimeSpan.FromMilliseconds(500);
            _statsTimer.Tick += delegate
            {
                PollStats();
                PollBubble();
                PollBattleSignal();
                PollGameZOrder();
                PollPetVisibility();
                PollPetScale();
                PollGameAlive();
                PollSummonHotkey();
            };
            _statsTimer.Start();
            _windowTimer.Interval = TimeSpan.FromMilliseconds(100);
            _windowTimer.Tick += delegate { PollAlwaysBottom(); };
            _windowTimer.Start();
            InstallWindowEventHooks();
            StartBootGuard();
            Closed += delegate
            {
                _windowTimer.Stop();
                RemoveWindowEventHooks();
                StopBootGuard();
                if (_bubbleWindow != null)
                {
                    try { _bubbleWindow.Close(); } catch { }
                }
            };
            Loaded += delegate
            {
                if (_bubbleWindow != null)
                {
                    try
                    {
                        _bubbleWindow.Owner = this;
                        _bubbleWindow.Topmost = Topmost;
                    }
                    catch { }
                }
                ApplyPetVisibility("startup");
                UpdateBubbleVisibility();
            };
            LocationChanged += delegate
            {
                if (!_bubbleDragging) PositionBubble();
            };
        }

        private MenuItem AddItem(ContextMenu menu, string header, RoutedEventHandler handler)
        {
            var item = new MenuItem();
            item.Header = header;
            item.Click += handler;
            menu.Items.Add(item);
            return item;
        }

        private MenuItem AddItem(MenuItem parent, string header, RoutedEventHandler handler)
        {
            var item = new MenuItem();
            item.Header = header;
            item.Click += handler;
            parent.Items.Add(item);
            return item;
        }

        private MenuItem AddBubbleMenuItem(MenuItem parent, string label, long id)
        {
            var item = new MenuItem { Header = label, IsCheckable = true };
            item.Click += delegate { ToggleBubbleItem(id); };
            parent.Items.Add(item);
            _bubbleMenuItems[id] = item;
            return item;
        }

        private void RefreshBubbleMenuChecks()
        {
            LoadBubbleTargets(false);
            foreach (KeyValuePair<long, MenuItem> pair in _bubbleMenuItems)
                pair.Value.IsChecked = _bubbleTargetIds.Contains(pair.Key);
            RefreshBubbleEnabledLabel();
        }

        private void RefreshBubbleEnabledLabel()
        {
            if (_bubbleEnabledMenuItem != null)
                _bubbleEnabledMenuItem.Header = _bubbleEnabled ? "显示气泡：开" : "显示气泡：关";
        }

        private void ToggleBubbleEnabled()
        {
            _bubbleEnabled = !_bubbleEnabled;
            WriteBubbleItemsConfig();
            RefreshBubbleEnabledLabel();
            UpdateBubbleVisibility();
        }

        private void ToggleBubbleItem(long id)
        {
            if (_bubbleTargetIds.Contains(id)) _bubbleTargetIds.Remove(id);
            else _bubbleTargetIds.Add(id);
            WriteBubbleItemsConfig();
            LoadBubbleTargets(true);
            RefreshBubbleMenuChecks();
        }

        private void WriteBubbleItemsConfig()
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath, Encoding.UTF8))
                    as Dictionary<string, object>;
                if (raw == null) return;
                raw["ninaBubbleItemIds"] = _bubbleTargetIds.ToArray();
                raw["ninaBubbleEnabled"] = _bubbleEnabled;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch (Exception e) { Log("bubble item config write failed: " + e.Message); }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if (source != null)
                {
                    source.AddHook(WndProc);
                    _hotkeyRegistered = RegisterHotKey(source.Handle, HotkeyId, ModControl | ModAlt | ModNoRepeat, VkKeyN);
                    _settingsHotkeyRegistered = RegisterHotKey(source.Handle, SettingsHotkeyId, ModControl | ModAlt | ModNoRepeat, VkKeyM);
                    RegisterSummonHotkey();
                    Log("hotkey Ctrl+Alt+N registered=" + _hotkeyRegistered + " Ctrl+Alt+M registered=" + _settingsHotkeyRegistered);
                }
            }
            catch (Exception ex) { Log("hotkey init failed: " + ex.Message); }
        }

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                if (_hotkeyRegistered)
                    UnregisterHotKey(new WindowInteropHelper(this).Handle, HotkeyId);
                if (_settingsHotkeyRegistered)
                    UnregisterHotKey(new WindowInteropHelper(this).Handle, SettingsHotkeyId);
                if (_summonHotkeyRegistered)
                    UnregisterHotKey(new WindowInteropHelper(this).Handle, SummonHotkeyId);
            }
            catch { }
            base.OnClosed(e);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
            {
                ToggleTopmost();
                handled = true;
            }
            else if (msg == WmHotkey && wParam.ToInt32() == SettingsHotkeyId)
            {
                ToggleSettings();
                handled = true;
            }
            else if (msg == WmHotkey && wParam.ToInt32() == SummonHotkeyId)
            {
                SummonPet();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void ToggleTopmost()
        {
            ApplyTopmost(!Topmost, "toggle");
        }

        private void ApplyTopmost(bool value, string reason)
        {
            Topmost = value;
            if (_bubbleWindow != null)
            {
                try { _bubbleWindow.Topmost = value; } catch { }
            }
            SaveTopmostState(value);
            if (!value)
            {
                _gameWasForeground = false;
                _lastGameWindow = IntPtr.Zero;
            }
            if (_pinMenuItem != null)
                _pinMenuItem.Header = Topmost ? "置顶：开" : "置顶：关";
            if (Topmost)
            {
                try { Activate(); } catch { }
            }
            Log("topmost=" + Topmost + " reason=" + reason);
        }

        private void ToggleSettings()
        {
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                _settingsWindow.Hide();
                Log("settings window hidden");
                return;
            }
            ShowSettings();
        }

        private void ShowSettings()
        {
            bool created = false;
            if (_settingsWindow == null)
            {
                _settingsWindow = new SlSettingsWindow(_configPath);
                _settingsWindow.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
                {
                    try
                    {
                        if (Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted) return;
                        e.Cancel = true;
                        ((Window)sender).Hide();
                        Log("settings window hidden");
                    }
                    catch { }
                };
                _settingsWindow.Closed += delegate { _settingsWindow = null; };
                created = true;
            }
            if (!_settingsWindow.IsVisible)
            {
                if (!created) _settingsWindow.ReloadFromConfigIfChanged();
                _settingsWindow.Show();
            }
            _settingsWindow.Activate();
            Log("settings window opened");
        }

        private void ShowDropStats()
        {
            try
            {
                if (_statsWindow != null)
                {
                    try
                    {
                        _statsWindow.RefreshData();
                        _statsWindow.Activate();
                        return;
                    }
                    catch
                    {
                        _statsWindow = null;
                    }
                }
                if (string.IsNullOrEmpty(_statsPath)) return;
                string itemsDir = Path.Combine(Path.GetDirectoryName(_statsPath), "items");
                _statsWindow = new DropStatsWindow(_statsPath, itemsDir);
                _statsWindow.Closed += delegate { _statsWindow = null; };
                _statsWindow.Show();
                Log("drop stats window opened");
            }
            catch (Exception e)
            {
                Log("drop stats window error: " + e.Message);
            }
        }

        private string GameStopFlagPath()
        {
            try
            {
                string dir = !string.IsNullOrEmpty(_statsPath)
                    ? Path.GetDirectoryName(_statsPath)
                    : AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "game_stop.flag");
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "game_stop.flag");
            }
        }

        private Dictionary<string, object> ReadConfigSnapshot()
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath)) return null;
                var info = new FileInfo(_configPath);
                if (!info.Exists) return null;
                lock (_configSnapshotLock)
                {
                    if (_configSnapshot != null
                        && info.LastWriteTimeUtc == _configSnapshotWriteUtc
                        && info.Length == _configSnapshotLength)
                        return _configSnapshot;
                    var raw = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                    if (raw == null) return null;
                    _configSnapshot = raw;
                    _configSnapshotWriteUtc = info.LastWriteTimeUtc;
                    _configSnapshotLength = info.Length;
                    return raw;
                }
            }
            catch { return null; }
        }

        private void InvalidateConfigSnapshot()
        {
            lock (_configSnapshotLock)
            {
                _configSnapshot = null;
                _configSnapshotLength = -1;
            }
        }

        private string ReadDmmPlayUrl()
        {
            try
            {
                var raw = ReadConfigSnapshot();
                object value;
                if (raw != null && raw.TryGetValue("dmmPlayUrl", out value) && value is string)
                {
                    string url = (string)value;
                    if (!string.IsNullOrWhiteSpace(url)) return url;
                }
            }
            catch { }
            return "dmmgameplayer://play/ACL/dotabyss_x_cl/cl/win";
        }

        private int KillGameProcesses()
        {
            int killed = 0;
            try
            {
                foreach (var p in Process.GetProcessesByName("ドットアビスX"))
                {
                    try
                    {
                        p.Kill();
                        killed++;
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }
            return killed;
        }

        private void StartGame()
        {
            try
            {
                string flag = GameStopFlagPath();
                if (File.Exists(flag)) File.Delete(flag);
                bool alreadyRunning = false;
                foreach (var p in Process.GetProcessesByName("ドットアビスX"))
                {
                    alreadyRunning = true;
                    try { p.Dispose(); } catch { }
                }
                if (alreadyRunning)
                {
                    _holdForManualStart = false;
                    Log("start game: already running");
                    return;
                }
                _holdForManualStart = true;
                string url = ReadDmmPlayUrl();
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true,
                });
                Log("start game requested");
            }
            catch (Exception e)
            {
                Log("start game failed: " + e.Message);
            }
        }

        private void StopGameAndHold()
        {
            try
            {
                string flag = GameStopFlagPath();
                if (File.Exists(flag)) File.Delete(flag);
                _holdForManualStart = true;
                int killed = 0;
                for (int i = 0; i < 5; i++)
                {
                    killed += KillGameProcesses();
                    if (i < 4) Thread.Sleep(200);
                }
                Log("manual stop requested; killed=" + killed + "; stop flag cleared");
            }
            catch (Exception e)
            {
                Log("stop game failed: " + e.Message);
            }
        }

        private void LoadState(string dir, string name)
        {
            string stateDir = Path.Combine(dir, name);
            if (!Directory.Exists(stateDir)) return;
            var files = Directory.GetFiles(stateDir, "*.png");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            var frames = new List<BitmapSource>();
            foreach (var file in files)
            {
                try
                {
                    var bmp = LoadBitmap(file);
                    if (bmp != null) frames.Add(bmp);
                }
                catch { }
            }
            if (frames.Count > 0) _states[name] = frames;
        }

        private bool SetState(string name)
        {
            return SetState(name, false);
        }

        private bool SetState(string name, bool oneShot)
        {
            List<BitmapSource> frames;
            if (!_states.TryGetValue(name, out frames) || frames.Count == 0) return false;
            StopJump();
            _currentState = name;
            UpdateBubbleVisibility();
            if (name != "cheer") _cheerActive = false;
            _frames = frames;
            _frameIndex = 0;
            _image.Source = _frames[0];
            _timer.Stop();
            _timer.Interval = TimeSpan.FromMilliseconds(name == "cheer" ? 60 : 33);
            if (_frames.Count > 1) _timer.Start();
            return true;
        }

        private void BuildBubble()
        {
            _bubbleItems = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            _bubble = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(242, 250, 250, 247)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(115, 125, 135)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(6, 4, 6, 4),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Child = _bubbleItems,
            };
            var trail = new Canvas
            {
                Width = 28,
                Height = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0),
            };
            var dot1 = MakeThoughtDot(4);
            Canvas.SetLeft(dot1, 0);
            Canvas.SetTop(dot1, 14);
            trail.Children.Add(dot1);
            var dot2 = MakeThoughtDot(6);
            Canvas.SetLeft(dot2, 7);
            Canvas.SetTop(dot2, 8);
            trail.Children.Add(dot2);
            var dot3 = MakeThoughtDot(8);
            Canvas.SetLeft(dot3, 14);
            Canvas.SetTop(dot3, 3);
            trail.Children.Add(dot3);
            _bubbleRoot = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed,
            };
            _bubbleRoot.Children.Add(_bubble);
            _bubbleRoot.Children.Add(trail);
            _bubbleRoot.LayoutTransform = new ScaleTransform(0.75, 0.75);
            _bubbleWindow = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Manual,
                Width = 136,
                Height = 80,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Title = "NinaBubble",
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Content = _bubbleRoot,
            };
            UpdateBubbleScale();
            LoadBubbleTargets(true);
        }

        private Border MakeThoughtDot(double size)
        {
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2.0),
                Background = new SolidColorBrush(Color.FromArgb(242, 250, 250, 247)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(115, 125, 135)),
                BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0),
            };
        }

        private void UpdateBubbleVisibility()
        {
            if (_bubbleRoot == null) return;
            bool visible = _bubbleEnabled && _currentState == "down" && _bubbleTargetIds.Count > 0 && _showPet;
            _bubbleRoot.Visibility = visible
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (_bubbleWindow == null) return;
            if (!visible)
            {
                if (_bubbleWindow.IsVisible) _bubbleWindow.Hide();
                return;
            }
            if (!IsLoaded || !IsVisible) return;
            if (!_bubbleWindow.IsVisible)
            {
                _bubbleWindow.Show();
                _bubbleWindow.UpdateLayout();
            }
            if (!_bubbleDragging) PositionBubble();
        }

        private void PollBubble()
        {
            try
            {
                LoadBubbleTargets(false);
                UpdateBubbleVisibility();
            }
            catch { }
        }

        private void PositionBubble()
        {
            try
            {
                if (_bubbleWindow == null || !_bubbleWindow.IsVisible || _bubbleDragging) return;
                double petRatio = _ninaScale / 0.25;
                double centerX = Left + (_bubbleOffsetX + 68.0) * petRatio;
                double centerY = Top + (_bubbleOffsetY + 40.0) * petRatio;
                double factor = BubbleScaleForNina() / 0.75;
                double bubbleW = 136.0 * factor;
                double bubbleH = 80.0 * factor;
                double x = centerX - bubbleW / 2.0;
                double y = centerY - bubbleH / 2.0;
                Rect wa = SystemParameters.WorkArea;
                x = Math.Max(wa.Left, Math.Min(wa.Right - bubbleW, x));
                y = Math.Max(wa.Top, Math.Min(wa.Bottom - bubbleH, y));
                _bubbleWindow.Left = x;
                _bubbleWindow.Top = y;
            }
            catch { }
        }

        private void UpdateBubbleScale()
        {
            if (_bubbleRoot == null || _bubbleWindow == null) return;
            double s = BubbleScaleForNina();
            double factor = s / 0.75;
            _bubbleWindow.Width = 136.0 * factor;
            _bubbleWindow.Height = 80.0 * factor;
            _bubbleRoot.LayoutTransform = new ScaleTransform(s, s);
            PositionBubble();
        }

        private double BubbleScaleForNina()
        {
            // Keep the bubble small at low pet scales, but follow larger Nina sizes
            // with a capped growth instead of scaling linearly to an oversized bubble.
            return Math.Min(2.2, 0.75 + Math.Max(0.0, _ninaScale - 0.25) * 2.0);
        }

        private void BubbleMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _bubbleWindow == null) return;
            _bubbleDragging = true;
            _bubbleDragStart = e.GetPosition(this);
            _bubbleDragLeft = _bubbleWindow.Left;
            _bubbleDragTop = _bubbleWindow.Top;
            _bubbleWindow.CaptureMouse();
            e.Handled = true;
        }

        private void BubbleMouseMove(object sender, MouseEventArgs e)
        {
            if (!_bubbleDragging || _bubbleWindow == null) return;
            Point p = e.GetPosition(this);
            _bubbleWindow.Left = _bubbleDragLeft + (p.X - _bubbleDragStart.X);
            _bubbleWindow.Top = _bubbleDragTop + (p.Y - _bubbleDragStart.Y);
            e.Handled = true;
        }

        private void BubbleMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_bubbleDragging || _bubbleWindow == null) return;
            EndBubbleDrag();
            e.Handled = true;
        }

        private void EndBubbleDrag()
        {
            if (_bubbleWindow == null) return;
            _bubbleDragging = false;
            try { _bubbleWindow.ReleaseMouseCapture(); } catch { }
            _bubbleOffsetX = _bubbleWindow.Left - Left;
            _bubbleOffsetY = _bubbleWindow.Top - Top;
        }

        private string BubblePositionPath()
        {
            return Path.Combine(Path.GetDirectoryName(_statsPath), "nina_bubble_pos.txt");
        }

        private string BubbleCenterPath()
        {
            return Path.Combine(Path.GetDirectoryName(_statsPath), "nina_bubble_center.txt");
        }

        private void LoadBubbleCenter()
        {
            try
            {
                string path = BubbleCenterPath();
                if (!File.Exists(path)) return;
                string[] parts = File.ReadAllText(path, Encoding.UTF8).Trim().Split(',');
                double x, y;
                if (parts.Length == 2
                    && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                    && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                {
                    _bubbleCenterX = x;
                    _bubbleCenterY = y;
                }
            }
            catch { }
        }

        private void SaveBubbleCenter()
        {
            try
            {
                if (double.IsNaN(_bubbleCenterX) || double.IsNaN(_bubbleCenterY)) return;
                string path = BubbleCenterPath();
                File.WriteAllText(path,
                    _bubbleCenterX.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                    _bubbleCenterY.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private void LoadBubblePosition()
        {
            try
            {
                string path = BubblePositionPath();
                if (!File.Exists(path)) return;
                string[] parts = File.ReadAllText(path, Encoding.UTF8).Trim().Split(',');
                double x, y;
                if (parts.Length == 2
                    && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                    && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                {
                    _bubbleOffsetX = x;
                    _bubbleOffsetY = y;
                }
            }
            catch { }
        }

        private void SaveBubblePosition()
        {
            try
            {
                string path = BubblePositionPath();
                File.WriteAllText(path,
                    _bubbleOffsetX.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                    _bubbleOffsetY.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    new UTF8Encoding(false));
            }
            catch { }
        }

        private void LoadBubbleTargets(bool force)
        {
            try
            {
                string configPath = Path.Combine(Path.GetDirectoryName(_statsPath), "config.json");
                if (!File.Exists(configPath))
                {
                    if (_bubbleTargetIds.Count == 0) _bubbleTargetIds.Add(110001L);
                    BuildBubbleContent();
                    return;
                }
                DateTime stamp = File.GetLastWriteTimeUtc(configPath);
                if (!force && stamp == _bubbleConfigStamp) return;
                _bubbleConfigStamp = stamp;
                var raw = _json.DeserializeObject(File.ReadAllText(configPath, Encoding.UTF8))
                    as Dictionary<string, object>;
                _bubbleTargetIds.Clear();
                if (raw != null)
                {
                    AddBubbleIds(raw, "ninaBubbleItemIds");
                    object enabledValue;
                    if (raw.TryGetValue("ninaBubbleEnabled", out enabledValue) && enabledValue != null)
                    {
                        try { _bubbleEnabled = Convert.ToBoolean(enabledValue); } catch { }
                    }
                }
                if (_bubbleTargetIds.Count == 0) _bubbleTargetIds.Add(110001L);
                if (_bubbleTargetIds.Remove(110001L)) _bubbleTargetIds.Insert(0, 110001L);

                _bubbleItemNames.Clear();
                string itemsDir = Path.Combine(Path.GetDirectoryName(_statsPath), "items");
                string indexPath = Path.Combine(itemsDir, "index.json");
                if (File.Exists(indexPath))
                {
                    try
                    {
                        var map = _json.Deserialize<Dictionary<string, string>>(File.ReadAllText(indexPath, Encoding.UTF8));
                        if (map != null)
                        {
                            foreach (KeyValuePair<string, string> pair in map)
                                _bubbleItemNames[pair.Key] = pair.Value;
                        }
                    }
                    catch { }
                }
                BuildBubbleContent();
            }
            catch { }
        }

        private void AddBubbleIds(Dictionary<string, object> raw, string key)
        {
            if (raw == null) return;
            object value;
            if (!raw.TryGetValue(key, out value) || value == null) return;
            var array = value as object[];
            if (array != null)
            {
                foreach (object item in array)
                {
                    try { _bubbleTargetIds.Add(Convert.ToInt64(item, System.Globalization.CultureInfo.InvariantCulture)); }
                    catch { }
                }
                return;
            }
            var list = value as System.Collections.ArrayList;
            if (list != null)
            {
                foreach (object item in list)
                {
                    try { _bubbleTargetIds.Add(Convert.ToInt64(item, System.Globalization.CultureInfo.InvariantCulture)); }
                    catch { }
                }
            }
        }

        private void BuildBubbleContent()
        {
            if (_bubbleItems == null) return;
            _bubbleItems.Children.Clear();
            if (_bubbleTargetIds.Count == 0)
            {
                UpdateBubbleVisibility();
                return;
            }
            string itemsDir = Path.Combine(Path.GetDirectoryName(_statsPath), "items");
            int shown = 0;
            foreach (long id in _bubbleTargetIds)
            {
                if (shown >= 3) break;
                string key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string name;
                if (!_bubbleItemNames.TryGetValue(key, out name) || string.IsNullOrEmpty(name))
                {
                    if (id == 110001L) name = "鉴定透镜";
                    else if (id == 510904011L) name = "新深渊金袋";
                    else if (id == 510904012L) name = "新深渊红袋";
                    else if (id == 14060540L) name = "漆黑弓";
                    else if (id == 16040540L) name = "晓光杖";
                    else name = key;
                }
                ImageSource icon = LoadBubbleIcon(itemsDir, key);
                if (icon == null) continue;
                var image = new Image
                {
                    Source = icon,
                    Width = 32,
                    Height = 32,
                    Stretch = Stretch.Uniform,
                    Margin = new Thickness(2, 0, 2, 0),
                    ToolTip = name,
                };
                _bubbleItems.Children.Add(image);
                shown++;
            }
            if (_bubbleTargetIds.Count > shown)
            {
                _bubbleItems.Children.Add(new TextBlock
                {
                    Text = "+" + (_bubbleTargetIds.Count - shown),
                    Foreground = new SolidColorBrush(Color.FromRgb(65, 70, 75)),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 1, 0),
                });
            }
            UpdateBubbleVisibility();
        }

        private ImageSource LoadBubbleIcon(string itemsDir, string key)
        {
            try
            {
                string path = Path.Combine(itemsDir, key + ".png");
                if (!File.Exists(path)) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.DecodePixelWidth = 48;
                bmp.EndInit();
                return bmp;
            }
            catch { return null; }
        }

        private void OnFrameTick(object sender, EventArgs e)
        {
            if (_frames == null || _frames.Count == 0) return;
            _frameIndex++;
            if (_frameIndex >= _frames.Count)
            {
                _frameIndex = 0;
            }
            _image.Source = _frames[_frameIndex];
        }

        private void TriggerCheer()
        {
            if (_cheerActive) return;
            if (!_states.ContainsKey("cheer")) return;
            _returnState = _currentState == "cheer" ? "down" : _currentState;
            _cheerActive = true;
            _cheerReturnAt = DateTime.UtcNow.AddMilliseconds(1500);
            SetState("cheer", true);
            StartJump();
            Log("target drop -> cheer (return=" + _returnState + ")");
        }

        private void SelectCheer()
        {
            if (_cheerActive || _currentState == "cheer") return;
            if (!_states.ContainsKey("cheer")) return;
            _returnState = _currentState == "cheer" ? "down" : _currentState;
            _cheerActive = true;
            _cheerReturnAt = DateTime.UtcNow.AddMilliseconds(1500);
            SetState("cheer", true);
            StartJump();
            Log("manual -> cheer (return=" + _returnState + ")");
        }

        private void StartJump()
        {
            _jumpBaseTop = Top;
            _jumpStarted = DateTime.UtcNow;
            _jumpActive = true;
            _jumpTimer.Start();
        }

        private void StopJump()
        {
            _jumpTimer.Stop();
            if (_jumpActive)
            {
                Top = _jumpBaseTop;
                _jumpActive = false;
            }
        }

        private void OnJumpTick(object sender, EventArgs e)
        {
            double t = (DateTime.UtcNow - _jumpStarted).TotalMilliseconds / 600.0;
            if (t >= 1.0)
            {
                Top = _jumpBaseTop;
                _jumpTimer.Stop();
                _jumpActive = false;
                return;
            }
            Top = _jumpBaseTop - Math.Sin(Math.PI * t) * 60.0;
        }

        private void PollStats()
        {
            if (string.IsNullOrEmpty(_statsPath) || !File.Exists(_statsPath)) return;
            string text;
            try
            {
                using (var fs = new FileStream(_statsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    text = sr.ReadToEnd();
            }
            catch { return; }
            DropStatsRoot root;
            try { root = _json.Deserialize<DropStatsRoot>(text); }
            catch { return; }
            if (root == null || root.items == null) return;

            bool first = !_statsBaseline;
            bool trigger = false;
            foreach (var pair in root.items)
            {
                var item = pair.Value;
                if (item == null || !item.target || item.events <= 0) continue;
                int old;
                if (_targetEvents.TryGetValue(pair.Key, out old))
                {
                    if (item.events > old) trigger = true;
                }
                else if (!first)
                {
                    trigger = true;
                }
                _targetEvents[pair.Key] = item.events;
            }
            _statsBaseline = true;
            if (first) Log("stats baseline loaded, targetItems=" + _targetEvents.Count);
            if (!first && trigger) TriggerCheer();
        }

        private void PollBattleSignal()
        {
            if (_cheerActive && _cheerReturnAt != DateTime.MinValue
                && DateTime.UtcNow >= _cheerReturnAt)
            {
                EndCheer("timeout");
            }
            if (string.IsNullOrEmpty(_battlePath) || !File.Exists(_battlePath)) return;
            string sig;
            try { sig = File.ReadAllText(_battlePath).Trim(); }
            catch { return; }
            if (string.IsNullOrEmpty(sig) || sig == _lastBattleSignal) return;
            _lastBattleSignal = sig;
            if (_cheerActive)
            {
                EndCheer("battle_start");
            }
        }

        private void EndCheer(string reason)
        {
            if (!_cheerActive) return;
            _cheerActive = false;
            _cheerReturnAt = DateTime.MinValue;
            Log("cheer end reason=" + reason + " return=" + _returnState);
            if (!SetState(_returnState)) SetState("down");
        }

        private bool ReadShowPet()
        {
            return ReadAutoClickConfigBool("showNinaPet", true);
        }

        private string TopmostStatePath()
        {
            try
            {
                string dir = !string.IsNullOrEmpty(_statsPath)
                    ? Path.GetDirectoryName(_statsPath)
                    : AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "nina_topmost_state.txt");
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nina_topmost_state.txt");
            }
        }

        private bool ReadTopmostState()
        {
            try
            {
                string path = TopmostStatePath();
                if (!File.Exists(path)) return false;
                bool value;
                return bool.TryParse(File.ReadAllText(path).Trim(), out value) && value;
            }
            catch { return false; }
        }

        private void SaveTopmostState(bool value)
        {
            try { File.WriteAllText(TopmostStatePath(), value ? "true" : "false", new UTF8Encoding(false)); }
            catch { }
        }

        private string BepConsoleStatePath()
        {
            string dir = Path.GetDirectoryName(_statsPath);
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(dir, "nina_bep_console_state.txt");
        }

        private string BepConsoleCommandPath()
        {
            string dir = Path.GetDirectoryName(_statsPath);
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(dir, "nina_bep_console_cmd.txt");
        }

        private string BepInExConfigPath()
        {
            string dir = Path.GetDirectoryName(_statsPath);
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.GetFullPath(Path.Combine(dir, "..", "..", "config", "BepInEx.cfg"));
        }

        private bool ReadBepConsoleConfigEnabled()
        {
            try
            {
                string path = BepInExConfigPath();
                if (!File.Exists(path)) return false;
                bool inConsole = false;
                foreach (string line in File.ReadAllLines(path))
                {
                    string text = line.Trim();
                    if (text.StartsWith("["))
                    {
                        inConsole = string.Equals(text, "[Logging.Console]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inConsole || !text.StartsWith("Enabled", StringComparison.OrdinalIgnoreCase))
                        continue;
                    int eq = text.IndexOf('=');
                    if (eq < 0) continue;
                    return string.Equals(text.Substring(eq + 1).Trim(), "true", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }
            return false;
        }

        private bool ReadBepConsoleOn()
        {
            try
            {
                if (IsGameRunning())
                {
                    string statePath = BepConsoleStatePath();
                    if (File.Exists(statePath))
                    {
                        string state = File.ReadAllText(statePath).Trim();
                        if (state == "1") return true;
                        if (state == "0") return false;
                    }
                }
            }
            catch { }
            return ReadBepConsoleConfigEnabled();
        }

        private void WriteBepConsoleConfigEnabled(bool enabled)
        {
            try
            {
                string path = BepInExConfigPath();
                if (!File.Exists(path))
                {
                    Log("bep console: config not found");
                    return;
                }
                string[] lines = File.ReadAllLines(path);
                bool inConsole = false;
                bool changed = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string text = lines[i].Trim();
                    if (text.StartsWith("["))
                    {
                        inConsole = string.Equals(text, "[Logging.Console]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inConsole || !text.StartsWith("Enabled", StringComparison.OrdinalIgnoreCase))
                        continue;
                    lines[i] = "Enabled = " + (enabled ? "true" : "false");
                    changed = true;
                    break;
                }
                if (changed)
                    File.WriteAllLines(path, lines, new UTF8Encoding(false));
                else
                    Log("bep console: Enabled line not found");
            }
            catch (Exception e)
            {
                Log("bep console config write failed: " + e.Message);
            }
        }

        private int GetGameProcessId()
        {
            if (_gamePid > 0)
            {
                try
                {
                    var p = Process.GetProcessById(_gamePid);
                    bool matching = !p.HasExited
                        && string.Equals(p.ProcessName, "ドットアビスX", StringComparison.OrdinalIgnoreCase);
                    p.Dispose();
                    if (matching) return _gamePid;
                }
                catch { }
            }
            try
            {
                foreach (var p in Process.GetProcessesByName("ドットアビスX"))
                {
                    int id = p.Id;
                    p.Dispose();
                    return id;
                }
            }
            catch { }
            return 0;
        }

        private void RefreshBepConsoleLabel()
        {
            if (_bepConsoleMenuItem == null) return;
            _bepConsoleMenuItem.Header = ReadBepConsoleOn() ? "BepInEx 控制台：开" : "BepInEx 控制台：关";
        }

        private void ToggleBepConsole()
        {
            try
            {
                bool desired = !ReadBepConsoleOn();
                WriteBepConsoleConfigEnabled(desired);
                int pid = IsGameRunning() ? GetGameProcessId() : 0;
                if (pid > 0)
                {
                    File.WriteAllText(BepConsoleCommandPath(),
                        (desired ? "on" : "off") + "\n" + pid.ToString(),
                        new UTF8Encoding(false));
                }
                if (_bepConsoleMenuItem != null)
                    _bepConsoleMenuItem.Header = desired ? "BepInEx 控制台：开" : "BepInEx 控制台：关";
                Log("bep console requested=" + desired + " gamePid=" + pid);
            }
            catch (Exception e)
            {
                Log("bep console toggle failed: " + e.Message);
            }
        }

        private bool ReadAutoSkipTitleMovie()
        {
            return ReadAutoClickConfigBool("autoSkipTitleMovie", true);
        }

        private void SetAutoSkipTitleMovieConfig(bool value)
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                if (raw == null) return;
                raw["autoSkipTitleMovie"] = value;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch (Exception e) { Log("title movie config write failed: " + e.Message); }
        }

        private void RefreshTitleMovieLabel()
        {
            if (_titleMovieMenuItem == null) return;
            _titleMovieMenuItem.Header = ReadAutoSkipTitleMovie() ? "开场动画：关" : "开场动画：开";
        }

        private void ToggleTitleMovie()
        {
            bool skip = ReadAutoSkipTitleMovie();
            SetAutoSkipTitleMovieConfig(!skip);
            if (_titleMovieMenuItem != null)
                _titleMovieMenuItem.Header = !skip ? "开场动画：关" : "开场动画：开";
            Log("title movie auto skip=" + (!skip));
        }

        private bool ReadAutoBurnTickets()
        {
            return ReadAutoClickConfigBool("autoBurnTickets", true);
        }

        private void SetAutoBurnTicketsConfig(bool value)
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                if (raw == null) return;
                raw["autoBurnTickets"] = value;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch (Exception e) { Log("auto burn config write failed: " + e.Message); }
        }

        private void RefreshAutoBurnLabel()
        {
            if (_autoBurnMenuItem == null) return;
            _autoBurnMenuItem.Header = ReadAutoBurnTickets() ? "自动烧票：开" : "自动烧票：关";
        }

        private void ToggleAutoBurnTickets()
        {
            bool enabled = ReadAutoBurnTickets();
            SetAutoBurnTicketsConfig(!enabled);
            if (_autoBurnMenuItem != null)
                _autoBurnMenuItem.Header = !enabled ? "自动烧票：开" : "自动烧票：关";
            Log("auto burn tickets=" + (!enabled));
        }

        private bool ReadAutoEnterAbyssValue(string key)
        {
            try
            {
                var raw = ReadConfigSnapshot();
                if (raw == null) return true;
                object value;
                if (raw.TryGetValue(key, out value) && value != null)
                    return Convert.ToBoolean(value, System.Globalization.CultureInfo.InvariantCulture);
                if (raw.TryGetValue("autoEnterAbyss", out value) && value != null)
                    return Convert.ToBoolean(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { }
            return true;
        }

        private void SetAutoEnterAbyssConfig(string key, bool value)
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                if (raw == null) return;
                raw[key] = value;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch (Exception e) { Log("auto enter abyss config write failed: " + e.Message); }
        }

        private void RefreshAutoEnterOldLabel()
        {
            if (_autoEnterOldAbyssMenuItem == null) return;
            _autoEnterOldAbyssMenuItem.Header = ReadAutoEnterAbyssValue("autoEnterOldAbyss")
                ? "自动进老深渊：开" : "自动进老深渊：关";
        }

        private void RefreshAutoEnterNewLabel()
        {
            if (_autoEnterNewAbyssMenuItem == null) return;
            _autoEnterNewAbyssMenuItem.Header = ReadAutoEnterAbyssValue("autoEnterNewAbyss")
                ? "自动进新深渊：开" : "自动进新深渊：关";
        }

        private void RefreshAutoNavigateAbyssEntryLabel()
        {
            if (_autoNavigateAbyssEntryMenuItem == null) return;
            _autoNavigateAbyssEntryMenuItem.Header = ReadAutoClickConfigBool("autoNavigateAbyssEntry", true)
                ? "自动前往深渊入口：开" : "自动前往深渊入口：关";
        }

        private void ToggleAutoNavigateAbyssEntry()
        {
            bool enabled = ReadAutoClickConfigBool("autoNavigateAbyssEntry", true);
            SetAutoEnterAbyssConfig("autoNavigateAbyssEntry", !enabled);
            if (_autoNavigateAbyssEntryMenuItem != null)
                _autoNavigateAbyssEntryMenuItem.Header = !enabled ? "自动前往深渊入口：开" : "自动前往深渊入口：关";
            Log("auto navigate abyss entry=" + (!enabled));
        }

        private void RefreshNewAbyssFloorCapLabel()
        {
            if (_newAbyssFloorCapMenuItem == null) return;
            _newAbyssFloorCapMenuItem.Header = ReadAutoClickConfigBool("newAbyssFloorCapEnabled", true)
                ? "新深渊连打层数上限：开" : "新深渊连打层数上限：关";
        }

        private void ToggleNewAbyssFloorCap()
        {
            bool enabled = ReadAutoClickConfigBool("newAbyssFloorCapEnabled", true);
            SetAutoEnterAbyssConfig("newAbyssFloorCapEnabled", !enabled);
            if (_newAbyssFloorCapMenuItem != null)
                _newAbyssFloorCapMenuItem.Header = !enabled ? "新深渊连打层数上限：开" : "新深渊连打层数上限：关";
            Log("new abyss floor cap=" + (!enabled));
        }

        private void RefreshOldAbyssFloorCapLabel()
        {
            if (_oldAbyssFloorCapMenuItem == null) return;
            _oldAbyssFloorCapMenuItem.Header = ReadAutoClickConfigBool("oldAbyssFloorCapEnabled", true)
                ? "老深渊连打层数上限：开" : "老深渊连打层数上限：关";
        }

        private void ToggleOldAbyssFloorCap()
        {
            bool enabled = ReadAutoClickConfigBool("oldAbyssFloorCapEnabled", true);
            SetAutoEnterAbyssConfig("oldAbyssFloorCapEnabled", !enabled);
            if (_oldAbyssFloorCapMenuItem != null)
                _oldAbyssFloorCapMenuItem.Header = !enabled ? "老深渊连打层数上限：开" : "老深渊连打层数上限：关";
            Log("old abyss floor cap=" + (!enabled));
        }

        private void RefreshAutoUseLostSignalLabel()
        {
            if (_autoUseLostSignalMenuItem == null) return;
            _autoUseLostSignalMenuItem.Header = ReadAutoClickConfigBool("autoUseLostSignal", true)
                ? "失败时使用失落信号：开" : "失败时使用失落信号：关";
        }

        private void ToggleAutoUseLostSignal()
        {
            bool enabled = ReadAutoClickConfigBool("autoUseLostSignal", true);
            SetAutoEnterAbyssConfig("autoUseLostSignal", !enabled);
            if (_autoUseLostSignalMenuItem != null)
                _autoUseLostSignalMenuItem.Header = !enabled ? "失败时使用失落信号：开" : "失败时使用失落信号：关";
            Log("auto use lost signal=" + (!enabled));
        }

        private void ToggleAutoEnterOldAbyss()
        {
            bool enabled = ReadAutoEnterAbyssValue("autoEnterOldAbyss");
            SetAutoEnterAbyssConfig("autoEnterOldAbyss", !enabled);
            if (_autoEnterOldAbyssMenuItem != null)
                _autoEnterOldAbyssMenuItem.Header = !enabled ? "自动进老深渊：开" : "自动进老深渊：关";
            Log("auto enter old abyss=" + (!enabled));
        }

        private void ToggleAutoEnterNewAbyss()
        {
            bool enabled = ReadAutoEnterAbyssValue("autoEnterNewAbyss");
            SetAutoEnterAbyssConfig("autoEnterNewAbyss", !enabled);
            if (_autoEnterNewAbyssMenuItem != null)
                _autoEnterNewAbyssMenuItem.Header = !enabled ? "自动进新深渊：开" : "自动进新深渊：关";
            Log("auto enter new abyss=" + (!enabled));
        }

        private bool ReadAutoNetherPartyChallenge()
        {
            return ReadAutoClickConfigBool("autoNetherPartyChallenge", true);
        }

        private void RefreshAutoNetherPartyChallengeLabel()
        {
            if (_autoNetherPartyChallengeMenuItem == null) return;
            _autoNetherPartyChallengeMenuItem.Header = ReadAutoNetherPartyChallenge()
                ? "自动确认倍数界面：开" : "自动确认倍数界面：关";
        }

        private void ToggleAutoNetherPartyChallenge()
        {
            bool enabled = ReadAutoNetherPartyChallenge();
            SetAutoEnterAbyssConfig("autoNetherPartyChallenge", !enabled);
            if (_autoNetherPartyChallengeMenuItem != null)
                _autoNetherPartyChallengeMenuItem.Header = !enabled ? "自动确认倍数界面：开" : "自动确认倍数界面：关";
            Log("auto nether party challenge=" + (!enabled));
        }

        private bool ReadAutoClickEnabled()
        {
            return ReadAutoClickConfigBool("autoClickEnabled", true);
        }

        private void RefreshAutoClickLabel()
        {
            if (_autoClickMenuItem == null) return;
            _autoClickMenuItem.Header = ReadAutoClickEnabled()
                ? "自动点击总开关：开" : "自动点击总开关：关";
        }

        private void ToggleAutoClickEnabled()
        {
            bool enabled = ReadAutoClickEnabled();
            SetAutoEnterAbyssConfig("autoClickEnabled", !enabled);
            if (_autoClickMenuItem != null)
                _autoClickMenuItem.Header = !enabled ? "自动点击总开关：开" : "自动点击总开关：关";
            Log("auto click=" + (!enabled));
        }

        private bool ReadAutoClickConfigBool(string key, bool fallback)
        {
            try
            {
                var raw = ReadConfigSnapshot();
                if (raw == null) return fallback;
                object value;
                if (raw.TryGetValue(key, out value) && value != null)
                    return Convert.ToBoolean(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { }
            return fallback;
        }

        private void RefreshAutoClimbLabel()
        {
            if (_autoClimbMenuItem != null)
                _autoClimbMenuItem.Header = ReadAutoClickConfigBool("autoClimb", true) ? "自动爬塔：开" : "自动爬塔：关";
        }

        private void ToggleAutoClimb()
        {
            bool enabled = ReadAutoClickConfigBool("autoClimb", true);
            SetAutoEnterAbyssConfig("autoClimb", !enabled);
            if (_autoClimbMenuItem != null) _autoClimbMenuItem.Header = !enabled ? "自动爬塔：开" : "自动爬塔：关";
            Log("auto climb=" + (!enabled));
        }

        private void RefreshAutoResumeBattleLabel()
        {
            if (_autoResumeBattleMenuItem != null)
                _autoResumeBattleMenuItem.Header = ReadAutoClickConfigBool("autoResumeBattle", true) ? "自动恢复战斗：开" : "自动恢复战斗：关";
        }

        private void ToggleAutoResumeBattle()
        {
            bool enabled = ReadAutoClickConfigBool("autoResumeBattle", true);
            SetAutoEnterAbyssConfig("autoResumeBattle", !enabled);
            if (_autoResumeBattleMenuItem != null) _autoResumeBattleMenuItem.Header = !enabled ? "自动恢复战斗：开" : "自动恢复战斗：关";
            Log("auto resume battle=" + (!enabled));
        }

        private void RefreshAutoTitleStartLabel()
        {
            if (_autoTitleStartMenuItem != null)
                _autoTitleStartMenuItem.Header = ReadAutoClickConfigBool("autoTitleStart", false) ? "自动标题开始：开" : "自动标题开始：关";
        }

        private void ToggleAutoTitleStart()
        {
            bool enabled = ReadAutoClickConfigBool("autoTitleStart", false);
            SetAutoEnterAbyssConfig("autoTitleStart", !enabled);
            if (_autoTitleStartMenuItem != null) _autoTitleStartMenuItem.Header = !enabled ? "自动标题开始：开" : "自动标题开始：关";
            Log("auto title start=" + (!enabled));
        }

        private void RefreshAutoRelaunchLabel()
        {
            if (_autoRelaunchMenuItem != null)
                _autoRelaunchMenuItem.Header = ReadAutoClickConfigBool("autoRelaunch", true) ? "自动重启：开" : "自动重启：关";
        }

        private void ToggleAutoRelaunch()
        {
            bool enabled = ReadAutoClickConfigBool("autoRelaunch", true);
            SetAutoEnterAbyssConfig("autoRelaunch", !enabled);
            if (_autoRelaunchMenuItem != null) _autoRelaunchMenuItem.Header = !enabled ? "自动重启：开" : "自动重启：关";
            Log("auto relaunch=" + (!enabled));
        }

        private void RefreshAutoNetworkRetryLabel()
        {
            if (_autoNetworkRetryMenuItem != null)
                _autoNetworkRetryMenuItem.Header = ReadAutoClickConfigBool("autoNetworkRetry", true) ? "自动网络重试：开" : "自动网络重试：关";
        }

        private void ToggleAutoNetworkRetry()
        {
            bool enabled = ReadAutoClickConfigBool("autoNetworkRetry", true);
            SetAutoEnterAbyssConfig("autoNetworkRetry", !enabled);
            if (_autoNetworkRetryMenuItem != null) _autoNetworkRetryMenuItem.Header = !enabled ? "自动网络重试：开" : "自动网络重试：关";
            Log("auto network retry=" + (!enabled));
        }

        private void RefreshAutoKillLabel()
        {
            if (_killMenuItem != null)
            _killMenuItem.Header = ReadAutoClickConfigBool("kill", false) ? "启用 SL：开" : "启用 SL：关";
        }

        private void ToggleAutoKill()
        {
            bool enabled = ReadAutoClickConfigBool("kill", false);
            SetAutoEnterAbyssConfig("kill", !enabled);
            if (_killMenuItem != null) _killMenuItem.Header = !enabled ? "启用 SL：开" : "启用 SL：关";
            Log("kill enabled=" + (!enabled));
        }

        private double ReadScale()
        {
            try
            {
                var raw = ReadConfigSnapshot();
                if (raw == null) return 1.0;
                object value;
                if (raw.TryGetValue("ninaScale", out value) && value != null)
                    return ClampScale(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture));
            }
            catch { }
            return 1.0;
        }

        private string ReadSummonHotkey()
        {
            try
            {
                var raw = ReadConfigSnapshot();
                if (raw == null) return HotkeyUtil.DefaultSummonHotkey;
                object value;
                if (raw.TryGetValue("ninaSummonHotkey", out value) && value is string)
                {
                    string text = (string)value;
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
            catch { }
            return HotkeyUtil.DefaultSummonHotkey;
        }

        private void RegisterSummonHotkey()
        {
            try
            {
                string raw = ReadSummonHotkey();
                uint modifiers;
                uint virtualKey;
                string normalized;
                if (!HotkeyUtil.TryParse(raw, out modifiers, out virtualKey, out normalized))
                {
                    raw = HotkeyUtil.DefaultSummonHotkey;
                    if (!HotkeyUtil.TryParse(raw, out modifiers, out virtualKey, out normalized))
                    {
                        _summonHotkeyRegistered = false;
                        Log("summon hotkey invalid and fallback failed");
                        return;
                    }
                }
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (_summonHotkeyRegistered)
                {
                    UnregisterHotKey(hwnd, SummonHotkeyId);
                    _summonHotkeyRegistered = false;
                }
                _summonHotkeyConfig = raw;
                _summonHotkeyNormalized = normalized;
                _summonHotkeyRegistered = RegisterHotKey(hwnd, SummonHotkeyId,
                    modifiers | ModNoRepeat, virtualKey);
                Log("summon hotkey " + normalized + " registered=" + _summonHotkeyRegistered);
            }
            catch (Exception e) { Log("summon hotkey init failed: " + e.Message); }
        }

        private void PollSummonHotkey()
        {
            string raw = ReadSummonHotkey();
            if (string.Equals(raw, _summonHotkeyConfig, StringComparison.Ordinal)) return;
            RegisterSummonHotkey();
        }

        private void SummonPet()
        {
            try
            {
                if (!_showPet)
                {
                    SetShowPetConfig(true);
                    _showPet = true;
                    ApplyPetVisibility("summon hotkey");
                }
                if (!IsVisible) Show();
                Activate();
                if (!Topmost)
                {
                    IntPtr pet = new WindowInteropHelper(this).Handle;
                    if (pet != IntPtr.Zero)
                    {
                        uint flags = SwpNoMove | SwpNoSize | SwpNoActivate;
                        SetWindowPos(pet, new IntPtr(-1), 0, 0, 0, 0, flags);
                        SetWindowPos(pet, new IntPtr(-2), 0, 0, 0, 0, flags);
                    }
                }
                Log("pet summoned by hotkey " + _summonHotkeyNormalized);
            }
            catch (Exception e) { Log("summon pet failed: " + e.Message); }
        }

        private void SetShowPetConfig(bool value)
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                if (raw == null) return;
                raw["showNinaPet"] = value;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch { }
        }

        private bool ReadCloseWithGame()
        {
            return ReadAutoClickConfigBool("ninaCloseWithGame", false);
        }

        private bool IsGameRunning()
        {
            if (_gamePid > 0)
            {
                try
                {
                    var p = Process.GetProcessById(_gamePid);
                    if (!p.HasExited && string.Equals(p.ProcessName, "ドットアビスX", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch { }
            }
            try
            {
                var list = Process.GetProcessesByName("ドットアビスX");
                if (list != null && list.Length > 0)
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        try { list[i].Dispose(); } catch { }
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        private void PollGameAlive()
        {
            if (_shuttingDownForGame) return;
            bool gameRunning = IsGameRunning();
            if (!ReadCloseWithGame()) return;
            if (gameRunning)
            {
                _holdForManualStart = false;
                return;
            }
            if (_holdForManualStart) return;
            _shuttingDownForGame = true;
            Log("game closed -> closing pet");
            try
            {
                if (Application.Current != null) Application.Current.Shutdown();
                else Close();
            }
            catch { try { Close(); } catch { } }
        }

        private bool ReadKeepGameBehind()
        {
            return ReadAutoClickConfigBool("keepGameBehind", false);
        }

        private void SetKeepGameBehindConfig(bool value)
        {
            try
            {
                if (string.IsNullOrEmpty(_configPath) || !File.Exists(_configPath)) return;
                var raw = _json.DeserializeObject(File.ReadAllText(_configPath)) as Dictionary<string, object>;
                if (raw == null) return;
                raw["keepGameBehind"] = value;
                string json = _json.Serialize(raw);
                string tmp = _configPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_configPath)) File.Replace(tmp, _configPath, null);
                else File.Move(tmp, _configPath);
                InvalidateConfigSnapshot();
            }
            catch (Exception e) { Log("keep game behind config write failed: " + e.Message); }
        }

        private void RefreshKeepGameBehindLabel()
        {
            if (_keepBehindMenuItem == null) return;
            _keepBehindMenuItem.Header = ReadKeepGameBehind() ? "游戏置底：开" : "游戏置底：关";
        }

        private void ToggleKeepGameBehind()
        {
            bool enabled = ReadKeepGameBehind();
            SetKeepGameBehindConfig(!enabled);
            if (_keepBehindMenuItem != null)
                _keepBehindMenuItem.Header = !enabled ? "游戏置底：开" : "游戏置底：关";
            if (!enabled) PollAlwaysBottom();
            Log("keep game behind=" + (!enabled));
        }

        private void InstallWindowEventHooks()
        {
            try
            {
                _winEventDelegate = new WinEventDelegate(OnWindowEvent);
                _winEventHookShow = SetWinEventHook(EventObjectShow, EventObjectShow, IntPtr.Zero,
                    _winEventDelegate, 0, 0, WineventOutOfContext);
                _winEventHookForeground = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero,
                    _winEventDelegate, 0, 0, WineventOutOfContext);
                _winEventHookCreate = SetWinEventHook(EventObjectCreate, EventObjectCreate, IntPtr.Zero,
                    _winEventDelegate, 0, 0, WineventOutOfContext);
                Log("win event hooks create=" + _winEventHookCreate.ToInt64()
                    + " show=" + _winEventHookShow.ToInt64()
                    + " foreground=" + _winEventHookForeground.ToInt64());
            }
            catch (Exception e) { Log("win event hook failed: " + e.Message); }
        }

        private void RemoveWindowEventHooks()
        {
            try
            {
                if (_winEventHookShow != IntPtr.Zero) UnhookWinEvent(_winEventHookShow);
                if (_winEventHookForeground != IntPtr.Zero) UnhookWinEvent(_winEventHookForeground);
                if (_winEventHookCreate != IntPtr.Zero) UnhookWinEvent(_winEventHookCreate);
            }
            catch { }
            _winEventHookShow = IntPtr.Zero;
            _winEventHookForeground = IntPtr.Zero;
            _winEventHookCreate = IntPtr.Zero;
            _winEventDelegate = null;
        }

        private void OnWindowEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint eventThread, uint eventTime)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                uint winPid;
                GetWindowThreadProcessId(hwnd, out winPid);
                if (winPid == 0 || winPid == (uint)_ownPid) return;
                if ((eventType == EventObjectCreate || eventType == EventObjectShow)
                    && GetAncestor(hwnd, GaRoot) != hwnd)
                    return;
                if (!ReadKeepGameBehind()) return;
                if (eventType == EventSystemForeground)
                {
                    if (IsPlayAssistStartupWindow(hwnd))
                    {
                        HidePlayAssistStartupWindow(hwnd);
                        IntPtr assistGame = FindGameWindow();
                        if (assistGame != IntPtr.Zero) TryHideGameDuringBoot(assistGame);
                        ArrangeWindowsToBottom(assistGame);
                        _lastBottomForeground = GetForegroundWindow();
                        if (assistGame != IntPtr.Zero) _lastBottomGame = assistGame;
                        _bottomInitialArrangeDone = true;
                        return;
                    }
                    bool foregroundIsGame = IsGameWindowProcess(hwnd);
                    if (!foregroundIsGame && !IsDmmWindowProcess(hwnd)) return;
                    if (foregroundIsGame) TryHideGameDuringBoot(hwnd);
                    IntPtr game = foregroundIsGame ? hwnd : FindGameWindow();
                    ArrangeWindowsToBottom(game);
                    _lastBottomForeground = hwnd;
                    if (game != IntPtr.Zero) _lastBottomGame = game;
                    _bottomInitialArrangeDone = true;
                    return;
                }
                if (eventType == EventObjectCreate)
                {
                    if (GetAncestor(hwnd, GaRoot) != hwnd || !IsGameWindowProcess(hwnd)) return;
                    if (IsUnityWindow(hwnd) && TryHideGameDuringBoot(hwnd))
                    {
                        _bottomInitialArrangeDone = true;
                        _lastBottomGame = hwnd;
                        return;
                    }
                    uint flags = SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder;
                    bool wasTopmost = IsTopmost(hwnd);
                    SetWindowPos(hwnd, new IntPtr(-2), 0, 0, 0, 0, flags);
                    SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, flags);
                    _bottomInitialArrangeDone = true;
                    _lastBottomGame = hwnd;
                    Log("win event create game hwnd=0x" + hwnd.ToInt64().ToString("X") + " topmost=" + wasTopmost);
                    return;
                }
                if (eventType == EventObjectShow)
                {
                    if (GetAncestor(hwnd, GaRoot) != hwnd || !IsWindowVisible(hwnd)) return;
                    if (IsPlayAssistStartupWindow(hwnd))
                    {
                        HidePlayAssistStartupWindow(hwnd);
                        IntPtr assistGame = FindGameWindow();
                        ArrangeWindowsToBottom(assistGame);
                        _lastBottomForeground = GetForegroundWindow();
                        if (assistGame != IntPtr.Zero) _lastBottomGame = assistGame;
                        _bottomInitialArrangeDone = true;
                        return;
                    }
                    bool showIsGame = IsGameWindowProcess(hwnd);
                    bool showIsDmm = IsDmmWindowProcess(hwnd);
                    if (!showIsGame && !showIsDmm) return;
                    if (showIsGame) TryHideGameDuringBoot(hwnd);
                    bool wasTopmost = IsTopmost(hwnd);
                    IntPtr game = FindGameWindow();
                    if (game == IntPtr.Zero && showIsGame) game = hwnd;
                    ArrangeWindowsToBottom(game);
                    _lastBottomForeground = GetForegroundWindow();
                    _lastBottomGame = game;
                    _bottomInitialArrangeDone = true;
                    Log("win event show " + (showIsGame ? "game" : "dmm")
                        + " hwnd=0x" + hwnd.ToInt64().ToString("X") + " topmost=" + wasTopmost);
                }
            }
            catch { }
        }

        private bool IsPlayAssistStartupWindow(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return false;
                string name = Process.GetProcessById((int)pid).ProcessName;
                if (!string.Equals(name, "GamesPlayAssist", StringComparison.OrdinalIgnoreCase)) return false;
                var title = new StringBuilder(256);
                GetWindowText(h, title, title.Capacity);
                return title.ToString().IndexOf("player-assist-startup-notification", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        private void HidePlayAssistStartupWindow(IntPtr h)
        {
            try
            {
                ShowWindow(h, 0);
                Log("hid GamesPlayAssist startup notification hwnd=0x" + h.ToInt64().ToString("X"));
            }
            catch { }
        }

        private static bool IsTopmost(IntPtr h)
        {
            try
            {
                return (GetWindowLong(h, -20) & 0x00000008) != 0;
            }
            catch { return false; }
        }

        private bool IsGameWindowProcess(IntPtr h)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return false;
                string name = Process.GetProcessById((int)pid).ProcessName;
                return string.Equals(name, "ドットアビスX", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool IsUnityWindow(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(128);
                GetClassName(h, sb, sb.Capacity);
                return sb.ToString() == "UnityWndClass";
            }
            catch { return false; }
        }

        private bool TryHideGameDuringBoot(IntPtr h)
        {
            try
            {
                if (!ReadHideGameDuringBoot()) return false;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return false;
                if (IsGameReadyForPid((int)pid)) return false;
                if (_bootHideTimedOutPid != 0 && _bootHideTimedOutPid != (int)pid)
                    _bootHideTimedOutPid = 0;
                if (_bootHideTimedOutPid == (int)pid) return false;
                HideGameForBoot(h, (int)pid);
                return true;
            }
            catch { return false; }
        }

        private void StartBootGuard()
        {
            try
            {
                if (_bootGuardThread != null) return;
                _bootGuardStop = false;
                _bootGuardThread = new Thread(BootGuardLoop)
                {
                    IsBackground = true,
                    Name = "NinaBootGuard",
                };
                _bootGuardThread.Start();
                Log("boot guard thread started");
            }
            catch (Exception e) { Log("boot guard start failed: " + e.Message); }
        }

        private void StopBootGuard()
        {
            _bootGuardStop = true;
        }

        private void BootGuardLoop()
        {
            DateTime nextConfigRead = DateTime.MinValue;
            bool keepGameBehind = false;
            bool hideGameDuringBoot = false;
            while (!_bootGuardStop)
            {
                try
                {
                    if (DateTime.UtcNow >= nextConfigRead)
                    {
                        keepGameBehind = ReadWorkerBool("keepGameBehind", false);
                        hideGameDuringBoot = ReadWorkerBool("hideGameDuringBoot", false);
                        nextConfigRead = DateTime.UtcNow.AddMilliseconds(250);
                    }

                    if (!keepGameBehind || !hideGameDuringBoot)
                    {
                        ClearWorkerCloak();
                        RestoreWorkerOffscreen();
                        Thread.Sleep(500);
                        continue;
                    }

                    IntPtr game = FindUnityWindowForCloak();
                    if (game == IntPtr.Zero)
                    {
                        ClearWorkerCloak();
                        RestoreWorkerOffscreen();
                        Thread.Sleep(250);
                        continue;
                    }

                    uint pid;
                    GetWindowThreadProcessId(game, out pid);
                    if (pid == 0)
                    {
                        Thread.Sleep(10);
                        continue;
                    }
                    if (_workerCloakTimedOutPid != 0 && _workerCloakTimedOutPid != (int)pid)
                        _workerCloakTimedOutPid = 0;
                    if (_workerHiddenTimedOutPid != 0 && _workerHiddenTimedOutPid != (int)pid)
                        _workerHiddenTimedOutPid = 0;

                    bool ready = IsGameReadyForPid((int)pid);
                    if (ready)
                    {
                        ClearWorkerCloak();
                        RestoreWorkerOffscreen();
                        Thread.Sleep(250);
                        continue;
                    }
                    if (_workerCloakTimedOutPid == (int)pid || _workerHiddenTimedOutPid == (int)pid)
                    {
                        ClearWorkerCloak();
                        RestoreWorkerOffscreen();
                        Thread.Sleep(250);
                        continue;
                    }

                    if (!_workerCloakUnsupported)
                    {
                        if (_workerCloakedWindow != game || _workerCloakedPid != (int)pid)
                        {
                            ClearWorkerCloak();
                            if (TrySetCloak(game, true))
                            {
                                _workerCloakedWindow = game;
                                _workerCloakedPid = (int)pid;
                                _workerCloakedSinceUtc = DateTime.UtcNow;
                                Log("boot guard: cloak on pid=" + pid + " hwnd=0x" + game.ToInt64().ToString("X"));
                                Thread.Sleep(10);
                                continue;
                            }
                            _workerCloakUnsupported = true;
                        }
                        else if ((DateTime.UtcNow - _workerCloakedSinceUtc).TotalSeconds >= BootHideMaxSeconds)
                        {
                            _workerCloakTimedOutPid = (int)pid;
                            ClearWorkerCloak();
                            Log("boot guard: cloak timeout pid=" + pid);
                            Thread.Sleep(10);
                            continue;
                        }
                    }

                    if (_workerHidden && _workerHiddenWindow == game && _workerHiddenPid == (int)pid)
                    {
                        if ((DateTime.UtcNow - _workerHiddenSinceUtc).TotalSeconds >= BootHideMaxSeconds)
                        {
                            _workerHiddenTimedOutPid = (int)pid;
                            RestoreWorkerOffscreen();
                            Log("boot guard: offscreen timeout pid=" + pid);
                        }
                        else
                        {
                            SetWindowPos(game, IntPtr.Zero, -32000, -32000, 0, 0,
                                SwpNoSize | SwpNoActivate | SwpNoZOrder | SwpAsyncWindowPos);
                            ApplyWorkerRegion(game);
                        }
                    }
                    else
                    {
                        RestoreWorkerOffscreen();
                        HideWorkerOffscreen(game, (int)pid);
                    }
                }
                catch { }
                Thread.Sleep(10);
            }
        }

        private bool ReadWorkerBool(string key, bool fallback)
        {
            return ReadAutoClickConfigBool(key, fallback);
        }

        private static IntPtr FindUnityWindowForCloak()
        {
            try
            {
                var pids = new HashSet<uint>();
                foreach (var p in Process.GetProcessesByName("ドットアビスX"))
                {
                    try { pids.Add((uint)p.Id); }
                    catch { }
                    finally { p.Dispose(); }
                }
                if (pids.Count == 0) return IntPtr.Zero;
                IntPtr found = IntPtr.Zero;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (!pids.Contains(pid)) return true;
                    var cls = new StringBuilder(128);
                    GetClassName(h, cls, cls.Capacity);
                    if (cls.ToString() == "UnityWndClass")
                    {
                        found = h;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
                return found;
            }
            catch { return IntPtr.Zero; }
        }

        private bool TrySetCloak(IntPtr h, bool on)
        {
            try
            {
                int value = on ? 1 : 0;
                int hr = DwmSetWindowAttribute(h, DwmwaCloak, ref value, sizeof(int));
                if (hr != 0)
                {
                    if ((DateTime.UtcNow - _lastCloakErrorAt).TotalSeconds >= 2.0)
                    {
                        _lastCloakErrorAt = DateTime.UtcNow;
                        Log("boot guard: DWM cloak failed hr=0x" + hr.ToString("X8"));
                    }
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                if ((DateTime.UtcNow - _lastCloakErrorAt).TotalSeconds >= 2.0)
                {
                    _lastCloakErrorAt = DateTime.UtcNow;
                    Log("boot guard: DWM cloak error " + e.Message);
                }
                return false;
            }
        }

        private void ClearWorkerCloak()
        {
            try
            {
                if (_workerCloakedWindow != IntPtr.Zero)
                {
                    TrySetCloak(_workerCloakedWindow, false);
                    Log("boot guard: cloak off hwnd=0x" + _workerCloakedWindow.ToInt64().ToString("X"));
                }
            }
            catch { }
            _workerCloakedWindow = IntPtr.Zero;
            _workerCloakedPid = 0;
            _workerCloakedSinceUtc = DateTime.MinValue;
        }

        private void HideWorkerOffscreen(IntPtr game, int pid)
        {
            try
            {
                bool newlyHidden = !_workerHidden || _workerHiddenWindow != game || _workerHiddenPid != pid;
                if (newlyHidden)
                {
                    RECT rect;
                    if (!GetWindowRect(game, out rect)) return;
                    if (rect.Right - rect.Left <= 0 || rect.Bottom - rect.Top <= 0) return;
                    _workerHiddenRect = rect;
                    _workerHiddenWindow = game;
                    _workerHiddenPid = pid;
                    _workerHidden = true;
                    _workerHiddenSinceUtc = DateTime.UtcNow;
                    Log("boot guard: offscreen pid=" + pid + " hwnd=0x" + game.ToInt64().ToString("X"));
                }
                SetWindowPos(game, IntPtr.Zero, -32000, -32000, 0, 0,
                    SwpNoSize | SwpNoActivate | SwpNoZOrder | SwpAsyncWindowPos);
                ApplyWorkerRegion(game);
            }
            catch { }
        }

        private void RestoreWorkerOffscreen()
        {
            try
            {
                if (_workerHidden)
                {
                    ClearWorkerRegion(_workerHiddenWindow);
                    RECT rect = _workerHiddenRect;
                    SetWindowPos(_workerHiddenWindow, new IntPtr(1), rect.Left, rect.Top, 0, 0,
                        SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder | SwpAsyncWindowPos);
                    Log("boot guard: offscreen off hwnd=0x" + _workerHiddenWindow.ToInt64().ToString("X"));
                }
            }
            catch { }
            _workerHidden = false;
            _workerRegionApplied = false;
            _workerHiddenWindow = IntPtr.Zero;
            _workerHiddenPid = 0;
            _workerHiddenSinceUtc = DateTime.MinValue;
        }

        private void ApplyWorkerRegion(IntPtr game)
        {
            try
            {
                IntPtr rgn = CreateRectRgn(0, 0, 0, 0);
                if (rgn == IntPtr.Zero) return;
                if (SetWindowRgn(game, rgn, true) == 0)
                {
                    DeleteObject(rgn);
                    if (!_workerRegionApplied)
                        Log("boot guard: empty region failed hwnd=0x" + game.ToInt64().ToString("X"));
                    return;
                }
                if (!_workerRegionApplied)
                    Log("boot guard: empty region on hwnd=0x" + game.ToInt64().ToString("X"));
                _workerRegionApplied = true;
            }
            catch { }
        }

        private void ClearWorkerRegion(IntPtr game)
        {
            try
            {
                if (_workerRegionApplied)
                {
                    SetWindowRgn(game, IntPtr.Zero, true);
                    Log("boot guard: empty region off hwnd=0x" + game.ToInt64().ToString("X"));
                }
            }
            catch { }
            _workerRegionApplied = false;
        }

        private void PollAlwaysBottom()
        {
            if (!ReadKeepGameBehind()) return;
            try
            {
                IntPtr game = FindGameWindow();
                if (game != IntPtr.Zero && IsWindowVisible(game) && !IsIconic(game))
                {
                    uint gamePid;
                    GetWindowThreadProcessId(game, out gamePid);
                    bool hide = ReadHideGameDuringBoot();
                    bool ready = !hide || IsGameReadyForPid((int)gamePid);
                    if (hide && !ready)
                    {
                        if (_bootHideTimedOutPid != 0 && _bootHideTimedOutPid != (int)gamePid)
                            _bootHideTimedOutPid = 0;
                        if (_bootHideTimedOutPid == (int)gamePid)
                        {
                            RestoreGameAfterBoot(game);
                        }
                        else if (_bootHidden && _bootHiddenWindow == game && _bootHiddenPid == (int)gamePid
                            && (DateTime.UtcNow - _bootHiddenAtUtc).TotalSeconds >= BootHideMaxSeconds)
                        {
                            _bootHideTimedOutPid = (int)gamePid;
                            RestoreGameAfterBoot(game);
                            Log("boot shield: timeout, game restored pid=" + gamePid);
                        }
                        else
                        {
                            HideGameForBoot(game, (int)gamePid);
                        }
                    }
                    else
                    {
                        RestoreGameAfterBoot(game);
                    }
                }

                IntPtr foreground = GetForegroundWindow();
                bool foregroundChanged = foreground != _lastBottomForeground;
                _lastBottomForeground = foreground;
                bool gameChanged = game != IntPtr.Zero && game != _lastBottomGame;
                if (game != IntPtr.Zero) _lastBottomGame = game;

                bool foregroundIsOurs = foreground != IntPtr.Zero
                    && (foreground == game || IsDmmWindowProcess(foreground));
                if (!_bottomInitialArrangeDone || gameChanged
                    || (foregroundChanged && foregroundIsOurs))
                {
                    _bottomInitialArrangeDone = true;
                    ArrangeWindowsToBottom(game);
                }
            }
            catch { }
        }

        private void ArrangeWindowsToBottom(IntPtr game)
        {
            try
            {
                var targets = new List<IntPtr>();
                if (game != IntPtr.Zero && IsWindowVisible(game) && !IsIconic(game))
                    targets.Add(game);

                var pids = new HashSet<uint>();
                foreach (var p in Process.GetProcessesByName("DMMGamePlayer"))
                {
                    try { pids.Add((uint)p.Id); } catch { }
                }
                if (pids.Count > 0)
                {
                    EnumWindows(delegate(IntPtr h, IntPtr l)
                    {
                        if (!IsWindowVisible(h) || IsIconic(h)) return true;
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);
                        if (pids.Contains(pid)) targets.Add(h);
                        return true;
                    }, IntPtr.Zero);
                }
                if (targets.Count == 0) return;

                uint flags = SwpNoMove | SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder;
                foreach (var h in targets)
                {
                    if (IsTopmost(h))
                        SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, flags);
                }
                IntPtr bottom = new IntPtr(1);
                IntPtr info = BeginDeferWindowPos(targets.Count);
                if (info == IntPtr.Zero) return;
                foreach (var h in targets)
                {
                    info = DeferWindowPos(info, h, bottom, 0, 0, 0, 0, flags);
                    if (info == IntPtr.Zero) return;
                }
                EndDeferWindowPos(info);
                Log("z-order bottom count=" + targets.Count);
            }
            catch { }
        }

        private bool IsDmmWindowProcess(IntPtr h)
        {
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

        private bool ReadHideGameDuringBoot()
        {
            // The boot guard worker owns the initial hide/restore cycle. Keep the
            // UI-thread path disabled so it cannot move or restore the game window
            // concurrently with the worker.
            return false;
        }

        private string GameReadyMarkerPath()
        {
            try
            {
                string dir = !string.IsNullOrEmpty(_statsPath)
                    ? Path.GetDirectoryName(_statsPath)
                    : AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "nina_game_ready.txt");
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nina_game_ready.txt");
            }
        }

        private bool IsGameReadyForPid(int pid)
        {
            try
            {
                string path = GameReadyMarkerPath();
                if (!File.Exists(path)) return false;
                int readyPid;
                return int.TryParse(File.ReadAllText(path).Trim(), out readyPid) && readyPid == pid;
            }
            catch { return false; }
        }

        private void HideGameForBoot(IntPtr game, int pid)
        {
            bool newlyHidden = !_bootHidden || _bootHiddenWindow != game || _bootHiddenPid != pid;
            if (newlyHidden)
            {
                RECT rect;
                if (!GetWindowRect(game, out rect)) return;
                _bootHiddenRect = rect;
                _bootHiddenWindow = game;
                _bootHiddenPid = pid;
                _bootHidden = true;
                _bootHiddenAtUtc = DateTime.UtcNow;
            }
            SetWindowPos(game, IntPtr.Zero, -32000, -32000, 0, 0,
                SwpNoSize | SwpNoActivate | SwpNoZOrder);
            if (newlyHidden) Log("boot shield: game moved offscreen pid=" + pid);
        }

        private void RestoreGameAfterBoot(IntPtr game)
        {
            if (!_bootHidden) return;
            RECT rect = _bootHiddenRect;
            SetWindowPos(game, new IntPtr(1), rect.Left, rect.Top, 0, 0,
                SwpNoSize | SwpNoActivate | SwpNoOwnerZOrder);
            _bootHidden = false;
            _bootHiddenWindow = IntPtr.Zero;
            _bootHiddenPid = 0;
            _bootHiddenAtUtc = DateTime.MinValue;
            Log("boot shield: game restored");
        }

        private static double ClampScale(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 1.0;
            if (value < 0.25) return 0.25;
            if (value > 2.5) return 2.5;
            return value;
        }

        private void PollPetVisibility()
        {
            bool show = ReadShowPet();
            if (show == _showPet) return;
            _showPet = show;
            ApplyPetVisibility("config");
        }

        private void PollPetScale()
        {
            double scale = ReadScale();
            if (Math.Abs(scale - _ninaScale) < 0.0001) return;
            ApplyPetScale(scale, "config");
        }

        private void ApplyPetScale(double scale, string reason)
        {
            scale = ClampScale(scale);
            double bottom = Top + Height;
            _ninaScale = scale;
            Width = BaseSize * scale;
            Height = BaseSize * scale;
            _image.Width = BaseSize * scale;
            _image.Height = BaseSize * scale;
            UpdateBubbleScale();
            Rect wa = SystemParameters.WorkArea;
            Top = Math.Max(wa.Top, bottom - Height);
            Log("pet scale=" + scale.ToString("0.##") + " reason=" + reason);
        }

        private void ApplyPetVisibility(string reason)
        {
            if (_showPet)
            {
                Opacity = 1.0;
                _gameWasForeground = false;
                _lastGameWindow = IntPtr.Zero;
                if (!IsVisible) Show();
            }
            else
            {
                if (IsVisible) Hide();
                Opacity = 0.0;
            }
            UpdateBubbleVisibility();
            Log("pet visible=" + _showPet + " reason=" + reason);
        }

        private void PollGameZOrder()
        {
            try
            {
                if (Topmost || !IsVisible) return;
                IntPtr game = FindGameWindow();
                if (game == IntPtr.Zero)
                {
                    _gameWasForeground = false;
                    _lastGameWindow = IntPtr.Zero;
                    return;
                }
                IntPtr foreground = GetForegroundWindow();
                bool gameForeground = foreground == game;
                if (!gameForeground)
                {
                    _gameWasForeground = false;
                    _lastGameWindow = game;
                    return;
                }
                IntPtr pet = new WindowInteropHelper(this).Handle;
                if (!_gameWasForeground || game != _lastGameWindow || !IsWindowAbove(pet, game))
                {
                    // The WPF pet has an owner window, so HWND_TOP alone does not
                    // raise it above a foreground game. Momentarily using topmost,
                    // then immediately clearing it, raises it into the normal layer
                    // above the game without leaving it permanently topmost.
                    uint flags = SwpNoMove | SwpNoSize | SwpNoActivate;
                    SetWindowPos(pet, new IntPtr(-1), 0, 0, 0, 0, flags);
                    SetWindowPos(pet, new IntPtr(-2), 0, 0, 0, 0, flags);
                    Log("z-order follow game");
                    _gameWasForeground = true;
                    _lastGameWindow = game;
                }
            }
            catch (Exception e) { Log("z-order follow failed: " + e.Message); }
        }

        private static IntPtr FindGameWindow()
        {
            var pids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName("ドットアビスX"))
            {
                try { pids.Add((uint)p.Id); }
                catch { }
                finally { p.Dispose(); }
            }
            if (pids.Count == 0) return IntPtr.Zero;
            IntPtr found = IntPtr.Zero;
            IntPtr fallback = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                var sb = new StringBuilder(128);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() == "UnityWndClass")
                {
                    found = h;
                    return false;
                }
                if (fallback == IntPtr.Zero) fallback = h;
                return true;
            }, IntPtr.Zero);
            return found != IntPtr.Zero ? found : fallback;
        }

        private static bool IsWindowAbove(IntPtr upper, IntPtr lower)
        {
            IntPtr h = lower;
            for (int i = 0; i < 512 && h != IntPtr.Zero; i++)
            {
                h = GetWindow(h, GwHwndPrev);
                if (h == upper) return true;
            }
            return false;
        }

        private void OnLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private static BitmapImage LoadBitmap(string path)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        private static void Log(string message)
        {
            try
            {
                lock (LogLock)
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nina_pet.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
                }
            }
            catch { }
        }

        private static readonly object LogLock = new object();
    }
}
