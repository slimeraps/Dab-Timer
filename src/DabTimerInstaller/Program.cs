using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Dab Timer Setup")]
[assembly: AssemblyProduct("Dab Timer")]
[assembly: AssemblyCompany("slimeraps")]
[assembly: AssemblyVersion("2.2.0.0")]
[assembly: AssemblyFileVersion("2.2.0.0")]

namespace DabTimerInstaller
{
    internal static class Program
    {
        private const string ProductName = "Dab Timer";
        private const string ProductVersion = "2.2.0";
        private const string Publisher = "slimeraps";
        private const string AppResourceName = "DabTimerInstaller.Payload.Dab Timer.exe";
        private const string AppExecutableName = "Dab Timer.exe";
        private const string UninstallerName = "Uninstall Dab Timer.exe";
        private const string ShortcutName = "Dab Timer.lnk";
        private const string UninstallRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DabTimer";

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool silent = HasArgument(args, "/silent");

            try
            {
                bool first;
                using (var setupLock = new Mutex(true, @"Local\WavWrld.DabTimer.Setup", out first))
                {
                    if (!first)
                    {
                        throw new InvalidOperationException("Another Dab Timer setup is already running.");
                    }

                    if (HasArgument(args, "/uninstall") || RunningFromInstallDirectory())
                    {
                        Uninstall(silent);
                    }
                    else
                    {
                        Install(silent);
                    }
                }
            }
            catch (Exception ex)
            {
                Environment.ExitCode = 1;
                if (silent)
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "DabTimerSetup.log"), ex.ToString());
                }
                else
                {
                    MessageBox.Show(ex.Message, ProductName + " Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static bool RunningFromInstallDirectory()
        {
            return string.Equals(Assembly.GetExecutingAssembly().Location,
                Path.Combine(GetInstallDirectory(), UninstallerName), StringComparison.OrdinalIgnoreCase);
        }

        private static void Install(bool silent)
        {
            string installDirectory = GetInstallDirectory();
            Directory.CreateDirectory(installDirectory);
            CheckInstallDirectory(installDirectory);

            string appPath = Path.Combine(installDirectory, AppExecutableName);
            string uninstallerPath = Path.Combine(installDirectory, UninstallerName);
            InstallFiles(installDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(GetStartMenuShortcutPath()));
            CreateShortcut(GetStartMenuShortcutPath(), appPath, installDirectory);
            CreateShortcut(GetDesktopShortcutPath(), appPath, installDirectory);
            WriteUninstallRegistry(installDirectory, appPath, uninstallerPath);

            if (silent)
            {
                return;
            }

            DialogResult result = MessageBox.Show(
                "Dab Timer was installed successfully.\n\nLaunch it now?",
                ProductName + " Setup",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (result == DialogResult.Yes)
            {
                Process.Start(appPath);
            }
        }

        private static void CheckInstallDirectory(string directory)
        {
            if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("Dab Timer setup cannot modify a linked installation directory.");
            }
        }

        private static void CheckAppClosed(string app)
        {
            if (!File.Exists(app)) return;
            try
            {
                using (File.Open(app, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException error)
            {
                throw new IOException("Close Dab Timer and retry setup.", error);
            }
        }

        // Prepare both files on the destination volume before changing a working install.
        private static void InstallFiles(string directory)
        {
            string app = Path.Combine(directory, AppExecutableName);
            string uninstaller = Path.Combine(directory, UninstallerName);
            CheckAppClosed(app);
            string stage = Path.Combine(directory, Guid.NewGuid().ToString("N"));
            string newApp = stage + ".app.tmp";
            string newSetup = stage + ".setup.tmp";
            string backup = stage + ".backup.tmp";
            try
            {
                ExtractResource(AppResourceName, newApp);
                File.Copy(Assembly.GetExecutingAssembly().Location, newSetup);
                bool upgrading = File.Exists(app);
                if (upgrading) File.Replace(newApp, app, backup);
                else File.Move(newApp, app);
                try
                {
                    if (File.Exists(uninstaller)) File.Replace(newSetup, uninstaller, null);
                    else File.Move(newSetup, uninstaller);
                }
                catch
                {
                    if (upgrading) File.Replace(backup, app, null);
                    else File.Delete(app);
                    throw;
                }
                DeleteIfExists(backup);
            }
            finally
            {
                DeleteIfExists(newApp);
                DeleteIfExists(newSetup);
            }
        }

        private static void Uninstall(bool silent)
        {
            if (!silent)
            {
                DialogResult result = MessageBox.Show(
                    "Remove Dab Timer from this computer?\n\nYour preferences will be kept.",
                    ProductName + " Uninstall",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result != DialogResult.Yes)
                {
                    return;
                }
            }

            string installDirectory = GetInstallDirectory();
            CheckInstallDirectory(installDirectory);
            string appPath = Path.Combine(installDirectory, AppExecutableName);
            CheckAppClosed(appPath);
            DeleteIfExists(appPath);
            string startMenuShortcut = GetStartMenuShortcutPath();
            DeleteIfExists(startMenuShortcut);
            DeleteEmptyDirectory(Path.GetDirectoryName(startMenuShortcut));
            DeleteIfExists(GetDesktopShortcutPath());

            if (RunningFromInstallDirectory())
            {
                ScheduleSelfRemoval(installDirectory);
            }
            else
            {
                DeleteIfExists(Path.Combine(installDirectory, UninstallerName));
                DeleteEmptyDirectory(installDirectory);
            }

            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            {
                root.DeleteSubKeyTree(UninstallRegistryKey, false);
            }

            if (!silent)
            {
                MessageBox.Show(
                    "Dab Timer was removed.",
                    ProductName + " Uninstall",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private static void DeleteEmptyDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, false);
            }
            catch (IOException)
            {
                // Never recursively remove files that were not installed by setup.
            }
        }

        // Windows locks the running uninstaller. Wait for this process to exit before
        // removing it. No shell interpolation of paths and no privileged reboot queue.
        private static void ScheduleSelfRemoval(string directory)
        {
            const string cleanup =
                "Wait-Process -Id ([int]$env:DabTimerSetupPid) -ErrorAction SilentlyContinue; " +
                "$dir = $env:DabTimerSetupDirectory; " +
                "if ([IO.File]::Exists([IO.Path]::Combine($dir,'Dab Timer.exe'))) { exit }; " +
                "[IO.File]::Delete([IO.Path]::Combine($dir,'Uninstall Dab Timer.exe')); " +
                "try { [IO.Directory]::Delete($dir,$false) } catch [IO.IOException] {}";
            var start = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                WorkingDirectory = Environment.SystemDirectory,
                Arguments = "-NoProfile -NonInteractive -Command \"" + cleanup + "\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            start.EnvironmentVariables["DabTimerSetupPid"] = Process.GetCurrentProcess().Id.ToString();
            start.EnvironmentVariables["DabTimerSetupDirectory"] = directory;
            using (Process.Start(start)) { }
        }

        private static string GetInstallDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "Dab Timer");
        }

        private static string GetStartMenuShortcutPath()
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "Dab Timer");
            return Path.Combine(directory, ShortcutName);
        }

        private static string GetDesktopShortcutPath()
        {
            string desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrEmpty(desktopDirectory) && Directory.Exists(desktopDirectory))
            {
                return Path.Combine(desktopDirectory, ShortcutName);
            }

            string oneDrive = Environment.GetEnvironmentVariable("OneDrive");
            if (!string.IsNullOrEmpty(oneDrive))
            {
                string oneDriveDesktop = Path.Combine(oneDrive, "Desktop");
                if (Directory.Exists(oneDriveDesktop))
                {
                    return Path.Combine(oneDriveDesktop, ShortcutName);
                }
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Desktop",
                ShortcutName);
        }

        private static void ExtractResource(string resourceName, string outputPath)
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (input == null)
                {
                    throw new InvalidOperationException("Missing installer payload: " + resourceName);
                }

                using (FileStream output = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write))
                {
                    input.CopyTo(output);
                }
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                return;
            }

            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath });

            Type shortcutType = shortcut.GetType();
            shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
            shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
            shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { ProductName });
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        private static void WriteUninstallRegistry(string installDirectory, string appPath, string uninstallerPath)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            using (RegistryKey key = root.CreateSubKey(UninstallRegistryKey))
            {
                if (key == null)
                {
                    throw new IOException("Windows could not register the Dab Timer uninstaller.");
                }

                key.SetValue("DisplayName", ProductName);
                key.SetValue("DisplayVersion", ProductVersion);
                key.SetValue("Publisher", Publisher);
                key.SetValue("InstallLocation", installDirectory);
                key.SetValue("DisplayIcon", appPath);
                key.SetValue("UninstallString", "\"" + uninstallerPath + "\" /uninstall");
                key.SetValue("QuietUninstallString", "\"" + uninstallerPath + "\" /uninstall /silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", EstimateInstalledSizeKb(installDirectory), RegistryValueKind.DWord);
            }
        }

        private static int EstimateInstalledSizeKb(string directory)
        {
            long bytes = new FileInfo(Path.Combine(directory, AppExecutableName)).Length
                + new FileInfo(Path.Combine(directory, UninstallerName)).Length;

            return (int)Math.Max(1, bytes / 1024);
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        private static bool HasArgument(string[] args, string expected)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], expected, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
