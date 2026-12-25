using System;

namespace DabTimer
{
    internal static class TestRunner
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                TimerTests.Run();
                Console.WriteLine("PASS  Timer");
                AudioTests.Run();
                Console.WriteLine("PASS  Audio");
                UiTests.Run();
                Console.WriteLine("PASS  UI");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}
