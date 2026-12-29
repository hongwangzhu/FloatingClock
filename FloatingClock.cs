using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FloatingClockApp
{
    public class ClockWindow : Window
    {
        private enum NapAlarmState
        {
            Idle,
            Armed,
            Ringing,
            AutoStopped
        }

        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "FloatingClock";
        private const int AutoStopSeconds = 120;
        private const int SnoozeMinutes = 5;
        private static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);

        private static readonly string[] ChineseWeekdays = new string[]
        {
            "周日", "周一", "周二", "周三", "周四", "周五", "周六"
        };

        private readonly string _configPath;
        private readonly string _deadlinesPath;
        private readonly string _holidaysPath;
        private readonly Border _cardBorder;
        private readonly TextBlock _usTimeText;
        private readonly TextBlock _usDateText;
        private readonly TextBlock _chinaTimeText;
        private readonly TextBlock _chinaDateText;
        private readonly Border _alarmFooterBorder;
        private readonly TextBlock _alarmCountdownText;
        private readonly TextBlock _alarmDeviceStatusText;
        private readonly Border _deadlineFooterBorder;
        private readonly TextBlock _deadlineLabelText;
        private readonly TextBlock _deadlineCountdownText;
        private readonly DispatcherTimer _timer;
        private readonly HeadphoneAudioEngine _audioEngine = new HeadphoneAudioEngine();

        private readonly Brush _normalBorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF));
        private readonly Brush _hoverBorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF));
        private readonly Brush _ringBorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        private readonly Brush _onlineBrush = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        private readonly Brush _offlineBrush = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
        private readonly Brush _alarmAmberBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        private readonly Brush _usTimeBrush = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD));
        private readonly Brush _chinaTimeBrush = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));

        private MenuItem _topmostItem;
        private MenuItem _autostartItem;
        private MenuItem _cancelAlarmItem;
        private MenuItem _stopAlarmItem;
        private MenuItem _snoozeAlarmItem;
        private Separator _alarmActionSeparator;
        private MenuItem _deadlineMenu;
        private MenuItem _showDeadlineBarItem;
        private readonly Dictionary<double, MenuItem> _opacityItems = new Dictionary<double, MenuItem>();
        private readonly Dictionary<string, MenuItem> _fontSizeItems = new Dictionary<string, MenuItem>();

        private string _fontSizeMode = "Medium";
        private double _windowOpacity = 0.85;
        private bool _hasSavedPosition = false;
        private double _savedLeft = 0;
        private double _savedTop = 0;
        private bool _showDeadlineBar = true;

        private readonly NapAlarmSettings _alarmSettings = new NapAlarmSettings();
        private NapAlarmState _alarmState = NapAlarmState.Idle;
        private DateTimeOffset _alarmTargetUtc;
        private bool _alarmIsTargetTimeMode = false;
        private string _alarmTargetLabel = string.Empty;
        private DateTimeOffset _ringStartedUtc;
        private int _deviceCheckTickCounter = 0;
        private bool _lastKnownDeviceOnline = false;
        private AlarmRingWindow _ringWindow;

        private List<DeadlineProject> _deadlines = new List<DeadlineProject>();
        private DeadlineManagerWindow _deadlineManagerWindow;
        private CalendarWindow _calendarWindow;
        private string _lastDisplayedDeadlineId = null;

        public ClockWindow()
        {
            _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini");
            _deadlinesPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "deadlines.ini");
            _holidaysPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "holidays.ini");
            LoadConfig();
            HolidayScheduleStore.LoadCustomOverrides(_holidaysPath);
            _deadlines = DeadlineStore.Load(_deadlinesPath);

            Title = "美中桌面悬浮时钟";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;

            _cardBorder = new Border();
            _cardBorder.CornerRadius = new CornerRadius(12);
            _cardBorder.Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x19, 0x22));
            _cardBorder.BorderBrush = _normalBorderBrush;
            _cardBorder.BorderThickness = new Thickness(1);
            _cardBorder.Cursor = Cursors.SizeAll;
            _cardBorder.UseLayoutRounding = true;
            TextElement.SetFontFamily(_cardBorder, new FontFamily("Microsoft YaHei UI, Segoe UI"));
            TextElement.SetForeground(_cardBorder, new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xCC)));

            Grid clockGrid = new Grid();
            clockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            clockGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            clockGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            clockGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            clockGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            clockGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _usTimeText = AddClockCell(clockGrid, 0, 0, string.Empty, _usTimeBrush);
            _usDateText = AddClockCell(clockGrid, 0, 1, string.Empty, null);
            _usTimeText.ToolTip = "美国时间（系统本地）";
            _usDateText.ToolTip = "美国时间（系统本地）";

            _chinaTimeText = AddClockCell(clockGrid, 1, 0, string.Empty, _chinaTimeBrush);
            _chinaDateText = AddClockCell(clockGrid, 1, 1, string.Empty, null);
            _chinaTimeText.ToolTip = "中国时间 (UTC+8)";
            _chinaDateText.ToolTip = "中国时间 (UTC+8)";

            // Compact 3rd row: shown ONLY when a nap alarm is armed/ringing
            _alarmFooterBorder = new Border();
            _alarmFooterBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
            _alarmFooterBorder.BorderThickness = new Thickness(0, 1, 0, 0);
            _alarmFooterBorder.Margin = new Thickness(0, 4, 0, 0);
            _alarmFooterBorder.Padding = new Thickness(0, 4, 0, 1);
            _alarmFooterBorder.Visibility = Visibility.Collapsed;

            DockPanel alarmRow = new DockPanel();
            alarmRow.LastChildFill = true;

            _alarmDeviceStatusText = new TextBlock();
            _alarmDeviceStatusText.VerticalAlignment = VerticalAlignment.Center;
            _alarmDeviceStatusText.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(_alarmDeviceStatusText, Dock.Right);
            alarmRow.Children.Add(_alarmDeviceStatusText);

            _alarmCountdownText = new TextBlock();
            _alarmCountdownText.VerticalAlignment = VerticalAlignment.Center;
            _alarmCountdownText.FontFamily = new FontFamily("Consolas, Segoe UI");
            _alarmCountdownText.FontWeight = FontWeights.Bold;
            _alarmCountdownText.Foreground = _alarmAmberBrush;
            alarmRow.Children.Add(_alarmCountdownText);

            _alarmFooterBorder.Child = alarmRow;
            Grid.SetRow(_alarmFooterBorder, 2);
            Grid.SetColumn(_alarmFooterBorder, 0);
            Grid.SetColumnSpan(_alarmFooterBorder, 2);
            clockGrid.Children.Add(_alarmFooterBorder);

            // Compact 4th row: shown ONLY when there is at least one active deadline task
            _deadlineFooterBorder = new Border();
            _deadlineFooterBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF));
            _deadlineFooterBorder.BorderThickness = new Thickness(0, 1, 0, 0);
            _deadlineFooterBorder.Margin = new Thickness(0, 4, 0, 0);
            _deadlineFooterBorder.Padding = new Thickness(0, 4, 0, 1);
            _deadlineFooterBorder.Visibility = Visibility.Collapsed;
            _deadlineFooterBorder.MouseLeftButtonDown += OnDeadlineFooterMouseLeftButtonDown;

            DockPanel deadlineRow = new DockPanel();
            deadlineRow.LastChildFill = true;

            _deadlineCountdownText = new TextBlock();
            _deadlineCountdownText.VerticalAlignment = VerticalAlignment.Center;
            _deadlineCountdownText.FontFamily = new FontFamily("Consolas, Segoe UI");
            _deadlineCountdownText.FontWeight = FontWeights.Bold;
            _deadlineCountdownText.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(_deadlineCountdownText, Dock.Right);
            deadlineRow.Children.Add(_deadlineCountdownText);

            _deadlineLabelText = new TextBlock();
            _deadlineLabelText.VerticalAlignment = VerticalAlignment.Center;
            _deadlineLabelText.Foreground = new SolidColorBrush(Color.FromRgb(0xD5, 0xDC, 0xE6));
            _deadlineLabelText.TextTrimming = TextTrimming.CharacterEllipsis;
            deadlineRow.Children.Add(_deadlineLabelText);

            _deadlineFooterBorder.Child = deadlineRow;
            Grid.SetRow(_deadlineFooterBorder, 3);
            Grid.SetColumn(_deadlineFooterBorder, 0);
            Grid.SetColumnSpan(_deadlineFooterBorder, 2);
            clockGrid.Children.Add(_deadlineFooterBorder);

            _cardBorder.Child = clockGrid;
            Content = _cardBorder;

            ApplyFontSizeMode(_fontSizeMode);
            Opacity = _windowOpacity;

            ContextMenu = BuildContextMenu();

            MouseEnter += OnWindowMouseEnter;
            MouseLeave += OnWindowMouseLeave;
            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;

            UpdateTimeDisplay();
            UpdateDeadlineUi();

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        private static TextBlock AddClockCell(Grid grid, int row, int column, string text, Brush foreground)
        {
            TextBlock cell = new TextBlock();
            cell.Text = text;
            cell.VerticalAlignment = VerticalAlignment.Center;
            if (column == 0)
            {
                cell.Margin = new Thickness(0, 0, 7, 0);
                cell.FontFamily = new FontFamily("Consolas, Segoe UI");
                cell.FontWeight = FontWeights.Bold;
                cell.Foreground = foreground ?? new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA));
            }
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
            return cell;
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem calendarItem = new MenuItem();
            calendarItem.Header = "日历与节假日…";
            calendarItem.Click += delegate { OpenCalendarWindow(); };
            menu.Items.Add(calendarItem);

            menu.Items.Add(new Separator());

            MenuItem napMenu = new MenuItem();
            napMenu.Header = "休息耳机闹钟";

            int[] presetMinutes = new int[] { 15, 20, 30, 45, 60 };
            for (int i = 0; i < presetMinutes.Length; i++)
            {
                int mins = presetMinutes[i];
                MenuItem presetItem = new MenuItem();
                presetItem.Header = string.Format(CultureInfo.InvariantCulture, "休息 {0} 分钟", mins);
                presetItem.Tag = mins;
                presetItem.Click += OnQuickNapPresetClick;
                napMenu.Items.Add(presetItem);
            }

            napMenu.Items.Add(new Separator());

            MenuItem customAlarmItem = new MenuItem();
            customAlarmItem.Header = "自定义 / 北京时间定点…";
            customAlarmItem.Click += delegate { OpenNapAlarmSettings(30, false); };
            napMenu.Items.Add(customAlarmItem);

            MenuItem audioSettingsItem = new MenuItem();
            audioSettingsItem.Header = "耳机与铃声设置…";
            audioSettingsItem.Click += delegate { OpenNapAlarmSettings(30, true); };
            napMenu.Items.Add(audioSettingsItem);

            _alarmActionSeparator = new Separator();
            _alarmActionSeparator.Visibility = Visibility.Collapsed;
            napMenu.Items.Add(_alarmActionSeparator);

            _stopAlarmItem = new MenuItem();
            _stopAlarmItem.Header = "停止响铃";
            _stopAlarmItem.Visibility = Visibility.Collapsed;
            _stopAlarmItem.Click += delegate { StopAlarmAndReset(); };
            napMenu.Items.Add(_stopAlarmItem);

            _snoozeAlarmItem = new MenuItem();
            _snoozeAlarmItem.Header = "再休息 5 分钟";
            _snoozeAlarmItem.Visibility = Visibility.Collapsed;
            _snoozeAlarmItem.Click += delegate { SnoozeAlarm(); };
            napMenu.Items.Add(_snoozeAlarmItem);

            _cancelAlarmItem = new MenuItem();
            _cancelAlarmItem.Header = "取消当前闹钟";
            _cancelAlarmItem.Visibility = Visibility.Collapsed;
            _cancelAlarmItem.Click += delegate { StopAlarmAndReset(); };
            napMenu.Items.Add(_cancelAlarmItem);

            menu.Items.Add(napMenu);

            _deadlineMenu = new MenuItem();
            _deadlineMenu.Header = "日期倒计时";
            _deadlineMenu.SubmenuOpened += delegate { RebuildDeadlineSubmenu(); };
            RebuildDeadlineSubmenu();
            menu.Items.Add(_deadlineMenu);

            menu.Items.Add(new Separator());

            _topmostItem = new MenuItem();
            _topmostItem.Header = "始终置顶";
            _topmostItem.IsCheckable = true;
            _topmostItem.IsChecked = Topmost;
            _topmostItem.Click += OnToggleTopmost;
            menu.Items.Add(_topmostItem);

            MenuItem opacityMenu = new MenuItem();
            opacityMenu.Header = "透明度";
            double[] opacityValues = new double[] { 1.0, 0.90, 0.85, 0.70, 0.50 };
            string[] opacityLabels = new string[] { "100%", "90%", "85%", "70%", "50%" };
            for (int i = 0; i < opacityValues.Length; i++)
            {
                double val = opacityValues[i];
                MenuItem item = new MenuItem();
                item.Header = opacityLabels[i];
                item.Tag = val;
                item.IsCheckable = true;
                item.IsChecked = Math.Abs(_windowOpacity - val) < 0.01;
                item.Click += OnSelectOpacity;
                _opacityItems[val] = item;
                opacityMenu.Items.Add(item);
            }
            menu.Items.Add(opacityMenu);

            MenuItem fontMenu = new MenuItem();
            fontMenu.Header = "字号大小";
            string[] fontKeys = new string[] { "Small", "Medium", "Large" };
            string[] fontLabels = new string[] { "小", "中", "大" };
            for (int i = 0; i < fontKeys.Length; i++)
            {
                string key = fontKeys[i];
                MenuItem item = new MenuItem();
                item.Header = fontLabels[i];
                item.Tag = key;
                item.IsCheckable = true;
                item.IsChecked = string.Equals(_fontSizeMode, key, StringComparison.OrdinalIgnoreCase);
                item.Click += OnSelectFontSize;
                _fontSizeItems[key] = item;
                fontMenu.Items.Add(item);
            }
            menu.Items.Add(fontMenu);

            MenuItem copyItem = new MenuItem();
            copyItem.Header = "复制当前时间";
            copyItem.Click += OnCopyCurrentTime;
            menu.Items.Add(copyItem);

            menu.Items.Add(new Separator());

            _autostartItem = new MenuItem();
            _autostartItem.Header = "开机自动启动";
            _autostartItem.IsCheckable = true;
            _autostartItem.IsChecked = IsAutoStartEnabled();
            _autostartItem.Click += OnToggleAutoStart;
            menu.Items.Add(_autostartItem);

            MenuItem resetPosItem = new MenuItem();
            resetPosItem.Header = "重置位置";
            resetPosItem.Click += OnResetPosition;
            menu.Items.Add(resetPosItem);

            menu.Items.Add(new Separator());

            MenuItem exitItem = new MenuItem();
            exitItem.Header = "退出";
            exitItem.Click += OnExitClick;
            menu.Items.Add(exitItem);

            return menu;
        }

        private void OnQuickNapPresetClick(object sender, RoutedEventArgs e)
        {
            MenuItem item = sender as MenuItem;
            if (item == null || !(item.Tag is int)) return;
            int minutes = (int)item.Tag;
            StartQuickCountdown(minutes);
        }

        private void StartQuickCountdown(int minutes)
        {
            // First-time setup: require user to confirm pinned headphone device
            if (string.IsNullOrEmpty(_alarmSettings.DeviceId))
            {
                OpenNapAlarmSettings(minutes, false);
                return;
            }

            string liveName;
            if (!HeadphoneAudioEngine.IsDeviceOnline(_alarmSettings.DeviceId, out liveName))
            {
                OfflineDevicePromptWindow prompt = new OfflineDevicePromptWindow(_alarmSettings.DeviceName, true);
                prompt.ShowDialog();
                if (prompt.Choice == OfflinePromptChoice.OpenSettings)
                {
                    OpenNapAlarmSettings(minutes, false);
                    return;
                }
                if (prompt.Choice != OfflinePromptChoice.ContinueAnyway)
                {
                    return;
                }
            }
            else if (!string.IsNullOrEmpty(liveName) && liveName != _alarmSettings.DeviceName)
            {
                _alarmSettings.DeviceName = liveName;
                SaveConfig();
            }

            ArmAlarm(DateTimeOffset.UtcNow.AddMinutes(minutes), false, string.Empty);
        }

        private void OpenNapAlarmSettings(int initialMinutes, bool settingsOnlyFocus)
        {
            NapAlarmSettingsWindow dlg = new NapAlarmSettingsWindow(_alarmSettings, initialMinutes, settingsOnlyFocus);
            bool? accepted = dlg.ShowDialog();
            if (accepted != true || dlg.ResultRequest == null)
            {
                return;
            }

            NapAlarmScheduleRequest req = dlg.ResultRequest;
            if (req.Settings != null)
            {
                _alarmSettings.DeviceId = req.Settings.DeviceId ?? string.Empty;
                _alarmSettings.DeviceName = req.Settings.DeviceName ?? string.Empty;
                _alarmSettings.UseCustomAudio = req.Settings.UseCustomAudio;
                _alarmSettings.CustomAudioPath = req.Settings.CustomAudioPath ?? string.Empty;
                _alarmSettings.Volume = req.Settings.Volume;
                SaveConfig();
            }

            if (req.StartAlarm)
            {
                string label = req.IsTargetTimeMode
                    ? string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", req.TargetBeijingHour, req.TargetBeijingMinute)
                    : string.Empty;
                ArmAlarm(req.TargetUtc, req.IsTargetTimeMode, label);
            }
            else if (_alarmState == NapAlarmState.Armed)
            {
                RefreshAlarmDeviceOnlineStatus();
                UpdateAlarmUi();
            }
        }

        internal void ArmAlarm(DateTimeOffset targetUtc, bool isTargetTimeMode, string targetLabel)
        {
            _audioEngine.Stop();
            CloseRingWindow();

            _alarmTargetUtc = targetUtc;
            _alarmIsTargetTimeMode = isTargetTimeMode;
            _alarmTargetLabel = targetLabel ?? string.Empty;
            _alarmState = NapAlarmState.Armed;
            _deviceCheckTickCounter = 0;

            RefreshAlarmDeviceOnlineStatus();
            UpdateAlarmUi();
            ScheduleClampAfterLayout();
        }

        private void TriggerAlarmRing()
        {
            _alarmState = NapAlarmState.Ringing;
            _ringStartedUtc = DateTimeOffset.UtcNow;

            DateTimeOffset chinaNow = DateTimeOffset.UtcNow.ToOffset(ChinaOffset);
            string timeLabel = chinaNow.ToString("HH:mm", CultureInfo.InvariantCulture);

            string err;
            bool playing = _audioEngine.StartPlaybackOnPinnedDevice(
                _alarmSettings.DeviceId,
                _alarmSettings.UseCustomAudio,
                _alarmSettings.CustomAudioPath,
                _alarmSettings.Volume,
                12.0,
                true,
                OnAudioDisconnectedDuringRing,
                out err);

            string deviceDisplay = string.IsNullOrEmpty(_alarmSettings.DeviceName) ? "已绑定耳机" : _alarmSettings.DeviceName;
            string statusMessage;
            bool mutedForSafety;

            if (playing)
            {
                mutedForSafety = false;
                statusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "正在通过「{0}」柔和渐强响铃…",
                    deviceDisplay);
                if (!string.IsNullOrEmpty(err))
                {
                    statusMessage += "\n(" + err + ")";
                }
            }
            else
            {
                mutedForSafety = true;
                statusMessage = "🔇 " + (err ?? "绑定耳机未连接，已自动静音防外放。");
            }

            ShowRingWindow(timeLabel, statusMessage, mutedForSafety);
            UpdateAlarmUi();
            ScheduleClampAfterLayout();
        }

        private void OnAudioDisconnectedDuringRing(string reason)
        {
            Dispatcher.BeginInvoke(new Action(delegate()
            {
                _lastKnownDeviceOnline = false;
                if (_ringWindow != null)
                {
                    _ringWindow.UpdateMutedWarning(reason);
                }
                UpdateAlarmUi();
            }));
        }

        private void ShowRingWindow(string timeLabel, string statusMessage, bool isMutedForSafety)
        {
            CloseRingWindow();

            AlarmRingWindow win = new AlarmRingWindow(timeLabel, statusMessage, isMutedForSafety);
            win.StopRequested += StopAlarmAndReset;
            win.SnoozeRequested += SnoozeAlarm;
            win.Closed += delegate
            {
                if (_ringWindow == win)
                {
                    _ringWindow = null;
                    if (_alarmState == NapAlarmState.Ringing || _alarmState == NapAlarmState.AutoStopped)
                    {
                        StopAlarmAndReset();
                    }
                }
            };
            _ringWindow = win;
            win.Show();
            win.Activate();
        }

        private void CloseRingWindow()
        {
            AlarmRingWindow win = _ringWindow;
            _ringWindow = null;
            if (win != null)
            {
                try
                {
                    win.Close();
                }
                catch
                {
                    // Ignore close errors
                }
            }
        }

        private void SnoozeAlarm()
        {
            ArmAlarm(DateTimeOffset.UtcNow.AddMinutes(SnoozeMinutes), false, string.Empty);
        }

        internal void StopAlarmAndReset()
        {
            _audioEngine.Stop();
            _alarmState = NapAlarmState.Idle;
            _alarmTargetLabel = string.Empty;
            CloseRingWindow();
            UpdateAlarmUi();
            ScheduleClampAfterLayout();
        }

        private void RefreshAlarmDeviceOnlineStatus()
        {
            string liveName;
            _lastKnownDeviceOnline = HeadphoneAudioEngine.IsDeviceOnline(_alarmSettings.DeviceId, out liveName);
            if (_lastKnownDeviceOnline && !string.IsNullOrEmpty(liveName) && liveName != _alarmSettings.DeviceName)
            {
                _alarmSettings.DeviceName = liveName;
            }
        }

        private void UpdateAlarmUi()
        {
            bool hasActive = _alarmState != NapAlarmState.Idle;
            _alarmFooterBorder.Visibility = hasActive ? Visibility.Visible : Visibility.Collapsed;

            if (_alarmActionSeparator != null)
            {
                _alarmActionSeparator.Visibility = hasActive ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_cancelAlarmItem != null)
            {
                _cancelAlarmItem.Visibility = _alarmState == NapAlarmState.Armed ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_stopAlarmItem != null)
            {
                _stopAlarmItem.Visibility = (_alarmState == NapAlarmState.Ringing || _alarmState == NapAlarmState.AutoStopped)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            if (_snoozeAlarmItem != null)
            {
                _snoozeAlarmItem.Visibility = (_alarmState == NapAlarmState.Ringing || _alarmState == NapAlarmState.AutoStopped)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }

            if (_alarmState == NapAlarmState.Idle)
            {
                _cardBorder.BorderBrush = IsMouseOver ? _hoverBorderBrush : _normalBorderBrush;
                return;
            }

            if (_alarmState == NapAlarmState.Armed)
            {
                _cardBorder.BorderBrush = IsMouseOver ? _hoverBorderBrush : _normalBorderBrush;
                TimeSpan remaining = _alarmTargetUtc - DateTimeOffset.UtcNow;
                string remainStr = NapAlarmTimeHelper.FormatRemainingCompact(remaining);
                if (_alarmIsTargetTimeMode && !string.IsNullOrEmpty(_alarmTargetLabel))
                {
                    _alarmCountdownText.Text = string.Format(CultureInfo.InvariantCulture, "⏰ {0} ({1})", _alarmTargetLabel, remainStr);
                }
                else
                {
                    _alarmCountdownText.Text = "⏰ " + remainStr;
                }
                _alarmCountdownText.Foreground = _alarmAmberBrush;
            }
            else if (_alarmState == NapAlarmState.Ringing)
            {
                _cardBorder.BorderBrush = _ringBorderBrush;
                _alarmCountdownText.Text = _audioEngine.IsPlaying ? "⏰ 响铃中" : "🔇 已静音提醒";
                _alarmCountdownText.Foreground = _audioEngine.IsPlaying ? _alarmAmberBrush : _offlineBrush;
            }
            else if (_alarmState == NapAlarmState.AutoStopped)
            {
                _cardBorder.BorderBrush = _normalBorderBrush;
                _alarmCountdownText.Text = "⏰ 已自动停止";
                _alarmCountdownText.Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xCC));
            }

            if (_lastKnownDeviceOnline)
            {
                _alarmDeviceStatusText.Text = "● 耳机在线";
                _alarmDeviceStatusText.Foreground = _onlineBrush;
            }
            else
            {
                _alarmDeviceStatusText.Text = "● 耳机离线";
                _alarmDeviceStatusText.Foreground = _offlineBrush;
            }

            string devName = string.IsNullOrEmpty(_alarmSettings.DeviceName) ? "未绑定" : _alarmSettings.DeviceName;
            _alarmFooterBorder.ToolTip = "绑定耳机：" + devName + "（断开时绝不外放）";
        }

        private void RebuildDeadlineSubmenu()
        {
            if (_deadlineMenu == null) return;
            _deadlineMenu.Items.Clear();

            MenuItem manageItem = new MenuItem();
            manageItem.Header = "查看时间轴与管理…";
            manageItem.Click += delegate { OpenDeadlineManager(_lastDisplayedDeadlineId); };
            _deadlineMenu.Items.Add(manageItem);

            MenuItem newItem = new MenuItem();
            newItem.Header = "新建倒计时…";
            newItem.Click += delegate { OpenQuickNewDeadlineEditor(); };
            _deadlineMenu.Items.Add(newItem);

            _deadlineMenu.Items.Add(new Separator());

            _showDeadlineBarItem = new MenuItem();
            _showDeadlineBarItem.Header = "显示倒计时栏";
            _showDeadlineBarItem.IsCheckable = true;
            _showDeadlineBarItem.IsChecked = _showDeadlineBar;
            _showDeadlineBarItem.Click += delegate
            {
                SetShowDeadlineBar(_showDeadlineBarItem.IsChecked, true);
            };
            _deadlineMenu.Items.Add(_showDeadlineBarItem);

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            List<DeadlineProject> activeProjects = new List<DeadlineProject>();
            bool anyActivePinned = false;

            for (int i = 0; i < _deadlines.Count; i++)
            {
                DeadlineProject p = _deadlines[i];
                if (p != null && p.IsEnabled && p.HasUpcomingMilestone(nowUtc))
                {
                    activeProjects.Add(p);
                    if (p.IsPinned) anyActivePinned = true;
                }
            }

            if (activeProjects.Count > 0)
            {
                activeProjects.Sort(delegate(DeadlineProject a, DeadlineProject b)
                {
                    DeadlineMilestone ma = a.GetNextMilestone(nowUtc);
                    DeadlineMilestone mb = b.GetNextMilestone(nowUtc);
                    if (ma == null && mb == null) return 0;
                    if (ma == null) return 1;
                    if (mb == null) return -1;
                    return ma.TargetUtc.CompareTo(mb.TargetUtc);
                });

                _deadlineMenu.Items.Add(new Separator());

                MenuItem autoItem = new MenuItem();
                autoItem.Header = "自动显示最近截止";
                autoItem.IsCheckable = true;
                autoItem.IsChecked = !anyActivePinned;
                autoItem.Click += delegate
                {
                    for (int i = 0; i < _deadlines.Count; i++)
                    {
                        if (_deadlines[i] != null) _deadlines[i].IsPinned = false;
                    }
                    DeadlineStore.Save(_deadlinesPath, _deadlines);
                    UpdateDeadlineUi();
                };
                _deadlineMenu.Items.Add(autoItem);

                for (int i = 0; i < activeProjects.Count; i++)
                {
                    DeadlineProject proj = activeProjects[i];
                    DeadlineMilestone next = proj.GetNextMilestone(nowUtc);
                    string compact = next != null ? DeadlineHelper.FormatCompactBar(next.TargetUtc - nowUtc) : string.Empty;
                    string captureId = proj.Id;

                    MenuItem pinItem = new MenuItem();
                    pinItem.Header = string.Format(CultureInfo.InvariantCulture, "{0} ({1})", proj.Title, compact);
                    pinItem.IsCheckable = true;
                    pinItem.IsChecked = proj.IsPinned;
                    pinItem.Click += delegate
                    {
                        for (int k = 0; k < _deadlines.Count; k++)
                        {
                            if (_deadlines[k] != null)
                            {
                                _deadlines[k].IsPinned = string.Equals(_deadlines[k].Id, captureId, StringComparison.OrdinalIgnoreCase);
                            }
                        }
                        if (!_showDeadlineBar)
                        {
                            _showDeadlineBar = true;
                            SaveConfig();
                        }
                        DeadlineStore.Save(_deadlinesPath, _deadlines);
                        UpdateDeadlineUi();
                    };
                    _deadlineMenu.Items.Add(pinItem);
                }
            }
        }

        private void OnDeadlineFooterMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                OpenDeadlineManager(_lastDisplayedDeadlineId);
                e.Handled = true;
            }
        }

        private void OpenDeadlineManager(string focusProjectId)
        {
            if (_deadlineManagerWindow != null)
            {
                try
                {
                    _deadlineManagerWindow.Activate();
                    return;
                }
                catch
                {
                    _deadlineManagerWindow = null;
                }
            }

            DeadlineManagerWindow win = new DeadlineManagerWindow(
                _deadlines,
                focusProjectId,
                delegate(List<DeadlineProject> updated)
                {
                    SetDeadlines(updated, true);
                });
            win.Closed += delegate
            {
                if (_deadlineManagerWindow == win)
                {
                    _deadlineManagerWindow = null;
                }
            };
            _deadlineManagerWindow = win;
            win.Show();
            win.Activate();
        }

        private void CloseDeadlineManagerWindow()
        {
            DeadlineManagerWindow win = _deadlineManagerWindow;
            _deadlineManagerWindow = null;
            if (win != null)
            {
                try
                {
                    win.Close();
                }
                catch
                {
                    // Ignore close errors
                }
            }
        }

        private void OpenCalendarWindow()
        {
            HolidayScheduleStore.LoadCustomOverrides(_holidaysPath);

            if (_calendarWindow != null)
            {
                try
                {
                    _calendarWindow.UpdateDeadlines(_deadlines);
                    _calendarWindow.Activate();
                    return;
                }
                catch
                {
                    _calendarWindow = null;
                }
            }

            CalendarWindow win = new CalendarWindow(_deadlines);
            win.Closed += delegate
            {
                if (_calendarWindow == win)
                {
                    _calendarWindow = null;
                }
            };
            _calendarWindow = win;
            win.Show();
            win.Activate();
        }

        private void CloseCalendarWindow()
        {
            CalendarWindow win = _calendarWindow;
            _calendarWindow = null;
            if (win != null)
            {
                try
                {
                    win.Close();
                }
                catch
                {
                    // Ignore close errors
                }
            }
        }

        private void OpenQuickNewDeadlineEditor()
        {
            DeadlineEditorWindow editor = new DeadlineEditorWindow(null);
            bool? accepted = editor.ShowDialog();
            if (accepted != true || editor.ResultProject == null) return;

            DeadlineProject created = editor.ResultProject;
            List<DeadlineProject> updated = new List<DeadlineProject>(_deadlines);
            if (created.IsPinned)
            {
                for (int i = 0; i < updated.Count; i++)
                {
                    if (updated[i] != null) updated[i].IsPinned = false;
                }
            }
            updated.Add(created);
            if (!_showDeadlineBar)
            {
                _showDeadlineBar = true;
                SaveConfig();
            }
            SetDeadlines(updated, true);
        }

        internal void SetDeadlines(List<DeadlineProject> projects, bool persist)
        {
            _deadlines = new List<DeadlineProject>();
            if (projects != null)
            {
                for (int i = 0; i < projects.Count; i++)
                {
                    if (projects[i] != null)
                    {
                        _deadlines.Add(projects[i].Clone());
                    }
                }
            }

            if (persist)
            {
                DeadlineStore.Save(_deadlinesPath, _deadlines);
            }

            UpdateDeadlineUi();

            if (_calendarWindow != null)
            {
                try
                {
                    _calendarWindow.UpdateDeadlines(_deadlines);
                }
                catch
                {
                    _calendarWindow = null;
                }
            }
        }

        internal void SetShowDeadlineBar(bool show, bool persist)
        {
            _showDeadlineBar = show;
            if (_showDeadlineBarItem != null)
            {
                _showDeadlineBarItem.IsChecked = show;
            }
            if (persist)
            {
                SaveConfig();
            }
            UpdateDeadlineUi();
        }

        private void UpdateDeadlineUi()
        {
            if (_deadlineFooterBorder == null) return;

            bool wasVisible = _deadlineFooterBorder.Visibility == Visibility.Visible;
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            ActiveDeadlineSelection active = _showDeadlineBar
                ? DeadlineHelper.SelectPrimaryActive(_deadlines, nowUtc)
                : null;

            if (active == null || active.Project == null || active.Milestone == null)
            {
                _deadlineFooterBorder.Visibility = Visibility.Collapsed;
                _lastDisplayedDeadlineId = null;
                if (wasVisible)
                {
                    ScheduleClampAfterLayout();
                }
                return;
            }

            _lastDisplayedDeadlineId = active.Project.Id;
            _deadlineFooterBorder.Visibility = Visibility.Visible;

            string label = DeadlineHelper.BuildCompactLabel(active.Project, active.Milestone);
            string countdown = DeadlineHelper.FormatCompactBar(active.Remaining);
            Brush urgencyBrush = DeadlineManagerWindow.GetUrgencyBrush(active.Urgency);

            if (_deadlineLabelText.Text != label) _deadlineLabelText.Text = label;
            if (_deadlineCountdownText.Text != countdown) _deadlineCountdownText.Text = countdown;
            _deadlineCountdownText.Foreground = urgencyBrush;
            _deadlineFooterBorder.ToolTip = DeadlineHelper.BuildTooltipText(active.Project, active.Milestone, nowUtc);

            if (!wasVisible)
            {
                ScheduleClampAfterLayout();
            }
        }

        private void ScheduleClampAfterLayout()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate()
            {
                ClampToVirtualScreen();
            }));
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_hasSavedPosition)
            {
                Left = _savedLeft;
                Top = _savedTop;
                ClampToVirtualScreen();
            }
            else
            {
                MoveToDefaultPosition();
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_timer != null)
            {
                _timer.Stop();
            }
            _audioEngine.Dispose();
            CloseRingWindow();
            CloseDeadlineManagerWindow();
            CloseCalendarWindow();
            SaveConfig();
        }

        private void OnWindowMouseEnter(object sender, MouseEventArgs e)
        {
            if (_alarmState != NapAlarmState.Ringing)
            {
                _cardBorder.BorderBrush = _hoverBorderBrush;
            }
        }

        private void OnWindowMouseLeave(object sender, MouseEventArgs e)
        {
            if (_alarmState != NapAlarmState.Ringing)
            {
                _cardBorder.BorderBrush = _normalBorderBrush;
            }
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (_alarmState == NapAlarmState.Ringing || _alarmState == NapAlarmState.AutoStopped)
                {
                    if (_ringWindow != null)
                    {
                        _ringWindow.Activate();
                    }
                }
                else
                {
                    OpenNapAlarmSettings(30, false);
                }
                e.Handled = true;
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    ClampToVirtualScreen();
                    SaveConfig();
                }
                catch
                {
                    // Ignore DragMove exceptions if mouse button was released prematurely
                }
            }
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            UpdateTimeDisplay();
            UpdateDeadlineUi();

            if (_alarmState == NapAlarmState.Armed)
            {
                if (DateTimeOffset.UtcNow >= _alarmTargetUtc)
                {
                    TriggerAlarmRing();
                    return;
                }

                _deviceCheckTickCounter++;
                if (_deviceCheckTickCounter >= 2)
                {
                    _deviceCheckTickCounter = 0;
                    RefreshAlarmDeviceOnlineStatus();
                }
                UpdateAlarmUi();
            }
            else if (_alarmState == NapAlarmState.Ringing)
            {
                int elapsed = (int)(DateTimeOffset.UtcNow - _ringStartedUtc).TotalSeconds;
                int remain = AutoStopSeconds - elapsed;
                if (remain <= 0)
                {
                    _audioEngine.Stop();
                    _alarmState = NapAlarmState.AutoStopped;
                    if (_ringWindow != null)
                    {
                        _ringWindow.MarkAutoStopped();
                    }
                    UpdateAlarmUi();
                }
                else
                {
                    if (_ringWindow != null)
                    {
                        _ringWindow.UpdateAutoStopCountdown(remain, _audioEngine.IsPlaying);
                    }
                    UpdateAlarmUi();
                }
            }
        }

        private void UpdateTimeDisplay()
        {
            DateTimeOffset systemNow = DateTimeOffset.Now;
            UpdateClockRow(systemNow, _usTimeText, _usDateText);
            UpdateClockRow(systemNow.ToOffset(ChinaOffset), _chinaTimeText, _chinaDateText);
        }

        private static void UpdateClockRow(DateTimeOffset now, TextBlock timeText, TextBlock dateText)
        {
            string time = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            string date = now.ToString("MM-dd", CultureInfo.InvariantCulture) + " " + ChineseWeekdays[(int)now.DayOfWeek];
            if (timeText.Text != time) timeText.Text = time;
            if (dateText.Text != date) dateText.Text = date;
        }

        private void MoveToDefaultPosition()
        {
            Rect workArea = SystemParameters.WorkArea;
            double width = ActualWidth > 0 ? ActualWidth : 180;
            Left = workArea.Right - width - 24;
            Top = workArea.Top + 24;
            ClampToVirtualScreen();
        }

        private void ClampToVirtualScreen()
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            double w = ActualWidth > 0 ? ActualWidth : 160;
            double h = ActualHeight > 0 ? ActualHeight : 60;

            if (Left < vLeft) Left = vLeft;
            if (Top < vTop) Top = vTop;
            if (Left + w > vRight) Left = vRight - w;
            if (Top + h > vBottom) Top = vBottom - h;
        }

        private void ApplyFontSizeMode(string mode)
        {
            double timeFontSize;
            double detailFontSize;
            double footerLabelFontSize;
            double footerValueFontSize;
            double deadlineLabelMaxWidth;
            if (string.Equals(mode, "Small", StringComparison.OrdinalIgnoreCase))
            {
                _fontSizeMode = "Small";
                timeFontSize = 19;
                detailFontSize = 11;
                footerLabelFontSize = 12.5;
                footerValueFontSize = 14.5;
                deadlineLabelMaxWidth = 112;
                _cardBorder.Padding = new Thickness(8, 4, 8, 4);
            }
            else if (string.Equals(mode, "Large", StringComparison.OrdinalIgnoreCase))
            {
                _fontSizeMode = "Large";
                timeFontSize = 31;
                detailFontSize = 14;
                footerLabelFontSize = 16;
                footerValueFontSize = 19;
                deadlineLabelMaxWidth = 165;
                _cardBorder.Padding = new Thickness(12, 6, 12, 6);
            }
            else
            {
                _fontSizeMode = "Medium";
                timeFontSize = 24;
                detailFontSize = 12;
                footerLabelFontSize = 14;
                footerValueFontSize = 16.5;
                deadlineLabelMaxWidth = 136;
                _cardBorder.Padding = new Thickness(10, 5, 10, 5);
            }

            _usTimeText.FontSize = timeFontSize;
            _chinaTimeText.FontSize = timeFontSize;
            TextElement.SetFontSize(_cardBorder, detailFontSize);
            if (_alarmCountdownText != null) _alarmCountdownText.FontSize = footerValueFontSize;
            if (_alarmDeviceStatusText != null) _alarmDeviceStatusText.FontSize = footerLabelFontSize;
            if (_deadlineLabelText != null)
            {
                _deadlineLabelText.FontSize = footerLabelFontSize;
                _deadlineLabelText.MaxWidth = deadlineLabelMaxWidth;
            }
            if (_deadlineCountdownText != null) _deadlineCountdownText.FontSize = footerValueFontSize;

            foreach (KeyValuePair<string, MenuItem> kvp in _fontSizeItems)
            {
                kvp.Value.IsChecked = string.Equals(kvp.Key, _fontSizeMode, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void OnToggleTopmost(object sender, RoutedEventArgs e)
        {
            Topmost = _topmostItem.IsChecked;
            SaveConfig();
        }

        private void OnSelectOpacity(object sender, RoutedEventArgs e)
        {
            MenuItem clicked = sender as MenuItem;
            if (clicked != null && clicked.Tag is double)
            {
                _windowOpacity = (double)clicked.Tag;
                Opacity = _windowOpacity;
                foreach (KeyValuePair<double, MenuItem> kvp in _opacityItems)
                {
                    kvp.Value.IsChecked = Math.Abs(kvp.Key - _windowOpacity) < 0.01;
                }
                SaveConfig();
            }
        }

        private void OnSelectFontSize(object sender, RoutedEventArgs e)
        {
            MenuItem clicked = sender as MenuItem;
            if (clicked != null && clicked.Tag is string)
            {
                ApplyFontSizeMode((string)clicked.Tag);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate()
                {
                    ClampToVirtualScreen();
                    SaveConfig();
                }));
            }
        }

        private void OnCopyCurrentTime(object sender, RoutedEventArgs e)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow.ToOffset(ChinaOffset);
            string text = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            try
            {
                Clipboard.SetText(text);
            }
            catch
            {
                // Ignore clipboard lock errors
            }
        }

        private void OnToggleAutoStart(object sender, RoutedEventArgs e)
        {
            SetAutoStart(_autostartItem.IsChecked);
            _autostartItem.IsChecked = IsAutoStartEnabled();
        }

        private void OnResetPosition(object sender, RoutedEventArgs e)
        {
            MoveToDefaultPosition();
            SaveConfig();
        }

        private void OnExitClick(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private static string GetExecutablePath()
        {
            return Assembly.GetExecutingAssembly().Location;
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetAutoStart(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = string.Format(CultureInfo.InvariantCulture, "\"{0}\"", GetExecutablePath());
                        key.SetValue(AppName, exePath);
                    }
                    else
                    {
                        key.DeleteValue(AppName, false);
                    }
                }
            }
            catch
            {
                // Ignore registry write errors
            }
        }

        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(_configPath)) return;
                string[] lines = File.ReadAllLines(_configPath);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                    int eqIndex = line.IndexOf('=');
                    if (eqIndex <= 0) continue;
                    string key = line.Substring(0, eqIndex).Trim();
                    string val = line.Substring(eqIndex + 1).Trim();

                    if (string.Equals(key, "Left", StringComparison.OrdinalIgnoreCase))
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            _savedLeft = d;
                            _hasSavedPosition = true;
                        }
                    }
                    else if (string.Equals(key, "Top", StringComparison.OrdinalIgnoreCase))
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            _savedTop = d;
                            _hasSavedPosition = true;
                        }
                    }
                    else if (string.Equals(key, "Topmost", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b))
                        {
                            Topmost = b;
                        }
                    }
                    else if (string.Equals(key, "Opacity", StringComparison.OrdinalIgnoreCase))
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            if (d >= 0.3 && d <= 1.0)
                            {
                                _windowOpacity = d;
                            }
                        }
                    }
                    else if (string.Equals(key, "FontSizeMode", StringComparison.OrdinalIgnoreCase))
                    {
                        _fontSizeMode = val;
                    }
                    else if (string.Equals(key, "AlarmAudioDeviceId", StringComparison.OrdinalIgnoreCase))
                    {
                        _alarmSettings.DeviceId = val;
                    }
                    else if (string.Equals(key, "AlarmAudioDeviceName", StringComparison.OrdinalIgnoreCase))
                    {
                        _alarmSettings.DeviceName = val;
                    }
                    else if (string.Equals(key, "AlarmUseCustomAudio", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b))
                        {
                            _alarmSettings.UseCustomAudio = b;
                        }
                    }
                    else if (string.Equals(key, "AlarmCustomAudioPath", StringComparison.OrdinalIgnoreCase))
                    {
                        _alarmSettings.CustomAudioPath = val;
                    }
                    else if (string.Equals(key, "AlarmVolume", StringComparison.OrdinalIgnoreCase))
                    {
                        double d;
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                        {
                            if (d >= 0.05 && d <= 1.0)
                            {
                                _alarmSettings.Volume = d;
                            }
                        }
                    }
                    else if (string.Equals(key, "ShowDeadlineBar", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b))
                        {
                            _showDeadlineBar = b;
                        }
                    }
                }
            }
            catch
            {
                // Ignore config read errors and use defaults
            }
        }

        private void SaveConfig()
        {
            try
            {
                List<string> lines = new List<string>();
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Left={0}", Left.ToString("F1", CultureInfo.InvariantCulture)));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Top={0}", Top.ToString("F1", CultureInfo.InvariantCulture)));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Topmost={0}", Topmost));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Opacity={0}", _windowOpacity.ToString("F2", CultureInfo.InvariantCulture)));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "FontSizeMode={0}", _fontSizeMode));
                lines.Add("AlarmAudioDeviceId=" + (_alarmSettings.DeviceId ?? string.Empty));
                lines.Add("AlarmAudioDeviceName=" + (_alarmSettings.DeviceName ?? string.Empty));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "AlarmUseCustomAudio={0}", _alarmSettings.UseCustomAudio));
                lines.Add("AlarmCustomAudioPath=" + (_alarmSettings.CustomAudioPath ?? string.Empty));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "AlarmVolume={0}", _alarmSettings.Volume.ToString("F2", CultureInfo.InvariantCulture)));
                lines.Add(string.Format(CultureInfo.InvariantCulture, "ShowDeadlineBar={0}", _showDeadlineBar));
                File.WriteAllLines(_configPath, lines.ToArray());
            }
            catch
            {
                // Ignore config write errors
            }
        }
    }

    public static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    return;
                }
            }
            catch
            {
                // Fallback for older Windows versions
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
                // Ignore if unavailable
            }
        }

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\FloatingClock_UTC8_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                EnableDpiAwareness();

                Application app = new Application();
                ClockWindow window = new ClockWindow();
                app.Run(window);
            }
        }
    }
}
