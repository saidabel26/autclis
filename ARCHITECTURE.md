# autclis architecture

The first version uses a separated-responsibilities architecture without adding unnecessary layers for a small product.

| Component | Responsibility |
| --- | --- |
| `MainWindow` | Coordinates the interface, validation, state, and lifecycle. |
| `NativeAutomation` | Single access point for Windows APIs that inject input and register hotkeys. |
| `MacroRecorder` | Captures global events, filters the app's injected events, and limits motion samples. |
| `ScreenDetector` | Captures small screen regions (GDI) and matches a signal with normalized cross-correlation. |
| `DetectionPlan`, `DetectionRunner` | Split a recording at its wait points and play it, waiting for each signal (continue as recorded, or click while visible). Input and screen checks are injectable for testing. |
| `MainWindow.SignalCrop` | Crop panel inside the main window (which grows smoothly while it is open) to select a signal on a frozen capture. |
| `MacroEvent`, `MacroFile`, `WaitPoint`, `DetectionSignal`, `UserSettings` | Serializable models independent of the interface. |
| `MacroCleanup` | Removes hotkey presses (stop and capture-signal) from recordings. |

Build and distribution:

| Path | Purpose |
| --- | --- |
| `scripts/Publish-Windows.ps1` | Builds the self-contained, compressed single-file `autclis.exe`; `-Installer` also builds `autclis-setup.exe`. |
| `installer/autclis.iss` | Inno Setup script for the per-user installer (Start menu and desktop shortcuts, uninstaller). |
| `.github/workflows/release.yml` | On a `v*` tag, builds both files and publishes a GitHub release with their SHA-256 hashes. |

Development: `dotnet build` and `dotnet run` (Windows, .NET 10 SDK). To publish a new version, update `<Version>` in `autclis.csproj`, commit, and push a matching tag (for example `git tag v0.2.0` and `git push origin v0.2.0`).

This is object-oriented design: each class encapsulates one concept and responsibility. It also applies separation of concerns and composition, without using a complex pattern for its own sake.

As the application grows, the next step is to move state and commands out of `MainWindow` into WPF MVVM ViewModels; native and file services can then be injected without changing the macro format.
