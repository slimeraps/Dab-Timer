# WAV WRLD Dab Timer 2.0.1

A small offline Windows timer with a countdown dial, a five-phase timeline and three independent sound cues. Built in C# with WPF for Windows 10 and 11 x64 with .NET Framework 4.8.

![Dab Timer at rest](docs/timer.png)

## Try it

Run [Dab Timer.exe](dist/Dab%20Timer.exe) directly or close any previous version and run [DabTimerSetup-2.0.1.exe](release/DabTimerSetup-2.0.1.exe). Setup installs for the current user in `%LOCALAPPDATA%\Programs\Dab Timer`, creates shortcuts, and registers an uninstaller. Installing is optional. These builds are unsigned.

Press **F8** with the window focused or click **Test cycle**. A one-second lead-in and two seconds per phase let you check all five states and all three alert selections in 11 seconds. The readout moves through your configured times at an accelerated rate. Press F8 again to cancel. A test never replaces a running session or closes the app. Longer previews can be cut short by the next alert.

| Control | Action |
| --- | --- |
| Space | Start, pause or resume |
| R | Stop playback and return to the beginning |
| F8 | Start or cancel a test cycle |
| Pin | Keep the window above others |
| Timeline → Edit | Change the first three durations and both dial colors while idle |
| Close after session | Exit after the final sound finishes. Off by default |

Drag the title bar to move the window. In the editor, press Enter to apply or Escape to cancel.

## OBS capture

The center and the space outside the timer are solid black (`#000000`). A narrow halo follows the ring colors. Toggle **Ring glow** in the Timeline panel to remove it immediately, even mid-session. The app remembers your choice. No side waves appear in either mode.

For an 896 × 584 capture, crop 74 px from the left, 89 px from the top, 462 px from the right and 135 px from the bottom. This leaves a centered 360 × 360 timer. Scale the margins proportionally for a larger or smaller source. Use F8 to check the overlay through the full cycle.

## Timeline

The one-second lead-in precedes the main countdown. The defaults preserve the original 90-second countdown and 30-second follow-up.

| Phase | Default duration | Alert at the end |
| --- | ---: | --- |
| Heat | 30 s | Ripple |
| Cooling | 40 s | — |
| Get ready | 20 s | Signal at countdown zero |
| Drop dab | 10 s | — |
| Dab time | 20 s | Ember on session completion |

## Sounds

![Sound controls](docs/sounds.png)

- Choose **Sounds**. Select the folder button on an alert to import a WAV or MP3. Use its dropdown to choose an existing sound or **Silent**. Use the play button to preview or stop it.
- **Timer ended** plays when the main countdown reaches zero. **Session complete** plays after the last two phases.
- Each import can be up to 16 MiB. Playback uses Windows media codecs and is capped at 30 seconds. A new cue replaces the previous one. Pause, reset and exit stop active playback.
- Volume and mute affect only this app. Missing or unplayable custom sounds fall back to Signal with a visible message.
- A local copy lives in `%APPDATA%\DabTimer\sounds-v2`. The original file can move. To remove an imported sound, switch its alerts to other sounds, close the app and remove its `custom-` file from that folder.
- Settings are stored in `%APPDATA%\DabTimer\settings-v2.txt`. The first launch can read volume and colors from v1's `settings.txt` without modifying it. The old gradient now colors the dial. Uninstalling keeps settings and sounds.

## Build and verify

Run from the repository root in PowerShell on 64-bit Windows. The build uses the local .NET Framework compiler. No NuGet restore or separate .NET SDK is needed.

```powershell
.\build.ps1 -Test
```

The command compiles the app, runs timer, audio, settings and WPF integration tests, builds the installer, and verifies that its embedded app matches the executable byte for byte. The tests use isolated temporary directories, do not install the app, and do not play audible alerts. Set `DAB_TEST_IMAGES` to a directory to render the UI states during tests.

Outputs are `bin\Dab Timer.exe` and `bin\DabTimerSetup-2.0.1.exe`. Copy verified outputs to the corresponding dist and release paths when preparing a version. Earlier versions remain in [release](release/).

### Implementation

- `TimerEngine.cs` samples elapsed time from a monotonic stopwatch. Delayed UI frames skip obsolete alerts and cannot accumulate countdown drift.
- `Dashboard.xaml` and the Dashboard partial class implement the timer, keyboard shortcuts, timeline, sound controls and editor. `Dial.cs` draws the face when the palette changes. Only the progress arc and marker move on clock updates. The UI timer stops when idle, paused or complete.
- `AudioService.cs` controls a single playback channel. Built-in filenames include the content digest to avoid stale caches. The three original notification effects were generated with Sound and converted to mono PCM for embedding.
- `Settings.cs` validates saved values, migrates v1 preferences and writes replacements atomically.
- `src/DabTimerInstaller` contains the per-user installer and uninstaller. Setup supports `/silent` and `/uninstall`.

See the [1.2 README](https://github.com/slimeraps/Dab-Timer/blob/1.2/README.md) for the original build instructions and version history.
