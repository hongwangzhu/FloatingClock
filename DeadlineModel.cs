using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FloatingClockApp
{
    public enum DeadlineTimeZoneKind
    {
        AoE,
        Beijing,
        Local,
        USEastern,
        USCentral,
        UTC,
        UK,
        EuropeCentral,
        Tokyo,
        Sydney,
        Brazil
    }

    public enum DeadlineUrgency
    {
        Normal,
        Warning,
        Critical,
        Expired
    }

    public sealed class DeadlineMilestone
    {
        public string Name { get; set; }
        public DateTimeOffset TargetUtc { get; set; }
        public DeadlineTimeZoneKind SourceTimeZone { get; set; }

        public DeadlineMilestone()
        {
            Name = string.Empty;
            TargetUtc = DateTimeOffset.UtcNow;
            SourceTimeZone = DeadlineTimeZoneKind.AoE;
        }

        public DeadlineMilestone Clone()
        {
            DeadlineMilestone copy = new DeadlineMilestone();
            copy.Name = Name ?? string.Empty;
            copy.TargetUtc = TargetUtc;
            copy.SourceTimeZone = SourceTimeZone;
            return copy;
        }
    }

    public sealed class DeadlineProject
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Venue { get; set; }
        public bool IsPinned { get; set; }
        public bool IsEnabled { get; set; }
        public List<DeadlineMilestone> Milestones { get; set; }

        public DeadlineProject()
        {
            Id = Guid.NewGuid().ToString("N");
            Title = string.Empty;
            Subtitle = string.Empty;
            Venue = string.Empty;
            IsPinned = false;
            IsEnabled = true;
            Milestones = new List<DeadlineMilestone>();
        }

        public DeadlineProject Clone()
        {
            DeadlineProject copy = new DeadlineProject();
            copy.Id = string.IsNullOrEmpty(Id) ? Guid.NewGuid().ToString("N") : Id;
            copy.Title = Title ?? string.Empty;
            copy.Subtitle = Subtitle ?? string.Empty;
            copy.Venue = Venue ?? string.Empty;
            copy.IsPinned = IsPinned;
            copy.IsEnabled = IsEnabled;
            copy.Milestones = new List<DeadlineMilestone>();
            if (Milestones != null)
            {
                for (int i = 0; i < Milestones.Count; i++)
                {
                    if (Milestones[i] != null)
                    {
                        copy.Milestones.Add(Milestones[i].Clone());
                    }
                }
            }
            return copy;
        }

        public void SortMilestones()
        {
            if (Milestones == null) return;
            Milestones.Sort(delegate(DeadlineMilestone a, DeadlineMilestone b)
            {
                if (a == null && b == null) return 0;
                if (a == null) return 1;
                if (b == null) return -1;
                int cmp = a.TargetUtc.CompareTo(b.TargetUtc);
                if (cmp != 0) return cmp;
                return string.Compare(a.Name ?? string.Empty, b.Name ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            });
        }

        public DeadlineMilestone GetNextMilestone(DateTimeOffset nowUtc)
        {
            if (Milestones == null || Milestones.Count == 0) return null;
            DeadlineMilestone best = null;
            for (int i = 0; i < Milestones.Count; i++)
            {
                DeadlineMilestone m = Milestones[i];
                if (m == null) continue;
                if (m.TargetUtc > nowUtc)
                {
                    if (best == null || m.TargetUtc < best.TargetUtc)
                    {
                        best = m;
                    }
                }
            }
            return best;
        }

        public bool HasUpcomingMilestone(DateTimeOffset nowUtc)
        {
            return GetNextMilestone(nowUtc) != null;
        }
    }

    public sealed class ActiveDeadlineSelection
    {
        public DeadlineProject Project { get; set; }
        public DeadlineMilestone Milestone { get; set; }
        public TimeSpan Remaining { get; set; }
        public DeadlineUrgency Urgency { get; set; }
    }

    public static class DeadlineHelper
    {
        public static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);
        public static readonly TimeSpan AoEOffset = TimeSpan.FromHours(-12);
        public static readonly TimeSpan TokyoOffset = TimeSpan.FromHours(9);

        private static readonly DeadlineTimeZoneKind[] AllTimeZones = new DeadlineTimeZoneKind[]
        {
            DeadlineTimeZoneKind.AoE,
            DeadlineTimeZoneKind.Beijing,
            DeadlineTimeZoneKind.Local,
            DeadlineTimeZoneKind.USEastern,
            DeadlineTimeZoneKind.USCentral,
            DeadlineTimeZoneKind.UTC,
            DeadlineTimeZoneKind.UK,
            DeadlineTimeZoneKind.EuropeCentral,
            DeadlineTimeZoneKind.Tokyo,
            DeadlineTimeZoneKind.Sydney,
            DeadlineTimeZoneKind.Brazil
        };

        public static DeadlineTimeZoneKind[] GetAllTimeZones()
        {
            DeadlineTimeZoneKind[] copy = new DeadlineTimeZoneKind[AllTimeZones.Length];
            Array.Copy(AllTimeZones, copy, AllTimeZones.Length);
            return copy;
        }

        private static TimeZoneInfo ResolveWindowsTimeZone(string id, TimeSpan fallbackOffset)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone(id, fallbackOffset, id, id);
            }
        }

        private static bool TryGetDynamicTimeZone(DeadlineTimeZoneKind zone, TimeZoneInfo localTzOverride, out TimeZoneInfo tz)
        {
            tz = null;
            if (zone == DeadlineTimeZoneKind.Local)
            {
                tz = localTzOverride ?? TimeZoneInfo.Local;
                return true;
            }
            if (zone == DeadlineTimeZoneKind.USEastern)
            {
                tz = ResolveWindowsTimeZone("Eastern Standard Time", TimeSpan.FromHours(-5));
                return true;
            }
            if (zone == DeadlineTimeZoneKind.USCentral)
            {
                tz = ResolveWindowsTimeZone("Central Standard Time", TimeSpan.FromHours(-6));
                return true;
            }
            if (zone == DeadlineTimeZoneKind.UK)
            {
                tz = ResolveWindowsTimeZone("GMT Standard Time", TimeSpan.Zero);
                return true;
            }
            if (zone == DeadlineTimeZoneKind.EuropeCentral)
            {
                tz = ResolveWindowsTimeZone("Central European Standard Time", TimeSpan.FromHours(1));
                return true;
            }
            if (zone == DeadlineTimeZoneKind.Sydney)
            {
                tz = ResolveWindowsTimeZone("AUS Eastern Standard Time", TimeSpan.FromHours(10));
                return true;
            }
            if (zone == DeadlineTimeZoneKind.Brazil)
            {
                tz = ResolveWindowsTimeZone("E. South America Standard Time", TimeSpan.FromHours(-3));
                return true;
            }
            return false;
        }

        private static TimeSpan GetFixedOffset(DeadlineTimeZoneKind zone)
        {
            if (zone == DeadlineTimeZoneKind.AoE) return AoEOffset;
            if (zone == DeadlineTimeZoneKind.Beijing) return ChinaOffset;
            if (zone == DeadlineTimeZoneKind.UTC) return TimeSpan.Zero;
            if (zone == DeadlineTimeZoneKind.Tokyo) return TokyoOffset;
            return TimeSpan.Zero;
        }

        public static DateTimeOffset ToUtcFromSourceZone(DateTime date, int hour, int minute, DeadlineTimeZoneKind zone)
        {
            return ToUtcFromSourceZone(date, hour, minute, zone, TimeZoneInfo.Local);
        }

        public static DateTimeOffset ToUtcFromSourceZone(
            DateTime date,
            int hour,
            int minute,
            DeadlineTimeZoneKind zone,
            TimeZoneInfo localTz)
        {
            DateTime unspecified = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified);
            TimeZoneInfo dynamicTz;
            if (TryGetDynamicTimeZone(zone, localTz, out dynamicTz))
            {
                if (dynamicTz.IsInvalidTime(unspecified))
                {
                    unspecified = unspecified.AddHours(1);
                }
                TimeSpan offset = dynamicTz.GetUtcOffset(unspecified);
                return new DateTimeOffset(unspecified, offset).ToUniversalTime();
            }

            return new DateTimeOffset(unspecified, GetFixedOffset(zone)).ToUniversalTime();
        }

        public static DateTimeOffset ToSourceZoneTime(DateTimeOffset targetUtc, DeadlineTimeZoneKind zone)
        {
            return ToSourceZoneTime(targetUtc, zone, TimeZoneInfo.Local);
        }

        public static DateTimeOffset ToSourceZoneTime(
            DateTimeOffset targetUtc,
            DeadlineTimeZoneKind zone,
            TimeZoneInfo localTz)
        {
            DateTimeOffset utc = targetUtc.ToUniversalTime();
            TimeZoneInfo dynamicTz;
            if (TryGetDynamicTimeZone(zone, localTz, out dynamicTz))
            {
                return TimeZoneInfo.ConvertTime(utc, dynamicTz);
            }

            return utc.ToOffset(GetFixedOffset(zone));
        }

        public static string FormatLocalTimestamp(DateTimeOffset targetUtc)
        {
            DateTimeOffset local = TimeZoneInfo.ConvertTime(targetUtc.ToUniversalTime(), TimeZoneInfo.Local);
            return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatBeijingTimestamp(DateTimeOffset targetUtc)
        {
            DateTimeOffset bj = targetUtc.ToUniversalTime().ToOffset(ChinaOffset);
            return bj.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatAoETimestamp(DateTimeOffset targetUtc)
        {
            DateTimeOffset aoe = targetUtc.ToUniversalTime().ToOffset(AoEOffset);
            return aoe.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatSourceTimestamp(DateTimeOffset targetUtc, DeadlineTimeZoneKind zone)
        {
            DateTimeOffset src = ToSourceZoneTime(targetUtc, zone);
            return src.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static string FormatTimeZoneShortTag(DeadlineTimeZoneKind zone)
        {
            if (zone == DeadlineTimeZoneKind.AoE) return "AoE";
            if (zone == DeadlineTimeZoneKind.Beijing) return "北京";
            if (zone == DeadlineTimeZoneKind.Local) return "美西";
            if (zone == DeadlineTimeZoneKind.USEastern) return "美东";
            if (zone == DeadlineTimeZoneKind.USCentral) return "美中";
            if (zone == DeadlineTimeZoneKind.UTC) return "UTC";
            if (zone == DeadlineTimeZoneKind.UK) return "伦敦";
            if (zone == DeadlineTimeZoneKind.EuropeCentral) return "欧洲中部";
            if (zone == DeadlineTimeZoneKind.Tokyo) return "东京";
            if (zone == DeadlineTimeZoneKind.Sydney) return "悉尼";
            if (zone == DeadlineTimeZoneKind.Brazil) return "巴西";
            return zone.ToString();
        }

        public static string FormatTimeZoneLabel(DeadlineTimeZoneKind zone)
        {
            if (zone == DeadlineTimeZoneKind.AoE) return "AoE (UTC-12 地球最晚)";
            if (zone == DeadlineTimeZoneKind.Beijing) return "北京 (UTC+8)";
            if (zone == DeadlineTimeZoneKind.Local) return "美西 / 洛杉矶 (PST/PDT)";
            if (zone == DeadlineTimeZoneKind.USEastern) return "美东 / 纽约 (EST/EDT)";
            if (zone == DeadlineTimeZoneKind.USCentral) return "美中 / 芝加哥 (CST/CDT)";
            if (zone == DeadlineTimeZoneKind.UTC) return "UTC / 格林威治 (UTC+0)";
            if (zone == DeadlineTimeZoneKind.UK) return "伦敦 (GMT/BST)";
            if (zone == DeadlineTimeZoneKind.EuropeCentral) return "欧洲中部 / 柏林 (CET/CEST)";
            if (zone == DeadlineTimeZoneKind.Tokyo) return "东京 / 首尔 (UTC+9)";
            if (zone == DeadlineTimeZoneKind.Sydney) return "悉尼 (AEST/AEDT)";
            if (zone == DeadlineTimeZoneKind.Brazil) return "巴西 / 里约 (UTC-3)";
            return zone.ToString();
        }

        public static bool TryParseTimeZone(string text, out DeadlineTimeZoneKind zone)
        {
            zone = DeadlineTimeZoneKind.AoE;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            try
            {
                object parsed = Enum.Parse(typeof(DeadlineTimeZoneKind), t, true);
                if (parsed is DeadlineTimeZoneKind)
                {
                    zone = (DeadlineTimeZoneKind)parsed;
                    return true;
                }
            }
            catch
            {
                // Fallback below
            }
            return false;
        }

        public static bool TryParseDate(string text, out DateTime date)
        {
            date = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string trimmed = text.Trim();
            string[] formats = new string[] { "yyyy-MM-dd", "yyyy/MM/dd", "yyyy-M-d", "yyyy/M/d" };
            DateTime parsed;
            if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                date = parsed.Date;
                return true;
            }
            return false;
        }

        public static DeadlineUrgency GetUrgency(TimeSpan remaining)
        {
            if (remaining <= TimeSpan.Zero) return DeadlineUrgency.Expired;
            if (remaining.TotalDays < 3.0) return DeadlineUrgency.Critical;
            if (remaining.TotalDays <= 14.0) return DeadlineUrgency.Warning;
            return DeadlineUrgency.Normal;
        }

        public static string FormatCompactBar(TimeSpan remaining)
        {
            if (remaining <= TimeSpan.Zero)
            {
                return "00m 00s";
            }

            long totalSeconds = (long)Math.Floor(remaining.TotalSeconds);
            if (totalSeconds <= 0) totalSeconds = 1;

            long days = totalSeconds / 86400;
            long hours = (totalSeconds % 86400) / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;

            if (days >= 1)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}d {1:00}h", days, hours);
            }
            if (hours >= 1)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0:00}h {1:00}m {2:00}s", hours, minutes, seconds);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:00}m {1:00}s", minutes, seconds);
        }

        public static string FormatDetailedHero(TimeSpan remaining)
        {
            if (remaining <= TimeSpan.Zero)
            {
                return "0d 00h 00m 00s";
            }

            long totalSeconds = (long)Math.Floor(remaining.TotalSeconds);
            long days = totalSeconds / 86400;
            long hours = (totalSeconds % 86400) / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}d {1:00}h {2:00}m {3:00}s",
                days,
                hours,
                minutes,
                seconds);
        }

        public static string FormatMilestoneRightBadge(TimeSpan remaining)
        {
            if (remaining <= TimeSpan.Zero)
            {
                return "已截止";
            }

            long totalSeconds = (long)Math.Floor(remaining.TotalSeconds);
            long days = totalSeconds / 86400;
            long hours = (totalSeconds % 86400) / 3600;
            long minutes = (totalSeconds % 3600) / 60;
            long seconds = totalSeconds % 60;

            if (days >= 1)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} days", days);
            }
            if (hours >= 1)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", hours, minutes);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}m {1:00}s", minutes, seconds);
        }

        public static string ShortenStageName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            string trimmed = name.Trim();
            if (string.Equals(trimmed, "Abstract Submission", StringComparison.OrdinalIgnoreCase)) return "Abstract";
            if (string.Equals(trimmed, "Paper Submission", StringComparison.OrdinalIgnoreCase)) return "Paper";
            if (string.Equals(trimmed, "Final Decisions", StringComparison.OrdinalIgnoreCase)) return "Decision";
            if (string.Equals(trimmed, "Final Decision", StringComparison.OrdinalIgnoreCase)) return "Decision";
            if (string.Equals(trimmed, "Notification", StringComparison.OrdinalIgnoreCase)) return "Notify";
            if (string.Equals(trimmed, "Conference Opening", StringComparison.OrdinalIgnoreCase)) return "Opening";
            if (string.Equals(trimmed, "Camera Ready", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "Camera-Ready", StringComparison.OrdinalIgnoreCase)) return "Camera";
            return trimmed;
        }

        public static string BuildCompactLabel(DeadlineProject project, DeadlineMilestone milestone)
        {
            if (project == null) return string.Empty;
            string title = (project.Title ?? string.Empty).Trim();
            string stage = milestone != null ? ShortenStageName(milestone.Name) : string.Empty;

            if (string.IsNullOrEmpty(stage) ||
                (project.Milestones != null && project.Milestones.Count <= 1 &&
                 (string.Equals(stage, title, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(stage, "截止日期", StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(stage, "Deadline", StringComparison.OrdinalIgnoreCase))))
            {
                return title;
            }

            if (string.IsNullOrEmpty(title)) return stage;
            return title + " " + stage;
        }

        public static ActiveDeadlineSelection SelectPrimaryActive(IList<DeadlineProject> projects, DateTimeOffset nowUtc)
        {
            if (projects == null || projects.Count == 0) return null;

            ActiveDeadlineSelection pinnedCandidate = null;
            ActiveDeadlineSelection nearestCandidate = null;

            for (int i = 0; i < projects.Count; i++)
            {
                DeadlineProject proj = projects[i];
                if (proj == null || !proj.IsEnabled) continue;

                DeadlineMilestone next = proj.GetNextMilestone(nowUtc);
                if (next == null) continue;

                TimeSpan rem = next.TargetUtc - nowUtc;
                ActiveDeadlineSelection sel = new ActiveDeadlineSelection
                {
                    Project = proj,
                    Milestone = next,
                    Remaining = rem,
                    Urgency = GetUrgency(rem)
                };

                if (proj.IsPinned)
                {
                    if (pinnedCandidate == null || sel.Milestone.TargetUtc < pinnedCandidate.Milestone.TargetUtc)
                    {
                        pinnedCandidate = sel;
                    }
                }

                if (nearestCandidate == null || sel.Milestone.TargetUtc < nearestCandidate.Milestone.TargetUtc)
                {
                    nearestCandidate = sel;
                }
            }

            return pinnedCandidate ?? nearestCandidate;
        }

        public static string BuildTooltipText(DeadlineProject project, DeadlineMilestone nextMilestone, DateTimeOffset nowUtc)
        {
            if (project == null || nextMilestone == null) return string.Empty;

            StringBuilder sb = new StringBuilder();
            sb.Append(project.Title ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(project.Subtitle))
            {
                sb.AppendLine();
                sb.Append(project.Subtitle.Trim());
            }

            TimeSpan rem = nextMilestone.TargetUtc - nowUtc;
            sb.AppendLine();
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "NEXT: {0}  ({1})",
                nextMilestone.Name,
                FormatDetailedHero(rem));

            sb.AppendLine();
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "美西/本地: {0}  |  北京: {1}",
                FormatLocalTimestamp(nextMilestone.TargetUtc),
                FormatBeijingTimestamp(nextMilestone.TargetUtc));

            if (nextMilestone.SourceTimeZone != DeadlineTimeZoneKind.Local &&
                nextMilestone.SourceTimeZone != DeadlineTimeZoneKind.Beijing)
            {
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "  |  {0}: {1}",
                    FormatTimeZoneShortTag(nextMilestone.SourceTimeZone),
                    FormatSourceTimestamp(nextMilestone.TargetUtc, nextMilestone.SourceTimeZone));
            }

            if (project.Milestones != null && project.Milestones.Count > 1)
            {
                List<DeadlineMilestone> sorted = new List<DeadlineMilestone>(project.Milestones);
                sorted.Sort(delegate(DeadlineMilestone a, DeadlineMilestone b)
                {
                    return a.TargetUtc.CompareTo(b.TargetUtc);
                });

                sb.AppendLine();
                sb.AppendLine("全部阶段:");
                for (int i = 0; i < sorted.Count; i++)
                {
                    DeadlineMilestone m = sorted[i];
                    TimeSpan mRem = m.TargetUtc - nowUtc;
                    string marker = object.ReferenceEquals(m, nextMilestone) ? "▶ " : (mRem <= TimeSpan.Zero ? "✓ " : "• ");
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "{0}{1}: {2} ({3})",
                        marker,
                        m.Name,
                        FormatLocalTimestamp(m.TargetUtc),
                        FormatMilestoneRightBadge(mRem));
                    if (i < sorted.Count - 1)
                    {
                        sb.AppendLine();
                    }
                }
            }

            sb.AppendLine();
            sb.Append("双击此行打开时间轴与管理");
            return sb.ToString();
        }
    }

    public static class DeadlineStore
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static List<DeadlineProject> Load(string filePath)
        {
            List<DeadlineProject> result = new List<DeadlineProject>();
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    return result;
                }

                string[] lines = File.ReadAllLines(filePath, Utf8NoBom);
                DeadlineProject current = null;

                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string line = raw.Trim();
                    if (line.StartsWith("#")) continue;

                    if (string.Equals(line, "[Project]", StringComparison.OrdinalIgnoreCase))
                    {
                        if (current != null && !string.IsNullOrWhiteSpace(current.Title))
                        {
                            current.SortMilestones();
                            result.Add(current);
                        }
                        current = new DeadlineProject();
                        continue;
                    }

                    if (current == null) continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (string.Equals(key, "Id", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(val)) current.Id = val;
                    }
                    else if (string.Equals(key, "Title", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Title = UnescapeField(val);
                    }
                    else if (string.Equals(key, "Subtitle", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Subtitle = UnescapeField(val);
                    }
                    else if (string.Equals(key, "Venue", StringComparison.OrdinalIgnoreCase))
                    {
                        current.Venue = UnescapeField(val);
                    }
                    else if (string.Equals(key, "Pinned", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b)) current.IsPinned = b;
                    }
                    else if (string.Equals(key, "Enabled", StringComparison.OrdinalIgnoreCase))
                    {
                        bool b;
                        if (bool.TryParse(val, out b)) current.IsEnabled = b;
                    }
                    else if (string.Equals(key, "Milestone", StringComparison.OrdinalIgnoreCase))
                    {
                        DeadlineMilestone m = ParseMilestoneLine(val);
                        if (m != null)
                        {
                            current.Milestones.Add(m);
                        }
                    }
                }

                if (current != null && !string.IsNullOrWhiteSpace(current.Title))
                {
                    current.SortMilestones();
                    result.Add(current);
                }
            }
            catch
            {
                // Ignore read/parse errors and return what was parsed safely
            }

            return result;
        }

        public static void Save(string filePath, IList<DeadlineProject> projects)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath)) return;
                List<string> lines = new List<string>();
                lines.Add("# FloatingClock Deadlines (UTF-8)");

                if (projects != null)
                {
                    for (int i = 0; i < projects.Count; i++)
                    {
                        DeadlineProject p = projects[i];
                        if (p == null || string.IsNullOrWhiteSpace(p.Title)) continue;

                        p.SortMilestones();
                        lines.Add(string.Empty);
                        lines.Add("[Project]");
                        lines.Add("Id=" + (string.IsNullOrEmpty(p.Id) ? Guid.NewGuid().ToString("N") : p.Id));
                        lines.Add("Title=" + EscapeField(p.Title));
                        if (!string.IsNullOrWhiteSpace(p.Subtitle))
                        {
                            lines.Add("Subtitle=" + EscapeField(p.Subtitle));
                        }
                        if (!string.IsNullOrWhiteSpace(p.Venue))
                        {
                            lines.Add("Venue=" + EscapeField(p.Venue));
                        }
                        lines.Add("Pinned=" + (p.IsPinned ? "True" : "False"));
                        lines.Add("Enabled=" + (p.IsEnabled ? "True" : "False"));

                        if (p.Milestones != null)
                        {
                            for (int j = 0; j < p.Milestones.Count; j++)
                            {
                                DeadlineMilestone m = p.Milestones[j];
                                if (m == null || string.IsNullOrWhiteSpace(m.Name)) continue;
                                lines.Add(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "Milestone={0}|{1}|{2}",
                                    EscapeField(m.Name),
                                    m.TargetUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                                    m.SourceTimeZone.ToString()));
                            }
                        }
                    }
                }

                File.WriteAllLines(filePath, lines.ToArray(), Utf8NoBom);
            }
            catch
            {
                // Ignore write errors
            }
        }

        private static DeadlineMilestone ParseMilestoneLine(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return null;
            string[] parts = val.Split('|');
            if (parts.Length < 2) return null;

            string name = UnescapeField(parts[0]).Trim();
            if (string.IsNullOrEmpty(name)) return null;

            DateTimeOffset utc;
            if (!DateTimeOffset.TryParse(
                parts[1].Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out utc))
            {
                return null;
            }

            DeadlineTimeZoneKind zone = DeadlineTimeZoneKind.AoE;
            if (parts.Length >= 3)
            {
                DeadlineTimeZoneKind parsedZone;
                if (DeadlineHelper.TryParseTimeZone(parts[2], out parsedZone))
                {
                    zone = parsedZone;
                }
            }

            return new DeadlineMilestone
            {
                Name = name,
                TargetUtc = utc.ToUniversalTime(),
                SourceTimeZone = zone
            };
        }

        private static string EscapeField(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string cleaned = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return cleaned.Replace("\\", "\\\\").Replace("|", "\\p");
        }

        private static string UnescapeField(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length)
                {
                    char next = text[i + 1];
                    if (next == 'p')
                    {
                        sb.Append('|');
                        i++;
                        continue;
                    }
                    if (next == '\\')
                    {
                        sb.Append('\\');
                        i++;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
