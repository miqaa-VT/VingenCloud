using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace VingenCloud;

public static class Program
{
    public const string AppVersion = "2.0.0";

    [STAThread]
    public static void Main()
    {
        // 1. Одна копия приложения
        using var mutex = new Mutex(true, "VingenCloud.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("VingenCloud уже запущен.", "VingenCloud",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 2. Фоновый приоритет процесса: игра получает CPU в первую очередь.
        //    Аудиопоток WASAPI работает в MMCSS "Pro Audio", поэтому звук не страдает.
        try
        {
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch { /* нет прав — не критично */ }

        // 3. Глобальные обработчики ошибок: приложение не падает молча
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log("FATAL", e.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log("TASK", e.Exception);
            e.SetObserved();
        };

        // 4. WPF без App.xaml: создаём Application вручную
        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose
        };

        app.DispatcherUnhandledException += (_, e) =>
        {
            Log("UI", e.Exception);
            e.Handled = true;
        };

        // 5. Запуск главного окна
        var main = new MainWindow();
        app.Run(main);
    }

    public static void Log(string tag, Exception? ex)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "VingenCloud");
            Directory.CreateDirectory(dir);

            File.AppendAllText(
                Path.Combine(dir, "log.txt"),
                $"{DateTime.Now:O} [{tag}] v{AppVersion} {ex}{Environment.NewLine}");
        }
        catch
        {
            // логирование не должно ронять приложение
        }
    }
}