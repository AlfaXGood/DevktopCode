using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;

namespace Devktop
{
    public partial class KeyboardOverlayWindow : Window
    {

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private ushort _currentLangId = 0;
        private int[] _currentVKeys = Array.Empty<int>();
        private Brush _currentAccentBrush = Brushes.Blue;
        private List<Border> _keyBorders = new List<Border>();

        private DispatcherTimer _langCheckTimer;
        public bool IsEditMode { get; private set; } = false;
        public HudConfig CurrentConfig { get; set; } = new HudConfig();

        public class HudConfig
        {
            public string ThemeColor { get; set; } = "Blue";
            public double Opacity { get; set; } = 1.0;
            public double Left { get; set; } = 20;
            public double Top { get; set; } = 20;
            public double Width { get; set; } = 400;
            public double Height { get; set; } = 150;
        }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOPMOST = 0x00000008;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;

            // Устанавливаем расширенные стили Win32: окно поверх всех, без активации фокуса, прозрачное для кликов
            int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST);

            // Принудительно прикрепляем окно к вершине Z-Order
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        private void CheckLanguageTick(object sender, EventArgs e)
        {
            try
            {
                // Убрали SetWindowPos — теперь таймер только опрашивает язык и клавиши 
                IntPtr activeWindow = GetForegroundWindow();
                uint threadId = GetWindowThreadProcessId(activeWindow, out _);
                IntPtr layout = GetKeyboardLayout(threadId);
                ushort langId = (ushort)((long)layout & 0xFFFF);

                if (langId == 0)
                {
                    layout = GetKeyboardLayout(0);
                    langId = (ushort)((long)layout & 0xFFFF);
                }

                if (_currentLangId != langId || _keyBorders.Count == 0)
                {
                    _currentLangId = langId;
                    ResetIndicators();

                    if (langId == 0x0419) // RU
                    {
                        _currentAccentBrush = GetBrush("#FF007ACC");
                        _currentVKeys = new int[] { 0x51, 0x57, 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F, 0x50, 0xDB, 0xDD, 0x41, 0x53, 0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C, 0xBA, 0xDE, 0x5A, 0x58, 0x43, 0x56, 0x42, 0x4E, 0x4D, 0xBC, 0xBE };
                        BuildKeyboard(IndicatorRU, TxtRU, new string[] { "Й Ц У К Е Н Г Ш Щ З Х Ъ", "Ф Ы В А П Р О Л Д Ж Э", "Я Ч С М И Т Ь Б Ю" });
                    }
                    else if (langId == 0x040D) // HE
                    {
                        _currentAccentBrush = GetBrush("#FF28A745");
                        _currentVKeys = new int[] { 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F, 0x50, 0xDB, 0xDD, 0x41, 0x53, 0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C, 0x5A, 0x58, 0x43, 0x56, 0x42, 0x4E, 0x4D, 0xBC };
                        BuildKeyboard(IndicatorHE, TxtHESafe(), new string[] { "ק ר א ט ו ן ם פ", "ש ד ג כ ע י ח ל ך ף", "ז ח ס ב נ מ צ ת ץ" });
                    }
                    else // EN
                    {
                        _currentAccentBrush = GetBrush("#FFE0A000");
                        _currentVKeys = new int[] { 0x51, 0x57, 0x45, 0x52, 0x54, 0x59, 0x55, 0x49, 0x4F, 0x50, 0x41, 0x53, 0x44, 0x46, 0x47, 0x48, 0x4A, 0x4B, 0x4C, 0x5A, 0x58, 0x43, 0x56, 0x42, 0x4E, 0x4D };
                        BuildKeyboard(IndicatorEN, TxtEN, new string[] { "Q W E R T Y U I O P", "A S D F G H J K L", "Z X C V B N M" });
                    }
                }

                // Подсветка нажатий
                for (int i = 0; i < _keyBorders.Count; i++)
                {
                    if (i < _currentVKeys.Length)
                    {
                        bool isPressed = (GetAsyncKeyState(_currentVKeys[i]) & 0x8000) != 0;
                        _keyBorders[i].Background = isPressed ? _currentAccentBrush : Brushes.Transparent;

                        if (_keyBorders[i].Child is TextBlock txt)
                            txt.Foreground = isPressed ? Brushes.Black : Brushes.White;
                    }
                }
            }
            catch { }
        }

        public KeyboardOverlayWindow()
        {
            InitializeComponent();
            LoadConfig();

            this.Loaded += Window_Loaded;

            // Настройка таймера отслеживания раскладки
            _langCheckTimer = new DispatcherTimer();
            _langCheckTimer.Interval = TimeSpan.FromMilliseconds(50);
            _langCheckTimer.Tick += CheckLanguageTick;
            _langCheckTimer.Start();

            // Моментальная проверка языка системы прямо при создании окна
            CheckLanguageTick(null, null);
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);

            // Повторная подгонка раскладки после создания HWND окна
            CheckLanguageTick(null, null);
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        public void LoadConfig()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string configFile = Path.Combine(appData, "Devktop", "hud_config.json");

