using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace FloatingClockApp
{
    public enum StatutoryDayKind
    {
        None = 0,
        Rest = 1,
        Work = 2
    }

    public sealed class StatutoryEntry
    {
        public StatutoryDayKind Kind { get; set; }
        public string Name { get; set; }
    }

    public sealed class CalendarDayInfo
    {
        public DateTime Date { get; set; }
        public bool IsCurrentMonth { get; set; }
        public bool IsTodayChina { get; set; }
        public bool IsWeekend { get; set; }

        public int LunarYear { get; set; }
        public int LunarMonth { get; set; }
        public int LunarDay { get; set; }
        public bool IsLeapMonth { get; set; }
        public string LunarMonthText { get; set; }
        public string LunarDayText { get; set; }
        public string LunarShortText { get; set; }
        public string GanZhiYear { get; set; }
        public string Zodiac { get; set; }

        public string SolarTerm { get; set; }
        public List<string> ChinaFestivals { get; set; }
        public List<string> UsHolidays { get; set; }

        public StatutoryDayKind StatutoryKind { get; set; }
        public string StatutoryName { get; set; }

        // Short single line under the Gregorian day number
        public string SubLabelText { get; set; }
        // Priority type for coloring SubLabelText: "festival", "term", "lunar"
        public string SubLabelKind { get; set; }

        public CalendarDayInfo()
        {
            ChinaFestivals = new List<string>();
            UsHolidays = new List<string>();
            LunarMonthText = string.Empty;
            LunarDayText = string.Empty;
            LunarShortText = string.Empty;
            GanZhiYear = string.Empty;
            Zodiac = string.Empty;
            SolarTerm = string.Empty;
            StatutoryName = string.Empty;
            SubLabelText = string.Empty;
            SubLabelKind = "lunar";
        }
    }

    public static class HolidayScheduleStore
    {
        private static readonly object SyncRoot = new object();
        private static Dictionary<DateTime, StatutoryEntry> _builtInEntries;
        private static HashSet<int> _builtInYears;
        private static Dictionary<DateTime, StatutoryEntry> _customEntries = new Dictionary<DateTime, StatutoryEntry>();
        private static HashSet<int> _customYears = new HashSet<int>();

        private static void EnsureBuiltIn()
        {
            if (_builtInEntries != null) return;

            Dictionary<DateTime, StatutoryEntry> map = new Dictionary<DateTime, StatutoryEntry>();
            HashSet<int> years = new HashSet<int>();

            // 2025 年（国办发明电〔2024〕12号）
            years.Add(2025);
            AddRange(map, new DateTime(2025, 1, 1), new DateTime(2025, 1, 1), StatutoryDayKind.Rest, "元旦");
            AddSingle(map, new DateTime(2025, 1, 26), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2025, 1, 28), new DateTime(2025, 2, 4), StatutoryDayKind.Rest, "春节");
            AddSingle(map, new DateTime(2025, 2, 8), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2025, 4, 4), new DateTime(2025, 4, 6), StatutoryDayKind.Rest, "清明节");
            AddSingle(map, new DateTime(2025, 4, 27), StatutoryDayKind.Work, "劳动节调休");
            AddRange(map, new DateTime(2025, 5, 1), new DateTime(2025, 5, 5), StatutoryDayKind.Rest, "劳动节");
            AddRange(map, new DateTime(2025, 5, 31), new DateTime(2025, 6, 2), StatutoryDayKind.Rest, "端午节");
            AddSingle(map, new DateTime(2025, 9, 28), StatutoryDayKind.Work, "国庆节调休");
            AddRange(map, new DateTime(2025, 10, 1), new DateTime(2025, 10, 8), StatutoryDayKind.Rest, "国庆节·中秋节");
            AddSingle(map, new DateTime(2025, 10, 11), StatutoryDayKind.Work, "国庆节调休");

            // 2026 年（国办发明电〔2025〕7号）
            years.Add(2026);
            AddRange(map, new DateTime(2026, 1, 1), new DateTime(2026, 1, 3), StatutoryDayKind.Rest, "元旦");
            AddSingle(map, new DateTime(2026, 1, 4), StatutoryDayKind.Work, "元旦调休");
            AddSingle(map, new DateTime(2026, 2, 14), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2026, 2, 15), new DateTime(2026, 2, 23), StatutoryDayKind.Rest, "春节");
            AddSingle(map, new DateTime(2026, 2, 28), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2026, 4, 4), new DateTime(2026, 4, 6), StatutoryDayKind.Rest, "清明节");
            AddRange(map, new DateTime(2026, 5, 1), new DateTime(2026, 5, 5), StatutoryDayKind.Rest, "劳动节");
            AddSingle(map, new DateTime(2026, 5, 9), StatutoryDayKind.Work, "劳动节调休");
            AddRange(map, new DateTime(2026, 6, 19), new DateTime(2026, 6, 21), StatutoryDayKind.Rest, "端午节");
            AddSingle(map, new DateTime(2026, 9, 20), StatutoryDayKind.Work, "国庆节调休");
            AddRange(map, new DateTime(2026, 9, 25), new DateTime(2026, 9, 27), StatutoryDayKind.Rest, "中秋节");
            AddRange(map, new DateTime(2026, 10, 1), new DateTime(2026, 10, 7), StatutoryDayKind.Rest, "国庆节");
            AddSingle(map, new DateTime(2026, 10, 10), StatutoryDayKind.Work, "国庆节调休");

            // 2027 年（国务院办公厅关于2027年部分节假日安排的通知）
            years.Add(2027);
            AddRange(map, new DateTime(2027, 1, 1), new DateTime(2027, 1, 3), StatutoryDayKind.Rest, "元旦");
            AddSingle(map, new DateTime(2027, 1, 31), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2027, 2, 5), new DateTime(2027, 2, 13), StatutoryDayKind.Rest, "春节");
            AddSingle(map, new DateTime(2027, 2, 14), StatutoryDayKind.Work, "春节调休");
            AddRange(map, new DateTime(2027, 4, 3), new DateTime(2027, 4, 5), StatutoryDayKind.Rest, "清明节");
            AddRange(map, new DateTime(2027, 5, 1), new DateTime(2027, 5, 5), StatutoryDayKind.Rest, "劳动节");
            AddSingle(map, new DateTime(2027, 5, 8), StatutoryDayKind.Work, "劳动节调休");
            AddSingle(map, new DateTime(2027, 6, 9), StatutoryDayKind.Rest, "端午节");
            AddSingle(map, new DateTime(2027, 9, 15), StatutoryDayKind.Rest, "中秋节");
            AddSingle(map, new DateTime(2027, 9, 26), StatutoryDayKind.Work, "国庆节调休");
            AddRange(map, new DateTime(2027, 10, 1), new DateTime(2027, 10, 7), StatutoryDayKind.Rest, "国庆节");
            AddSingle(map, new DateTime(2027, 10, 9), StatutoryDayKind.Work, "国庆节调休");

            _builtInEntries = map;
            _builtInYears = years;
        }

        private static void AddRange(
            Dictionary<DateTime, StatutoryEntry> map,
            DateTime start,
            DateTime end,
            StatutoryDayKind kind,
            string name)
        {
            for (DateTime d = start.Date; d <= end.Date; d = d.AddDays(1))
            {
                AddSingle(map, d, kind, name);
            }
        }

        private static void AddSingle(
            Dictionary<DateTime, StatutoryEntry> map,
            DateTime date,
            StatutoryDayKind kind,
            string name)
        {
            map[date.Date] = new StatutoryEntry
            {
                Kind = kind,
                Name = name ?? string.Empty
            };
        }

        // Optional local override/extension file (e.g. holidays.ini):
        //   2028-01-01=休|元旦
        //   2028-01-02=班|元旦调休
        //   2028-01-03=无|取消标记
        public static void LoadCustomOverrides(string filePath)
        {
            lock (SyncRoot)
            {
                Dictionary<DateTime, StatutoryEntry> custom = new Dictionary<DateTime, StatutoryEntry>();
                HashSet<int> customYears = new HashSet<int>();

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    try
                    {
                        string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string line = lines[i].Trim();
                            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("["))
                            {
                                continue;
                            }
                            int eq = line.IndexOf('=');
                            if (eq <= 0) continue;

                            string dateStr = line.Substring(0, eq).Trim();
                            string valStr = line.Substring(eq + 1).Trim();
                            DateTime dt;
                            if (!DateTime.TryParseExact(dateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            {
                                continue;
                            }

                            string[] parts = valStr.Split(new char[] { '|' }, 2);
                            string kindToken = parts[0].Trim();
                            string label = parts.Length > 1 ? parts[1].Trim() : string.Empty;

                            StatutoryDayKind kind = StatutoryDayKind.None;
                            if (string.Equals(kindToken, "休", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(kindToken, "rest", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(kindToken, "holiday", StringComparison.OrdinalIgnoreCase))
                            {
                                kind = StatutoryDayKind.Rest;
                            }
                            else if (string.Equals(kindToken, "班", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(kindToken, "work", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(kindToken, "workday", StringComparison.OrdinalIgnoreCase))
                            {
                                kind = StatutoryDayKind.Work;
                            }

                            custom[dt.Date] = new StatutoryEntry { Kind = kind, Name = label };
                            customYears.Add(dt.Year);
                        }
                    }
                    catch
                    {
                        // Ignore malformed override file; fall back to built-in schedule
                    }
                }

                _customEntries = custom;
                _customYears = customYears;
            }
        }

        public static StatutoryEntry GetEntry(DateTime date)
        {
            lock (SyncRoot)
            {
                EnsureBuiltIn();
                DateTime key = date.Date;
                StatutoryEntry entry;
                if (_customEntries != null && _customEntries.TryGetValue(key, out entry))
                {
                    if (entry.Kind == StatutoryDayKind.None) return null;
                    return entry;
                }
                if (_builtInEntries.TryGetValue(key, out entry))
                {
                    return entry;
                }
                return null;
            }
        }

        public static bool HasYearData(int year)
        {
            lock (SyncRoot)
            {
                EnsureBuiltIn();
                return _builtInYears.Contains(year) || _customYears.Contains(year);
            }
        }

        public static string GetBuiltInYearSummary()
        {
            lock (SyncRoot)
            {
                EnsureBuiltIn();
                List<int> list = new List<int>(_builtInYears);
                list.Sort();
                if (list.Count == 0) return string.Empty;
                return string.Format(CultureInfo.InvariantCulture, "{0}–{1}", list[0], list[list.Count - 1]);
            }
        }
    }

    public static class ChineseCalendarHelper
    {
        private static readonly ChineseLunisolarCalendar LunarCal = new ChineseLunisolarCalendar();

        private static readonly string[] HeavenlyStems = new string[]
        {
            "甲", "乙", "丙", "丁", "戊", "己", "庚", "辛", "壬", "癸"
        };

        private static readonly string[] EarthlyBranches = new string[]
        {
            "子", "丑", "寅", "卯", "辰", "巳", "午", "未", "申", "酉", "戌", "亥"
        };

        private static readonly string[] Zodiacs = new string[]
        {
            "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪"
        };

        private static readonly string[] LunarMonthNames = new string[]
        {
            "正", "二", "三", "四", "五", "六", "七", "八", "九", "十", "冬", "腊"
        };

        private static readonly string[] LunarDayTens = new string[]
        {
            "初", "十", "廿", "三"
        };

        private static readonly string[] LunarDayOnes = new string[]
        {
            "十", "一", "二", "三", "四", "五", "六", "七", "八", "九"
        };

        private static readonly string[] SolarTermNames = new string[]
        {
            "小寒", "大寒", "立春", "雨水", "惊蛰", "春分",
            "清明", "谷雨", "立夏", "小满", "芒种", "夏至",
            "小暑", "大暑", "立秋", "处暑", "白露", "秋分",
            "寒露", "霜降", "立冬", "小雪", "大雪", "冬至"
        };

        // 24 solar terms C-values for 20th century (1900-1999) and 21st century (2000-2099)
        private static readonly double[] SolarTermC20 = new double[]
        {
            6.11, 20.84, 4.6295, 19.4599, 6.3826, 21.4155,
            5.59, 20.888, 6.318, 21.86, 6.5, 22.2,
            7.928, 23.65, 8.35, 23.95, 8.44, 23.822,
            9.098, 24.218, 8.218, 23.08, 7.9, 22.60
        };

        private static readonly double[] SolarTermC21 = new double[]
        {
            5.4055, 20.12, 3.87, 18.73, 5.63, 20.646,
            4.81, 20.1, 5.52, 21.04, 5.678, 21.37,
            7.108, 22.83, 7.5, 23.13, 7.646, 23.042,
            8.318, 23.438, 7.438, 22.36, 7.18, 21.94
        };

        // Fine-tune exceptions for known 1-day formula offsets in 2000-2099
        private static readonly Dictionary<int, string> SolarTermCache = new Dictionary<int, string>();
        private static readonly object TermLock = new object();

        public static string GetSolarTerm(DateTime date)
        {
            int year = date.Year;
            if (year < 1900 || year > 2099) return string.Empty;

            int key = year * 10000 + date.Month * 100 + date.Day;
            lock (TermLock)
            {
                string cached;
                if (SolarTermCache.TryGetValue(key, out cached))
                {
                    return cached;
                }

                // Populate whole year once
                bool is21st = year >= 2000;
                int y = is21st ? (year - 2000) : (year - 1900);
                double[] cArr = is21st ? SolarTermC21 : SolarTermC20;
                for (int i = 0; i < 24; i++)
                {
                    int month = (i / 2) + 1;
                    int day = (int)Math.Floor(y * 0.2422 + cArr[i]) - (int)Math.Floor((y - 1) / 4.0);
                    // Known formula adjustments
                    if (i == 0 && year == 2019) day -= 1;   // 小寒
                    else if (i == 1 && year == 2082) day += 1; // 大寒
                    else if (i == 10 && year == 2026) day += 0; // 芒种
                    else if (i == 12 && year == 2016) day += 1; // 小暑
                    else if (i == 22 && year == 1978) day += 1; // 大雪
                    else if (i == 23 && year == 2021) day -= 1; // 冬至

                    if (day < 1) day = 1;
                    int maxDay = DateTime.DaysInMonth(year, month);
                    if (day > maxDay) day = maxDay;

                    int termKey = year * 10000 + month * 100 + day;
                    SolarTermCache[termKey] = SolarTermNames[i];
                }

                return SolarTermCache.TryGetValue(key, out cached) ? cached : string.Empty;
            }
        }

        public static bool TryGetLunarDate(
            DateTime date,
            out int lunarYear,
            out int lunarMonth,
            out int lunarDay,
            out bool isLeapMonth)
        {
            lunarYear = 0;
            lunarMonth = 0;
            lunarDay = 0;
            isLeapMonth = false;

            DateTime min = LunarCal.MinSupportedDateTime.Date;
            DateTime max = LunarCal.MaxSupportedDateTime.Date;
            if (date.Date < min || date.Date > max) return false;

            lunarYear = LunarCal.GetYear(date);
            int rawMonth = LunarCal.GetMonth(date);
            lunarDay = LunarCal.GetDayOfMonth(date);

            int leapMonth = LunarCal.GetLeapMonth(lunarYear);
            if (leapMonth > 0)
            {
                if (rawMonth == leapMonth)
                {
                    isLeapMonth = true;
                    lunarMonth = rawMonth - 1;
                }
                else if (rawMonth > leapMonth)
                {
                    lunarMonth = rawMonth - 1;
                }
                else
                {
                    lunarMonth = rawMonth;
                }
            }
            else
            {
                lunarMonth = rawMonth;
            }
            return true;
        }

        public static string FormatGanZhiYear(int lunarYear)
        {
            int idx = (lunarYear - 4) % 60;
            if (idx < 0) idx += 60;
            return HeavenlyStems[idx % 10] + EarthlyBranches[idx % 12];
        }

        public static string FormatZodiac(int lunarYear)
        {
            int idx = (lunarYear - 4) % 12;
            if (idx < 0) idx += 12;
            return Zodiacs[idx];
        }

        public static string FormatLunarMonth(int lunarMonth, bool isLeapMonth)
        {
            if (lunarMonth < 1 || lunarMonth > 12) return string.Empty;
            return (isLeapMonth ? "闰" : string.Empty) + LunarMonthNames[lunarMonth - 1] + "月";
        }

        public static string FormatLunarDay(int lunarDay)
        {
            if (lunarDay < 1 || lunarDay > 30) return string.Empty;
            if (lunarDay == 10) return "初十";
            if (lunarDay == 20) return "二十";
            if (lunarDay == 30) return "三十";
            return LunarDayTens[lunarDay / 10] + LunarDayOnes[lunarDay % 10];
        }

        public static CalendarDayInfo GetDayInfo(DateTime date, DateTime todayChina, bool isCurrentMonth)
        {
            DateTime d = date.Date;
            CalendarDayInfo info = new CalendarDayInfo
            {
                Date = d,
                IsCurrentMonth = isCurrentMonth,
                IsTodayChina = d == todayChina.Date,
                IsWeekend = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday
            };

            int ly, lm, ld;
            bool leap;
            if (TryGetLunarDate(d, out ly, out lm, out ld, out leap))
            {
                info.LunarYear = ly;
                info.LunarMonth = lm;
                info.LunarDay = ld;
                info.IsLeapMonth = leap;
                info.LunarMonthText = FormatLunarMonth(lm, leap);
                info.LunarDayText = FormatLunarDay(ld);
                info.LunarShortText = (ld == 1) ? info.LunarMonthText : info.LunarDayText;
                info.GanZhiYear = FormatGanZhiYear(ly);
                info.Zodiac = FormatZodiac(ly);

                AddLunarFestivals(d, lm, ld, leap, info.ChinaFestivals);
            }

            info.SolarTerm = GetSolarTerm(d);
            AddGregorianFestivals(d, info.ChinaFestivals);
            AddUsFederalHolidays(d, info.UsHolidays);

            StatutoryEntry stat = HolidayScheduleStore.GetEntry(d);
            if (stat != null)
            {
                info.StatutoryKind = stat.Kind;
                info.StatutoryName = stat.Name;
            }

            // Pick best single-line label for calendar cell
            if (info.ChinaFestivals.Count > 0)
            {
                info.SubLabelText = ShortenLabel(info.ChinaFestivals[0]);
                info.SubLabelKind = "festival";
            }
            else if (!string.IsNullOrEmpty(info.SolarTerm))
            {
                info.SubLabelText = info.SolarTerm;
                info.SubLabelKind = "term";
            }
            else
            {
                info.SubLabelText = info.LunarShortText;
                info.SubLabelKind = "lunar";
            }

            return info;
        }

        private static string ShortenLabel(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.Length <= 4) return text;
            return text.Substring(0, 4);
        }

        private static void AddLunarFestivals(DateTime date, int lunarMonth, int lunarDay, bool isLeap, List<string> target)
        {
            if (isLeap) return;

            // 除夕: 次日为正月初一
            int nly, nlm, nld;
            bool nleap;
            if (TryGetLunarDate(date.AddDays(1), out nly, out nlm, out nld, out nleap))
            {
                if (!nleap && nlm == 1 && nld == 1)
                {
                    target.Add("除夕");
                }
            }

            if (lunarMonth == 1 && lunarDay == 1) target.Add("春节");
            else if (lunarMonth == 1 && lunarDay == 15) target.Add("元宵节");
            else if (lunarMonth == 2 && lunarDay == 2) target.Add("龙抬头");
            else if (lunarMonth == 5 && lunarDay == 5) target.Add("端午节");
            else if (lunarMonth == 7 && lunarDay == 7) target.Add("七夕节");
            else if (lunarMonth == 7 && lunarDay == 15) target.Add("中元节");
            else if (lunarMonth == 8 && lunarDay == 15) target.Add("中秋节");
            else if (lunarMonth == 9 && lunarDay == 9) target.Add("重阳节");
            else if (lunarMonth == 10 && lunarDay == 1) target.Add("寒衣节");
            else if (lunarMonth == 12 && lunarDay == 8) target.Add("腊八节");
            else if (lunarMonth == 12 && lunarDay == 23) target.Add("北方小年");
            else if (lunarMonth == 12 && lunarDay == 24) target.Add("南方小年");
        }

        private static void AddGregorianFestivals(DateTime d, List<string> target)
        {
            int m = d.Month;
            int day = d.Day;

            if (m == 1 && day == 1) target.Add("元旦");
            else if (m == 2 && day == 14) target.Add("情人节");
            else if (m == 3 && day == 8) target.Add("妇女节");
            else if (m == 3 && day == 12) target.Add("植树节");
            else if (m == 4 && day == 1) target.Add("愚人节");
            else if (m == 5 && day == 1) target.Add("劳动节");
            else if (m == 5 && day == 4) target.Add("青年节");
            else if (m == 6 && day == 1) target.Add("儿童节");
            else if (m == 7 && day == 1) target.Add("建党节");
            else if (m == 8 && day == 1) target.Add("建军节");
            else if (m == 9 && day == 10) target.Add("教师节");
            else if (m == 10 && day == 1) target.Add("国庆节");
            else if (m == 10 && day == 31) target.Add("万圣节");
            else if (m == 12 && day == 24) target.Add("平安夜");
            else if (m == 12 && day == 25) target.Add("圣诞节");

            if (IsNthWeekdayOfMonth(d, DayOfWeek.Sunday, 2) && m == 5) target.Add("母亲节");
            if (IsNthWeekdayOfMonth(d, DayOfWeek.Sunday, 3) && m == 6) target.Add("父亲节");
        }

        private static void AddUsFederalHolidays(DateTime d, List<string> target)
        {
            int m = d.Month;
            int day = d.Day;

            if (m == 1 && day == 1) target.Add("New Year's Day（美国新年）");
            if (m == 1 && IsNthWeekdayOfMonth(d, DayOfWeek.Monday, 3)) target.Add("MLK Day（马丁·路德·金日）");
            if (m == 2 && IsNthWeekdayOfMonth(d, DayOfWeek.Monday, 3)) target.Add("Presidents' Day（总统日）");
            if (m == 5 && IsLastWeekdayOfMonth(d, DayOfWeek.Monday)) target.Add("Memorial Day（阵亡将士纪念日）");
            if (m == 6 && day == 19) target.Add("Juneteenth（六月节）");
            if (m == 7 && day == 4) target.Add("Independence Day（独立日）");
            if (m == 9 && IsNthWeekdayOfMonth(d, DayOfWeek.Monday, 1)) target.Add("Labor Day（美国劳工节）");
            if (m == 10 && IsNthWeekdayOfMonth(d, DayOfWeek.Monday, 2)) target.Add("Columbus Day（哥伦布日）");
            if (m == 11 && day == 11) target.Add("Veterans Day（退伍军人节）");
            if (m == 11 && IsNthWeekdayOfMonth(d, DayOfWeek.Thursday, 4)) target.Add("Thanksgiving（感恩节）");
            if (m == 12 && day == 25) target.Add("Christmas Day（圣诞节）");
        }

        private static bool IsNthWeekdayOfMonth(DateTime d, DayOfWeek dow, int n)
        {
            if (d.DayOfWeek != dow) return false;
            return ((d.Day - 1) / 7) + 1 == n;
        }

        private static bool IsLastWeekdayOfMonth(DateTime d, DayOfWeek dow)
        {
            if (d.DayOfWeek != dow) return false;
            return d.AddDays(7).Month != d.Month;
        }

        public static List<CalendarDayInfo> BuildMonthGrid(int year, int month, DateTime todayChina)
        {
            List<CalendarDayInfo> cells = new List<CalendarDayInfo>(42);
            DateTime firstDay = new DateTime(year, month, 1);
            // Monday = 0 .. Sunday = 6
            int offset = ((int)firstDay.DayOfWeek + 6) % 7;
            DateTime gridStart = firstDay.AddDays(-offset);

            for (int i = 0; i < 42; i++)
            {
                DateTime cur = gridStart.AddDays(i);
                bool inCurrent = cur.Year == year && cur.Month == month;
                cells.Add(GetDayInfo(cur, todayChina, inCurrent));
            }
            return cells;
        }
    }
}
