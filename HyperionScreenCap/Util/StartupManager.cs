using log4net;
using Microsoft.Win32;
using System;

namespace HyperionScreenCap
{
    /// <summary>
    /// Starts the application with Windows, through the Run key of the current user.
    /// </summary>
    internal static class StartupManager
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(StartupManager));
        private const string RUN_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string VALUE_NAME = "HyperionScreenCap";

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using ( RegistryKey key = Registry.CurrentUser.OpenSubKey(RUN_KEY) )
                    {
                        return key?.GetValue(VALUE_NAME) is string value && !string.IsNullOrWhiteSpace(value);
                    }
                }
                catch ( Exception ex )
                {
                    LOG.Warn("Unable to read the startup registration", ex);
                    return false;
                }
            }
        }

        public static void SetEnabled(bool enabled)
        {
            try
            {
                using ( RegistryKey key = Registry.CurrentUser.CreateSubKey(RUN_KEY) )
                {
                    if ( enabled )
                        key.SetValue(VALUE_NAME, $"\"{Environment.ProcessPath}\"");
                    else if ( key.GetValue(VALUE_NAME) != null )
                        key.DeleteValue(VALUE_NAME);
                }
                LOG.Info($"Start with Windows: {enabled}");
            }
            catch ( Exception ex )
            {
                LOG.Error("Unable to change the startup registration", ex);
            }
        }

        /// <summary>
        /// Keeps the registration pointing to this executable after it was moved or updated.
        /// </summary>
        public static void RefreshPath()
        {
            if ( IsEnabled )
                SetEnabled(true);
        }
    }
}