            if (File.Exists(configFile))
            {
                try { CurrentConfig = JsonSerializer.Deserialize<HudConfig>(File.ReadAllText(configFile)) ?? new HudConfig(); } catch { }
            }
            else
            {
                string themeFile = Path.Combine(appData, "Devktop", "hud_theme.txt");
                if (File.Exists(themeFile)) CurrentConfig.ThemeColor = File.ReadAllText(themeFile);
            }

            this.Left = CurrentConfig.Left;
            this.Top = CurrentConfig.Top;
            this.Width = CurrentConfig.Width;
            this.Height = CurrentConfig.Height;
            this.Opacity = CurrentConfig.Opacity;

            ApplyTheme(CurrentConfig.ThemeColor);
        }

        public void SaveConfig()
        {
            CurrentConfig.Left = this.Left;
            CurrentConfig.Top = this.Top;
            CurrentConfig.Width = this.Width;
            CurrentConfig.Height = this.Height;
            CurrentConfig.Opacity = this.Opacity;

            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "Devktop");
            Directory.CreateDirectory(dir);
            string configFile = Path.Combine(dir, "hud_config.json");
            File.WriteAllText(configFile, JsonSerializer.Serialize(CurrentConfig));
        }

        private SolidColorBrush GetBrush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private Color GetColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        public void ApplyTheme(string theme)
        {
            CurrentConfig.ThemeColor = theme;

            if (theme == "Red") { MainBorder.BorderBrush = GetBrush("#FF4444"); MainShadow.Color = GetColor("#FF4444"); MainBorder.Background = GetBrush("#CC111111"); }
            else if (theme == "Green") { MainBorder.BorderBrush = GetBrush("#28A745"); MainShadow.Color = GetColor("#28A745"); MainBorder.Background = GetBrush("#CC111111"); }
            else if (theme == "Purple") { MainBorder.BorderBrush = GetBrush("#A020F0"); MainShadow.Color = GetColor("#A020F0"); MainBorder.Background = GetBrush("#CC111111"); }
            else if (theme == "None") { MainBorder.BorderBrush = Brushes.Transparent; MainShadow.Color = Colors.Transparent; MainBorder.Background = Brushes.Transparent; }
            else { MainBorder.BorderBrush = GetBrush("#007ACC"); MainShadow.Color = GetColor("#007ACC"); MainBorder.Background = GetBrush("#CC111111"); }

            if (!IsEditMode) SaveConfig();
        }

        public void UpdateOpacity(double opacity)
        {
            this.Opacity = opacity;
            CurrentConfig.Opacity = opacity;
            SaveConfig();
        }

        public void ToggleEditMode(bool enable)
        {
            IsEditMode = enable;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);

            if (enable)
            {
                SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle & ~WS_EX_TRANSPARENT);
                EditOverlay.Visibility = Visibility.Visible;
                MainBorder.BorderBrush = Brushes.Yellow;
                MainBorder.BorderThickness = new Thickness(2);
            }
            else
            {
                SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_TRANSPARENT);
                EditOverlay.Visibility = Visibility.Collapsed;
                MainBorder.BorderThickness = new Thickness(1.5);
                ApplyTheme(CurrentConfig.ThemeColor);
                SaveConfig();
            }
        }

        private void ResizeThumb_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            if (this.Width + e.HorizontalChange > 180) this.Width += e.HorizontalChange;
            if (this.Height + e.VerticalChange > 100) this.Height += e.VerticalChange;
        }

        private TextBlock TxtHESafe() => TxtHE;

        // ИСПРАВЛЕННЫЙ МЕТОД: принимает массив строк `string[] rows` и строит клавиатуру построчно
        private void BuildKeyboard(Border indicator, TextBlock text, string[] rows)
        {
            indicator.Background = _currentAccentBrush;
            text.Foreground = Brushes.White;

            KeyboardHost.Children.Clear();
            _keyBorders.Clear();

            foreach (string row in rows)
            {
                var rowPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 1)
                };

                string[] keys = row.Split(' ');
                foreach (string k in keys)
                {
                    var border = new Border
                    {
                        Width = 24,
                        Height = 24,
                        Margin = new Thickness(1.5),
                        CornerRadius = new CornerRadius(4),
                        Background = Brushes.Transparent,
                        BorderBrush = GetBrush("#444444"),
                        BorderThickness = new Thickness(1)
                    };

                    var txt = new TextBlock
                    {
                        Text = k,
                        Foreground = Brushes.White,
                        FontFamily = new FontFamily("Consolas"),
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 12,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    border.Child = txt;
                    rowPanel.Children.Add(border);
                    _keyBorders.Add(border); // Добавляем элемент для подсветки нажатия
                }

                KeyboardHost.Children.Add(rowPanel);
            }
        }

        private void ResetIndicators()
        {
            var darkBrush = GetBrush("#333333");
            IndicatorEN.Background = darkBrush;
            IndicatorRU.Background = darkBrush;
            IndicatorHE.Background = darkBrush;

            TxtEN.Foreground = Brushes.Gray;
            TxtRU.Foreground = Brushes.Gray;
            TxtHE.Foreground = Brushes.Gray;
        }

        protected override void OnClosed(EventArgs e)
        {
            _langCheckTimer?.Stop();
            base.OnClosed(e);
        }
    }
}