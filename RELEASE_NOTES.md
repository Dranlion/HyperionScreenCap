## HyperionScreenCap 2.10.0

First release of this fork, focused on stability.

### Fixes
- Sleep, monitor power-off, session lock: capture pauses and resumes cleanly instead of stopping for good.
- Resolution changes, exclusive fullscreen games and display changes no longer stop the capture: it rebuilds itself automatically.
- Screens no longer get swapped: each capture is now tied to a monitor by its identity (name and device path), not by its position in the GPU list.
- Each Hyperion server reconnects on its own, with a bounded timeout and backoff, without blocking the others.

### Improvements
- New "Monitor" selector in the capture settings (recommended over raw adapter/monitor indexes).
- Optional GPU downscale (compute shader) to reduce VRAM use and CPU load.
- Each frame is captured once and sent to every server.
- Fewer allocations per frame.

### Install
Download the zip below, extract it and replace your existing `HyperionScreenCap.exe` (your settings are kept).
