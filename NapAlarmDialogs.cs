using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace FloatingClockApp
{
    public sealed class NapAlarmSettings
    {
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public bool UseCustomAudio { get; set; }
        public string CustomAudioPath { get; set; }
        public double Volume { get; set; }

        public NapAlarmSettings()
        {
            DeviceId = string.Empty;
            DeviceName = string.Empty;
            UseCustomAudio = false;
            CustomAudioPath = string.Empty;
            Volume = 0.65;
        }

        public NapAlarmSettings Clone()
        {
            NapAlarmSettings copy = new NapAlarmSettings();
            copy.DeviceId = DeviceId ?? string.Empty;
            copy.DeviceName = DeviceName ?? string.Empty;
            copy.UseCustomAudio = UseCustomAudio;
            copy.CustomAudioPath = CustomAudioPath ?? string.Empty;
            copy.Volume = Volume;
            return copy;
        }
    }

    public sealed class NapAlarmScheduleRequest
    {
        public bool StartAlarm { get; set; }
        public bool IsTargetTimeMode { get; set; }
        public int CountdownMinutes { get; set; }
        public int TargetBeijingHour { get; set; }
        public int TargetBeijingMinute { get; set; }
        public DateTimeOffset TargetUtc { get; set; }
        public NapAlarmSettings Settings { get; set; }
    }

    public enum OfflinePromptChoice
    {
        Cancel,
        OpenSettings,
        ContinueAnyway
    }

    public static class NapAlarmTimeHelper
    {
        public static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);

        public static DateTimeOffset CalculateBeijingTargetUtc(DateTimeOffset nowUtc, int hour, int minute)
        {
            DateTimeOffset nowChina = nowUtc.ToOffset(ChinaOffset);
            DateTimeOffset candidate = new DateTimeOffset(
                nowChina.Year,
                nowChina.Month,
                nowChina.Day,
                hour,
                minute,
                0,
                ChinaOffset);

            if (candidate <= nowChina.AddSeconds(5))
            {
                candidate = candidate.AddDays(1);
            }

            return candidate.ToUniversalTime();
        }

        public static bool TryParseHourMinute(string text, out int hour, out int minute)
        {
            hour = 0;
            minute = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string trimmed = text.Trim().Replace('：', ':');
            string[] parts = trimmed.Split(':');
            if (parts.Length != 2) return false;
            if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hour)) return false;
            if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minute)) return false;
            return hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59;
        }

        public static string FormatRemainingCompact(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            int totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
            int hours = totalSeconds / 3600;
            int minutes = (totalSeconds % 3600) / 60;
            int seconds = totalSeconds % 60;
            if (hours > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", hours, minutes, seconds);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minutes, seconds);
        }

        public static string FormatHumanDuration(TimeSpan span)
        {
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            int totalMinutes = (int)Math.Ceiling(span.TotalMinutes);
            if (totalMinutes < 1) return "不到 1 分钟";
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            if (hours > 0 && minutes > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} 小时 {1} 分钟", hours, minutes);
            }
            if (hours > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} 小时", hours);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0} 分钟", minutes);
        }
    }

    internal static class DarkDialogStyle
    {
        public static readonly SolidColorBrush WindowBg = new SolidColorBrush(Color.FromRgb(0x16, 0x19, 0x22));
        public static readonly SolidColorBrush SurfaceBg = new SolidColorBrush(Color.FromRgb(0x21, 0x26, 0x34));
        public static readonly SolidColorBrush InputBg = new SolidColorBrush(Color.FromRgb(0x12, 0x15, 0x1D));
        public static readonly SolidColorBrush BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
        public static readonly SolidColorBrush SubtleBorder = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        public static readonly SolidColorBrush PrimaryText = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFA));
        public static readonly SolidColorBrush SecondaryText = new SolidColorBrush(Color.FromRgb(0xB8, 0xC0, 0xCC));
        public static readonly SolidColorBrush AccentBlue = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        public static readonly SolidColorBrush AccentGreen = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        public static readonly SolidColorBrush AccentAmber = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        public static readonly SolidColorBrush AccentRed = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Segoe UI");
        public static readonly FontFamily MonoFont = new FontFamily("Consolas, Segoe UI");

        public static Button CreateButton(string text, Brush background, Brush foreground, double minWidth)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.MinWidth = minWidth;
            btn.Padding = new Thickness(12, 6, 12, 6);
            btn.Background = background;
            btn.Foreground = foreground;
            btn.BorderBrush = SubtleBorder;
            btn.BorderThickness = new Thickness(1);
            btn.FontFamily = UiFont;
            btn.FontSize = 12.5;
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "bd";
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

            FrameworkElementFactory contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(contentFactory);
            tpl.VisualTree = borderFactory;

            Trigger hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "bd"));
            tpl.Triggers.Add(hoverTrigger);

            Trigger disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
            tpl.Triggers.Add(disabledTrigger);

            btn.Template = tpl;
            return btn;
        }
    }

    public sealed class NapAlarmSettingsWindow : Window
    {
        private sealed class DeviceComboItem
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public bool IsOnline { get; set; }
            public bool IsHeadphone { get; set; }
            public string DisplayText { get; set; }

            public override string ToString()
            {
                return DisplayText;
            }
        }

        private readonly NapAlarmSettings _workingSettings;
        private readonly HeadphoneAudioEngine _previewEngine = new HeadphoneAudioEngine();

        private RadioButton _countdownRadio;
        private RadioButton _targetTimeRadio;
        private TextBox _minutesBox;
        private TextBox _targetTimeBox;
        private TextBlock _schedulePreviewText;

        private ComboBox _deviceCombo;
        private TextBlock _deviceStatusText;

        private RadioButton _builtinSoundRadio;
        private RadioButton _customSoundRadio;
        private TextBox _customPathBox;
        private Button _browseButton;
        private Slider _volumeSlider;
        private TextBlock _volumePercentText;
        private Button _previewButton;
        private TextBlock _previewFeedbackText;

        public NapAlarmScheduleRequest ResultRequest { get; private set; }

        public NapAlarmSettingsWindow(
            NapAlarmSettings currentSettings,
            int initialCountdownMinutes,
            bool startInSettingsOnlyMode)
        {
            _workingSettings = currentSettings != null ? currentSettings.Clone() : new NapAlarmSettings();

            Title = "休息耳机闹钟设置";
            Width = 430;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = DarkDialogStyle.WindowBg;
            Foreground = DarkDialogStyle.PrimaryText;
            FontFamily = DarkDialogStyle.UiFont;
            FontSize = 12.5;

            BuildUi(initialCountdownMinutes, startInSettingsOnlyMode);
            PopulateAudioDevices();
            UpdateSchedulePreview();
            UpdateSoundInputState();

            Closing += delegate { _previewEngine.Dispose(); };
            PreviewKeyDown += OnDialogKeyDown;
        }

        private void OnDialogKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
                e.Handled = true;
            }
        }

        private void BuildUi(int initialMinutes, bool settingsOnlyFocus)
        {
            StackPanel root = new StackPanel();
            root.Margin = new Thickness(16);

            // Section 1: Schedule
            root.Children.Add(CreateSectionHeader("1. 定时方式"));
            Border timeCard = CreateCard();
            StackPanel timeStack = new StackPanel();

            // Countdown mode row
            StackPanel countdownRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _countdownRadio = CreateRadio("倒计时", true);
            _countdownRadio.Width = 76;
            _countdownRadio.Checked += delegate { UpdateSchedulePreview(); };
            countdownRow.Children.Add(_countdownRadio);

            _minutesBox = CreateTextBox(Math.Max(1, initialMinutes).ToString(CultureInfo.InvariantCulture), 58);
            _minutesBox.TextChanged += delegate
            {
                if (_countdownRadio != null) _countdownRadio.IsChecked = true;
                UpdateSchedulePreview();
            };
            countdownRow.Children.Add(_minutesBox);
            countdownRow.Children.Add(new TextBlock
            {
                Text = "分钟",
                Foreground = DarkDialogStyle.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            timeStack.Children.Add(countdownRow);

            // Quick preset pills
            WrapPanel presetsPanel = new WrapPanel { Margin = new Thickness(76, 6, 0, 8) };
            int[] presets = new int[] { 15, 20, 30, 45, 60 };
            for (int i = 0; i < presets.Length; i++)
            {
                int mins = presets[i];
                Button pill = DarkDialogStyle.CreateButton(mins.ToString(CultureInfo.InvariantCulture) + "分", DarkDialogStyle.InputBg, DarkDialogStyle.PrimaryText, 44);
                pill.Padding = new Thickness(6, 3, 6, 3);
                pill.Margin = new Thickness(0, 0, 6, 0);
                pill.FontSize = 11.5;
                pill.Click += delegate
                {
                    _countdownRadio.IsChecked = true;
                    _minutesBox.Text = mins.ToString(CultureInfo.InvariantCulture);
                    UpdateSchedulePreview();
                };
                presetsPanel.Children.Add(pill);
            }
            timeStack.Children.Add(presetsPanel);

            // Beijing target time mode row
            StackPanel targetRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _targetTimeRadio = CreateRadio("北京时间", false);
            _targetTimeRadio.Width = 76;
            _targetTimeRadio.Checked += delegate { UpdateSchedulePreview(); };
            targetRow.Children.Add(_targetTimeRadio);

            DateTimeOffset defaultTargetChina = DateTimeOffset.UtcNow.ToOffset(NapAlarmTimeHelper.ChinaOffset).AddMinutes(Math.Max(1, initialMinutes));
            _targetTimeBox = CreateTextBox(defaultTargetChina.ToString("HH:mm", CultureInfo.InvariantCulture), 72);
            _targetTimeBox.TextChanged += delegate
            {
                if (_targetTimeRadio != null && _targetTimeBox.IsFocused) _targetTimeRadio.IsChecked = true;
                UpdateSchedulePreview();
            };
            targetRow.Children.Add(_targetTimeBox);
            targetRow.Children.Add(new TextBlock
            {
                Text = "格式 HH:mm (UTC+8)",
                Foreground = DarkDialogStyle.SecondaryText,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            });
            timeStack.Children.Add(targetRow);

            _schedulePreviewText = new TextBlock
            {
                Foreground = DarkDialogStyle.AccentGreen,
                FontSize = 11.5,
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            timeStack.Children.Add(_schedulePreviewText);

            timeCard.Child = timeStack;
            root.Children.Add(timeCard);

            // Section 2: Pinned Headphone Output
            root.Children.Add(CreateSectionHeader("2. 绑定耳机设备（防外放锁死）"));
            Border devCard = CreateCard();
            StackPanel devStack = new StackPanel();

            DockPanel devRow = new DockPanel();
            Button refreshBtn = DarkDialogStyle.CreateButton("刷新", DarkDialogStyle.InputBg, DarkDialogStyle.PrimaryText, 54);
            refreshBtn.Margin = new Thickness(8, 0, 0, 0);
            refreshBtn.Click += delegate { PopulateAudioDevices(); };
            DockPanel.SetDock(refreshBtn, Dock.Right);
            devRow.Children.Add(refreshBtn);

            _deviceCombo = new ComboBox();
            _deviceCombo.Height = 28;
            _deviceCombo.VerticalContentAlignment = VerticalAlignment.Center;
            _deviceCombo.Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27));
            _deviceCombo.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            _deviceCombo.SelectionChanged += delegate { UpdateDeviceStatusLabel(); };
            devRow.Children.Add(_deviceCombo);
            devStack.Children.Add(devRow);

            _deviceStatusText = new TextBlock
            {
                FontSize = 11.5,
                Margin = new Thickness(0, 7, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            devStack.Children.Add(_deviceStatusText);

            devCard.Child = devStack;
            root.Children.Add(devCard);

            // Section 3: Sound & Volume
            root.Children.Add(CreateSectionHeader("3. 铃声与独立音量"));
            Border soundCard = CreateCard();
            StackPanel soundStack = new StackPanel();

            _builtinSoundRadio = CreateRadio("内置柔和渐强和弦铃声（推荐，戴降噪耳机不惊吓）", !_workingSettings.UseCustomAudio);
            _builtinSoundRadio.Margin = new Thickness(0, 0, 0, 6);
            _builtinSoundRadio.Checked += delegate { UpdateSoundInputState(); };
            soundStack.Children.Add(_builtinSoundRadio);

            _customSoundRadio = CreateRadio("本地音频文件 (.wav / .mp3，同样渐强播放)", _workingSettings.UseCustomAudio);
            _customSoundRadio.Margin = new Thickness(0, 0, 0, 6);
            _customSoundRadio.Checked += delegate { UpdateSoundInputState(); };
            soundStack.Children.Add(_customSoundRadio);

            DockPanel fileRow = new DockPanel { Margin = new Thickness(20, 0, 0, 10) };
            _browseButton = DarkDialogStyle.CreateButton("浏览…", DarkDialogStyle.InputBg, DarkDialogStyle.PrimaryText, 60);
            _browseButton.Margin = new Thickness(8, 0, 0, 0);
            _browseButton.Click += OnBrowseAudioFile;
            DockPanel.SetDock(_browseButton, Dock.Right);
            fileRow.Children.Add(_browseButton);

            _customPathBox = CreateTextBox(_workingSettings.CustomAudioPath ?? string.Empty, double.NaN);
            fileRow.Children.Add(_customPathBox);
            soundStack.Children.Add(fileRow);

            // Volume row + test button
            DockPanel volRow = new DockPanel();
            _previewButton = DarkDialogStyle.CreateButton("试听(仅耳机)", DarkDialogStyle.InputBg, DarkDialogStyle.PrimaryText, 92);
            _previewButton.Margin = new Thickness(10, 0, 0, 0);
            _previewButton.Click += OnTogglePreview;
            DockPanel.SetDock(_previewButton, Dock.Right);
            volRow.Children.Add(_previewButton);

            _volumePercentText = new TextBlock
            {
                Width = 42,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = DarkDialogStyle.PrimaryText,
                FontFamily = DarkDialogStyle.MonoFont,
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(_volumePercentText, Dock.Right);
            volRow.Children.Add(_volumePercentText);

            TextBlock volLabel = new TextBlock
            {
                Text = "音量",
                Foreground = DarkDialogStyle.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(volLabel, Dock.Left);
            volRow.Children.Add(volLabel);

            _volumeSlider = new Slider
            {
                Minimum = 0.05,
                Maximum = 1.0,
                Value = Math.Max(0.05, Math.Min(1.0, _workingSettings.Volume)),
                VerticalAlignment = VerticalAlignment.Center
            };
            _volumeSlider.ValueChanged += delegate
            {
                UpdateVolumeLabel();
                _previewEngine.SetVolume(_volumeSlider.Value);
            };
            volRow.Children.Add(_volumeSlider);
            UpdateVolumeLabel();
            soundStack.Children.Add(volRow);

            _previewFeedbackText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = DarkDialogStyle.SecondaryText,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            soundStack.Children.Add(_previewFeedbackText);

            soundCard.Child = soundStack;
            root.Children.Add(soundCard);

            // Footer buttons
            DockPanel footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };

            Button saveOnlyBtn = DarkDialogStyle.CreateButton("仅保存设置", DarkDialogStyle.SurfaceBg, DarkDialogStyle.SecondaryText, 92);
            saveOnlyBtn.Click += delegate { CompleteDialog(false); };
            DockPanel.SetDock(saveOnlyBtn, Dock.Left);
            footer.Children.Add(saveOnlyBtn);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button cancelBtn = DarkDialogStyle.CreateButton("取消", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 70);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate
            {
                DialogResult = false;
                Close();
            };
            rightBtns.Children.Add(cancelBtn);

            Button startBtn = DarkDialogStyle.CreateButton("开始计时", DarkDialogStyle.AccentBlue, Brushes.White, 92);
            startBtn.FontWeight = FontWeights.SemiBold;
            startBtn.IsDefault = !settingsOnlyFocus;
            startBtn.Click += delegate { CompleteDialog(true); };
            rightBtns.Children.Add(startBtn);

            if (settingsOnlyFocus)
            {
                saveOnlyBtn.IsDefault = true;
            }

            footer.Children.Add(rightBtns);
            root.Children.Add(footer);

            Content = root;
        }

        private static TextBlock CreateSectionHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = DarkDialogStyle.SecondaryText,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 8, 0, 5)
            };
        }

        private static Border CreateCard()
        {
            return new Border
            {
                Background = DarkDialogStyle.SurfaceBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private static RadioButton CreateRadio(string label, bool isChecked)
        {
            return new RadioButton
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = DarkDialogStyle.PrimaryText,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static TextBox CreateTextBox(string text, double width)
        {
            TextBox tb = new TextBox
            {
                Text = text,
                Background = DarkDialogStyle.InputBg,
                Foreground = DarkDialogStyle.PrimaryText,
                CaretBrush = DarkDialogStyle.PrimaryText,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4, 6, 4),
                FontFamily = DarkDialogStyle.MonoFont,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            if (!double.IsNaN(width))
            {
                tb.Width = width;
            }
            return tb;
        }

        private void PopulateAudioDevices()
        {
            string previouslySelectedId = null;
            DeviceComboItem currentSel = _deviceCombo.SelectedItem as DeviceComboItem;
            if (currentSel != null)
            {
                previouslySelectedId = currentSel.Id;
            }
            else if (!string.IsNullOrEmpty(_workingSettings.DeviceId))
            {
                previouslySelectedId = _workingSettings.DeviceId;
            }

            _deviceCombo.Items.Clear();

            List<AudioOutputDeviceInfo> activeDevices = HeadphoneAudioEngine.GetActiveOutputDevices();
            DeviceComboItem toSelect = null;

            for (int i = 0; i < activeDevices.Count; i++)
            {
                AudioOutputDeviceInfo d = activeDevices[i];
                DeviceComboItem item = new DeviceComboItem
                {
                    Id = d.Id,
                    Name = d.Name,
                    IsOnline = true,
                    IsHeadphone = d.IsHeadphone,
                    DisplayText = d.DisplayLabel
                };
                _deviceCombo.Items.Add(item);

                if (!string.IsNullOrEmpty(previouslySelectedId) &&
                    string.Equals(d.Id, previouslySelectedId, StringComparison.OrdinalIgnoreCase))
                {
                    toSelect = item;
                }
            }

            // If saved device is currently offline, keep it visible at top so user knows what is bound
            if (toSelect == null && !string.IsNullOrEmpty(_workingSettings.DeviceId))
            {
                string savedName = string.IsNullOrEmpty(_workingSettings.DeviceName)
                    ? _workingSettings.DeviceId
                    : _workingSettings.DeviceName;
                DeviceComboItem offlineItem = new DeviceComboItem
                {
                    Id = _workingSettings.DeviceId,
                    Name = savedName,
                    IsOnline = false,
                    IsHeadphone = true,
                    DisplayText = "[离线] " + savedName
                };
                _deviceCombo.Items.Insert(0, offlineItem);
                toSelect = offlineItem;
            }

            // If no device ever bound yet, auto-highlight preferred headphone (never auto-select speakers!)
            if (toSelect == null && activeDevices.Count > 0)
            {
                AudioOutputDeviceInfo preferred = HeadphoneAudioEngine.FindPreferredHeadphone(activeDevices);
                if (preferred != null)
                {
                    for (int i = 0; i < _deviceCombo.Items.Count; i++)
                    {
                        DeviceComboItem item = _deviceCombo.Items[i] as DeviceComboItem;
                        if (item != null && string.Equals(item.Id, preferred.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            toSelect = item;
                            break;
                        }
                    }
                }
            }

            if (toSelect != null)
            {
                _deviceCombo.SelectedItem = toSelect;
            }
            else if (_deviceCombo.Items.Count > 0)
            {
                // Leave unselected if only speakers exist, prompting user to explicitly confirm
                _deviceCombo.SelectedIndex = -1;
            }

            UpdateDeviceStatusLabel();
        }

        private void UpdateDeviceStatusLabel()
        {
            DeviceComboItem item = _deviceCombo.SelectedItem as DeviceComboItem;
            if (item == null)
            {
                _deviceStatusText.Text = "● 尚未选择耳机设备（未检测到在线耳机时请先连接蓝牙耳机再点刷新）";
                _deviceStatusText.Foreground = DarkDialogStyle.AccentRed;
                return;
            }

            if (!item.IsOnline)
            {
                _deviceStatusText.Text = "● 绑定设备当前离线 · 到点将自动静音防外放（仅弹窗提醒）";
                _deviceStatusText.Foreground = DarkDialogStyle.AccentRed;
            }
            else if (!item.IsHeadphone)
            {
                _deviceStatusText.Text = "⚠ 所选设备识别为非耳机设备（可能外放），请确认无误后再使用";
                _deviceStatusText.Foreground = DarkDialogStyle.AccentAmber;
            }
            else
            {
                _deviceStatusText.Text = "● 已在线 · 严格锁定此耳机播放，断开时绝不回退到外放扬声器";
                _deviceStatusText.Foreground = DarkDialogStyle.AccentGreen;
            }
        }

        private void UpdateSoundInputState()
        {
            bool custom = _customSoundRadio != null && _customSoundRadio.IsChecked == true;
            if (_customPathBox != null) _customPathBox.IsEnabled = custom;
            if (_browseButton != null) _browseButton.IsEnabled = custom;
        }

        private void UpdateVolumeLabel()
        {
            if (_volumeSlider == null || _volumePercentText == null) return;
            int pct = (int)Math.Round(_volumeSlider.Value * 100.0);
            _volumePercentText.Text = pct.ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void UpdateSchedulePreview()
        {
            if (_schedulePreviewText == null) return;

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            DateTimeOffset nowChina = nowUtc.ToOffset(NapAlarmTimeHelper.ChinaOffset);

            if (_countdownRadio != null && _countdownRadio.IsChecked == true)
            {
                int mins;
                if (!int.TryParse(_minutesBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 1 || mins > 720)
                {
                    _schedulePreviewText.Text = "请输入 1 到 720 之间的整数分钟";
                    _schedulePreviewText.Foreground = DarkDialogStyle.AccentRed;
                    return;
                }

                DateTimeOffset targetChina = nowChina.AddMinutes(mins);
                string dayTag = targetChina.Date == nowChina.Date ? "今日" : "明日";
                _schedulePreviewText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "预计北京时间 {0} {1} 响铃（{2}后）",
                    dayTag,
                    targetChina.ToString("HH:mm", CultureInfo.InvariantCulture),
                    NapAlarmTimeHelper.FormatHumanDuration(TimeSpan.FromMinutes(mins)));
                _schedulePreviewText.Foreground = DarkDialogStyle.AccentGreen;
            }
            else
            {
                int hour;
                int minute;
                if (!NapAlarmTimeHelper.TryParseHourMinute(_targetTimeBox.Text, out hour, out minute))
                {
                    _schedulePreviewText.Text = "时间格式无效，请输入 24 小时制如 14:00 或 09:30";
                    _schedulePreviewText.Foreground = DarkDialogStyle.AccentRed;
                    return;
                }

                DateTimeOffset targetUtc = NapAlarmTimeHelper.CalculateBeijingTargetUtc(nowUtc, hour, minute);
                DateTimeOffset targetChina = targetUtc.ToOffset(NapAlarmTimeHelper.ChinaOffset);
                string dayTag = targetChina.Date == nowChina.Date ? "今日" : "明日";
                TimeSpan diff = targetUtc - nowUtc;
                _schedulePreviewText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "将于北京时间 {0} {1} 响铃（约 {2}后）",
                    dayTag,
                    targetChina.ToString("HH:mm", CultureInfo.InvariantCulture),
                    NapAlarmTimeHelper.FormatHumanDuration(diff));
                _schedulePreviewText.Foreground = DarkDialogStyle.AccentGreen;
            }
        }

        private void OnBrowseAudioFile(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Title = "选择休息闹钟音频文件";
            dlg.Filter = "音频文件 (*.mp3;*.wav;*.m4a;*.wma)|*.mp3;*.wav;*.m4a;*.wma|所有文件 (*.*)|*.*";
            if (!string.IsNullOrEmpty(_customPathBox.Text))
            {
                try
                {
                    string dir = Path.GetDirectoryName(_customPathBox.Text);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    {
                        dlg.InitialDirectory = dir;
                    }
                }
                catch { }
            }

            if (dlg.ShowDialog(this) == true)
            {
                _customSoundRadio.IsChecked = true;
                _customPathBox.Text = dlg.FileName;
                UpdateSoundInputState();
            }
        }

        private void OnTogglePreview(object sender, RoutedEventArgs e)
        {
            if (_previewEngine.IsPlaying)
            {
                _previewEngine.Stop();
                _previewButton.Content = "试听(仅耳机)";
                _previewFeedbackText.Visibility = Visibility.Collapsed;
                return;
            }

            DeviceComboItem selected = _deviceCombo.SelectedItem as DeviceComboItem;
            if (selected == null || string.IsNullOrEmpty(selected.Id))
            {
                ShowPreviewFeedback("请先选择一个耳机输出设备再试听。", DarkDialogStyle.AccentRed);
                return;
            }

            bool useCustom = _customSoundRadio.IsChecked == true;
            string customPath = _customPathBox.Text != null ? _customPathBox.Text.Trim() : string.Empty;

            string err;
            bool ok = _previewEngine.StartPlaybackOnPinnedDevice(
                selected.Id,
                useCustom,
                customPath,
                _volumeSlider.Value,
                0.6,
                true,
                delegate(string disconnectMsg)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _previewButton.Content = "试听(仅耳机)";
                        ShowPreviewFeedback(disconnectMsg, DarkDialogStyle.AccentRed);
                    }));
                },
                out err);

            if (!ok)
            {
                ShowPreviewFeedback(err ?? "无法在绑定设备上试听。", DarkDialogStyle.AccentRed);
                return;
            }

            _previewButton.Content = "停止试听";
            if (!string.IsNullOrEmpty(err))
            {
                ShowPreviewFeedback(err, DarkDialogStyle.AccentAmber);
            }
            else
            {
                ShowPreviewFeedback("正在「" + selected.Name + "」试听中，拖动滑块可实时调音量…", DarkDialogStyle.AccentGreen);
            }
        }

        private void ShowPreviewFeedback(string message, Brush color)
        {
            _previewFeedbackText.Text = message;
            _previewFeedbackText.Foreground = color;
            _previewFeedbackText.Visibility = Visibility.Visible;
        }

        private void CompleteDialog(bool startAlarm)
        {
            _previewEngine.Stop();

            DeviceComboItem selectedDev = _deviceCombo.SelectedItem as DeviceComboItem;
            NapAlarmSettings saved = new NapAlarmSettings();
            if (selectedDev != null)
            {
                saved.DeviceId = selectedDev.Id;
                saved.DeviceName = selectedDev.Name;
            }
            saved.UseCustomAudio = _customSoundRadio.IsChecked == true;
            saved.CustomAudioPath = _customPathBox.Text != null ? _customPathBox.Text.Trim() : string.Empty;
            saved.Volume = Math.Max(0.05, Math.Min(1.0, _volumeSlider.Value));

            if (saved.UseCustomAudio && (string.IsNullOrEmpty(saved.CustomAudioPath) || !File.Exists(saved.CustomAudioPath)))
            {
                ShowPreviewFeedback("请选择一个存在的本地音频文件，或切换回内置铃声。", DarkDialogStyle.AccentRed);
                return;
            }

            NapAlarmScheduleRequest req = new NapAlarmScheduleRequest();
            req.StartAlarm = startAlarm;
            req.Settings = saved;

            if (startAlarm)
            {
                if (selectedDev == null || string.IsNullOrEmpty(selectedDev.Id))
                {
                    ShowPreviewFeedback("请先绑定一个耳机设备，才能开启防外放休息闹钟。", DarkDialogStyle.AccentRed);
                    return;
                }

                bool targetMode = _targetTimeRadio.IsChecked == true;
                req.IsTargetTimeMode = targetMode;

                if (!targetMode)
                {
                    int mins;
                    if (!int.TryParse(_minutesBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 1 || mins > 720)
                    {
                        ShowPreviewFeedback("倒计时分钟数必须在 1 ~ 720 之间。", DarkDialogStyle.AccentRed);
                        return;
                    }
                    req.CountdownMinutes = mins;
                    req.TargetUtc = DateTimeOffset.UtcNow.AddMinutes(mins);
                }
                else
                {
                    int hour;
                    int minute;
                    if (!NapAlarmTimeHelper.TryParseHourMinute(_targetTimeBox.Text, out hour, out minute))
                    {
                        ShowPreviewFeedback("北京时间格式不正确，请输入如 14:00。", DarkDialogStyle.AccentRed);
                        return;
                    }
                    req.TargetBeijingHour = hour;
                    req.TargetBeijingMinute = minute;
                    req.TargetUtc = NapAlarmTimeHelper.CalculateBeijingTargetUtc(DateTimeOffset.UtcNow, hour, minute);
                }

                // Live check online state before arming
                string liveName;
                if (!HeadphoneAudioEngine.IsDeviceOnline(saved.DeviceId, out liveName))
                {
                    OfflineDevicePromptWindow warn = new OfflineDevicePromptWindow(saved.DeviceName, false);
                    warn.Owner = this;
                    warn.ShowDialog();
                    if (warn.Choice != OfflinePromptChoice.ContinueAnyway)
                    {
                        PopulateAudioDevices();
                        return;
                    }
                }
                else if (!string.IsNullOrEmpty(liveName))
                {
                    saved.DeviceName = liveName;
                }
            }

            ResultRequest = req;
            DialogResult = true;
            Close();
        }
    }

    public sealed class OfflineDevicePromptWindow : Window
    {
        public OfflinePromptChoice Choice { get; private set; }

        public OfflineDevicePromptWindow(string deviceName, bool showOpenSettingsButton)
        {
            Choice = OfflinePromptChoice.Cancel;

            Title = "耳机未连接提醒";
            Width = 390;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = DarkDialogStyle.WindowBg;
            Foreground = DarkDialogStyle.PrimaryText;
            FontFamily = DarkDialogStyle.UiFont;

            StackPanel root = new StackPanel { Margin = new Thickness(18) };

            TextBlock title = new TextBlock
            {
                Text = "绑定的耳机当前未在线",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = DarkDialogStyle.AccentAmber,
                Margin = new Thickness(0, 0, 0, 8)
            };
            root.Children.Add(title);

            string displayName = string.IsNullOrEmpty(deviceName) ? "未命名耳机" : deviceName;
            TextBlock desc = new TextBlock
            {
                Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "耳机「{0}」目前未连接。为避免办公室外放，到点若仍未连接将自动静音（仅弹出置顶视觉提醒）。\n\n是否仍要继续开始倒计时？",
                    displayName),
                Foreground = DarkDialogStyle.SecondaryText,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 19,
                Margin = new Thickness(0, 0, 0, 16)
            };
            root.Children.Add(desc);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

            Button cancelBtn = DarkDialogStyle.CreateButton("取消", DarkDialogStyle.SurfaceBg, DarkDialogStyle.SecondaryText, 64);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate
            {
                Choice = OfflinePromptChoice.Cancel;
                Close();
            };
            btnRow.Children.Add(cancelBtn);

            if (showOpenSettingsButton)
            {
                Button settingsBtn = DarkDialogStyle.CreateButton("更换/检查设备", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 102);
                settingsBtn.Margin = new Thickness(0, 0, 8, 0);
                settingsBtn.Click += delegate
                {
                    Choice = OfflinePromptChoice.OpenSettings;
                    Close();
                };
                btnRow.Children.Add(settingsBtn);
            }

            Button continueBtn = DarkDialogStyle.CreateButton("仍继续计时", DarkDialogStyle.AccentBlue, Brushes.White, 92);
            continueBtn.Click += delegate
            {
                Choice = OfflinePromptChoice.ContinueAnyway;
                Close();
            };
            btnRow.Children.Add(continueBtn);

            root.Children.Add(btnRow);
            Content = root;
        }
    }

    public sealed class AlarmRingWindow : Window
    {
        private readonly Border _cardBorder;
        private readonly TextBlock _titleText;
        private readonly TextBlock _statusText;
        private readonly TextBlock _autoStopText;
        private readonly Button _stopButton;
        private readonly Button _snoozeButton;

        public event Action StopRequested;
        public event Action SnoozeRequested;

        public AlarmRingWindow(string alarmLabel, string statusMessage, bool isMutedForSafety)
        {
            Title = "休息闹钟响铃";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            ShowInTaskbar = true;
            ShowActivated = true;
            WindowStartupLocation = WindowStartupLocation.Manual;

            _cardBorder = new Border
            {
                Width = 340,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x16, 0x19, 0x22)),
                BorderBrush = isMutedForSafety ? DarkDialogStyle.AccentRed : DarkDialogStyle.AccentAmber,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(18, 16, 18, 16)
            };

            StackPanel stack = new StackPanel();

            _titleText = new TextBlock
            {
                Text = "⏰ 休息时间到  " + alarmLabel,
                Foreground = DarkDialogStyle.PrimaryText,
                FontFamily = DarkDialogStyle.UiFont,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            stack.Children.Add(_titleText);

            _statusText = new TextBlock
            {
                Text = statusMessage,
                Foreground = isMutedForSafety ? DarkDialogStyle.AccentRed : DarkDialogStyle.AccentGreen,
                FontFamily = DarkDialogStyle.UiFont,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            stack.Children.Add(_statusText);

            _autoStopText = new TextBlock
            {
                Text = "按 Esc / 空格键可快速停止",
                Foreground = DarkDialogStyle.SecondaryText,
                FontFamily = DarkDialogStyle.UiFont,
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 0, 14)
            };
            stack.Children.Add(_autoStopText);

            Grid btnGrid = new Grid();
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _stopButton = DarkDialogStyle.CreateButton("停止闹钟", DarkDialogStyle.AccentBlue, Brushes.White, 100);
            _stopButton.FontWeight = FontWeights.Bold;
            _stopButton.Padding = new Thickness(12, 9, 12, 9);
            _stopButton.Click += delegate
            {
                Action h = StopRequested;
                if (h != null) h();
            };
            Grid.SetColumn(_stopButton, 0);
            btnGrid.Children.Add(_stopButton);

            _snoozeButton = DarkDialogStyle.CreateButton("再休息 5 分钟", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 100);
            _snoozeButton.Padding = new Thickness(12, 9, 12, 9);
            _snoozeButton.Click += delegate
            {
                Action h = SnoozeRequested;
                if (h != null) h();
            };
            Grid.SetColumn(_snoozeButton, 2);
            btnGrid.Children.Add(_snoozeButton);

            stack.Children.Add(btnGrid);
            _cardBorder.Child = stack;
            Content = _cardBorder;

            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape || e.Key == Key.Space || e.Key == Key.Enter)
                {
                    Action h = StopRequested;
                    if (h != null) h();
                    e.Handled = true;
                }
            };

            Loaded += delegate { PositionNearPrimaryTopRight(); };
        }

        public void UpdateMutedWarning(string reason)
        {
            _cardBorder.BorderBrush = DarkDialogStyle.AccentRed;
            _statusText.Text = "🔇 " + reason;
            _statusText.Foreground = DarkDialogStyle.AccentRed;
        }

        public void UpdateAutoStopCountdown(int remainingSeconds, bool isPlayingAudio)
        {
            if (isPlayingAudio)
            {
                int m = Math.Max(0, remainingSeconds) / 60;
                int s = Math.Max(0, remainingSeconds) % 60;
                _autoStopText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "按 Esc / 空格键停止 · {0}:{1:00} 后自动停止响铃",
                    m,
                    s);
            }
            else
            {
                _autoStopText.Text = "按 Esc / 空格键关闭提醒";
            }
        }

        public void MarkAutoStopped()
        {
            _cardBorder.BorderBrush = DarkDialogStyle.SecondaryText;
            _statusText.Text = "已响铃 2 分钟并自动停止（未外放）";
            _statusText.Foreground = DarkDialogStyle.SecondaryText;
            _autoStopText.Text = "点击「知道了」关闭提醒，或选择再睡 5 分钟";
            _stopButton.Content = "知道了";
        }

        private void PositionNearPrimaryTopRight()
        {
            Rect workArea = SystemParameters.WorkArea;
            double w = ActualWidth > 0 ? ActualWidth : 340;
            double h = ActualHeight > 0 ? ActualHeight : 160;
            Left = workArea.Right - w - 28;
            Top = workArea.Bottom - h - 28;
        }
    }
}
