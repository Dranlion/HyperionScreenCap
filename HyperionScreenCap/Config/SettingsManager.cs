using HyperionScreenCap.Model;
using log4net;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace HyperionScreenCap.Config
{
    /// <summary>
    /// Loads and saves <see cref="AppSettings"/> in %LocalAppData%\HyperionScreenCap\settings.json.
    /// On the first start, the settings of the 2.x versions (user.config) are imported.
    /// </summary>
    internal static class SettingsManager
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(SettingsManager));
        private static readonly object SAVE_LOCK = new object();

        public static readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private static volatile AppSettings _settings = new AppSettings();

        /// <summary>
        /// Current settings. Never modify this instance: edit a <see cref="AppSettings.DeepCopy"/> and pass it to <see cref="Save"/>.
        /// </summary>
        public static AppSettings Settings => _settings;

        public static string DataDirectory
        {
            get
            {
                string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperionScreenCap");
                Directory.CreateDirectory(directory);
                return directory;
            }
        }

        public static string LogDirectory
        {
            get
            {
                string directory = Path.Combine(DataDirectory, "logs");
                Directory.CreateDirectory(directory);
                return directory;
            }
        }

        public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

        public static void Load()
        {
            AppSettings settings = null;
            string file = SettingsFile;
            if ( File.Exists(file) )
            {
                try
                {
                    settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), JSON_OPTIONS);
                    LOG.Info($"Settings loaded from {file}");
                }
                catch ( Exception ex )
                {
                    string backup = file + ".invalid-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    LOG.Error($"Unable to read {file}, keeping a copy in {backup} and starting with default settings", ex);
                    try { File.Copy(file, backup, true); } catch { }
                }
            }
            else
            {
                settings = ImportLegacySettings();
                if ( settings != null )
                {
                    Normalize(settings);
                    Save(settings);
                }
            }

            settings ??= new AppSettings();
            Normalize(settings);
            _settings = settings;
        }

        public static void Save(AppSettings settings)
        {
            Normalize(settings);
            lock ( SAVE_LOCK )
            {
                string file = SettingsFile;
                string temporaryFile = file + ".tmp";
                File.WriteAllText(temporaryFile, JsonSerializer.Serialize(settings, JSON_OPTIONS));
                File.Move(temporaryFile, file, true);
                _settings = settings;
                LOG.Info($"Settings saved to {file}");
            }
        }

        /// <summary>
        /// Fixes values that would prevent the capture from working.
        /// </summary>
        private static void Normalize(AppSettings settings)
        {
            settings.HyperionTaskConfigurations ??= new List<HyperionTaskConfiguration>();
            settings.HyperionTaskConfigurations.RemoveAll(task => task == null);
            if ( settings.ApiPort <= 0 || settings.ApiPort > 65535 )
                settings.ApiPort = 9191;

            var ids = new HashSet<string>();
            foreach ( HyperionTaskConfiguration task in settings.HyperionTaskConfigurations )
            {
                if ( string.IsNullOrWhiteSpace(task.Id) || !ids.Add(task.Id) )
                {
                    task.Id = HyperionTaskConfiguration.GetNewId();
                    ids.Add(task.Id);
                }
                task.Normalize();
            }
        }

        #region Import of the 2.x settings

        /// <summary>
        /// Reads the most recent user.config written by a 2.x version (.NET Framework settings).
        /// </summary>
        private static AppSettings ImportLegacySettings()
        {
            try
            {
                string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "@sabaatworld");
                if ( !Directory.Exists(root) )
                    return null;

                FileInfo latest = Directory.EnumerateFiles(root, "user.config", SearchOption.AllDirectories)
                    .Select(path => new FileInfo(path))
                    .Where(info => info.Directory?.Parent?.Name.StartsWith("HyperionScreenCap", StringComparison.OrdinalIgnoreCase) == true)
                    .OrderByDescending(info => ParseVersion(info.Directory.Name))
                    .ThenByDescending(info => info.LastWriteTimeUtc)
                    .FirstOrDefault();
                if ( latest == null )
                    return null;

                LOG.Info($"Importing the settings of the previous version from {latest.FullName}");
                AppSettings settings = ParseLegacyUserConfig(XDocument.Load(latest.FullName));
                LOG.Info($"Imported {settings.HyperionTaskConfigurations.Count} capture task(s) from the previous version");
                return settings;
            }
            catch ( Exception ex )
            {
                LOG.Error("Unable to import the settings of the previous version", ex);
                return null;
            }
        }

        private static Version ParseVersion(string text)
        {
            return Version.TryParse(text, out Version version) ? version : new Version(0, 0);
        }

        internal static AppSettings ParseLegacyUserConfig(XDocument document)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ( XElement setting in document.Descendants("setting") )
            {
                string name = (string) setting.Attribute("name");
                if ( name != null )
                    values[name] = setting.Element("value")?.Value ?? "";
            }

            var settings = new AppSettings();
            settings.CaptureOnStartup = GetBool(values, "captureOnStartup", settings.CaptureOnStartup);
            settings.PauseOnUserSwitch = GetBool(values, "pauseOnUserSwitch", settings.PauseOnUserSwitch);
            settings.PauseOnSystemSuspend = GetBool(values, "pauseOnSystemSuspend", settings.PauseOnSystemSuspend);
            settings.CheckUpdateOnStartup = GetBool(values, "checkUpdateOnStartup", settings.CheckUpdateOnStartup);
            settings.ApiEnabled = GetBool(values, "apiEnabled", settings.ApiEnabled);
            settings.ApiExcludedTimesEnabled = GetBool(values, "apiExcludedTimesEnabled", settings.ApiExcludedTimesEnabled);
            settings.ApiPort = GetInt(values, "apiPort", settings.ApiPort);
            settings.ApiExcludeTimeStart = GetTime(values, "apiExcludeTimeStart", settings.ApiExcludeTimeStart);
            settings.ApiExcludeTimeEnd = GetTime(values, "apiExcludeTimeEnd", settings.ApiExcludeTimeEnd);
            if ( values.TryGetValue("notificationLevel", out string level) && Enum.TryParse(level, true, out NotificationLevel notificationLevel) )
                settings.NotificationLevel = notificationLevel;

            if ( values.TryGetValue("hyperionTaskConfigurations", out string json) && !string.IsNullOrWhiteSpace(json) )
            {
                settings.HyperionTaskConfigurations = JsonSerializer.Deserialize<List<HyperionTaskConfiguration>>(json, JSON_OPTIONS)
                    ?? new List<HyperionTaskConfiguration>();
            }
            return settings;
        }

        private static bool GetBool(Dictionary<string, string> values, string name, bool defaultValue)
        {
            return values.TryGetValue(name, out string text) && bool.TryParse(text, out bool value) ? value : defaultValue;
        }

        private static int GetInt(Dictionary<string, string> values, string name, int defaultValue)
        {
            return values.TryGetValue(name, out string text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value : defaultValue;
        }

        private static TimeSpan GetTime(Dictionary<string, string> values, string name, TimeSpan defaultValue)
        {
            if ( !values.TryGetValue(name, out string text) )
                return defaultValue;
            if ( DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) )
                return date.TimeOfDay;
            if ( DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out date) )
                return date.TimeOfDay;
            return defaultValue;
        }

        #endregion
    }
}
