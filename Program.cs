using TwitchNotifier.Services;

namespace TwitchNotifier;

static class Program
{
    [STAThread]
    static void Main()
    {
        try
        {
            using var mutex = new Mutex(true, @"Local\TwitchNotifier_SingleInstance", out bool isFirstInstance);

            if (!isFirstInstance)
            {
                MessageBox.Show(
                    "Twitch Notifier ya se está ejecutando.\nBusca su ícono en la bandeja del sistema (flecha ^).",
                    "Twitch Notifier");
                return;
            }

            ApplicationConfiguration.Initialize();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                LogService.Error("Excepción en el hilo de la interfaz", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                LogService.Error("Excepción no controlada", (Exception)e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogService.Error("Tarea con error sin observar", e.Exception);
                e.SetObserved();
            };

            LogService.Info("Aplicación iniciada.");
            Application.Run(new TrayApplicationContext());
            LogService.Info("Aplicación cerrada.");
        }
        catch (Exception ex)
        {
            LogService.Error("Fallo al iniciar", ex);
            MessageBox.Show(ex.ToString(), "Twitch Notifier - Error al iniciar");
        }
    }
}