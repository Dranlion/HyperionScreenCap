using HyperionScreenCap.Config;
using log4net;
using System;
using System.Diagnostics;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace HyperionScreenCap
{
    /// <summary>
    /// Small HTTP API to control the capture: GET /API?command=ON|OFF|STATE[&amp;force=true]
    /// </summary>
    class ApiServer
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(ApiServer));

        private readonly MainForm _mainForm;
        private HttpListener _listener;
        private Thread _thread;

        public ApiServer(MainForm mainForm)
        {
            _mainForm = mainForm;
        }

        public void StartServer(string hostname, string port)
        {
            try
            {
                if ( _listener != null )
                    return;

                LOG.Info("Checking if ACL URL is reserved");
                if ( !IsAclUrlReserved(hostname, port) )
                {
                    LOG.Info("ACL URL not reserved. Attempting to reserve.");
                    ReserveAclUrl(hostname, port);
                }

                LOG.Info($"Starting API server: {hostname}:{port}");
                var listener = new HttpListener();
                listener.Prefixes.Add(GetAclUrl(hostname, port));
                listener.Start();
                _listener = listener;
                _thread = new Thread(() => Listen(listener)) { IsBackground = true, Name = "API server" };
                _thread.Start();
                LOG.Info("API server started");
            }
            catch ( Exception ex )
            {
                LOG.Error("Failed to start API server", ex);
                _listener = null;
            }
        }

        public void StopServer()
        {
            HttpListener listener = _listener;
            _listener = null;
            if ( listener == null )
                return;
            LOG.Info("Stopping API server");
            try { listener.Close(); } catch { }
            LOG.Info("API server stopped");
        }

        private void Listen(HttpListener listener)
        {
            while ( listener.IsListening )
            {
                HttpListenerContext context;
                try
                {
                    context = listener.GetContext();
                }
                catch ( Exception )
                {
                    // Listener stopped
                    return;
                }

                try
                {
                    string response = HandleRequest(context.Request);
                    byte[] body = Encoding.UTF8.GetBytes(response);
                    context.Response.ContentType = "text/plain; charset=utf-8";
                    context.Response.ContentLength64 = body.Length;
                    context.Response.OutputStream.Write(body, 0, body.Length);
                }
                catch ( Exception ex )
                {
                    LOG.Error("Error while processing an API request", ex);
                    try { context.Response.StatusCode = 500; } catch { }
                }
                finally
                {
                    try { context.Response.Close(); } catch { }
                }
            }
        }

        private string HandleRequest(HttpListenerRequest request)
        {
            if ( !string.Equals(request.Url?.AbsolutePath.TrimEnd('/'), "/API", StringComparison.OrdinalIgnoreCase) )
                return "Unknown path. Use /API?command=ON, OFF or STATE.";

            string command = (request.QueryString["command"] ?? "").ToUpperInvariant();
            bool force = string.Equals(request.QueryString["force"], "true", StringComparison.OrdinalIgnoreCase);
            LOG.Info($"API command received: {command}");

            switch ( command )
            {
                case "ON":
                case "OFF":
                    if ( !force && SettingsManager.Settings.IsInApiExcludedTimeRange(DateTime.Now.TimeOfDay) )
                        return "API exclude times enabled and within time range.";
                    _mainForm.ToggleCapture(command == "ON" ? MainForm.CaptureCommand.ON : MainForm.CaptureCommand.OFF);
                    return $"API command {command} completed successfully.";

                case "STATE":
                    return _mainForm.CaptureEnabled.ToString();

                default:
                    LOG.Warn("API command empty or invalid");
                    return "No valid API command received.";
            }
        }

        private static string GetAclUrl(string hostname, string port)
        {
            return "http://" + hostname + ":" + port + "/";
        }

        private static bool IsAclUrlReserved(string hostname, string port)
        {
            var aclUrl = GetAclUrl(hostname, port);
            var processStartInfo = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                CreateNoWindow = true,
                UseShellExecute = false,
                Arguments = $"http show urlacl url={aclUrl}",
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true
            };
            using ( Process process = Process.Start(processStartInfo) )
            {
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                return output.Contains(aclUrl);
            }
        }

        private static void ReserveAclUrl(string hostname, string port)
        {
            var aclUrl = GetAclUrl(hostname, port);
            var user = WindowsIdentity.GetCurrent().Name;
            var processStartInfo = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                CreateNoWindow = true,
                UseShellExecute = true,
                Arguments = $"http add urlacl url={aclUrl} user=\"{user}\"",
                WindowStyle = ProcessWindowStyle.Hidden,
                Verb = "runas",
            };
            LOG.Info($"Starting elevated process: {processStartInfo.FileName} {processStartInfo.Arguments}");
            using ( Process process = Process.Start(processStartInfo) )
            {
                process.WaitForExit();
            }
        }
    }
}
