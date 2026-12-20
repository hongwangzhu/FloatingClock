using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace FloatingClockApp
{
    public sealed class DeadlineManagerWindow : Window
    {
        private static readonly SolidColorBrush SelectedItemBg = new SolidColorBrush(Color.FromRgb(0x25, 0x32, 0x4A));
        private static readonly SolidColorBrush NextCardBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x2A, 0x40));
        private static readonly SolidColorBrush NextCardBorder = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA));
        private static readonly SolidColorBrush TrackLineBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush MutedTextBrush = new SolidColorBrush(Color.FromRgb(0x7E, 0x88, 0x99));
        private static readonly SolidColorBrush BadgeBgBlue = new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8));

        private readonly List<DeadlineProject> _projects;
        private readonly Action<List<DeadlineProject>> _onProjectsChanged;
        private readonly DispatcherTimer _tickTimer;

        private readonly StackPanel _projectListPanel;
        private readonly ScrollViewer _detailScrollViewer;
        private readonly StackPanel _detailPanel;

        private string _selectedProjectId;
        private string _lastRenderedNextMilestoneKey = string.Empty;

        // Live-updated controls in the detail view
        private TextBlock _heroCountdownText;
        private TextBlock _heroStageLabelText;
        private Canvas _timelineCanvas;
        private DeadlineProject _timelineProject;
        private readonly List<Tuple<DeadlineMilestone, TextBlock>> _liveBadgeRefs = new List<Tuple<DeadlineMilestone, TextBlock>>();

        public DeadlineManagerWindow(
            IList<DeadlineProject> initialProjects,
            string initialSelectProjectId,
            Action<List<DeadlineProject>> onProjectsChanged)
        {
            _projects = new List<DeadlineProject>();
            if (initialProjects != null)
            {
                for (int i = 0; i < initialProjects.Count; i++)
                {
                    if (initialProjects[i] != null)
                    {
                        _projects.Add(initialProjects[i].Clone());
                    }
                }
            }
            _selectedProjectId = initialSelectProjectId;
            _onProjectsChanged = onProjectsChanged;

            Title = "日期倒计时 · 时间轴与管理";
            Width = 740;
            Height = 580;
            MinWidth = 640;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = DarkDialogStyle.WindowBg;
            Foreground = DarkDialogStyle.PrimaryText;
            FontFamily = DarkDialogStyle.UiFont;
            FontSize = 12.5;

            Grid rootGrid = new Grid();
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(215) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left sidebar
            Border leftPanel = new Border
            {
                Background = DarkDialogStyle.InputBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(12, 12, 12, 12)
            };

            DockPanel leftDock = new DockPanel { LastChildFill = true };

            Button addBtn = DarkDialogStyle.CreateButton("+ 新建倒计时", DarkDialogStyle.AccentBlue, Brushes.White, 120);
            addBtn.FontWeight = FontWeights.SemiBold;
            addBtn.Margin = new Thickness(0, 0, 0, 10);
            addBtn.Click += delegate { OnCreateNewProject(); };
            DockPanel.SetDock(addBtn, Dock.Top);
            leftDock.Children.Add(addBtn);

            TextBlock hintText = new TextBlock
            {
                Text = "无未到期任务时主悬浮窗自动隐藏倒计时行。",
                Foreground = MutedTextBrush,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 10, 2, 0)
            };
            DockPanel.SetDock(hintText, Dock.Bottom);
            leftDock.Children.Add(hintText);

            ScrollViewer listScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _projectListPanel = new StackPanel();
            listScroll.Content = _projectListPanel;
            leftDock.Children.Add(listScroll);

            leftPanel.Child = leftDock;
            Grid.SetColumn(leftPanel, 0);
            rootGrid.Children.Add(leftPanel);

            // Right detail area
            _detailScrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(20, 16, 20, 18)
            };
            _detailPanel = new StackPanel();
            _detailScrollViewer.Content = _detailPanel;
            Grid.SetColumn(_detailScrollViewer, 1);
            rootGrid.Children.Add(_detailScrollViewer);

            Content = rootGrid;

            EnsureValidSelection();
            RebuildAll();

            _tickTimer = new DispatcherTimer();
            _tickTimer.Interval = TimeSpan.FromSeconds(1);
            _tickTimer.Tick += OnTick;
            _tickTimer.Start();

            PreviewKeyDown += OnWindowKeyDown;
            Closed += delegate
            {
                if (_tickTimer != null)
                {
                    _tickTimer.Stop();
                }
            };
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            DeadlineProject selected = FindSelectedProject();
            if (selected == null) return;

            DeadlineMilestone next = selected.GetNextMilestone(nowUtc);
            string currentKey = next != null
                ? (next.Name + "|" + next.TargetUtc.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture))
                : "EXPIRED";

            if (!string.Equals(currentKey, _lastRenderedNextMilestoneKey, StringComparison.Ordinal))
            {
                RebuildAll();
                return;
            }

            if (next != null && _heroCountdownText != null)
            {
                TimeSpan rem = next.TargetUtc - nowUtc;
                _heroCountdownText.Text = DeadlineHelper.FormatDetailedHero(rem);
                _heroCountdownText.Foreground = GetUrgencyBrush(DeadlineHelper.GetUrgency(rem));
            }

            for (int i = 0; i < _liveBadgeRefs.Count; i++)
            {
                DeadlineMilestone m = _liveBadgeRefs[i].Item1;
                TextBlock badge = _liveBadgeRefs[i].Item2;
                TimeSpan rem = m.TargetUtc - nowUtc;
                badge.Text = DeadlineHelper.FormatMilestoneRightBadge(rem);
                badge.Foreground = GetUrgencyBrush(DeadlineHelper.GetUrgency(rem));
            }
        }

        private void NotifyChanged()
        {
            if (_onProjectsChanged == null) return;
            List<DeadlineProject> snapshot = new List<DeadlineProject>();
            for (int i = 0; i < _projects.Count; i++)
            {
                snapshot.Add(_projects[i].Clone());
            }
            _onProjectsChanged(snapshot);
        }

        private DeadlineProject FindSelectedProject()
        {
            if (string.IsNullOrEmpty(_selectedProjectId)) return null;
            for (int i = 0; i < _projects.Count; i++)
            {
                if (string.Equals(_projects[i].Id, _selectedProjectId, StringComparison.OrdinalIgnoreCase))
                {
                    return _projects[i];
                }
            }
            return null;
        }

        private void EnsureValidSelection()
        {
            if (FindSelectedProject() != null) return;

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            ActiveDeadlineSelection primary = DeadlineHelper.SelectPrimaryActive(_projects, nowUtc);
            if (primary != null && primary.Project != null)
            {
                _selectedProjectId = primary.Project.Id;
                return;
            }

            if (_projects.Count > 0)
            {
                _selectedProjectId = _projects[0].Id;
            }
            else
            {
                _selectedProjectId = null;
            }
        }

        private void RebuildAll()
        {
            EnsureValidSelection();
            RebuildProjectList();
            RebuildDetailPanel();
        }

        private void RebuildProjectList()
        {
            _projectListPanel.Children.Clear();
            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;

            List<DeadlineProject> activeList = new List<DeadlineProject>();
            List<DeadlineProject> endedList = new List<DeadlineProject>();

            for (int i = 0; i < _projects.Count; i++)
            {
                DeadlineProject p = _projects[i];
                if (p.HasUpcomingMilestone(nowUtc))
                {
                    activeList.Add(p);
                }
                else
                {
                    endedList.Add(p);
                }
            }

            activeList.Sort(delegate(DeadlineProject a, DeadlineProject b)
            {
                if (a.IsPinned != b.IsPinned) return a.IsPinned ? -1 : 1;
                DeadlineMilestone ma = a.GetNextMilestone(nowUtc);
                DeadlineMilestone mb = b.GetNextMilestone(nowUtc);
                if (ma == null && mb == null) return 0;
                if (ma == null) return 1;
                if (mb == null) return -1;
                return ma.TargetUtc.CompareTo(mb.TargetUtc);
            });

            if (activeList.Count > 0)
            {
                _projectListPanel.Children.Add(CreateSidebarSectionLabel("进行中"));
                for (int i = 0; i < activeList.Count; i++)
                {
                    _projectListPanel.Children.Add(CreateProjectListItem(activeList[i], nowUtc, false));
                }
            }

            if (endedList.Count > 0)
            {
                _projectListPanel.Children.Add(CreateSidebarSectionLabel("已结束"));
                for (int i = 0; i < endedList.Count; i++)
                {
                    _projectListPanel.Children.Add(CreateProjectListItem(endedList[i], nowUtc, true));
                }
            }

            if (_projects.Count == 0)
            {
                _projectListPanel.Children.Add(new TextBlock
                {
                    Text = "还没有倒计时项目",
                    Foreground = MutedTextBrush,
                    FontSize = 11.5,
                    Margin = new Thickness(4, 12, 4, 0)
                });
            }
        }

        private static TextBlock CreateSidebarSectionLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = MutedTextBrush,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(4, 6, 0, 5)
            };
        }

        private Border CreateProjectListItem(DeadlineProject proj, DateTimeOffset nowUtc, bool isEnded)
        {
            bool isSelected = string.Equals(proj.Id, _selectedProjectId, StringComparison.OrdinalIgnoreCase);

            Border card = new Border
            {
                Background = isSelected ? SelectedItemBg : DarkDialogStyle.SurfaceBg,
                BorderBrush = isSelected ? NextCardBorder : DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };

            StackPanel stack = new StackPanel();

            string titlePrefix = proj.IsPinned ? "📌 " : string.Empty;
            TextBlock titleText = new TextBlock
            {
                Text = titlePrefix + proj.Title,
                Foreground = isEnded ? DarkDialogStyle.SecondaryText : DarkDialogStyle.PrimaryText,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(titleText);

            DockPanel subRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DeadlineMilestone next = proj.GetNextMilestone(nowUtc);

            TextBlock rightBadge = new TextBlock
            {
                FontFamily = DarkDialogStyle.MonoFont,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 0, 0, 0)
            };
            DockPanel.SetDock(rightBadge, Dock.Right);

            TextBlock stageText = new TextBlock
            {
                FontSize = 11,
                Foreground = MutedTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            if (next != null)
            {
                TimeSpan rem = next.TargetUtc - nowUtc;
                rightBadge.Text = DeadlineHelper.FormatCompactBar(rem);
                rightBadge.Foreground = GetUrgencyBrush(DeadlineHelper.GetUrgency(rem));
                stageText.Text = next.Name;
            }
            else
            {
                rightBadge.Text = "已结束";
                rightBadge.Foreground = MutedTextBrush;
                stageText.Text = string.Format(CultureInfo.InvariantCulture, "共 {0} 个阶段", proj.Milestones.Count);
            }

            subRow.Children.Add(rightBadge);
            subRow.Children.Add(stageText);
            stack.Children.Add(subRow);

            card.Child = stack;

            string captureId = proj.Id;
            card.MouseLeftButtonDown += delegate
            {
                _selectedProjectId = captureId;
                RebuildAll();
            };

            return card;
        }

        private void RebuildDetailPanel()
        {
            _detailPanel.Children.Clear();
            _liveBadgeRefs.Clear();
            _heroCountdownText = null;
            _heroStageLabelText = null;
            _timelineCanvas = null;
            _timelineProject = null;

            DeadlineProject proj = FindSelectedProject();
            if (proj == null)
            {
                _lastRenderedNextMilestoneKey = string.Empty;
                BuildEmptyState();
                return;
            }

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            proj.SortMilestones();
            DeadlineMilestone next = proj.GetNextMilestone(nowUtc);
            _lastRenderedNextMilestoneKey = next != null
                ? (next.Name + "|" + next.TargetUtc.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture))
                : "EXPIRED";

            // 1. Header with title & action buttons
            DockPanel headerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };

            StackPanel actionBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(12, 2, 0, 0)
            };

            Button pinBtn = DarkDialogStyle.CreateButton(
                proj.IsPinned ? "取消置顶" : "📌 置顶主窗",
                proj.IsPinned ? SelectedItemBg : DarkDialogStyle.SurfaceBg,
                proj.IsPinned ? NextCardBorder : DarkDialogStyle.PrimaryText,
                76);
            pinBtn.Padding = new Thickness(9, 4, 9, 4);
            pinBtn.FontSize = 11.5;
            pinBtn.Margin = new Thickness(0, 0, 6, 0);
            pinBtn.Click += delegate { OnTogglePin(proj); };
            actionBtns.Children.Add(pinBtn);

            Button editBtn = DarkDialogStyle.CreateButton("编辑", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 52);
            editBtn.Padding = new Thickness(9, 4, 9, 4);
            editBtn.FontSize = 11.5;
            editBtn.Margin = new Thickness(0, 0, 6, 0);
            editBtn.Click += delegate { OnEditProject(proj); };
            actionBtns.Children.Add(editBtn);

            Button deleteBtn = DarkDialogStyle.CreateButton("删除", DarkDialogStyle.SurfaceBg, DarkDialogStyle.AccentRed, 52);
            deleteBtn.Padding = new Thickness(9, 4, 9, 4);
            deleteBtn.FontSize = 11.5;
            deleteBtn.Click += delegate { OnDeleteProject(proj); };
            actionBtns.Children.Add(deleteBtn);

            DockPanel.SetDock(actionBtns, Dock.Right);
            headerRow.Children.Add(actionBtns);

            StackPanel titleStack = new StackPanel();
            TextBlock bigTitle = new TextBlock
            {
                Text = proj.Title,
                FontSize = 23,
                FontWeight = FontWeights.Bold,
                Foreground = DarkDialogStyle.PrimaryText,
                TextWrapping = TextWrapping.Wrap
            };
            titleStack.Children.Add(bigTitle);

            if (!string.IsNullOrWhiteSpace(proj.Subtitle))
            {
                titleStack.Children.Add(new TextBlock
                {
                    Text = proj.Subtitle,
                    FontSize = 13,
                    Foreground = DarkDialogStyle.SecondaryText,
                    Margin = new Thickness(0, 3, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            if (!string.IsNullOrWhiteSpace(proj.Venue))
            {
                titleStack.Children.Add(new TextBlock
                {
                    Text = "VENUE · " + proj.Venue,
                    FontSize = 11.5,
                    Foreground = MutedTextBrush,
                    Margin = new Thickness(0, 5, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            headerRow.Children.Add(titleStack);
            _detailPanel.Children.Add(headerRow);

            // 2. Hero Countdown Card (NEXT DEADLINE IN)
            Border heroCard = new Border
            {
                Background = DarkDialogStyle.InputBg,
                BorderBrush = next != null ? DarkDialogStyle.BorderBrush : DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 12, 0, 16)
            };

            StackPanel heroStack = new StackPanel();
            if (next != null)
            {
                TimeSpan rem = next.TargetUtc - nowUtc;
                DeadlineUrgency urgency = DeadlineHelper.GetUrgency(rem);

                _heroStageLabelText = new TextBlock
                {
                    Text = "NEXT DEADLINE IN  ·  " + next.Name,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = DarkDialogStyle.SecondaryText
                };
                heroStack.Children.Add(_heroStageLabelText);

                _heroCountdownText = new TextBlock
                {
                    Text = DeadlineHelper.FormatDetailedHero(rem),
                    FontFamily = DarkDialogStyle.MonoFont,
                    FontSize = 31,
                    FontWeight = FontWeights.Bold,
                    Foreground = GetUrgencyBrush(urgency),
                    Margin = new Thickness(0, 6, 0, 6)
                };
                heroStack.Children.Add(_heroCountdownText);

                string tzLine = string.Format(
                    CultureInfo.InvariantCulture,
                    "美西/本地: {0}    ·    北京: {1}",
                    DeadlineHelper.FormatLocalTimestamp(next.TargetUtc),
                    DeadlineHelper.FormatBeijingTimestamp(next.TargetUtc));
                if (next.SourceTimeZone != DeadlineTimeZoneKind.Local &&
                    next.SourceTimeZone != DeadlineTimeZoneKind.Beijing)
                {
                    tzLine += string.Format(
                        CultureInfo.InvariantCulture,
                        "    ·    {0}: {1}",
                        DeadlineHelper.FormatTimeZoneShortTag(next.SourceTimeZone),
                        DeadlineHelper.FormatSourceTimestamp(next.TargetUtc, next.SourceTimeZone));
                }

                heroStack.Children.Add(new TextBlock
                {
                    Text = tzLine,
                    FontSize = 11.5,
                    Foreground = MutedTextBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                heroStack.Children.Add(new TextBlock
                {
                    Text = "STATUS",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = MutedTextBrush
                });
                heroStack.Children.Add(new TextBlock
                {
                    Text = "全部阶段已结束",
                    FontSize = 22,
                    FontWeight = FontWeights.Bold,
                    Foreground = MutedTextBrush,
                    Margin = new Thickness(0, 6, 0, 4)
                });
                heroStack.Children.Add(new TextBlock
                {
                    Text = "此项目已自动从主悬浮窗隐藏，你仍可在此查看历史节点或删除。",
                    FontSize = 11.5,
                    Foreground = MutedTextBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }

            heroCard.Child = heroStack;
            _detailPanel.Children.Add(heroCard);

            // 3. Visual Timeline (IMPORTANT DEADLINES)
            if (proj.Milestones != null && proj.Milestones.Count > 0)
            {
                _detailPanel.Children.Add(new TextBlock
                {
                    Text = "IMPORTANT DEADLINES",
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = DarkDialogStyle.SecondaryText,
                    Margin = new Thickness(2, 0, 0, 8)
                });

                Border timelineWrap = new Border
                {
                    Background = DarkDialogStyle.SurfaceBg,
                    BorderBrush = DarkDialogStyle.SubtleBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 14)
                };

                _timelineProject = proj;
                _timelineCanvas = new Canvas { Height = 58, ClipToBounds = false };
                _timelineCanvas.SizeChanged += delegate { RenderTimeline(); };
                timelineWrap.Child = _timelineCanvas;
                _detailPanel.Children.Add(timelineWrap);

                // Trigger initial render once layout width is available
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate()
                {
                    RenderTimeline();
                }));

                // 4. Milestone Cards
                for (int i = 0; i < proj.Milestones.Count; i++)
                {
                    DeadlineMilestone m = proj.Milestones[i];
                    bool isNext = object.ReferenceEquals(m, next);
                    _detailPanel.Children.Add(CreateMilestoneCard(m, isNext, nowUtc));
                }
            }
        }

        private Border CreateMilestoneCard(DeadlineMilestone m, bool isNext, DateTimeOffset nowUtc)
        {
            TimeSpan rem = m.TargetUtc - nowUtc;
            bool isExpired = rem <= TimeSpan.Zero;

            Border card = new Border
            {
                Background = isNext ? NextCardBg : DarkDialogStyle.SurfaceBg,
                BorderBrush = isNext ? NextCardBorder : DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(isNext ? 1.5 : 1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Opacity = isExpired ? 0.58 : 1.0
            };

            DockPanel dock = new DockPanel();

            TextBlock rightBadge = new TextBlock
            {
                Text = DeadlineHelper.FormatMilestoneRightBadge(rem),
                FontFamily = DarkDialogStyle.MonoFont,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = GetUrgencyBrush(DeadlineHelper.GetUrgency(rem)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            DockPanel.SetDock(rightBadge, Dock.Right);
            dock.Children.Add(rightBadge);
            _liveBadgeRefs.Add(new Tuple<DeadlineMilestone, TextBlock>(m, rightBadge));

            StackPanel leftStack = new StackPanel();

            StackPanel nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameRow.Children.Add(new TextBlock
            {
                Text = m.Name,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = isExpired ? DarkDialogStyle.SecondaryText : DarkDialogStyle.PrimaryText,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (isNext)
            {
                Border nextPill = new Border
                {
                    Background = BadgeBgBlue,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                nextPill.Child = new TextBlock
                {
                    Text = "NEXT",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                };
                nameRow.Children.Add(nextPill);
            }
            leftStack.Children.Add(nameRow);

            string detailTime = string.Format(
                CultureInfo.InvariantCulture,
                "美西/本地 {0}  ·  北京 {1}",
                DeadlineHelper.FormatLocalTimestamp(m.TargetUtc),
                DeadlineHelper.FormatBeijingTimestamp(m.TargetUtc));
            if (m.SourceTimeZone != DeadlineTimeZoneKind.Local &&
                m.SourceTimeZone != DeadlineTimeZoneKind.Beijing)
            {
                detailTime += string.Format(
                    CultureInfo.InvariantCulture,
                    "  ·  {0} {1}",
                    DeadlineHelper.FormatTimeZoneShortTag(m.SourceTimeZone),
                    DeadlineHelper.FormatSourceTimestamp(m.TargetUtc, m.SourceTimeZone));
            }

            leftStack.Children.Add(new TextBlock
            {
                Text = detailTime,
                FontSize = 11.5,
                Foreground = MutedTextBrush,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });

            dock.Children.Add(leftStack);
            card.Child = dock;
            return card;
        }

        private void RenderTimeline()
        {
            if (_timelineCanvas == null || _timelineProject == null || _timelineProject.Milestones.Count == 0)
            {
                return;
            }

            double width = _timelineCanvas.ActualWidth;
            if (width < 80) return;

            _timelineCanvas.Children.Clear();

            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
            List<DeadlineMilestone> sorted = _timelineProject.Milestones;
            DeadlineMilestone next = _timelineProject.GetNextMilestone(nowUtc);

            DateTimeOffset firstTime = sorted[0].TargetUtc < nowUtc ? sorted[0].TargetUtc : nowUtc;
            DateTimeOffset lastTime = sorted[sorted.Count - 1].TargetUtc > nowUtc ? sorted[sorted.Count - 1].TargetUtc : nowUtc;
            double totalSpanSeconds = Math.Max(1.0, (lastTime - firstTime).TotalSeconds);

            double padX = 14.0;
            double usableW = Math.Max(40.0, width - padX * 2.0);
            double trackY = 28.0;

            // Main horizontal track
            Line track = new Line
            {
                X1 = padX,
                Y1 = trackY,
                X2 = width - padX,
                Y2 = trackY,
                Stroke = TrackLineBrush,
                StrokeThickness = 3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _timelineCanvas.Children.Add(track);

            // Compute raw positions for NOW + milestones
            double nowRatio = (nowUtc - firstTime).TotalSeconds / totalSpanSeconds;
            double nowX = padX + nowRatio * usableW;

            // Progress line up to NOW
            if (nowX > padX)
            {
                Line elapsedLine = new Line
                {
                    X1 = padX,
                    Y1 = trackY,
                    X2 = nowX,
                    Y2 = trackY,
                    Stroke = DarkDialogStyle.AccentAmber,
                    StrokeThickness = 3,
                    StrokeStartLineCap = PenLineCap.Round
                };
                _timelineCanvas.Children.Add(elapsedLine);
            }

            // Compute milestone X positions with minimal anti-overlap spacing
            double[] msX = new double[sorted.Count];
            for (int i = 0; i < sorted.Count; i++)
            {
                double ratio = (sorted[i].TargetUtc - firstTime).TotalSeconds / totalSpanSeconds;
                msX[i] = padX + ratio * usableW;
            }
            double minGap = 15.0;
            for (int i = 1; i < msX.Length; i++)
            {
                if (msX[i] - msX[i - 1] < minGap)
                {
                    msX[i] = Math.Min(width - padX, msX[i - 1] + minGap);
                }
            }

            // Draw milestone dots
            for (int i = 0; i < sorted.Count; i++)
            {
                DeadlineMilestone m = sorted[i];
                bool isExpired = m.TargetUtc <= nowUtc;
                bool isNext = object.ReferenceEquals(m, next);

                double diameter = isNext ? 12.0 : 9.0;
                Ellipse dot = new Ellipse
                {
                    Width = diameter,
                    Height = diameter,
                    Fill = isExpired ? MutedTextBrush : DarkDialogStyle.SurfaceBg,
                    Stroke = isExpired ? MutedTextBrush : (isNext ? DarkDialogStyle.AccentGreen : NextCardBorder),
                    StrokeThickness = isNext ? 2.5 : 2.0,
                    ToolTip = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}\n美西/本地: {1}\n北京: {2} ({3})",
                        m.Name,
                        DeadlineHelper.FormatLocalTimestamp(m.TargetUtc),
                        DeadlineHelper.FormatBeijingTimestamp(m.TargetUtc),
                        DeadlineHelper.FormatMilestoneRightBadge(m.TargetUtc - nowUtc))
                };
                Canvas.SetLeft(dot, msX[i] - diameter / 2.0);
                Canvas.SetTop(dot, trackY - diameter / 2.0);
                _timelineCanvas.Children.Add(dot);
            }

            // Draw NOW marker on top
            double nowDia = 14.0;
            Ellipse nowDot = new Ellipse
            {
                Width = nowDia,
                Height = nowDia,
                Fill = DarkDialogStyle.SurfaceBg,
                Stroke = DarkDialogStyle.AccentAmber,
                StrokeThickness = 3,
                ToolTip = "当前时间: " + DeadlineHelper.FormatLocalTimestamp(nowUtc)
            };
            Canvas.SetLeft(nowDot, nowX - nowDia / 2.0);
            Canvas.SetTop(nowDot, trackY - nowDia / 2.0);
            _timelineCanvas.Children.Add(nowDot);

            TextBlock nowLabel = new TextBlock
            {
                Text = "NOW",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = DarkDialogStyle.AccentAmber
            };
            double nowLabelLeft = Math.Max(0, Math.Min(width - 30, nowX - 13));
            Canvas.SetLeft(nowLabel, nowLabelLeft);
            Canvas.SetTop(nowLabel, 3);
            _timelineCanvas.Children.Add(nowLabel);

            // Bottom start & end date labels
            TextBlock startLabel = new TextBlock
            {
                Text = TimeZoneInfo.ConvertTime(firstTime, TimeZoneInfo.Local).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                FontSize = 10.5,
                FontFamily = DarkDialogStyle.MonoFont,
                Foreground = MutedTextBrush
            };
            Canvas.SetLeft(startLabel, 2);
            Canvas.SetTop(startLabel, 41);
            _timelineCanvas.Children.Add(startLabel);

            TextBlock endLabel = new TextBlock
            {
                Text = TimeZoneInfo.ConvertTime(lastTime, TimeZoneInfo.Local).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                FontSize = 10.5,
                FontFamily = DarkDialogStyle.MonoFont,
                Foreground = MutedTextBrush
            };
            Canvas.SetRight(endLabel, 2);
            Canvas.SetTop(endLabel, 41);
            _timelineCanvas.Children.Add(endLabel);
        }

        private void BuildEmptyState()
        {
            Border emptyCard = new Border
            {
                Background = DarkDialogStyle.SurfaceBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(24, 34, 24, 34),
                Margin = new Thickness(0, 30, 0, 0)
            };

            StackPanel stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = "暂无日期倒计时",
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = DarkDialogStyle.PrimaryText,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = "支持学术会议多阶段节点（如 Abstract → Paper → Decision）或单日倒计时。\n支持 AoE (UTC-12)、美西本地与北京时间自动换算。",
                FontSize = 12,
                Foreground = DarkDialogStyle.SecondaryText,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 18)
            });

            Button createBtn = DarkDialogStyle.CreateButton("+ 创建第一个倒计时", DarkDialogStyle.AccentBlue, Brushes.White, 150);
            createBtn.FontWeight = FontWeights.SemiBold;
            createBtn.HorizontalAlignment = HorizontalAlignment.Center;
            createBtn.Click += delegate { OnCreateNewProject(); };
            stack.Children.Add(createBtn);

            emptyCard.Child = stack;
            _detailPanel.Children.Add(emptyCard);
        }

        private void OnCreateNewProject()
        {
            DeadlineEditorWindow editor = new DeadlineEditorWindow(null);
            editor.Owner = this;
            bool? accepted = editor.ShowDialog();
            if (accepted != true || editor.ResultProject == null) return;

            DeadlineProject created = editor.ResultProject;
            if (created.IsPinned)
            {
                ClearOtherPins(created.Id);
            }
            _projects.Add(created);
            _selectedProjectId = created.Id;
            NotifyChanged();
            RebuildAll();
        }

        private void OnEditProject(DeadlineProject target)
        {
            DeadlineEditorWindow editor = new DeadlineEditorWindow(target);
            editor.Owner = this;
            bool? accepted = editor.ShowDialog();
            if (accepted != true || editor.ResultProject == null) return;

            DeadlineProject updated = editor.ResultProject;
            if (updated.IsPinned)
            {
                ClearOtherPins(updated.Id);
            }

            for (int i = 0; i < _projects.Count; i++)
            {
                if (string.Equals(_projects[i].Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _projects[i] = updated;
                    break;
                }
            }
            _selectedProjectId = updated.Id;
            NotifyChanged();
            RebuildAll();
        }

        private void OnTogglePin(DeadlineProject target)
        {
            bool newPin = !target.IsPinned;
            if (newPin)
            {
                ClearOtherPins(target.Id);
            }
            target.IsPinned = newPin;
            NotifyChanged();
            RebuildAll();
        }

        private void ClearOtherPins(string keepProjectId)
        {
            for (int i = 0; i < _projects.Count; i++)
            {
                if (!string.Equals(_projects[i].Id, keepProjectId, StringComparison.OrdinalIgnoreCase))
                {
                    _projects[i].IsPinned = false;
                }
            }
        }

        private void OnDeleteProject(DeadlineProject target)
        {
            MessageBoxResult res = MessageBox.Show(
                this,
                string.Format(CultureInfo.InvariantCulture, "确定删除倒计时项目「{0}」吗？", target.Title),
                "确认删除",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;

            for (int i = 0; i < _projects.Count; i++)
            {
                if (string.Equals(_projects[i].Id, target.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _projects.RemoveAt(i);
                    break;
                }
            }
            _selectedProjectId = null;
            NotifyChanged();
            RebuildAll();
        }

        internal static Brush GetUrgencyBrush(DeadlineUrgency urgency)
        {
            if (urgency == DeadlineUrgency.Critical) return DarkDialogStyle.AccentRed;
            if (urgency == DeadlineUrgency.Warning) return DarkDialogStyle.AccentAmber;
            if (urgency == DeadlineUrgency.Normal) return DarkDialogStyle.AccentGreen;
            return MutedTextBrush;
        }
    }

    public sealed class DeadlineEditorWindow : Window
    {
        private sealed class TimeZoneOption
        {
            public DeadlineTimeZoneKind Kind { get; set; }
            public string Label { get; set; }

            public override string ToString()
            {
                return Label;
            }
        }

        private sealed class MilestoneRowEditor
        {
            public Border RootBorder { get; set; }
            public TextBox NameBox { get; set; }
            public DatePicker DatePicker { get; set; }
            public TextBox TimeBox { get; set; }
            public ComboBox ZoneCombo { get; set; }
            public TextBlock PreviewText { get; set; }
        }

        private readonly string _editingId;
        private readonly bool _editingEnabled;
        private readonly TextBox _titleBox;
        private readonly TextBox _subtitleBox;
        private readonly TextBox _venueBox;
        private readonly CheckBox _pinCheck;
        private readonly StackPanel _milestonesStack;
        private readonly List<MilestoneRowEditor> _rows = new List<MilestoneRowEditor>();

        public DeadlineProject ResultProject { get; private set; }

        public DeadlineEditorWindow(DeadlineProject existing)
        {
            bool isEdit = existing != null;
            _editingId = isEdit ? existing.Id : Guid.NewGuid().ToString("N");
            _editingEnabled = isEdit ? existing.IsEnabled : true;

            Title = isEdit ? "编辑倒计时项目" : "新建倒计时项目";
            Width = 665;
            SizeToContent = SizeToContent.Height;
            MaxHeight = 700;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = DarkDialogStyle.WindowBg;
            Foreground = DarkDialogStyle.PrimaryText;
            FontFamily = DarkDialogStyle.UiFont;
            FontSize = 12.5;

            StackPanel root = new StackPanel { Margin = new Thickness(16) };

            // Section 1: Project metadata
            root.Children.Add(CreateSectionTitle("1. 项目信息"));
            Border infoCard = new Border
            {
                Background = DarkDialogStyle.SurfaceBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10)
            };

            Grid infoGrid = new Grid();
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddFormLabel(infoGrid, 0, "项目名称 *");
            _titleBox = CreateInputBox(isEdit ? existing.Title : string.Empty, false);
            _titleBox.ToolTip = "例如：ICML 2027、ACL 2027、论文开题";
            Grid.SetRow(_titleBox, 0);
            Grid.SetColumn(_titleBox, 1);
            infoGrid.Children.Add(_titleBox);

            AddFormLabel(infoGrid, 1, "副标题");
            _subtitleBox = CreateInputBox(isEdit ? existing.Subtitle : string.Empty, false);
            _subtitleBox.Margin = new Thickness(0, 6, 0, 0);
            _subtitleBox.ToolTip = "可选，例如：International Conference on Machine Learning";
            Grid.SetRow(_subtitleBox, 1);
            Grid.SetColumn(_subtitleBox, 1);
            infoGrid.Children.Add(_subtitleBox);

            AddFormLabel(infoGrid, 2, "地点/备注");
            _venueBox = CreateInputBox(isEdit ? existing.Venue : string.Empty, false);
            _venueBox.Margin = new Thickness(0, 6, 0, 0);
            _venueBox.ToolTip = "可选，例如：Rio de Janeiro, Brazil";
            Grid.SetRow(_venueBox, 2);
            Grid.SetColumn(_venueBox, 1);
            infoGrid.Children.Add(_venueBox);

            _pinCheck = new CheckBox
            {
                Content = "置顶显示到主悬浮窗（不勾选则自动显示全局最近截止的项目）",
                IsChecked = isEdit ? existing.IsPinned : false,
                Foreground = DarkDialogStyle.SecondaryText,
                FontSize = 11.5,
                Margin = new Thickness(0, 8, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(_pinCheck, 3);
            Grid.SetColumn(_pinCheck, 1);
            infoGrid.Children.Add(_pinCheck);

            infoCard.Child = infoGrid;
            root.Children.Add(infoCard);

            // Section 2: Milestones
            root.Children.Add(CreateSectionTitle("2. 截止日期节点（单节点或多阶段，保存时自动按时间排序）"));

            // Quick-add stage buttons
            WrapPanel quickBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] stagePresets = new string[]
            {
                "Abstract Submission",
                "Paper Submission",
                "Rebuttal",
                "Final Decisions",
                "Conference Opening"
            };
            string[] stageLabels = new string[]
            {
                "+ Abstract",
                "+ Paper",
                "+ Rebuttal",
                "+ Decision",
                "+ Conference"
            };
            for (int i = 0; i < stagePresets.Length; i++)
            {
                string presetName = stagePresets[i];
                Button pill = DarkDialogStyle.CreateButton(stageLabels[i], DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 68);
                pill.Padding = new Thickness(8, 3, 8, 3);
                pill.Margin = new Thickness(0, 0, 6, 4);
                pill.FontSize = 11.5;
                pill.Click += delegate
                {
                    AddMilestoneRow(presetName, SuggestNextDate(), "23:59", DeadlineTimeZoneKind.AoE);
                };
                quickBar.Children.Add(pill);
            }

            Button addCustomBtn = DarkDialogStyle.CreateButton("+ 自定义节点", DarkDialogStyle.InputBg, DarkDialogStyle.AccentGreen, 86);
            addCustomBtn.Padding = new Thickness(8, 3, 8, 3);
            addCustomBtn.Margin = new Thickness(0, 0, 0, 4);
            addCustomBtn.FontSize = 11.5;
            addCustomBtn.Click += delegate
            {
                AddMilestoneRow(string.Empty, SuggestNextDate(), "23:59", DeadlineTimeZoneKind.AoE);
            };
            quickBar.Children.Add(addCustomBtn);
            root.Children.Add(quickBar);

            ScrollViewer msScroll = new ScrollViewer
            {
                MaxHeight = 290,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _milestonesStack = new StackPanel();
            msScroll.Content = _milestonesStack;
            root.Children.Add(msScroll);

            // Populate initial rows
            if (isEdit && existing.Milestones != null && existing.Milestones.Count > 0)
            {
                existing.SortMilestones();
                for (int i = 0; i < existing.Milestones.Count; i++)
                {
                    DeadlineMilestone m = existing.Milestones[i];
                    DateTimeOffset srcTime = DeadlineHelper.ToSourceZoneTime(m.TargetUtc, m.SourceTimeZone);
                    AddMilestoneRow(
                        m.Name,
                        srcTime.Date,
                        srcTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                        m.SourceTimeZone);
                }
            }
            else
            {
                AddMilestoneRow("截止日期", DateTime.Today.AddDays(30), "23:59", DeadlineTimeZoneKind.AoE);
            }

            // Footer buttons
            StackPanel footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            Button cancelBtn = DarkDialogStyle.CreateButton("取消", DarkDialogStyle.SurfaceBg, DarkDialogStyle.PrimaryText, 74);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate
            {
                DialogResult = false;
                Close();
            };
            footer.Children.Add(cancelBtn);

            Button saveBtn = DarkDialogStyle.CreateButton("保存项目", DarkDialogStyle.AccentBlue, Brushes.White, 92);
            saveBtn.FontWeight = FontWeights.SemiBold;
            saveBtn.IsDefault = true;
            saveBtn.Click += delegate { OnSave(); };
            footer.Children.Add(saveBtn);

            root.Children.Add(footer);
            Content = root;

            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    DialogResult = false;
                    Close();
                    e.Handled = true;
                }
            };
        }

        private DateTime SuggestNextDate()
        {
            if (_rows.Count > 0)
            {
                DateTime? last = _rows[_rows.Count - 1].DatePicker.SelectedDate;
                if (last.HasValue)
                {
                    return last.Value.AddDays(7);
                }
            }
            return DateTime.Today.AddDays(30);
        }

        private void AddMilestoneRow(string name, DateTime date, string timeText, DeadlineTimeZoneKind zone)
        {
            Border rowCard = new Border
            {
                Background = DarkDialogStyle.SurfaceBg,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            StackPanel outer = new StackPanel();
            Grid topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(172) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

            TextBox nameBox = CreateInputBox(name ?? string.Empty, false);
            nameBox.Margin = new Thickness(0, 0, 6, 0);
            nameBox.ToolTip = "阶段名称，如 Abstract Submission";
            Grid.SetColumn(nameBox, 0);
            topGrid.Children.Add(nameBox);

            DatePicker dp = new DatePicker
            {
                SelectedDate = date,
                SelectedDateFormat = DatePickerFormat.Short,
                Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27)),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Height = 27
            };
            Grid.SetColumn(dp, 1);
            topGrid.Children.Add(dp);

            TextBox timeBox = CreateInputBox(string.IsNullOrEmpty(timeText) ? "23:59" : timeText, true);
            timeBox.Margin = new Thickness(0, 0, 6, 0);
            timeBox.ToolTip = "时间 (HH:mm)，如 23:59";
            Grid.SetColumn(timeBox, 2);
            topGrid.Children.Add(timeBox);

            ComboBox zoneCombo = new ComboBox
            {
                Height = 27,
                VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27)),
                Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 6, 0)
            };
            DeadlineTimeZoneKind[] allZones = DeadlineHelper.GetAllTimeZones();
            int selIdx = 0;
            for (int i = 0; i < allZones.Length; i++)
            {
                DeadlineTimeZoneKind z = allZones[i];
                zoneCombo.Items.Add(new TimeZoneOption
                {
                    Kind = z,
                    Label = DeadlineHelper.FormatTimeZoneLabel(z)
                });
                if (z == zone) selIdx = i;
            }
            zoneCombo.SelectedIndex = selIdx;
            Grid.SetColumn(zoneCombo, 3);
            topGrid.Children.Add(zoneCombo);

            Button removeBtn = DarkDialogStyle.CreateButton("×", DarkDialogStyle.InputBg, DarkDialogStyle.AccentRed, 26);
            removeBtn.Padding = new Thickness(0, 2, 0, 2);
            removeBtn.Height = 27;
            removeBtn.ToolTip = "删除此节点";
            Grid.SetColumn(removeBtn, 4);
            topGrid.Children.Add(removeBtn);

            outer.Children.Add(topGrid);

            TextBlock previewText = new TextBlock
            {
                FontSize = 11,
                Foreground = DarkDialogStyle.SecondaryText,
                Margin = new Thickness(2, 5, 0, 0)
            };
            outer.Children.Add(previewText);

            rowCard.Child = outer;

            MilestoneRowEditor row = new MilestoneRowEditor
            {
                RootBorder = rowCard,
                NameBox = nameBox,
                DatePicker = dp,
                TimeBox = timeBox,
                ZoneCombo = zoneCombo,
                PreviewText = previewText
            };

            dp.SelectedDateChanged += delegate { UpdateRowPreview(row); };
            timeBox.TextChanged += delegate { UpdateRowPreview(row); };
            zoneCombo.SelectionChanged += delegate { UpdateRowPreview(row); };
            removeBtn.Click += delegate
            {
                if (_rows.Count <= 1)
                {
                    MessageBox.Show(this, "至少保留 1 个截止节点。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _rows.Remove(row);
                _milestonesStack.Children.Remove(rowCard);
            };

            _rows.Add(row);
            _milestonesStack.Children.Add(rowCard);
            UpdateRowPreview(row);
        }

        private static void UpdateRowPreview(MilestoneRowEditor row)
        {
            DateTimeOffset targetUtc;
            string error;
            if (!TryBuildRowTargetUtc(row, out targetUtc, out error))
            {
                row.PreviewText.Text = error;
                row.PreviewText.Foreground = DarkDialogStyle.AccentRed;
                return;
            }

            row.PreviewText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "换算结果 → 美西/本地: {0}   |   北京: {1}",
                DeadlineHelper.FormatLocalTimestamp(targetUtc),
                DeadlineHelper.FormatBeijingTimestamp(targetUtc));
            row.PreviewText.Foreground = DarkDialogStyle.AccentGreen;
        }

        private static bool TryBuildRowTargetUtc(MilestoneRowEditor row, out DateTimeOffset targetUtc, out string error)
        {
            targetUtc = DateTimeOffset.UtcNow;
            error = string.Empty;

            DateTime date;
            if (row.DatePicker.SelectedDate.HasValue)
            {
                date = row.DatePicker.SelectedDate.Value.Date;
            }
            else if (!DeadlineHelper.TryParseDate(row.DatePicker.Text, out date))
            {
                error = "请选择或输入有效日期 (如 2027-01-15)";
                return false;
            }

            int hour;
            int minute;
            if (!NapAlarmTimeHelper.TryParseHourMinute(row.TimeBox.Text, out hour, out minute))
            {
                error = "请输入 24 小时制时间 (如 23:59 或 03:59)";
                return false;
            }

            TimeZoneOption opt = row.ZoneCombo.SelectedItem as TimeZoneOption;
            DeadlineTimeZoneKind zone = opt != null ? opt.Kind : DeadlineTimeZoneKind.AoE;
            targetUtc = DeadlineHelper.ToUtcFromSourceZone(date, hour, minute, zone);
            return true;
        }

        private void OnSave()
        {
            string title = (_titleBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(title))
            {
                MessageBox.Show(this, "请填写项目名称（例如 ICML 2027）。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                _titleBox.Focus();
                return;
            }

            List<DeadlineMilestone> milestones = new List<DeadlineMilestone>();
            for (int i = 0; i < _rows.Count; i++)
            {
                MilestoneRowEditor row = _rows[i];
                string stageName = (row.NameBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(stageName))
                {
                    MessageBox.Show(
                        this,
                        string.Format(CultureInfo.InvariantCulture, "第 {0} 个节点名称不能为空。", i + 1),
                        "提示",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    row.NameBox.Focus();
                    return;
                }

                DateTimeOffset targetUtc;
                string err;
                if (!TryBuildRowTargetUtc(row, out targetUtc, out err))
                {
                    MessageBox.Show(
                        this,
                        string.Format(CultureInfo.InvariantCulture, "节点「{0}」时间无效：{1}", stageName, err),
                        "提示",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    row.TimeBox.Focus();
                    return;
                }

                TimeZoneOption opt = row.ZoneCombo.SelectedItem as TimeZoneOption;
                DeadlineTimeZoneKind zone = opt != null ? opt.Kind : DeadlineTimeZoneKind.AoE;

                milestones.Add(new DeadlineMilestone
                {
                    Name = stageName,
                    TargetUtc = targetUtc,
                    SourceTimeZone = zone
                });
            }

            if (milestones.Count == 0)
            {
                MessageBox.Show(this, "请至少添加 1 个截止节点。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            DeadlineProject proj = new DeadlineProject
            {
                Id = _editingId,
                Title = title,
                Subtitle = (_subtitleBox.Text ?? string.Empty).Trim(),
                Venue = (_venueBox.Text ?? string.Empty).Trim(),
                IsPinned = _pinCheck.IsChecked == true,
                IsEnabled = _editingEnabled,
                Milestones = milestones
            };
            proj.SortMilestones();

            ResultProject = proj;
            DialogResult = true;
            Close();
        }

        private static TextBlock CreateSectionTitle(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = DarkDialogStyle.SecondaryText,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 10, 0, 5)
            };
        }

        private static void AddFormLabel(Grid grid, int row, string text)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                Foreground = DarkDialogStyle.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, row == 0 ? 0 : 6, 8, 0)
            };
            Grid.SetRow(tb, row);
            Grid.SetColumn(tb, 0);
            grid.Children.Add(tb);
        }

        private static TextBox CreateInputBox(string text, bool mono)
        {
            return new TextBox
            {
                Text = text ?? string.Empty,
                Background = DarkDialogStyle.InputBg,
                Foreground = DarkDialogStyle.PrimaryText,
                CaretBrush = DarkDialogStyle.PrimaryText,
                BorderBrush = DarkDialogStyle.SubtleBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4, 6, 4),
                FontFamily = mono ? DarkDialogStyle.MonoFont : DarkDialogStyle.UiFont,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }
    }
}
