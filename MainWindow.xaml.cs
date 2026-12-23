
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using FpsMonitor.Services;

namespace FpsMonitor
{
    public partial class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(
            IntPtr hWnd,
            out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowText(
            IntPtr hWnd,
            StringBuilder text,
            int count);

        private const int WM_MOUSEACTIVATE = 0x0021;
        private static readonly IntPtr MA_NOACTIVATE = new IntPtr(3);

        private HardwareService? hardwareService;
        private DispatcherTimer? updateTimer;
        private PresentMonReader? presentMonReader;

        private readonly Dictionary<int, (double Fps, DateTime Updated)> processFps = new();

        // История последних 30 значений FPS.
        private readonly Queue<double> fpsHistory = new();

        private const int MaxGraphPoints = 30;

        private int ownProcessId;

        // Цветовые темы.
        private readonly (string Name, Color Accent, Color Border, Color Button)[] themes =
        {
            (
                "зелёная",
                Color.FromRgb(101, 230, 163),
                Color.FromRgb(53, 67, 84),
                Color.FromRgb(38, 55, 71)
            ),
            (
                "синяя",
                Color.FromRgb(85, 185, 255),
                Color.FromRgb(40, 85, 125),
                Color.FromRgb(30, 65, 95)
            ),
            (
                "красная",
                Color.FromRgb(255, 95, 95),
                Color.FromRgb(125, 55, 55),
                Color.FromRgb(85, 38, 38)
            ),
            (
                "фиолетовая",
                Color.FromRgb(190, 130, 255),
                Color.FromRgb(90, 60, 125),
                Color.FromRgb(60, 40, 85)
            )
        };

        private int currentTheme = 0;

        public MainWindow()
        {
            InitializeComponent();

            ownProcessId = Process.GetCurrentProcess().Id;

            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
            SourceInitialized += MainWindow_SourceInitialized;
        }

        private void MainWindow_SourceInitialized(
            object? sender, EventArgs e)
        {
            // Не позволяем оверлею забирать фокус у игры.
            var source = PresentationSource.FromVisual(this) as HwndSource;

            source?.AddHook(WindowHook);
        }

        private IntPtr WindowHook(
            IntPtr hwnd,
            int msg,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (msg == WM_MOUSEACTIVATE)
            {
                handled = true;
                return MA_NOACTIVATE;
            }

            return IntPtr.Zero;
        }

        private void MainWindow_Loaded(
            object sender, RoutedEventArgs e)
        {
            try
            {
                ApplyTheme();

                hardwareService = new HardwareService();

                updateTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(1)
                };

                updateTimer.Tick += UpdateTimer_Tick;
                updateTimer.Start();

                UpdateTimer_Tick(this, EventArgs.Empty);

                StartPresentMon();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Не удалось запустить мониторинг:\n" + ex.Message,
                    "FPS Monitor",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void StartPresentMon()
        {
            presentMonReader = new PresentMonReader();

            presentMonReader.ProcessFpsUpdated += (pid, fps) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    processFps[pid] = (fps, DateTime.Now);
                }));
            };

            presentMonReader.ErrorOccurred += error =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MessageBox.Show(
                        "Ошибка PresentMon:\n" + error,
                        "FPS Monitor",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }));
            };

            _ = presentMonReader.StartAsync();
        }

        private void UpdateTimer_Tick(
            object? sender, EventArgs e)
        {
            UpdateHardware();

            IntPtr foregroundWindow = GetForegroundWindow();

            if (foregroundWindow == IntPtr.Zero)
            {
                ShowNoGame();
                return;
            }

            GetWindowThreadProcessId(
                foregroundWindow,
                out uint activePid);

            // Не показываем FPS самого оверлея.
            if (activePid == 0 || activePid == (uint)ownProcessId)
            {
                ShowNoGame();
                return;
            }

            int pid = (int)activePid;

            if (processFps.TryGetValue(pid, out var data))
            {
                // Не показываем старые данные.
                if ((DateTime.Now - data.Updated).TotalSeconds <= 3)
                {
                    FpsText.Text = $"{data.Fps:F0}";
                    LowText.Text = GetGameName(foregroundWindow, pid);

                    AddFpsToGraph(data.Fps);
                    return;
                }
            }

            ShowNoGame();
        }

        // Получение названия игры.
        private string GetGameName(IntPtr window, int pid)
        {
            try
            {
                StringBuilder title = new StringBuilder(256);

                GetWindowText(window, title, title.Capacity);

                if (!string.IsNullOrWhiteSpace(title.ToString()))
                    return title.ToString();

                return Process.GetProcessById(pid).ProcessName;
            }
            catch
            {
                return "Игра";
            }
        }

        // Переключение цветовой темы.
        private void ThemeButton_Click(
            object sender, RoutedEventArgs e)
        {
            currentTheme++;

            if (currentTheme >= themes.Length)
                currentTheme = 0;

            ApplyTheme();
        }

        // Применение выбранной темы ко всему интерфейсу.
        private void ApplyTheme()
        {
            var theme = themes[currentTheme];

            SolidColorBrush accentBrush =
                new SolidColorBrush(theme.Accent);

            SolidColorBrush borderBrush =
                new SolidColorBrush(theme.Border);

            SolidColorBrush buttonBrush =
                new SolidColorBrush(theme.Button);

            // FPS, CPU и GPU.
            FpsText.Foreground = accentBrush;
            CpuText.Foreground = accentBrush;
            GpuText.Foreground = accentBrush;

            // Температуры процессора и видеокарты.
            CpuTempText.Foreground = accentBrush;
            GpuTempText.Foreground = accentBrush;

            // Индикатор LIVE.
            LiveText.Foreground = accentBrush;

            // График FPS.
            FpsGraphLine.Stroke = accentBrush;

            // Рамка оверлея.
            MainBorder.BorderBrush = borderBrush;

            // Кнопки.
            ThemeButton.Background = buttonBrush;
            ThemeButton.BorderBrush = borderBrush;

            ToggleGraphButton.Background = buttonBrush;
            ToggleGraphButton.BorderBrush = borderBrush;

            // Название текущей темы.
            ThemeButton.Content = "Тема: " + theme.Name;
        }

        private void AddFpsToGraph(double fps)
        {
            if (fps <= 0)
                return;

            fpsHistory.Enqueue(fps);

            while (fpsHistory.Count > MaxGraphPoints)
            {
                fpsHistory.Dequeue();
            }

            DrawFpsGraph();
        }

        private void DrawFpsGraph()
        {
            if (FpsGraphCanvas == null || FpsGraphLine == null)
                return;

            double width = FpsGraphCanvas.ActualWidth;
            double height = FpsGraphCanvas.ActualHeight;

            if (width <= 0 || height <= 0 || fpsHistory.Count < 2)
            {
                FpsGraphLine.Points = new PointCollection();
                return;
            }

            double[] values = fpsHistory.ToArray();

            double maxFps = Math.Max(60, values.Max());
            double scaleMax = Math.Ceiling(maxFps / 30.0) * 30.0;

            var points = new PointCollection();

            for (int i = 0; i < values.Length; i++)
            {
                double x = i * width / (MaxGraphPoints - 1);

                double y = height -
                    (values[i] / scaleMax * (height - 5)) - 2;

                points.Add(new Point(x, y));
            }

            FpsGraphLine.Points = points;
        }

        private void ToggleGraphButton_Click(
            object sender, RoutedEventArgs e)
        {
            if (GraphPanel.Visibility == Visibility.Collapsed)
            {
                GraphPanel.Visibility = Visibility.Visible;
                ToggleGraphButton.Content = "График −";

                UpdateLayout();
                DrawFpsGraph();
            }
            else
            {
                GraphPanel.Visibility = Visibility.Collapsed;
                ToggleGraphButton.Content = "График +";
            }
        }

        private void FpsGraphCanvas_SizeChanged(
            object sender, SizeChangedEventArgs e)
        {
            DrawFpsGraph();
        }

        private void UpdateHardware()
        {
            if (hardwareService == null)
                return;

            try
            {
                HardwareSnapshot data = hardwareService.Read();

                CpuText.Text = FormatPercent(data.CpuLoad);
                CpuTempText.Text = FormatTemperature(data.CpuTemperature);

                GpuText.Text = FormatPercent(data.GpuLoad);
                GpuTempText.Text = FormatTemperature(data.GpuTemperature);

                VramText.Text = data.VramUsed.HasValue
                    ? $"VRAM: {data.VramUsed.Value:F1} GB"
                    : "VRAM: N/A";
            }
            catch
            {
                // Игнорируем временные ошибки датчиков.
            }
        }

        private void ShowNoGame()
        {
            FpsText.Text = "--";
            LowText.Text = "Ожидание игры";

            fpsHistory.Clear();
            DrawFpsGraph();
        }

        private static string FormatPercent(float? value)
        {
            return value.HasValue
                ? $"{value.Value:F0}%"
                : "--%";
        }

        private static string FormatTemperature(float? value)
        {
            return value.HasValue
                ? $"{value.Value:F0}°C"
                : "--°C";
        }

        private void Window_MouseLeftButtonDown(
            object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                }
            }
        }

        private void MainWindow_Closed(
            object? sender, EventArgs e)
        {
            updateTimer?.Stop();
            updateTimer = null;

            presentMonReader?.Stop();
            presentMonReader = null;

            hardwareService?.Dispose();
            hardwareService = null;
        }
    }
}
