## HyperionScreenCap 3.0

### Highlights
- **Runs on .NET 10.** Nothing else to install: no .NET Framework, DirectX runtime or Visual C++ redistributable.
- **New settings window.** Each screen shows a live preview of the image sent to Hyperion and its state (FPS, connected servers, errors). The screen editor is clearer: monitor by name, image size with the resulting resolution, servers with a connection test.
- **Start with Windows** option and **light / dark theme** (follows Windows by default).

### Under the hood
- SharpDX and SlimDX (unmaintained) replaced by Vortice.Windows.
- Google.FlatBuffers instead of FlatBuffers.Core; Protobuf messages encoded directly (no more Google.ProtocolBuffers 2.4); messages sent in a single write with reused buffers.
- HTTP API on HttpListener, update check with HttpClient, settings in JSON, log4net 3.6.

### Upgrading from 2.x
- Your settings are imported automatically on the first start. They are now stored in `%LocalAppData%\HyperionScreenCap\settings.json`, the logs in `%LocalAppData%\HyperionScreenCap\logs`.
- DirectX 9 capture was removed (Windows 10 or later is required). DirectX 9 captures are converted to DirectX 11: check their monitor in the settings.
- Quit the 2.x version before starting this one.

### Download
- `…-win-x64.zip`: works as is (the .NET runtime is included).
- `…-win-x64-requires-dotnet10.zip`: much smaller, needs the .NET 10 Desktop Runtime.
