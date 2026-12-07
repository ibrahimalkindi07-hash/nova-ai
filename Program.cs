using System;
using System.Threading.Tasks;
using System.Windows;
using Nova.UI;
using Nova.Utilities;

namespace Nova
{
    internal class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // Centralized error handling: catch anything that escapes
            // normal try/catch blocks anywhere in the application.
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
            {
                ErrorHandler.Handle((Exception)e.ExceptionObject, "Unhandled application exception");
            };

            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                ErrorHandler.Handle(e.Exception, "Unobserved task exception");
                e.SetObserved();
            };

            try
            {
                Logger.LogStartup();

                var app = new Application();
                var mainWindow = new MainWindow();
                app.Run(mainWindow);

                Logger.LogShutdown();
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Application entry point");
            }
        }
    }
}
