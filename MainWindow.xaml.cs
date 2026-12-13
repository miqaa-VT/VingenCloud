using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using VingenCloud.Services;

namespace VingenCloud;

public partial class MainWindow : Window
{
    // Вставь сюда Client ID из developers.soundcloud.com
    private const string ClientId = "PASTE_YOUR_CLIENT_ID";

    private readonly AudioEngine _audio = new();
    private readonly SoundCloudAuth _auth = new(ClientId);
    private readonly float[] _bands = new float[AudioEngine.Bands];
    private readonly Rectangle[] _bars = new Rectangle[AudioEngine.Bands];
    private readonly DispatcherTimer _timer;
    private TokenInfo? _token;

    public MainWindow()
    {
        InitializeComponent();

        var brush = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x00));
        brush.Freeze();

        for (int i = 0; i < _bars.Length; i++)
        {
            _bars[i] = new Rectangle { Fill = brush, RadiusX = 2, RadiusY = 2 };
            Visualizer.Children.Add(_bars[i]);
        }

        // 30 FPS: достаточно для визуалайзера и почти не нагружает систему
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += (_, _) => UpdateVisualizer();

        Closed += (_, _) =>
        {
            _timer.Stop();
            _audio.Dispose();
        };
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        if (ClientId == "PASTE_YOUR_CLIENT_ID")
        {
            StatusText.Text = "Сначала вставь Client ID в MainWindow.xaml.cs";
            return;
        }

        SignInButton.IsEnabled = false;
        StatusText.Text = "Жду подтверждения входа в браузере...";

        try
        {
            _token = await _auth.SignInAsync();
            StatusText.Text = "Вход выполнен";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Ошибка входа: " + ex.Message;
            Program.Log("AUTH", ex);
        }
        finally
        {
            SignInButton.IsEnabled = true;
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Аудио|*.mp3;*.wav;*.flac;*.aiff|Все файлы|*.*"
        };

        if (dlg.ShowDialog(this) != true) return;

        try
        {
            _timer.Stop();
            _audio.Load(dlg.FileName);
            StatusText.Text = System.IO.Path.GetFileName(dlg.FileName);
            PlayButton.Content = "▶";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Не удалось открыть файл: " + ex.Message;
            Program.Log("LOAD", ex);
        }
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_audio.Duration == TimeSpan.Zero) return;

        if (_audio.IsPlaying)
        {
            _audio.Pause();
            _timer.Stop();
            PlayButton.Content = "▶";
        }
        else
        {
            _audio.Play();
            _timer.Start();
            PlayButton.Content = "❚❚";
        }
    }

    private void UpdateVisualizer()
    {
        double w = Visualizer.ActualWidth;
        double h = Visualizer.ActualHeight;
        if (w <= 0 || h <= 0) return;

        _audio.GetBands(_bands);

        double slot = w / _bars.Length;
        for (int i = 0; i < _bars.Length; i++)
        {
            Rectangle r = _bars[i];
            r.Width = Math.Max(1, slot - 4);
            r.Height = Math.Max(2, _bands[i] * h);
            Canvas.SetLeft(r, i * slot + 2);
            Canvas.SetBottom(r, 0);
        }
    }
}
