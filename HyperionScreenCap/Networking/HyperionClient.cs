using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using HyperionScreenCap.Config;
using log4net;

namespace HyperionScreenCap.Networking
{
    abstract class HyperionClient : IDisposable
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(HyperionClient));

        public bool Initialized { get; private set; }

        /// <summary>
        /// Number of consecutive connection or send failures, used for the reconnection backoff.
        /// </summary>
        public int ConsecutiveFailures { get; private set; }

        /// <summary>
        /// No reconnection is attempted before this time.
        /// </summary>
        public DateTime NextConnectAttemptUtc { get; private set; } = DateTime.MinValue;

        protected string _host;
        protected int _port;
        protected int _priority;
        protected int _messageDuration;

        private TcpClient _socket;
        protected Stream _stream;
        private DateTime _connectedAtUtc;
        private long _framesSent;

        public HyperionClient(string host, int port, int priority, int messageDuration)
        {
            _host = host;
            _port = port;
            _priority = priority;
            _messageDuration = messageDuration;
        }

        public bool CanAttemptConnect()
        {
            return DateTime.UtcNow >= NextConnectAttemptUtc;
        }

        public void Connect()
        {
            if ( IsConnected() )
            {
                return;
            }
            Disconnect(false);

            var socket = new TcpClient
            {
                SendTimeout = AppConstants.PROTO_CLIENT_SOCKET_TIMEOUT,
                ReceiveTimeout = AppConstants.PROTO_CLIENT_SOCKET_TIMEOUT
            };

            try
            {
                // TcpClient.Connect can block for ~20 s when the host is unreachable (e.g. right after a wake up)
                IAsyncResult connectResult = socket.BeginConnect(_host, _port, null, null);
                if ( !connectResult.AsyncWaitHandle.WaitOne(AppConstants.HYPERION_CONNECT_TIMEOUT_MILLIS) )
                    throw new TimeoutException($"Connection to {_host}:{_port} timed out");
                socket.EndConnect(connectResult);

                _socket = socket;
                _stream = socket.GetStream();
                Initialized = true;
                _connectedAtUtc = DateTime.UtcNow;
                _framesSent = 0;
                OnConnected();
                ConsecutiveFailures = 0;
                NextConnectAttemptUtc = DateTime.MinValue;
            }
            catch
            {
                socket.Close();
                _socket = null;
                _stream = null;
                Initialized = false;
                RegisterFailure();
                throw;
            }
        }

        public bool IsConnected()
        {
            return _socket != null && _socket.Connected;
        }

        /// <summary>
        /// Called after each successful connection, e.g. to register the priority again.
        /// </summary>
        protected virtual void OnConnected()
        {
        }

        public void Dispose()
        {
            Disconnect(true);
        }

        /// <summary>
        /// Closes the connection. The priority is only cleared on a healthy connection: writing on a
        /// broken socket would block until the send timeout.
        /// </summary>
        public void Disconnect(bool clearPriority)
        {
            if ( _socket == null )
                return;

            LOG.Info($"Disconnecting {this}");
            if ( clearPriority )
                TryClearPriority();
            try { _stream?.Dispose(); } catch { }
            try { _socket?.Close(); } catch { }
            _stream = null;
            _socket = null;
            Initialized = false;
            LOG.Info($"{this} disconnected");
        }

        public void SendImageData(byte[] pixeldata, int width, int height)
        {
            if ( !IsConnected() )
                return;
            try
            {
                SendImageDataMessage(pixeldata, width, height);
                _framesSent++;
            }
            catch
            {
                // The server went away (restart, sleep, network...): reconnect later
                double seconds = (DateTime.UtcNow - _connectedAtUtc).TotalSeconds;
                LOG.Warn($"{this}: send failed after {_framesSent} frame(s) of {width}×{height} in {seconds:0.0} s ({(seconds > 0 ? _framesSent / seconds : 0):0.0} frames/s)");
                Disconnect(false);
                RegisterFailure();
                throw;
            }
        }

        private void RegisterFailure()
        {
            ConsecutiveFailures++;
            int exponent = Math.Min(ConsecutiveFailures - 1, 5);
            int delay = Math.Min(AppConstants.HYPERION_RECONNECT_MAX_DELAY_MILLIS, AppConstants.HYPERION_RECONNECT_BASE_DELAY_MILLIS << exponent);
            NextConnectAttemptUtc = DateTime.UtcNow.AddMilliseconds(delay);
        }

        private void TryClearPriority()
        {
            try
            {
                LOG.Info($"Clearing Hyperion priority for {this}");
                if ( IsConnected() ) { SendClearPriorityMessage(); }
                Thread.Sleep(25);
                if ( IsConnected() ) { SendClearPriorityMessage(); }
                LOG.Info($"Hyperion priority cleared for {this}");
            }
            catch ( Exception ex )
            {
                LOG.Error($"Failed to clear Hyperion priority for {this}", ex);
            }
        }

        /// <summary>
        /// Sends a complete message (size header included) in a single write.
        /// </summary>
        protected void WriteMessage(byte[] buffer, int length)
        {
            _stream.Write(buffer, 0, length);
        }

        protected abstract void SendImageDataMessage(byte[] pixeldata, int width, int height);

        protected abstract void SendClearPriorityMessage();

        /// <summary>
        /// Server address, e.g. "192.168.1.10:19400".
        /// </summary>
        public string Endpoint => $"{_host}:{_port}";

        public abstract override String ToString();
    }
}
