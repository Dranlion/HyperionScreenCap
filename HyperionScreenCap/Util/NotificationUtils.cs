using HyperionScreenCap.Config;
using HyperionScreenCap.Model;
using log4net;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    class NotificationUtils
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(NotificationUtils));

        private readonly NotifyIcon _trayIcon;

        public NotificationUtils(NotifyIcon trayIcon)
        {
            _trayIcon = trayIcon;
        }

        public void Error(string errorMsg)
        {
            LOG.Error("Error notification: " + errorMsg);
            NotificationLevel level = SettingsManager.Settings.NotificationLevel;
            if ( level != NotificationLevel.Info && level != NotificationLevel.Error )
                return;
            _trayIcon.ShowBalloonTip(5000, "Hyperion Screen Capture", errorMsg, ToolTipIcon.Error);
        }

        public void Info(string infoMsg)
        {
            LOG.Info("Info notification: " + infoMsg);
            if ( SettingsManager.Settings.NotificationLevel != NotificationLevel.Info )
                return;
            _trayIcon.ShowBalloonTip(2000, "Hyperion Screen Capture", infoMsg, ToolTipIcon.Info);
        }
    }
}
