using HyperionScreenCap.Config;
using log4net;
using log4net.Config;
using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace HyperionScreenCap
{
    internal static class Program
    {
        private const string SINGLE_INSTANCE_MUTEX = @"Local\HyperionScreenCap.SingleInstance";

        private static ILog LOG;

        [STAThread]
        private static void Main()
        {
            ConfigureLog4Net();
            LOG = LogManager.GetLogger(typeof(Program));
            LOG.Info("**********************************************************");
            LOG.Info($"Application startup, version {Helper.UpdateChecker.CurrentVersionText}, {Environment.OSVersion}");
            LOG.Info("**********************************************************");

            using ( var mutex = new Mutex(true, SINGLE_INSTANCE_MUTEX, out bool createdNew) )
            {
                if ( !createdNew )
                {
                    LOG.Error("Hyperion Screen Capture process already running.");
                    MessageBox.Show("Hyperion Screen Capture is already running. Look for its icon in the notification area.",
                        "Hyperion Screen Capture", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.ThreadException += (sender, e) => LOG.Error("Unhandled UI exception", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (sender, e) => LOG.Fatal("Unhandled exception", e.ExceptionObject as Exception);

                SettingsManager.Load();
                StartupManager.RefreshPath();
                ApplicationConfiguration.Initialize();
                Theme.Apply(SettingsManager.Settings.Theme);

                Application.Run(new MainForm());
            }
        }

        private static void ConfigureLog4Net()
        {
            GlobalContext.Properties["logFilePath"] = Path.Combine(MiscUtils.GetLogDirectory(), AppConstants.LOG_FILE_NAME);
            using ( var configStream = new MemoryStream(Encoding.UTF8.GetBytes(AppResources.LogConfiguration)) )
            {
                XmlConfigurator.Configure(LogManager.GetRepository(Assembly.GetEntryAssembly()), configStream);
            }
        }
    }
}
