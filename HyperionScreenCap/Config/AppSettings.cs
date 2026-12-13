using HyperionScreenCap.Model;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HyperionScreenCap.Config
{
    public enum AppTheme
    {
        System,
        Light,
        Dark
    }

    /// <summary>
    /// Everything the user can configure. Saved as JSON by <see cref="SettingsManager"/>.
    /// </summary>
    public class AppSettings
    {
        public int SchemaVersion { get; set; } = 1;

        public bool CaptureOnStartup { get; set; } = true;
        public bool PauseOnUserSwitch { get; set; } = true;
        public bool PauseOnSystemSuspend { get; set; } = true;
        public bool CheckUpdateOnStartup { get; set; } = true;
        public NotificationLevel NotificationLevel { get; set; } = NotificationLevel.Error;
        public AppTheme Theme { get; set; } = AppTheme.System;

        public bool ApiEnabled { get; set; }
        public int ApiPort { get; set; } = 9191;
        public bool ApiExcludedTimesEnabled { get; set; }
        public TimeSpan ApiExcludeTimeStart { get; set; } = new TimeSpan(10, 0, 0);
        public TimeSpan ApiExcludeTimeEnd { get; set; } = new TimeSpan(22, 0, 0);

        public List<HyperionTaskConfiguration> HyperionTaskConfigurations { get; set; } = new List<HyperionTaskConfiguration>();

        public AppSettings DeepCopy()
        {
            var copy = (AppSettings) MemberwiseClone();
            copy.HyperionTaskConfigurations = HyperionTaskConfigurations.Select(task => task.DeepCopy()).ToList();
            return copy;
        }

        /// <summary>
        /// true when the remote API must ignore ON/OFF commands right now.
        /// </summary>
        public bool IsInApiExcludedTimeRange(TimeSpan now)
        {
            if ( !ApiExcludedTimesEnabled )
                return false;
            TimeSpan start = ApiExcludeTimeStart;
            TimeSpan end = ApiExcludeTimeEnd;
            if ( start <= end )
                return now >= start && now <= end;
            // The range goes over midnight, e.g. 22:00 -> 07:00
            return now >= start || now <= end;
        }
    }
}
