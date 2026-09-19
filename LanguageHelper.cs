using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace get_link_manga
{
    public static class LanguageHelper
    {
        private static readonly Dictionary<string, string> _englishMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _vietnameseMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _reverseVietnameseToEnglish = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _syncLock = new object();
        private static bool _initialized = false;

        public static bool IsVietnameseUi { get; set; } = false;

        public static void Initialize()
        {
            lock (_syncLock)
            {
                if (_initialized) return;
                try
                {
                    LoadLanguageFiles();
                }
                catch
                {
                }
                _initialized = true;
            }
        }

        public static void Reload()
        {
            lock (_syncLock)
            {
                _englishMap.Clear();
                _vietnameseMap.Clear();
                _reverseVietnameseToEnglish.Clear();
                _initialized = false;
                Initialize();
            }
        }

        private static void LoadLanguageFiles()
        {
            string mdPath = ResolveFilePath("languages.md");
            if (File.Exists(mdPath))
            {
                LoadMarkdownTable(mdPath);
                return;
            }

            string enPath = ResolveFilePath("english.ini");
            string viPath = ResolveFilePath("vietnamese.ini");

            if (File.Exists(enPath))
            {
                LoadIniIntoMap(enPath, _englishMap, null);
            }

            if (File.Exists(viPath))
            {
                LoadIniIntoMap(viPath, _vietnameseMap, _reverseVietnameseToEnglish);
            }
        }

        private static void LoadMarkdownTable(string filePath)
        {
            try
            {
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                int colEnIndex = 0;
                int colViIndex = 1;
                bool headerFound = false;

                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("|"))
                    {
                        continue;
                    }

                    List<string> cells = SplitMarkdownRow(line);
                    if (cells.Count < 2) continue;

                    if (!headerFound)
                    {
                        bool isHeader = false;
                        for (int i = 0; i < cells.Count; i++)
                        {
                            string c = cells[i].ToLowerInvariant();
                            if (c.Contains("english") || c.Contains("eng"))
                            {
                                colEnIndex = i;
                                isHeader = true;
                            }
                            else if (c.Contains("vietnamese") || c.Contains("vi"))
                            {
                                colViIndex = i;
                                isHeader = true;
                            }
                        }

                        if (isHeader)
                        {
                            headerFound = true;
                            continue;
                        }
                    }

                    // Skip delimiter row | :--- | :--- |
                    if (line.Replace("|", "").Replace("-", "").Replace(":", "").Replace(" ", "").Length == 0)
                    {
                        continue;
                    }

                    string en = colEnIndex < cells.Count ? cells[colEnIndex].Trim() : string.Empty;
                    string vi = colViIndex < cells.Count ? cells[colViIndex].Trim() : en;

                    if (string.IsNullOrEmpty(en)) continue;
                    if (string.IsNullOrEmpty(vi)) vi = en;

                    vi = NormalizeMojibakeText(vi);

                    _englishMap[en] = en;
                    _vietnameseMap[en] = vi;

                    if (en.Equals("AppTitle_EN", StringComparison.OrdinalIgnoreCase))
                    {
                        _englishMap["AppTitle_EN"] = vi;
                    }
                    else if (en.Equals("AppTitle_VI", StringComparison.OrdinalIgnoreCase))
                    {
                        _vietnameseMap["AppTitle_VI"] = vi;
                    }
                    else if (en.Equals("AppTitle", StringComparison.OrdinalIgnoreCase))
                    {
                        _vietnameseMap["AppTitle"] = vi;
                    }

                    if (!string.IsNullOrEmpty(vi))
                    {
                        _reverseVietnameseToEnglish[vi] = en;
                    }
                }

                if (!_englishMap.ContainsKey("AppTitle_EN")) _englishMap["AppTitle_EN"] = "Comic-GMTPC v1.0 - English";
                if (!_vietnameseMap.ContainsKey("AppTitle_VI")) _vietnameseMap["AppTitle_VI"] = "Comic-GMTPC v1.0 - Tiếng Việt";
            }
            catch { }
        }

        private static List<string> SplitMarkdownRow(string line)
        {
            var cells = new List<string>();
            var sb = new StringBuilder();
            bool escape = false;

            string content = line.Trim();
            if (content.StartsWith("|")) content = content.Substring(1);
            if (content.EndsWith("|") && !content.EndsWith("\\|")) content = content.Substring(0, content.Length - 1);

            for (int i = 0; i < content.Length; i++)
            {
                char c = content[i];
                if (escape)
                {
                    if (c == '|') sb.Append('|');
                    else if (c == 'n') sb.Append('\n');
                    else if (c == 'r') sb.Append('\r');
                    else if (c == 't') sb.Append('\t');
                    else if (c == '\\') sb.Append('\\');
                    else
                    {
                        sb.Append('\\');
                        sb.Append(c);
                    }
                    escape = false;
                }
                else if (c == '\\')
                {
                    escape = true;
                }
                else if (c == '|')
                {
                    cells.Add(sb.ToString().Trim());
                    sb.Clear();
                }
                else
                {
                    sb.Append(c);
                }
            }

            if (escape) sb.Append('\\');
            cells.Add(sb.ToString().Trim());
            return cells;
        }

        private static string ResolveFilePath(string filename)
        {
            try
            {
                string appRoot = PortablePaths.AppRoot;
                if (!string.IsNullOrEmpty(appRoot))
                {
                    string pathInAppRoot = Path.Combine(appRoot, filename);
                    if (File.Exists(pathInAppRoot)) return pathInAppRoot;
                }
            }
            catch { }

            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    string pathInBaseDir = Path.Combine(baseDir, filename);
                    if (File.Exists(pathInBaseDir)) return pathInBaseDir;
                }
            }
            catch { }

            return filename;
        }

        private static void LoadIniIntoMap(string filePath, Dictionary<string, string> targetMap, Dictionary<string, string> reverseMap)
        {
            try
            {
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("["))
                    {
                        continue;
                    }

                    string key;
                    string val;

                    if (line.StartsWith("\""))
                    {
                        int quoteEnd = line.IndexOf('"', 1);
                        if (quoteEnd <= 0) continue;
                        key = line.Substring(1, quoteEnd - 1);
                        int eq = line.IndexOf('=', quoteEnd + 1);
                        if (eq <= 0) continue;
                        val = line.Substring(eq + 1).Trim();
                    }
                    else
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        key = line.Substring(0, eq).Trim();
                        val = line.Substring(eq + 1).Trim();
                    }

                    if (val.StartsWith("\"") && val.EndsWith("\"") && val.Length >= 2)
                    {
                        val = val.Substring(1, val.Length - 2);
                    }

                    val = val.Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t");

                    targetMap[key] = val;

                    if (reverseMap != null && !string.IsNullOrEmpty(val))
                    {
                        reverseMap[val] = key;
                    }
                }
            }
            catch { }
        }

        public static string Get(string key, bool isVietnamese)
        {
            Initialize();
            if (string.IsNullOrEmpty(key)) return key;

            if (isVietnamese)
            {
                if (_vietnameseMap.TryGetValue(key, out string vi) && !string.IsNullOrEmpty(vi))
                {
                    return vi;
                }
            }
            else
            {
                if (_englishMap.TryGetValue(key, out string en) && !string.IsNullOrEmpty(en))
                {
                    return en;
                }
            }

            return key;
        }

        public static string Get(string key, string defaultValue, bool isVietnamese)
        {
            Initialize();
            if (string.IsNullOrEmpty(key)) return defaultValue;

            string val = Get(key, isVietnamese);
            return (val == key && val != defaultValue) ? defaultValue : val;
        }

        public static string Get(string key, string defaultValue)
        {
            return Get(key, defaultValue, IsVietnameseUi);
        }

        public static string Get(string key)
        {
            return Get(key, IsVietnameseUi);
        }

        public static string Translate(string currentText, bool toVietnamese)
        {
            Initialize();
            if (string.IsNullOrWhiteSpace(currentText)) return currentText;

            string normalized = NormalizeMojibakeText(currentText)?.Trim();
            if (string.IsNullOrWhiteSpace(normalized)) return currentText;

            if (toVietnamese)
            {
                if (_vietnameseMap.TryGetValue(normalized, out string viVal))
                {
                    return viVal;
                }

                if (_reverseVietnameseToEnglish.ContainsKey(normalized))
                {
                    return normalized;
                }

                return normalized;
            }
            else
            {
                if (_reverseVietnameseToEnglish.TryGetValue(normalized, out string enKey))
                {
                    if (_englishMap.TryGetValue(enKey, out string enVal))
                    {
                        return enVal;
                    }
                    return enKey;
                }

                if (_englishMap.TryGetValue(normalized, out string directEn))
                {
                    return directEn;
                }

                return normalized;
            }
        }

        public static string NormalizeMojibakeText(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !LooksLikeMojibake(value))
            {
                return value;
            }

            string current = value;
            for (int i = 0; i < 2; i++)
            {
                try
                {
                    string decoded = Encoding.UTF8.GetString(Encoding.GetEncoding(1252).GetBytes(current));
                    if (CountMojibakeMarkers(decoded) >= CountMojibakeMarkers(current))
                    {
                        break;
                    }

                    current = decoded;
                }
                catch
                {
                    break;
                }
            }

            return current;
        }

        private static bool LooksLikeMojibake(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.IndexOf("Ã", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("Â", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("â", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("ð", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("ï¿½", StringComparison.Ordinal) >= 0 ||
                   value.IndexOf("\uFFFD", StringComparison.Ordinal) >= 0;
        }

        private static int CountMojibakeMarkers(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return 0;
            }

            return CountMarker(value, "Ã") +
                   CountMarker(value, "Â") +
                   CountMarker(value, "â") +
                   CountMarker(value, "ð") +
                   CountMarker(value, "ï¿½") +
                   CountMarker(value, "\uFFFD");
        }

        private static int CountMarker(string value, string marker)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(marker))
            {
                return 0;
            }

            int count = 0;
            int index = 0;
            while ((index = value.IndexOf(marker, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += marker.Length;
                if (marker.Length == 0) break;
            }

            return count;
        }
    }
}
