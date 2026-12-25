# WAV WRLD Dab Timer 2.2.1

A small offline Windows timer with a countdown dial, a five-phase timeline and three independent sound cues. Built in C# with WPF for Windows 10 and 11 x64 with .NET Framework 4.8.

## Download

- [Windows installer](https://github.com/slimeraps/Dab-Timer/releases/download/2.2.1/DabTimerSetup-2.2.1.exe) — Close Dab Timer before installing or upgrading. Setup installs for the current user in `%LOCALAPPDATA%\Programs\Dab Timer`, creates shortcuts and registers an uninstaller.
- [Portable ZIP](https://github.com/slimeraps/Dab-Timer/releases/download/2.2.1/DabTimer-2.2.1-win-x64.zip) — Extract the archive and run `Dab Timer.exe` directly.

Both builds are unsigned. The [standalone executable](dist/Dab%20Timer.exe) and [installer](release/DabTimerSetup-2.2.1.exe) are also available in this repository.

## Controls

The timer area stays solid black until you press **Start timer**, Space or F8. Reset, R and cancelling a test return it to black. Start and Reset remain outside the OBS crop.

Press **F8** with the window focused or click **Test cycle**. A one-second lead-in and two seconds per phase let you check all five states and all three alert selections in 11 seconds. The readout moves through your configured times at an accelerated rate. Press F8 again to cancel. A test never replaces a running session or closes the app. Longer previews can be cut short by the next alert.

| Control | Action |
| --- | --- |
| Space | Start, pause or resume |
| R | Stop playback and return to the beginning |
| F8 | Start or cancel a test cycle |
| Pin | Keep the window above others |
| Drawer icon beside Test cycle | Show or hide Timeline and Sounds. The drawer starts closed and remembers your choice |
| Timeline → Edit | Set Heat, Cooling, Drop dab and Dab time while stopped |
| Close after session | Fade the window to black during the last four seconds of Dab time and close after the final cue. Off by default |

Drag the title bar to move the window. In the editor, press Enter to apply or Escape to cancel.

If Dab time lasts less than four seconds, the whole phase fades. Pausing freezes the fade. The display reaches solid black at zero and stays black while the final cue plays. In a test cycle, the display fades back in and the app stays open.

## OBS capture

The center and the space outside the timer are solid black (`#000000`). The digits, label, ring and halo change colors together. The halo peaks below 25% opacity and fades to black. Toggle **Ring glow** in the Timeline panel to remove it immediately, even mid-session. The app remembers your choice. No side waves appear in either mode.

Close the drawer for the largest centered dial. Start and Reset stay below the crop. Use these margins for an 896 × 584 source and scale them proportionally for other capture sizes.

| Drawer | Left | Top | Right | Bottom | Result |
| --- | ---: | ---: | ---: | ---: | --- |
| Closed | 228 px | 72 px | 228 px | 72 px | 440 × 440 |
| Open | 74 px | 89 px | 462 px | 135 px | 360 × 360 |

## Timeline

Press **Start timer** to light the ring in pink, clockwise from the top. The center stays black for one full turn. After one second, Heat begins and the countdown appears. Heat and Cooling make up the countdown. The default is 30 seconds of Heat and 60 seconds of Cooling. Get ready occupies the last 20% of Cooling, so a 37-second Cooling setting includes 7.4 seconds of Get ready. The phase label above the digits turns pastel yellow for Get ready. At zero, the digits give way to a single centered phase name, first Drop dab in pink and then Dab time in blue.

Enter whole seconds from 1 to 600 for Cooling and 1 to 300 for the other three settings. Saved 2.0.1 Cooling and Get ready durations are added once to preserve the countdown length.

| Phase | Default duration | Alert at the end |
| --- | ---: | --- |
| Heat | 30 s | Ripple |
| Cooling | 48 s | — |
| Get ready | 12 s | Signal at countdown zero |
| Drop dab | 10 s | — |
| Dab time | 20 s | Ember on session completion |

## Sounds

- Choose **Sounds**. Select the folder button on an alert to import a WAV or MP3. Use its dropdown to choose an existing sound or **Silent**. Use the play button to preview or stop it.
- **Timer ended** plays when the main countdown reaches zero. **Session complete** plays after the last two phases.
- Each import can be up to 16 MiB. Playback uses Windows media codecs and is capped at 30 seconds. A new cue replaces the previous one. Pause, reset and exit stop active playback.
- Volume and mute affect only this app. Missing or unplayable custom sounds fall back to Signal with a visible message.
- A local copy lives in `%APPDATA%\DabTimer\sounds-v2`. The original file can move. To remove an imported sound, switch its alerts to other sounds, close the app and remove its `custom-` file from that folder.
- Settings are stored in `%APPDATA%\DabTimer\settings-v2.txt`. The first launch can read volume and colors from v1's `settings.txt` without modifying it. Uninstalling keeps settings and sounds.

## Build and verify

Run from the repository root in PowerShell on 64-bit Windows. The build uses the local .NET Framework compiler. No NuGet restore or separate .NET SDK is needed.

```powershell
.\build.ps1 -Test
```

The command compiles the app, runs timer, audio, settings and WPF integration tests, builds the installer, and verifies that its embedded app matches the executable byte for byte. The tests use isolated temporary directories, do not install the app, and do not play audible alerts. Set `DAB_TEST_IMAGES` to a directory to render the UI states during tests.

Outputs are `bin\Dab Timer.exe` and `bin\DabTimerSetup-2.0.1.exe`. The build leaves the published files unchanged.

### Implementation

- `TimerEngine.cs` samples elapsed time from a monotonic stopwatch. Delayed UI frames skip obsolete alerts and cannot accumulate countdown drift.
- `Dashboard.xaml` and the Dashboard partial class implement the timer, keyboard shortcuts, timeline, sound controls and editor. `Drawer.cs` positions the panels and dial. `Dial.cs` builds the face once and `PhasePalette.cs` updates the shared brushes over 400 ms. The UI timer stops when no countdown or transition is active.
- `AudioService.cs` controls a single playback channel. Built-in filenames include the content digest to avoid stale caches. The three original notification effects were generated with Sound and converted to mono PCM for embedding.
- `Settings.cs` validates saved values, migrates v1 preferences and writes replacements atomically.
- `src/DabTimerInstaller` contains the per-user installer and uninstaller. Setup supports `/silent` and `/uninstall`.

See the [1.2 README](https://github.com/slimeraps/Dab-Timer/blob/1.2/README.md) for the original build instructions and version history.
