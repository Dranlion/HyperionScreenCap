using HyperionScreenCap.Capture;
using log4net;
using SharpGen.Runtime;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace HyperionScreenCap
{
    /// <summary>
    /// Captures a monitor with the DXGI desktop duplication API and downscales it on the GPU.
    /// </summary>
    class DX11ScreenCapture : IScreenCapture
    {
        private static readonly ILog LOG = LogManager.GetLogger(typeof(DX11ScreenCapture));

        /// <summary>
        /// Box filter computed directly from the desktop image: avoids keeping a full resolution
        /// copy of the screen (with its mip chain) in video memory.
        /// </summary>
        private const string DOWNSCALE_SHADER = @"
#define FACTOR __FACTOR__
Texture2D<float4> Src : register(t0);
RWTexture2D<float4> Dst : register(u0);

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    uint w, h;
    Dst.GetDimensions(w, h);
    if (id.x >= w || id.y >= h)
        return;

    int2 origin = int2(id.xy) * FACTOR;
    float4 sum = float4(0, 0, 0, 0);
    [loop] for (int y = 0; y < FACTOR; y++)
    {
        [loop] for (int x = 0; x < FACTOR; x++)
        {
            sum += Src.Load(int3(origin.x + x, origin.y + y, 0));
        }
    }
    Dst[id.xy] = sum / (FACTOR * FACTOR);
}";

        private static readonly object SHADER_CACHE_LOCK = new object();
        private static readonly Dictionary<int, byte[]> SHADER_CACHE = new Dictionary<int, byte[]>();

        private static readonly FeatureLevel[] FEATURE_LEVELS =
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
            FeatureLevel.Level_10_1,
            FeatureLevel.Level_10_0
        };

        private readonly int _adapterIndex;
        private readonly int _monitorIndex;
        private readonly string _monitorDevicePath;
        private readonly int _scalingFactor;
        private readonly int _maxFps;
        private readonly int _frameCaptureTimeout;
        private readonly bool _gpuDownscaleAllowed;

        private IDXGIFactory1 _factory;
        private IDXGIAdapter1 _adapter;
        private IDXGIOutput _output;
        private IDXGIOutput1 _output1;
        private ID3D11Device _device;
        private ID3D11DeviceContext _context;
        private IDXGIOutputDuplication _duplicatedOutput;

        // Resources are created on the first frame, once the real size of the desktop image is known.
        private bool _resourcesCreated;
        private bool _useGpuDownscale;
        private int _width;
        private int _height;
        private int _scalingFactorLog2;
        private ID3D11Texture2D _stagingTexture;
        private bool _stagingIsBgra;

        // GPU downscale path
        private ID3D11ComputeShader _downscaleShader;
        private ID3D11Texture2D _downscaledTexture;
        private ID3D11UnorderedAccessView _downscaledView;

        // Mipmap path (fallback)
        private ID3D11Texture2D _smallerTexture;
        private ID3D11ShaderResourceView _smallerTextureView;

        private byte[] _frameBuffer;
        private byte[] _lastCapturedFrame;
        private int _minCaptureTime;
        private Stopwatch _captureTimer;
        private bool _disposed;

        public int CaptureWidth { get; private set; }
        public int CaptureHeight { get; private set; }

        /// <summary>
        /// Name of the monitor being captured, once initialized.
        /// </summary>
        public string MonitorName { get; private set; }

        /// <summary>
        /// true when the image is reduced with the compute shader.
        /// </summary>
        public bool UsesGpuDownscale => _useGpuDownscale;

        public static string GetAvailableMonitors()
        {
            StringBuilder response = new StringBuilder();
            int lastAdapter = -1;
            foreach ( MonitorInfo monitor in DisplayInfo.EnumerateMonitors() )
            {
                if ( monitor.AdapterIndex != lastAdapter )
                {
                    if ( lastAdapter != -1 )
                        response.Append('\n');
                    response.Append($"Adapter {monitor.AdapterIndex}: {monitor.AdapterName}\n");
                    lastAdapter = monitor.AdapterIndex;
                }
                response.Append($"\tMonitor {monitor.MonitorIndex}: {monitor.GdiDeviceName} {monitor.FriendlyName} {monitor.Width}×{monitor.Height}\n");
            }
            return response.ToString();
        }

        public DX11ScreenCapture(int adapterIndex, int monitorIndex, string monitorDevicePath, int scalingFactor, int maxFps, int frameCaptureTimeout,
            bool gpuDownscaleAllowed)
        {
            _gpuDownscaleAllowed = gpuDownscaleAllowed;
            _adapterIndex = adapterIndex;
            _monitorIndex = monitorIndex;
            _monitorDevicePath = monitorDevicePath;
            _scalingFactor = scalingFactor;
            _maxFps = maxFps;
            _frameCaptureTimeout = frameCaptureTimeout;
            _disposed = true;
        }

        public void Initialize()
        {
            if ( _scalingFactor < 1 || (_scalingFactor & (_scalingFactor - 1)) != 0 )
                throw new ArgumentException("Invalid scaling factor. Allowed valued are 1, 2, 4, etc.");
            _scalingFactorLog2 = (int) Math.Round(Math.Log(_scalingFactor, 2));

            int adapterIndex = _adapterIndex;
            int monitorIndex = _monitorIndex;
            MonitorName = null;

            // Resolve the monitor from its stable identity, indices can change at any time.
            if ( !string.IsNullOrEmpty(_monitorDevicePath) )
            {
                MonitorInfo monitor = DisplayInfo.FindByDevicePath(_monitorDevicePath);
                if ( monitor == null )
                    throw new CaptureReinitRequiredException($"Monitor not connected: {_monitorDevicePath}");
                adapterIndex = monitor.AdapterIndex;
                monitorIndex = monitor.MonitorIndex;
                MonitorName = monitor.ShortName;
                LOG.Info($"Resolved monitor {monitor.DisplayName} to adapter {adapterIndex}, monitor {monitorIndex}");
            }

            try
            {
                _factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
                _factory.EnumAdapters1((uint) adapterIndex, out _adapter).CheckError();
                _adapter.EnumOutputs((uint) monitorIndex, out _output).CheckError();
                _output1 = _output.QueryInterface<IDXGIOutput1>();
                D3D11.D3D11CreateDevice(_adapter, DriverType.Unknown, DeviceCreationFlags.None, FEATURE_LEVELS, out _device).CheckError();
                _context = _device.ImmediateContext;
            }
            catch ( SharpGenException ex )
            {
                // The adapter or the output disappeared (monitor unplugged, driver reset...)
                throw new CaptureReinitRequiredException($"Unable to open adapter {adapterIndex}, monitor {monitorIndex}: {ex.Message}", ex);
            }

            MonitorName ??= _output.Description.DeviceName;
            _minCaptureTime = 1000 / Math.Max(1, _maxFps);
            _captureTimer = new Stopwatch();
            _resourcesCreated = false;
            _lastCapturedFrame = null;

            // Exposes a sensible size before the first frame; refined once the frame is received.
            var desktopBounds = _output.Description.DesktopCoordinates;
            CaptureWidth = Math.Max(1, (desktopBounds.Right - desktopBounds.Left) / _scalingFactor);
            CaptureHeight = Math.Max(1, (desktopBounds.Bottom - desktopBounds.Top) / _scalingFactor);

            try
            {
                _duplicatedOutput = _output1.DuplicateOutput(_device);
            }
            catch ( SharpGenException ex )
            {
                // Typically E_ACCESSDENIED on the secure desktop (UAC, lock screen) or
                // DXGI_ERROR_UNSUPPORTED / NOT_CURRENTLY_AVAILABLE while the display mode changes.
                throw new CaptureReinitRequiredException($"Unable to duplicate the output: {ex.Message}", ex);
            }

            _disposed = false;
        }

        public byte[] Capture()
        {
            _captureTimer.Restart();
            try
            {
                return ManagedCapture();
            }
            finally
            {
                _captureTimer.Stop();
            }
        }

        private byte[] ManagedCapture()
        {
            IDXGIResource screenResource = null;
            bool frameAcquired = false;
            bool mapped = false;

            try
            {
                Result result = _duplicatedOutput.AcquireNextFrame((uint) _frameCaptureTimeout, out OutduplFrameInfo frameInformation, out screenResource);

                // Nothing changed on screen during the timeout: resend the last frame (may be null)
                if ( result == Vortice.DXGI.ResultCode.WaitTimeout )
                    return _lastCapturedFrame;

                // ACCESS_LOST (mode change, fullscreen switch), ACCESS_DENIED (secure desktop),
                // DEVICE_REMOVED... Everything has to be recreated.
                if ( result.Failure )
                    throw new CaptureReinitRequiredException($"Desktop duplication lost: {result}");
                frameAcquired = true;

                // Only the mouse moved
                if ( frameInformation.LastPresentTime == 0 && _lastCapturedFrame != null )
                    return _lastCapturedFrame;

                using ( var screenTexture = screenResource.QueryInterface<ID3D11Texture2D>() )
                {
                    Texture2DDescription description = screenTexture.Description;
                    if ( !_resourcesCreated )
                        CreateResources(description);
                    else if ( description.Width != _width || description.Height != _height )
                        throw new CaptureReinitRequiredException($"Desktop size changed from {_width}×{_height} to {description.Width}×{description.Height}");

                    if ( _scalingFactor == 1 )
                    {
                        _context.CopyResource(_stagingTexture, screenTexture);
                    }
                    else if ( _useGpuDownscale )
                    {
                        using ( ID3D11ShaderResourceView sourceView = _device.CreateShaderResourceView(screenTexture) )
                        {
                            _context.CSSetShader(_downscaleShader);
                            _context.CSSetShaderResource(0, sourceView);
                            _context.CSSetUnorderedAccessView(0, _downscaledView);
                            _context.Dispatch((uint) ((CaptureWidth + 7) / 8), (uint) ((CaptureHeight + 7) / 8), 1);
                            _context.CSSetShaderResource(0, null);
                            _context.CSSetUnorderedAccessView(0, null);
                            _context.CSSetShader(null);
                        }
                        _context.CopyResource(_stagingTexture, _downscaledTexture);
                    }
                    else
                    {
                        _context.CopySubresourceRegion(_smallerTexture, 0, 0, 0, 0, screenTexture, 0);
                        _context.GenerateMips(_smallerTextureView);
                        _context.CopySubresourceRegion(_stagingTexture, 0, 0, 0, 0, _smallerTexture, (uint) _scalingFactorLog2);
                    }
                }

                MappedSubresource mapSource = _context.Map(_stagingTexture, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                mapped = true;
                _lastCapturedFrame = ToRGBArray(mapSource);
                return _lastCapturedFrame;
            }
            catch ( SharpGenException ex )
            {
                throw new CaptureReinitRequiredException($"DirectX error during capture: {ex.Message}", ex);
            }
            finally
            {
                screenResource?.Dispose();
                if ( mapped )
                {
                    // Fixed OUT_OF_MEMORY issue on AMD Radeon cards. Ignoring all exceptions during unmapping.
                    try { _context.Unmap(_stagingTexture, 0); } catch { }
                }
                if ( frameAcquired )
                {
                    try { _duplicatedOutput.ReleaseFrame(); } catch { }
                }
            }
        }

        private void CreateResources(Texture2DDescription screenDescription)
        {
            _width = (int) screenDescription.Width;
            _height = (int) screenDescription.Height;
            CaptureWidth = Math.Max(1, _width / _scalingFactor);
            CaptureHeight = Math.Max(1, _height / _scalingFactor);

            _useGpuDownscale = _gpuDownscaleAllowed
                && _scalingFactor > 1
                && (screenDescription.BindFlags & BindFlags.ShaderResource) != 0
                && TryCreateGpuDownscale();

            if ( _scalingFactor > 1 && !_useGpuDownscale )
            {
                LOG.Info("Using the mipmap downscale path");
                var smallerTextureDesc = new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint) _width, (uint) _height,
                    arraySize: 1, mipLevels: (uint) (_scalingFactorLog2 + 1),
                    bindFlags: BindFlags.RenderTarget | BindFlags.ShaderResource,
                    usage: ResourceUsage.Default, cpuAccessFlags: CpuAccessFlags.None,
                    sampleCount: 1, sampleQuality: 0, miscFlags: ResourceOptionFlags.GenerateMips);
                _smallerTexture = _device.CreateTexture2D(smallerTextureDesc);
                _smallerTextureView = _device.CreateShaderResourceView(_smallerTexture);
            }

            // The compute shader writes RGBA, the other paths keep the desktop BGRA format.
            _stagingIsBgra = !_useGpuDownscale;
            var stagingTextureDesc = new Texture2DDescription(_stagingIsBgra ? Format.B8G8R8A8_UNorm : Format.R8G8B8A8_UNorm,
                (uint) CaptureWidth, (uint) CaptureHeight,
                arraySize: 1, mipLevels: 1, bindFlags: BindFlags.None, usage: ResourceUsage.Staging,
                cpuAccessFlags: CpuAccessFlags.Read, sampleCount: 1, sampleQuality: 0, miscFlags: ResourceOptionFlags.None);
            _stagingTexture = _device.CreateTexture2D(stagingTextureDesc);

            _resourcesCreated = true;
            LOG.Info($"Capture resources created: {_width}×{_height} -> {CaptureWidth}×{CaptureHeight}, GPU downscale: {_useGpuDownscale}");
        }

        private bool TryCreateGpuDownscale()
        {
            if ( _device.FeatureLevel < FeatureLevel.Level_11_0 )
                return false;
            try
            {
                byte[] bytecode = GetDownscaleShaderBytecode(_scalingFactor);
                _downscaleShader = _device.CreateComputeShader(bytecode);

                var downscaledDesc = new Texture2DDescription(Format.R8G8B8A8_UNorm, (uint) CaptureWidth, (uint) CaptureHeight,
                    arraySize: 1, mipLevels: 1, bindFlags: BindFlags.UnorderedAccess, usage: ResourceUsage.Default,
                    cpuAccessFlags: CpuAccessFlags.None, sampleCount: 1, sampleQuality: 0, miscFlags: ResourceOptionFlags.None);
                _downscaledTexture = _device.CreateTexture2D(downscaledDesc);
                _downscaledView = _device.CreateUnorderedAccessView(_downscaledTexture);
                return true;
            }
            catch ( Exception ex )
            {
                LOG.Warn("GPU downscale unavailable, falling back to mipmaps", ex);
                _downscaledView?.Dispose();
                _downscaledView = null;
                _downscaledTexture?.Dispose();
                _downscaledTexture = null;
                _downscaleShader?.Dispose();
                _downscaleShader = null;
                return false;
            }
        }

        private static byte[] GetDownscaleShaderBytecode(int factor)
        {
            lock ( SHADER_CACHE_LOCK )
            {
                if ( SHADER_CACHE.TryGetValue(factor, out byte[] bytecode) )
                    return bytecode;

                string source = DOWNSCALE_SHADER.Replace("__FACTOR__", factor.ToString(System.Globalization.CultureInfo.InvariantCulture));
                bytecode = Compiler.Compile(source, "main", "downscale.hlsl", "cs_5_0", ShaderFlags.OptimizationLevel3).ToArray();
                SHADER_CACHE[factor] = bytecode;
                return bytecode;
            }
        }

        /// <summary>
        /// Converts the mapped staging texture into a packed RGB array, reusing the same buffer on every frame.
        /// </summary>
        private unsafe byte[] ToRGBArray(MappedSubresource mapSource)
        {
            int width = CaptureWidth;
            int height = CaptureHeight;
            int frameBytes = width * height * 3;
            if ( _frameBuffer == null || _frameBuffer.Length != frameBytes )
                _frameBuffer = new byte[frameBytes];

            byte* source = (byte*) mapSource.DataPointer;
            int rowPitch = (int) mapSource.RowPitch;
            // Red and blue offsets in each 4 byte source pixel
            int red = _stagingIsBgra ? 2 : 0;
            int blue = _stagingIsBgra ? 0 : 2;

            fixed ( byte* frame = _frameBuffer )
            {
                byte* destination = frame;
                for ( int y = 0; y < height; y++ )
                {
                    byte* pixel = source + (long) y * rowPitch;
                    byte* rowEnd = pixel + width * 4;
                    for ( ; pixel < rowEnd; pixel += 4 )
                    {
                        destination[0] = pixel[red];
                        destination[1] = pixel[1];
                        destination[2] = pixel[blue];
                        destination += 3;
                    }
                }
            }
            return _frameBuffer;
        }

        public void DelayNextCapture()
        {
            int remainingFrameTime = _minCaptureTime - (int) _captureTimer.ElapsedMilliseconds;
            if ( remainingFrameTime > 0 )
            {
                Thread.Sleep(remainingFrameTime);
            }
        }

        public void Dispose()
        {
            _duplicatedOutput?.Dispose();
            _duplicatedOutput = null;
            _downscaledView?.Dispose();
            _downscaledView = null;
            _downscaledTexture?.Dispose();
            _downscaledTexture = null;
            _downscaleShader?.Dispose();
            _downscaleShader = null;
            _smallerTextureView?.Dispose();
            _smallerTextureView = null;
            _smallerTexture?.Dispose();
            _smallerTexture = null;
            _stagingTexture?.Dispose();
            _stagingTexture = null;
            _context?.Dispose();
            _context = null;
            _output1?.Dispose();
            _output1 = null;
            _output?.Dispose();
            _output = null;
            _device?.Dispose();
            _device = null;
            _adapter?.Dispose();
            _adapter = null;
            _factory?.Dispose();
            _factory = null;
            _resourcesCreated = false;
            _useGpuDownscale = false;
            _lastCapturedFrame = null;
            _disposed = true;
        }

        public bool IsDisposed()
        {
            return _disposed;
        }
    }
}
