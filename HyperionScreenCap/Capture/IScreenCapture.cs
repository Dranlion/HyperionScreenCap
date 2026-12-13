using System;

namespace HyperionScreenCap.Capture
{
    interface IScreenCapture : IDisposable
    {
        int CaptureWidth { get; }
        int CaptureHeight { get; }
        string MonitorName { get; }
        bool UsesGpuDownscale { get; }
        void Initialize();
        byte[] Capture();
        void DelayNextCapture();
        bool IsDisposed();
    }
}
