using NotyStream.Services;

namespace NotyStream;

static class Program
{
    [STAThread]
    static void Main()
    {
        try
        {
            using var mutex = new Mutex(true, @"Local\NotyStream_SingleInstance", out bool isFirstInstance);

            if (!isFirstInstance)
            {
                MessageBox.Show(
                    "NotyStream ya se est� ejecutando.\nBusca su �cono en la bandeja del sistema (flecha ^).",
                    "NotyStream");
                return;
            }

            if (!LegacyMigration.Run()) return;

            ApplicationConfiguration.Initialize();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                LogService.Error("Excepci�n en el hilo de la interfaz", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                LogService.Error("Excepci�n no controlada", (Exception)e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogService.Error("Tarea con error sin observar", e.Exception);
                e.SetObserved();
            };

            LogService.Info("Aplicaci�n iniciada.");
            Application.Run(new TrayApplicationContext());
            LogService.Info("Aplicaci�n cerrada.");
        }
        catch (Exception ex)
        {
            LogService.Error("Fallo al iniciar", ex);
            MessageBox.Show(ex.ToString(), "NotyStream - Error al iniciar");
        }
    }
}