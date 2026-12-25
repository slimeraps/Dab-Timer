using System;

namespace DabTimer
{
    internal static class TestRunner
    {
        [STAThread]
        private static int Main()
        {
            bool passed = Run("Timer", TimerTests.Run);
            passed &= Run("Audio", AudioTests.Run);
            passed &= Run("Settings", SettingsTests.Run);
            passed &= Run("UI", UiTests.Run);
            passed &= Run("Timing editor", EditorTests.Run);
            passed &= Run("Phase and glow colors", PhasePaletteTests.Run);
            passed &= Run("Fade to black and auto-close", ExitFadeTests.Run);
            return passed ? 0 : 1;
        }

        private static bool Run(string name, Action test)
        {
            try
            {
                test();
                Console.WriteLine("PASS  " + name);
                return true;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL  " + name + Environment.NewLine + error);
                return false;
            }
        }
    }
}
