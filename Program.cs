namespace TwitchNotifier;

static class Program
{
    [STAThread]
    static void Main()
    {
        // El mutex debe vivir mientras la app corra (por eso "using var" en Main)
        using var mutex = new Mutex(true, @"Local\TwitchNotifier_SingleInstance", out bool isFirstInstance);

        if (!isFirstInstance)
        {
            MessageBox.Show(
                "Twitch Notifier ya se está ejecutando.\nBusca su ícono en la bandeja del sistema (flecha ^).",
                "Twitch Notifier");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
    }
}