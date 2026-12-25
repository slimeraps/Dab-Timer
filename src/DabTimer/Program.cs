using System;
using System.IO;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("WAV WRLD Dab Timer")]
[assembly: AssemblyProduct("Dab Timer")]
[assembly: AssemblyVersion("2.0.1.0")]
[assembly: AssemblyFileVersion("2.0.1.0")]

namespace DabTimer
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DabTimer");
            var dashboard = new Dashboard(root, new TimerEngine());
            app.Run(dashboard.Window);
        }
    }
}
