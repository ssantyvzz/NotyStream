using NotyStream.Services;

namespace NotyStream;

/// <summary>
/// EN: Entry point: single-instance check, legacy migration, global error logging and the tray context.
/// ES: Punto de entrada: control de instancia única, migración, registro de errores globales y contexto de bandeja.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        try
        {
            using var mutex = new Mutex(true, $@"Local\{AppInfo.Name}_SingleInstance", out bool isFirstInstance);

            // EN: Messages shown before the settings are loaded use the Windows language.
            // ES: Los mensajes anteriores a cargar los ajustes usan el idioma de Windows.
            Loc.SetLanguage(Loc.Auto);

            if (!isFirstInstance)
            {
                MessageBox.Show(Loc.T("app.alreadyRunning", AppInfo.Name), AppInfo.Name);
                return;
            }

            if (!LegacyMigration.Run()) return;

            ApplicationConfiguration.Initialize();

            // EN: Unexpected errors are logged instead of getting lost.
            // ES: Los errores inesperados se registran en vez de perderse.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
                LogService.Error("Exception on the UI thread", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                LogService.Error("Unhandled exception", (Exception)e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                LogService.Error("Unobserved task exception", e.Exception);
                e.SetObserved();
            };

            LogService.Info("Application started.");
            Application.Run(new TrayApplicationContext());
            LogService.Info("Application closed.");
        }
        catch (Exception ex)
        {
            LogService.Error("Startup failure", ex);
            MessageBox.Show(ex.ToString(), Loc.T("app.startupError", AppInfo.Name));
        }
    }
}
