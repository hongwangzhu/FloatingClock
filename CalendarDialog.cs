using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FloatingClockApp
{
    public sealed class CalendarWindow : Window
    {
        private static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);

        private static readonly string[] WeekdayHeaders = new string[]
        {
            "一", "二", "三", "四", "五", "六", "日"
        };

        private static readonly string[] ChineseWeekdays = new string[]
        {
            "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六"
        };

        private static readonly SolidColorBrush CellBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x20, 0x2B));
        private static readonly SolidColorBrush CellTodayBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x2E, 0x4C));
        private static readonly SolidColorBrush CellSelectedBg = new SolidColorBrush(Color.FromRgb(0x25, 0x32, 0x4A));
        private static readonly SolidColorBrush CellHoverBg = new SolidColorBrush(Color.FromRgb(0x22, 0x28, 0x38));
        private static readonly SolidColorBrush SelectedBorderBrush = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
        private static readonly SolidColorBrush TodayBorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        private static readonly SolidColorBrush WeekendBrush = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
        private static readonly SolidColorBrush FestivalBrush = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
        private static readonly SolidColorBrush SolarTermBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7));
        private static readonly SolidColorBrush LunarMutedBrush = new SolidColorBrush(Color.FromRgb(0x8E, 0x98, 0xA8));
        private static readonly SolidColorBrush RestBadgeBg = new SolidColorBrush(Color.FromRgb(0x05, 0x96, 0x69));
        private static readonly SolidColorBrush WorkBadgeBg = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
        private static readonly SolidColorBrush RestCardBg = new SolidColorBrush(Color.FromRgb(0x06, 0x3A, 0x2C));
        private static readonly SolidColorBrush WorkCardBg = new SolidColorBrush(Color.FromRgb(0x42, 0x2A, 0x08));
        private static readonly SolidColorBrush DeadlineDotBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
        private static readonly SolidColorBrush UsHolidayBrush = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD));

        private int _viewYear;
        private int _viewMonth;
        private DateTime _selectedDate;
        private Dictionary<DateTime, List<string>> _deadlineMap = new Dictionary<DateTime, List<string>>();

        private readonly TextBlock _monthTitleText;
        private readonly TextBlock _lunarYearText;
        private readonly TextBlock _dualTodayText;
        private readonly Grid _daysGrid;
        private readonly Border _detailBadgeBorder;
        private readonly TextBlock _detailBadgeText;
        private readonly TextBlock _detailSolarText;
        private readonly TextBlock _detailLunarText;
        private readonly TextBlock _detailTagsText;
        private readonly TextBlock _yearCoverageText;

        public CalendarWindow(IList<DeadlineProject> deadlines)
        {
            UpdateDeadlines(deadlines);

            DateTime todayChina = GetTodayChina();
            _viewYear = todayChina.Year;
            _viewMonth = todayChina.Month;
            _selectedDate = todayChina;

            Title = "日历 · 节日与法定节假日";
            Width = 600;
            Height = 610;
            MinWidth = 520;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = DarkDialogStyle.WindowBg;
            Foreground = DarkDialogStyle.PrimaryText;
            FontFamily = DarkDialogStyle.UiFont;
            FontSize = 12.5;

            DockPanel root = new DockPanel { LastChildFill = true, Margin = new Thickness(14) };

            // Top bar: navigation + title
            Border topBar = new Border
            {
                Background = DarkDialogStyle.InputBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };

            DockPanel topDock = new DockPanel { LastChildFill = true };

            StackPanel leftNav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button prevYearBtn = CreateNavButton("«", "上一年");
            prevYearBtn.Click += delegate { ShiftMonth(-12); };
            Button prevMonthBtn = CreateNavButton("‹", "上一月");
            prevMonthBtn.Margin = new Thickness(4, 0, 0, 0);
            prevMonthBtn.Click += delegate { ShiftMonth(-1); };
            leftNav.Children.Add(prevYearBtn);
            leftNav.Children.Add(prevMonthBtn);
            DockPanel.SetDock(leftNav, Dock.Left);
            topDock.Children.Add(leftNav);

            StackPanel rightNav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button nextMonthBtn = CreateNavButton("›", "下一月");
            nextMonthBtn.Click += delegate { ShiftMonth(1); };
            Button nextYearBtn = CreateNavButton("»", "下一年");
            nextYearBtn.Margin = new Thickness(4, 0, 0, 0);
            nextYearBtn.Click += delegate { ShiftMonth(12); };
            Button todayBtn = DarkDialogStyle.CreateButton("今天", DarkDialogStyle.AccentBlue, Brushes.White, 54);
            todayBtn.Height = 26;
            todayBtn.Padding = new Thickness(8, 0, 8, 0);
            todayBtn.Margin = new Thickness(8, 0, 0, 0);
            todayBtn.Click += delegate { JumpToToday(); };
            rightNav.Children.Add(nextMonthBtn);
            rightNav.Children.Add(nextYearBtn);
            rightNav.Children.Add(todayBtn);
            DockPanel.SetDock(rightNav, Dock.Right);
            topDock.Children.Add(rightNav);

            StackPanel titleStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _monthTitleText = new TextBlock
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = DarkDialogStyle.PrimaryText,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _lunarYearText = new TextBlock
            {
                FontSize = 11,
                Foreground = LunarMutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            };
            titleStack.Children.Add(_monthTitleText);
            titleStack.Children.Add(_lunarYearText);
            topDock.Children.Add(titleStack);

            topBar.Child = topDock;
            DockPanel.SetDock(topBar, Dock.Top);
            root.Children.Add(topBar);

            // Bottom detail card
            Border detailCard = new Border
            {
                Background = DarkDialogStyle.InputBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 10, 0, 0)
            };

            DockPanel detailDock = new DockPanel { LastChildFill = true };

            // Footer row inside detail card
            DockPanel footerRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 8, 0, 0) };
            Button closeBtn = DarkDialogStyle.CreateButton("关闭", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 64);
            closeBtn.Height = 26;
            closeBtn.Click += delegate { Close(); };
            DockPanel.SetDock(closeBtn, Dock.Right);
            footerRow.Children.Add(closeBtn);

            StackPanel metaStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _dualTodayText = new TextBlock { FontSize = 11, Foreground = LunarMutedBrush };
            _yearCoverageText = new TextBlock { FontSize = 11, Foreground = LunarMutedBrush, Margin = new Thickness(0, 2, 0, 0) };
            metaStack.Children.Add(_dualTodayText);
            metaStack.Children.Add(_yearCoverageText);
            footerRow.Children.Add(metaStack);

            DockPanel.SetDock(footerRow, Dock.Bottom);
            detailDock.Children.Add(footerRow);

            // Detail top info
            DockPanel infoTop = new DockPanel { LastChildFill = true };
            _detailBadgeBorder = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _detailBadgeText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            _detailBadgeBorder.Child = _detailBadgeText;
            DockPanel.SetDock(_detailBadgeBorder, Dock.Right);
            infoTop.Children.Add(_detailBadgeBorder);

            StackPanel dateTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _detailSolarText = new TextBlock
            {
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                Foreground = DarkDialogStyle.PrimaryText
            };
            _detailLunarText = new TextBlock
            {
                FontSize = 12,
                Foreground = DarkDialogStyle.SecondaryText,
                Margin = new Thickness(0, 2, 0, 0)
            };
            dateTexts.Children.Add(_detailSolarText);
            dateTexts.Children.Add(_detailLunarText);
            infoTop.Children.Add(dateTexts);

            DockPanel.SetDock(infoTop, Dock.Top);
            detailDock.Children.Add(infoTop);

            _detailTagsText = new TextBlock
            {
                FontSize = 12,
                Foreground = DarkDialogStyle.PrimaryText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 0)
            };
            detailDock.Children.Add(_detailTagsText);

            detailCard.Child = detailDock;
            DockPanel.SetDock(detailCard, Dock.Bottom);
            root.Children.Add(detailCard);

            // Main calendar grid (weekday header + 6x7 days)
            Grid calendarContainer = new Grid();
            calendarContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            calendarContainer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            for (int c = 0; c < 7; c++)
            {
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock dowText = new TextBlock
                {
                    Text = WeekdayHeaders[c],
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = (c >= 5) ? WeekendBrush : DarkDialogStyle.SecondaryText,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                Grid.SetColumn(dowText, c);
                headerGrid.Children.Add(dowText);
            }
            Grid.SetRow(headerGrid, 0);
            calendarContainer.Children.Add(headerGrid);

            _daysGrid = new Grid();
            for (int c = 0; c < 7; c++)
            {
                _daysGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            for (int r = 0; r < 6; r++)
            {
                _daysGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            }
            Grid.SetRow(_daysGrid, 1);
            calendarContainer.Children.Add(_daysGrid);

            root.Children.Add(calendarContainer);
            Content = root;

            PreviewKeyDown += OnCalendarKeyDown;

            RenderCalendar();
        }

        public void UpdateDeadlines(IList<DeadlineProject> deadlines)
        {
            Dictionary<DateTime, List<string>> map = new Dictionary<DateTime, List<string>>();
            if (deadlines != null)
            {
                for (int i = 0; i < deadlines.Count; i++)
                {
                    DeadlineProject p = deadlines[i];
                    if (p == null || !p.IsEnabled) continue;

                    if (p.Milestones != null && p.Milestones.Count > 0)
                    {
                        for (int j = 0; j < p.Milestones.Count; j++)
                        {
                            DeadlineMilestone m = p.Milestones[j];
                            if (m == null) continue;
                            DateTime d = m.TargetUtc.ToOffset(ChinaOffset).Date;
                            string label = string.IsNullOrWhiteSpace(m.Name) ? p.Title : (p.Title + " · " + m.Name);
                            AddDeadlineLabel(map, d, label);
                        }
                    }
                }
            }
            _deadlineMap = map;
            if (_daysGrid != null)
            {
                RenderCalendar();
            }
        }

        private static void AddDeadlineLabel(Dictionary<DateTime, List<string>> map, DateTime date, string label)
        {
            List<string> list;
            if (!map.TryGetValue(date, out list))
            {
                list = new List<string>();
                map[date] = list;
            }
            if (!list.Contains(label))
            {
                list.Add(label);
            }
        }

        private static DateTime GetTodayChina()
        {
            return DateTimeOffset.UtcNow.ToOffset(ChinaOffset).Date;
        }

        private static Button CreateNavButton(string text, string tooltip)
        {
            Button btn = new Button
            {
                Content = text,
                Width = 28,
                Height = 26,
                Background = DarkDialogStyle.SurfaceBg,
                Foreground = DarkDialogStyle.PrimaryText,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip
            };
            return btn;
        }

        private void ShiftMonth(int deltaMonths)
        {
            DateTime target = new DateTime(_viewYear, _viewMonth, 1).AddMonths(deltaMonths);
            if (target.Year < 1902 || target.Year > 2099) return;
            _viewYear = target.Year;
            _viewMonth = target.Month;
            RenderCalendar();
        }

        private void JumpToToday()
        {
            DateTime todayChina = GetTodayChina();
            _viewYear = todayChina.Year;
            _viewMonth = todayChina.Month;
            _selectedDate = todayChina;
            RenderCalendar();
        }

        private void OnCalendarKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Home)
            {
                JumpToToday();
                e.Handled = true;
            }
            else if (e.Key == Key.PageUp)
            {
                ShiftMonth(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.PageDown)
            {
                ShiftMonth(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)
            {
                int delta = 0;
                if (e.Key == Key.Left) delta = -1;
                else if (e.Key == Key.Right) delta = 1;
                else if (e.Key == Key.Up) delta = -7;
                else if (e.Key == Key.Down) delta = 7;

                DateTime next = _selectedDate.AddDays(delta);
                if (next.Year >= 1902 && next.Year <= 2099)
                {
                    _selectedDate = next;
                    _viewYear = next.Year;
                    _viewMonth = next.Month;
                    RenderCalendar();
                }
                e.Handled = true;
            }
        }

        private void RenderCalendar()
        {
            DateTime todayChina = GetTodayChina();
            DateTime todayUs = DateTime.Now.Date;

            _monthTitleText.Text = string.Format(CultureInfo.InvariantCulture, "{0} 年 {1} 月", _viewYear, _viewMonth);
            CalendarDayInfo midMonth = ChineseCalendarHelper.GetDayInfo(new DateTime(_viewYear, _viewMonth, 15), todayChina, true);
            if (!string.IsNullOrEmpty(midMonth.GanZhiYear))
            {
                _lunarYearText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "农历 {0}{1}年 · {2}",
                    midMonth.GanZhiYear,
                    midMonth.Zodiac,
                    midMonth.LunarMonthText);
            }
            else
            {
                _lunarYearText.Text = string.Empty;
            }

            if (todayUs == todayChina)
            {
                _dualTodayText.Text = string.Format(CultureInfo.InvariantCulture, "今天（中国/美国）：{0:yyyy-MM-dd}", todayChina);
            }
            else
            {
                _dualTodayText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "今天：中国 {0:MM-dd} · 美国 {1:MM-dd}",
                    todayChina,
                    todayUs);
            }

            string builtInRange = HolidayScheduleStore.GetBuiltInYearSummary();
            if (HolidayScheduleStore.HasYearData(_viewYear))
            {
                _yearCoverageText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "法定「休/班」已内置 {0}（支持 holidays.ini 扩展） · 键盘方向键/PgUp/PgDn/Home 快捷切换",
                    builtInRange);
            }
            else
            {
                _yearCoverageText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} 年暂无内置法定「休/班」安排（仍显示农历/节气/传统与公历节日；内置范围 {1}）",
                    _viewYear,
                    builtInRange);
            }

            _daysGrid.Children.Clear();
            List<CalendarDayInfo> cells = ChineseCalendarHelper.BuildMonthGrid(_viewYear, _viewMonth, todayChina);

            for (int i = 0; i < cells.Count; i++)
            {
                CalendarDayInfo info = cells[i];
                Border cellBorder = BuildDayCell(info);
                Grid.SetRow(cellBorder, i / 7);
                Grid.SetColumn(cellBorder, i % 7);
                _daysGrid.Children.Add(cellBorder);
            }

            RenderSelectedDetail(ChineseCalendarHelper.GetDayInfo(_selectedDate, todayChina, true));
        }

        private Border BuildDayCell(CalendarDayInfo info)
        {
            bool isSelected = info.Date == _selectedDate;
            bool hasDeadline = _deadlineMap.ContainsKey(info.Date);

            Brush bg = CellBg;
            Brush borderBrush = DarkDialogStyle.SubtleBorder;
            Thickness borderThickness = new Thickness(1);

            if (isSelected)
            {
                bg = CellSelectedBg;
                borderBrush = SelectedBorderBrush;
                borderThickness = new Thickness(1.5);
            }
            else if (info.IsTodayChina)
            {
                bg = CellTodayBg;
                borderBrush = TodayBorderBrush;
                borderThickness = new Thickness(1.5);
            }
            else if (info.StatutoryKind == StatutoryDayKind.Rest && info.IsCurrentMonth)
            {
                bg = RestCardBg;
            }
            else if (info.StatutoryKind == StatutoryDayKind.Work && info.IsCurrentMonth)
            {
                bg = WorkCardBg;
            }

            Border cell = new Border
            {
                Background = bg,
                BorderBrush = borderBrush,
                BorderThickness = borderThickness,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(2),
                Padding = new Thickness(4, 3, 4, 3),
                Cursor = Cursors.Hand,
                Opacity = info.IsCurrentMonth ? 1.0 : 0.36
            };

            Grid inner = new Grid();

            // Top-right statutory pill: 休 / 班
            if (info.StatutoryKind != StatutoryDayKind.None)
            {
                Border badge = new Border
                {
                    Background = (info.StatutoryKind == StatutoryDayKind.Rest) ? RestBadgeBg : WorkBadgeBg,
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(3, 0, 3, 1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top
                };
                TextBlock badgeText = new TextBlock
                {
                    Text = (info.StatutoryKind == StatutoryDayKind.Rest) ? "休" : "班",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                };
                badge.Child = badgeText;
                inner.Children.Add(badge);
            }

            // Bottom-right subtle deadline dot
            if (hasDeadline)
            {
                Ellipse dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Fill = DeadlineDotBrush,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 1, 1)
                };
                inner.Children.Add(dot);
            }

            StackPanel content = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Brush dayColor = DarkDialogStyle.PrimaryText;
            if (info.IsTodayChina)
            {
                dayColor = new SolidColorBrush(Color.FromRgb(0xBF, 0xDB, 0xFE));
            }
            else if (info.StatutoryKind == StatutoryDayKind.Rest)
            {
                dayColor = new SolidColorBrush(Color.FromRgb(0x6E, 0xE7, 0xB7));
            }
            else if (info.StatutoryKind == StatutoryDayKind.Work)
            {
                dayColor = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A));
            }
            else if (info.IsWeekend)
            {
                dayColor = WeekendBrush;
            }

            TextBlock dayNum = new TextBlock
            {
                Text = info.Date.Day.ToString(CultureInfo.InvariantCulture),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = dayColor,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            content.Children.Add(dayNum);

            Brush subColor = LunarMutedBrush;
            if (info.SubLabelKind == "festival") subColor = FestivalBrush;
            else if (info.SubLabelKind == "term") subColor = SolarTermBrush;

            TextBlock subLabel = new TextBlock
            {
                Text = info.SubLabelText,
                FontSize = 10.5,
                Foreground = subColor,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            content.Children.Add(subLabel);

            inner.Children.Add(content);
            cell.Child = inner;

            // Hover & click feedback
            Brush normalBg = bg;
            DateTime clickedDate = info.Date;
            cell.MouseEnter += delegate
            {
                if (!isSelected && !info.IsTodayChina && info.StatutoryKind == StatutoryDayKind.None)
                {
                    cell.Background = CellHoverBg;
                }
            };
            cell.MouseLeave += delegate
            {
                cell.Background = normalBg;
            };
            cell.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                _selectedDate = clickedDate;
                _viewYear = clickedDate.Year;
                _viewMonth = clickedDate.Month;
                RenderCalendar();
                e.Handled = true;
            };

            return cell;
        }

        private void RenderSelectedDetail(CalendarDayInfo info)
        {
            string weekdayName = ChineseWeekdays[(int)info.Date.DayOfWeek];
            _detailSolarText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "{0:yyyy年M月d日}  {1}",
                info.Date,
                weekdayName) + (info.IsTodayChina ? "  ·  今天" : string.Empty);

            if (!string.IsNullOrEmpty(info.LunarMonthText))
            {
                _detailLunarText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "农历 {0}{1}年 {2}{3}",
                    info.GanZhiYear,
                    info.Zodiac,
                    info.LunarMonthText,
                    info.LunarDayText);
            }
            else
            {
                _detailLunarText.Text = string.Empty;
            }

            if (info.StatutoryKind == StatutoryDayKind.Rest)
            {
                _detailBadgeBorder.Visibility = Visibility.Visible;
                _detailBadgeBorder.Background = RestBadgeBg;
                _detailBadgeText.Text = string.IsNullOrEmpty(info.StatutoryName)
                    ? "法定休假"
                    : ("休 · " + info.StatutoryName);
            }
            else if (info.StatutoryKind == StatutoryDayKind.Work)
            {
                _detailBadgeBorder.Visibility = Visibility.Visible;
                _detailBadgeBorder.Background = WorkBadgeBg;
                _detailBadgeText.Text = string.IsNullOrEmpty(info.StatutoryName)
                    ? "调休补班"
                    : ("班 · " + info.StatutoryName);
            }
            else
            {
                _detailBadgeBorder.Visibility = Visibility.Collapsed;
            }

            List<string> lines = new List<string>();
            if (info.ChinaFestivals.Count > 0)
            {
                lines.Add("节日：" + string.Join(" / ", info.ChinaFestivals.ToArray()));
            }
            if (!string.IsNullOrEmpty(info.SolarTerm))
            {
                lines.Add("节气：" + info.SolarTerm);
            }
            if (info.UsHolidays.Count > 0)
            {
                lines.Add("美国：" + string.Join(" / ", info.UsHolidays.ToArray()));
            }
            List<string> dayDeadlines;
            if (_deadlineMap.TryGetValue(info.Date, out dayDeadlines) && dayDeadlines.Count > 0)
            {
                lines.Add("倒计时：" + string.Join("、", dayDeadlines.ToArray()));
            }

            if (lines.Count > 0)
            {
                _detailTagsText.Text = string.Join("\n", lines.ToArray());
                _detailTagsText.Foreground = (info.UsHolidays.Count > 0 && info.ChinaFestivals.Count == 0 && string.IsNullOrEmpty(info.SolarTerm))
                    ? UsHolidayBrush
                    : DarkDialogStyle.PrimaryText;
            }
            else
            {
                _detailTagsText.Text = info.IsWeekend ? "普通周末 · 无特殊节日" : "普通工作日 · 无特殊节日";
                _detailTagsText.Foreground = LunarMutedBrush;
            }
        }
    }
}
