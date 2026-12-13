using HyperionScreenCap.Capture;
using HyperionScreenCap.Config;
using HyperionScreenCap.Model;
using HyperionScreenCap.Networking;
using log4net;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace HyperionScreenCap.Helper
{
    /// <summary>
    /// Captures one monitor and sends it to one or more Hyperion servers.
    /// The capture loop never gives up on its own: capture and connection failures are retried
    /// with an increasing delay until capture is disabled.
    /// </summary>
    class HyperionTask
    {
        public enum TaskState
        {
            Starting,
            WaitingForServer,
            Capturing,
            Retrying,
            Stopped
        }

        public struct ServerState
        {
            public string Name;
            public bool Connected;
        }

        private const int PREVIEW_INTERVAL_MILLIS = 150;
        private const int PREVIEW_REQUEST_LIFETIME_MILLIS = 2000;

        private static readonly ILog LOG = LogManager.GetLogger(typeof(HyperionTask));

        private readonly HyperionTaskConfiguration _configuration;
        private readonly NotificationUtils _notificationUtils;

        private IScreenCapture _screenCapture;
        private readonly List<HyperionClient> _hyperionClients;
        private volatile bool _captureEnabled;
        private volatile bool _reinitRequested;
        private bool _debugFrameSaved;
        private Thread _captureThread;

        // Status shown in the user interface
        private volatile TaskState _state = TaskState.Stopped;
        private volatile string _lastError;
        private double _framesPerSecond;
        private int _framesInWindow;
        private readonly Stopwatch _fpsWindow = new Stopwatch();

        // Live preview: only copied while the user interface asks for it
        private readonly object _previewLock = new object();
        private long _previewRequestedAt = long.MinValue;
        private long _previewCopiedAt = long.MinValue;
        private byte[] _previewFrame;
        private int _previewWidth;
        private int _previewHeight;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public bool CaptureEnabled { get { return _captureEnabled; } }
        public string Id => _configuration.Id;
        public HyperionTaskConfiguration Configuration => _configuration;
        public TaskState State => _state;
        public string LastError => _lastError;
        public double FramesPerSecond => Volatile.Read(ref _framesPerSecond);
        public string MonitorName { get; private set; }
        public int CaptureWidth { get; private set; }
        public int CaptureHeight { get; private set; }
        public bool UsesGpuDownscale { get; private set; }

        public List<ServerState> GetServerStates()
        {
            HyperionClient[] clients;
            lock ( _hyperionClients )
            {
                clients = _hyperionClients.ToArray();
            }
            if ( clients.Length == 0 )
            {
                return _configuration.HyperionServers.Select(server => new ServerState { Name = server.ToString(), Connected = false }).ToList();
            }
            return clients.Select(client => new ServerState { Name = client.Endpoint, Connected = client.IsConnected() }).ToList();
        }

        /// <summary>
        /// Returns a copy of the last frame sent, and keeps copying frames for the next seconds.
        /// Call it periodically while a preview is displayed.
        /// </summary>
        public bool TryGetPreview(out byte[] rgb, out int width, out int height)
        {
            lock ( _previewLock )
            {
                _previewRequestedAt = _clock.ElapsedMilliseconds;
                rgb = _previewFrame;
                width = _previewWidth;
                height = _previewHeight;
                return rgb != null;
            }
        }

        public HyperionTask(HyperionTaskConfiguration configuration, NotificationUtils notificationUtils)
        {
            _configuration = configuration;
            _notificationUtils = notificationUtils;
            _hyperionClients = new List<HyperionClient>();
        }

        /// <summary>
        /// Asks the capture thread to recreate the screen capture, e.g. after a display configuration change.
        /// </summary>
        public void RequestReinit()
        {
            LOG.Info($"{this}: Screen capture re-initialization requested");
            _reinitRequested = true;
        }

        private void EnsureScreenCapture()
        {
            if ( _screenCapture == null )
                _screenCapture = InstantiateScreenCapture();

            if ( !_screenCapture.IsDisposed() )
                return;

            try
            {
                LOG.Info($"{this}: Initializing screen capture");
                _debugFrameSaved = false;
                _screenCapture.Initialize();
                MonitorName = _screenCapture.MonitorName;
                LOG.Info($"{this}: Screen capture initialized on {MonitorName}");
            }
            catch ( Exception )
            {
                _screenCapture.Dispose();
                throw;
            }
        }

        private void DisposeScreenCapture()
        {
            try
            {
                _screenCapture?.Dispose();
            }
            catch ( Exception ex )
            {
                LOG.Warn($"{this}: Error while disposing screen capture", ex);
            }
        }

        private void InstantiateHyperionClients()
        {
            lock ( _hyperionClients )
            {
                foreach ( HyperionServer server in _configuration.HyperionServers )
                {
                    switch ( server.Protocol )
                    {
                        case HyperionServerProtocol.PROTOCOL_BUFFERS:
                            _hyperionClients.Add(new ProtoClient(server.Host, server.Port, server.Priority, server.MessageDuration));
                            break;

                        case HyperionServerProtocol.FLAT_BUFFERS:
                            _hyperionClients.Add(new FbsClient(server.Host, server.Port, server.Priority, server.MessageDuration));
                            break;

                        default:
                            throw new NotImplementedException($"Hyperion server protocol {server.Protocol} is not supported yet");
                    }
                }
            }
        }

        private IScreenCapture InstantiateScreenCapture()
        {
            // DirectX 9 was removed in 3.0: old configurations are converted to DirectX 11 when loaded
            return new DX11ScreenCapture(_configuration.Dx11AdapterIndex, _configuration.Dx11MonitorIndex, _configuration.Dx11MonitorDevicePath,
                _configuration.Dx11ImageScalingFactor, _configuration.Dx11MaxFps, _configuration.Dx11FrameCaptureTimeout,
                _configuration.Dx11GpuDownscale);
        }

        private void DisconnectHyperionClients()
        {
            foreach ( HyperionClient hyperionClient in _hyperionClients )
            {
                try
                {
                    hyperionClient.Dispose();
                }
                catch ( Exception ex )
                {
                    LOG.Warn($"{this}: Error while disconnecting {hyperionClient}", ex);
                }
            }
        }

        /// <summary>
        /// Connects the clients that are not connected yet. Each server is handled independently:
        /// one server being down does not stop the others.
        /// </summary>
        /// <returns>true if at least one server is connected</returns>
        private bool ConnectHyperionClients()
        {
            bool anyConnected = false;
            foreach ( HyperionClient hyperionClient in _hyperionClients )
            {
                if ( !hyperionClient.IsConnected() && hyperionClient.CanAttemptConnect() )
                {
                    try
                    {
                        LOG.Info($"{this}: Connecting {hyperionClient}");
                        hyperionClient.Connect();
                        LOG.Info($"{this}: {hyperionClient} connected");
                        _notificationUtils.Info($"Connected to Hyperion server using {hyperionClient}!");
                    }
                    catch ( Exception ex )
                    {
                        LOG.Warn($"{this}: Failed to connect {hyperionClient} (attempt {hyperionClient.ConsecutiveFailures}): {ex.Message}");
                        if ( hyperionClient.ConsecutiveFailures == AppConstants.NOTIFY_AFTER_FAILURES )
                            _notificationUtils.Error($"Failed to connect to Hyperion server using {hyperionClient}. Retrying in the background.");
                    }
                }
                if ( hyperionClient.IsConnected() )
                    anyConnected = true;
            }
            return anyConnected;
        }

        private void TransmitFrame(byte[] imageData)
        {
            int width = _screenCapture.CaptureWidth;
            int height = _screenCapture.CaptureHeight;
            CaptureWidth = width;
            CaptureHeight = height;
            UsesGpuDownscale = _screenCapture.UsesGpuDownscale;
            SaveDebugFrame(imageData, width, height);
            UpdateFrameRate();
            UpdatePreview(imageData, width, height);
            foreach ( HyperionClient hyperionClient in _hyperionClients )
            {
                if ( !hyperionClient.IsConnected() )
                    continue;
                try
                {
                    hyperionClient.SendImageData(imageData, width, height);
                }
                catch ( Exception ex )
                {
                    LOG.Warn($"{this}: Error while sending image to {hyperionClient}, will reconnect: {ex.Message}");
                }
            }

        }

        private void UpdateFrameRate()
        {
            if ( !_fpsWindow.IsRunning )
                _fpsWindow.Start();
            _framesInWindow++;
            long elapsed = _fpsWindow.ElapsedMilliseconds;
            if ( elapsed >= 1000 )
            {
                Volatile.Write(ref _framesPerSecond, _framesInWindow * 1000.0 / elapsed);
                _framesInWindow = 0;
                _fpsWindow.Restart();
            }
        }

        private void ResetFrameRate()
        {
            _framesInWindow = 0;
            _fpsWindow.Reset();
            Volatile.Write(ref _framesPerSecond, 0);
        }

        private void UpdatePreview(byte[] imageData, int width, int height)
        {
            long now = _clock.ElapsedMilliseconds;
            lock ( _previewLock )
            {
                if ( now - _previewRequestedAt > PREVIEW_REQUEST_LIFETIME_MILLIS || now - _previewCopiedAt < PREVIEW_INTERVAL_MILLIS )
                    return;
                int length = width * height * 3;
                if ( imageData.Length < length )
                    return;
                // A new array each time: the user interface may still be reading the previous one
                var copy = new byte[length];
                Buffer.BlockCopy(imageData, 0, copy, 0, length);
                _previewFrame = copy;
                _previewWidth = width;
                _previewHeight = height;
                _previewCopiedAt = now;
            }
        }

        /// <summary>
        /// Logs the brightness of the first frame after each initialization, to spot black captures.
        /// </summary>
        private void SaveDebugFrame(byte[] imageData, int width, int height)
        {
            if ( _debugFrameSaved )
                return;
            _debugFrameSaved = true;
            int length = Math.Min(imageData.Length, width * height * 3);
            long sum = 0;
            for ( int i = 0; i < length; i++ )
                sum += imageData[i];
            double average = length == 0 ? 0 : (double) sum / length;
            LOG.Info($"{this}: First frame {width}×{height}, GPU downscale {_screenCapture.UsesGpuDownscale}, average brightness {average:0.0}/255");
        }

        private void CaptureLoop()
        {
            InstantiateHyperionClients();
            int captureFailures = 0;
            bool failureNotified = false;

            while ( _captureEnabled )
            {
                try
                {
                    if ( _reinitRequested )
                    {
                        _reinitRequested = false;
                        DisposeScreenCapture();
                    }

                    if ( !ConnectHyperionClients() )
                    {
                        // No server reachable: don't capture for nothing
                        _state = TaskState.WaitingForServer;
                        ResetFrameRate();
                        InterruptibleSleep(AppConstants.NO_SERVER_POLL_INTERVAL_MILLIS);
                        continue;
                    }

                    EnsureScreenCapture();
                    _state = TaskState.Capturing;
                    byte[] imageData = _screenCapture.Capture();
                    if ( imageData != null )
                        TransmitFrame(imageData);
                    _screenCapture.DelayNextCapture();

                    if ( captureFailures > 0 )
                    {
                        LOG.Info($"{this}: Screen capture recovered after {captureFailures} failure(s)");
                        if ( failureNotified )
                            _notificationUtils.Info("Screen capture resumed");
                        captureFailures = 0;
                        failureNotified = false;
                        _lastError = null;
                    }
                }
                catch ( Exception ex )
                {
                    captureFailures++;
                    _state = TaskState.Retrying;
                    _lastError = ex.Message;
                    ResetFrameRate();
                    if ( ex is CaptureReinitRequiredException )
                        LOG.Info($"{this}: Screen capture must be re-initialized (failure {captureFailures}): {ex.Message}");
                    else
                        LOG.Error($"{this}: Exception in screen capture (failure {captureFailures})", ex);

                    // Unknown errors may come from a broken capture object as well: recreate it
                    DisposeScreenCapture();

                    if ( captureFailures == AppConstants.NOTIFY_AFTER_FAILURES )
                    {
                        _notificationUtils.Error($"Screen capture interrupted: {ex.Message}. Retrying in the background.");
                        failureNotified = true;
                    }

                    int exponent = Math.Min(captureFailures - 1, 5);
                    int delay = Math.Min(AppConstants.CAPTURE_RETRY_MAX_DELAY_MILLIS, AppConstants.CAPTURE_RETRY_BASE_DELAY_MILLIS << exponent);
                    InterruptibleSleep(delay);
                }
            }
        }

        /// <summary>
        /// Sleeps while staying responsive to stop and re-initialization requests.
        /// </summary>
        private void InterruptibleSleep(int millis)
        {
            const int step = 50;
            int remaining = millis;
            while ( remaining > 0 && _captureEnabled && !_reinitRequested )
            {
                Thread.Sleep(Math.Min(step, remaining));
                remaining -= step;
            }
        }

        private void RunCapture()
        {
            try
            {
                CaptureLoop();
            }
            catch ( Exception ex )
            {
                LOG.Error($"{this}: Unexpected error, capture stopped", ex);
                _notificationUtils.Error($"Screen capture stopped: {ex.Message}");
                _captureEnabled = false;
            }
            finally
            {
                DisposeScreenCapture();
                DisconnectHyperionClients();
                _state = TaskState.Stopped;
                ResetFrameRate();
            }
            LOG.Info($"{this}: Screen Capture finished");
        }

        public void EnableCapture()
        {
            LOG.Info($"{this}: Enabling screen capture");
            _captureEnabled = true;
            _state = TaskState.Starting;
            _captureThread = new Thread(RunCapture) { IsBackground = true, Name = $"Capture {_configuration.Id}" };
            _captureThread.Start();
        }

        public void DisableCapture()
        {
            LOG.Info($"{this}: Disabling screen capture");
            _captureEnabled = false;
        }

        /// <summary>
        /// Waits for the capture thread to release the screen and the connections.
        /// </summary>
        public bool WaitForStop(int timeoutMillis)
        {
            Thread thread = _captureThread;
            return thread == null || thread.Join(Math.Max(0, timeoutMillis));
        }

        public override String ToString()
        {
            return $"HyperionTask[ConfigurationId: {_configuration.Id}]";
        }
    }
}
