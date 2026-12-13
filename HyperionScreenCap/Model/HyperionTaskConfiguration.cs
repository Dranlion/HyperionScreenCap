using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace HyperionScreenCap.Model
{
    /// <summary>
    /// One captured monitor and the Hyperion servers its image is sent to.
    /// </summary>
    public class HyperionTaskConfiguration
    {
        public const int DEFAULT_SCALING_FACTOR = 32;
        public const int DEFAULT_MAX_FPS = 60;
        public const int DEFAULT_FRAME_CAPTURE_TIMEOUT = 1250;

        public string Id { get; set; }
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Kept to read old settings: DirectX 9 capture was removed in 3.0 and is converted to DirectX 11.
        /// </summary>
        public CaptureMethod CaptureMethod { get; set; } = CaptureMethod.DX11;

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Dx9MonitorIndex { get; set; }

        public int Dx11MaxFps { get; set; } = DEFAULT_MAX_FPS;
        public int Dx11FrameCaptureTimeout { get; set; } = DEFAULT_FRAME_CAPTURE_TIMEOUT;
        public int Dx11ImageScalingFactor { get; set; } = DEFAULT_SCALING_FACTOR;
        public int Dx11AdapterIndex { get; set; }
        public int Dx11MonitorIndex { get; set; }

        /// <summary>
        /// Stable Windows identity of the captured monitor. When set, it takes precedence over the
        /// adapter and monitor indices, which can change after sleep or display changes.
        /// </summary>
        public string Dx11MonitorDevicePath { get; set; }

        /// <summary>
        /// Human readable name of the captured monitor, for display only.
        /// </summary>
        public string Dx11MonitorName { get; set; }

        /// <summary>
        /// Downscale with a compute shader instead of mipmaps (lower video memory use).
        /// </summary>
        public bool Dx11GpuDownscale { get; set; } = true;

        public List<HyperionServer> HyperionServers { get; set; } = new List<HyperionServer>();

        public static HyperionTaskConfiguration BuildUsingDefaultSettings()
        {
            return new HyperionTaskConfiguration
            {
                Id = GetNewId(),
                HyperionServers = new List<HyperionServer> { HyperionServer.BuildUsingDefaultFbsSettings() }
            };
        }

        public static string GetNewId()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        public static bool IsValidScalingFactor(int factor)
        {
            return factor >= 1 && factor <= 256 && (factor & (factor - 1)) == 0;
        }

        /// <summary>
        /// Converts the removed DirectX 9 capture and replaces invalid values with defaults.
        /// </summary>
        public void Normalize()
        {
            if ( CaptureMethod != CaptureMethod.DX11 )
            {
                CaptureMethod = CaptureMethod.DX11;
                Dx11AdapterIndex = 0;
                Dx11MonitorIndex = Math.Max(0, Dx9MonitorIndex);
                Dx11MonitorDevicePath = null;
            }
            Dx9MonitorIndex = 0;

            if ( !IsValidScalingFactor(Dx11ImageScalingFactor) )
                Dx11ImageScalingFactor = DEFAULT_SCALING_FACTOR;
            if ( Dx11MaxFps < 1 || Dx11MaxFps > 500 )
                Dx11MaxFps = DEFAULT_MAX_FPS;
            if ( Dx11FrameCaptureTimeout < 16 || Dx11FrameCaptureTimeout > 60000 )
                Dx11FrameCaptureTimeout = DEFAULT_FRAME_CAPTURE_TIMEOUT;
            if ( Dx11AdapterIndex < 0 )
                Dx11AdapterIndex = 0;
            if ( Dx11MonitorIndex < 0 )
                Dx11MonitorIndex = 0;

            HyperionServers ??= new List<HyperionServer>();
            HyperionServers.RemoveAll(server => server == null || string.IsNullOrWhiteSpace(server.Host));
            foreach ( HyperionServer server in HyperionServers )
                server.Normalize();
        }

        public HyperionTaskConfiguration DeepCopy()
        {
            var copy = (HyperionTaskConfiguration) MemberwiseClone();
            copy.HyperionServers = (HyperionServers ?? new List<HyperionServer>()).Select(server => server.DeepCopy()).ToList();
            return copy;
        }
    }
}
