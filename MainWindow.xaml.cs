using System;
using System.Collections.Generic; // Для работы со списками List<>
using System.Diagnostics;
using System.IO;
using System.Linq; // Обязательно! Чтобы работал FirstOrDefault и поиск строк
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks; // Обязательно! Чтобы работали паузы Task.Delay
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media; // Обязательно! Для цветов и кистей в WPF
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Forms.Clipboard;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Control = System.Windows.Controls.Control;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.Forms.MessageBox;
using Panel = System.Windows.Controls.Panel; // Чтобы не путать окна сообщений

namespace Devktop
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // === WIN32 API & GLOBAL HOOK CONSTANTS ===
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private static IntPtr _keyboardHookID = IntPtr.Zero;
        private static LowLevelKeyboardProc _keyboardProc = KeyboardHookCallback;
        private static MainWindow _instance; // Ссылка на окно для вызова смены языка из статического хука

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, uint dwExtraInfo);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        private List<AppProfile> _profilesList = new List<AppProfile>();
        // ... дальнейшие поля

        public Dictionary<string, string> TempMacros = new Dictionary<string, string>();

        private System.Windows.Forms.NotifyIcon _notifyIcon;

        // Укажи здесь СВОЙ ник на GitHub и имя СВОЕГО репозитория
        private const string GitHubUser = "AlfaXGood";
        private const string GitHubRepo = "Devktop";

        private int _currentTutorialStep = 0; // Счетчик шагов обучения

        private KeyboardOverlayWindow _hudWindow = null;

        private bool _isSidebarOpen = false;

        // Универсальное хранилище для произвольного количества зажатых клавиш
        private HashSet<System.Windows.Input.Key> _currentCustomHotkey = new HashSet<System.Windows.Input.Key>
        {
            System.Windows.Input.Key.LeftShift,
            System.Windows.Input.Key.S
        };
        private bool _isListeningForNewHotkey = false;

        // === ПЕРЕМЕННЫЕ И ЛОГИКА МИКРОФОНА И СОХРАНЕНИЯ ===
        private VoiceOverlayWindow _voiceMicWindow;
        private bool _isListeningForMicHotkey = false;
        private HashSet<System.Windows.Input.Key> _micCustomHotkey = new HashSet<System.Windows.Input.Key> { System.Windows.Input.Key.LeftAlt, System.Windows.Input.Key.V };

        public void ToggleVoiceMic()
        {
            if (_voiceMicWindow == null) _voiceMicWindow = new VoiceOverlayWindow();
            _voiceMicWindow.ToggleListening();
        }

        private void OnChangeMicHotkeyClick(object sender, RoutedEventArgs e)
        {
            _isListeningForMicHotkey = true;
            _micCustomHotkey.Clear();
            if (MicHotkeyBadgeContainer != null) MicHotkeyBadgeContainer.Children.Clear();
            if (this.FindName("ChangeMicHotkeyBtn") is System.Windows.Controls.Button btn) btn.Content = "⏳ Зажимайте клавиши...";
            this.Focus();
        }

        private void UpdateMicHotkeyBadgesUI()
        {
            if (MicHotkeyBadgeContainer == null) return;
            MicHotkeyBadgeContainer.Children.Clear();
            int index = 0;
            foreach (var key in _micCustomHotkey)
            {
                if (index > 0) MicHotkeyBadgeContainer.Children.Add(new System.Windows.Controls.TextBlock { Text = "+", Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#8AB4F8")), FontSize = 16, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
                Border badge = new Border { Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2A2B2E")), BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#444746")), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8) };
                badge.Child = new System.Windows.Controls.TextBlock { Text = key.ToString(), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.Bold, FontSize = 13 };
                MicHotkeyBadgeContainer.Children.Add(badge);
                index++;
            }
        }

        private void SaveHotkeys()
        {
            try
            {
                var data = new { LangKeys = _currentCustomHotkey.Select(k => (int)k).ToList(), MicKeys = _micCustomHotkey.Select(k => (int)k).ToList(), HudKeys = _hudCustomHotkey.Select(k => (int)k).ToList() };
                System.IO.File.WriteAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "hotkeys.json"), System.Text.Json.JsonSerializer.Serialize(data));
            }
            catch { }
        }

        private void LoadHotkeys()
        {
            try
            {
                string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "hotkeys.json");
                if (System.IO.File.Exists(path))
                {
                    using (var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(path)))
                    {
                        if (doc.RootElement.TryGetProperty("LangKeys", out var langArr) && langArr.GetArrayLength() > 0) { _currentCustomHotkey.Clear(); foreach (var k in langArr.EnumerateArray()) _currentCustomHotkey.Add((System.Windows.Input.Key)k.GetInt32()); }
                        if (doc.RootElement.TryGetProperty("MicKeys", out var micArr) && micArr.GetArrayLength() > 0) { _micCustomHotkey.Clear(); foreach (var k in micArr.EnumerateArray()) _micCustomHotkey.Add((System.Windows.Input.Key)k.GetInt32()); }
                        if (doc.RootElement.TryGetProperty("HudKeys", out var hudArr) && hudArr.GetArrayLength() > 0) { _hudCustomHotkey.Clear(); foreach (var k in hudArr.EnumerateArray()) _hudCustomHotkey.Add((System.Windows.Input.Key)k.GetInt32()); }
                    }
                }
            }
            catch { }
        }

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            System.Windows.Input.Key pressedKey = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
            if (pressedKey == System.Windows.Input.Key.None || pressedKey == System.Windows.Input.Key.ImeProcessed) return;

            if (_isListeningForNewHotkey) { e.Handled = true; _currentCustomHotkey.Add(pressedKey); UpdateHotkeyBadgesUI(_currentCustomHotkey); }
            else if (_isListeningForMicHotkey) { e.Handled = true; _micCustomHotkey.Add(pressedKey); UpdateMicHotkeyBadgesUI(); }
            else if (_isListeningForHudHotkey) { e.Handled = true; _hudCustomHotkey.Add(pressedKey); UpdateHudHotkeyBadgesUI(); }
        }

        private void Window_PreviewKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (_isListeningForNewHotkey && _currentCustomHotkey.Count > 0) { _isListeningForNewHotkey = false; if (this.FindName("ChangeHotkeyBtn") is System.Windows.Controls.Button btn) btn.Content = "Изменить сочетание"; SaveHotkeys(); }
            else if (_isListeningForMicHotkey && _micCustomHotkey.Count > 0) { _isListeningForMicHotkey = false; if (this.FindName("ChangeMicHotkeyBtn") is System.Windows.Controls.Button btn) btn.Content = "Изменить сочетание"; SaveHotkeys(); }
            else if (_isListeningForHudHotkey && _hudCustomHotkey.Count > 0) { _isListeningForHudHotkey = false; if (this.FindName("ChangeHudHotkeyBtn") is System.Windows.Controls.Button btn) btn.Content = "Изменить хоткей HUD"; SaveHotkeys(); }
        }

        private static IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vkCode = Marshal.ReadInt32(lParam);
                int wmMessage = wParam.ToInt32();

                if (wmMessage == WM_KEYDOWN || wmMessage == WM_SYSKEYDOWN)
                {
                    _pressedVkKeys.Add(vkCode);
                    if (_instance != null)
                    {
                        if (_instance._currentCustomHotkey.Count > 0 && !_instance._isListeningForNewHotkey && _instance._currentCustomHotkey.All(k => _pressedVkKeys.Contains(KeyInterop.VirtualKeyFromKey(k))))
                            _instance.Dispatcher.InvokeAsync(() => _instance.TriggerLanguageSwitchAction());

                        if (_instance._micCustomHotkey.Count > 0 && !_instance._isListeningForMicHotkey && _instance._micCustomHotkey.All(k => _pressedVkKeys.Contains(KeyInterop.VirtualKeyFromKey(k))))
                        {
                            _pressedVkKeys.Clear();
                            _instance.Dispatcher.InvokeAsync(() => _instance.ToggleVoiceMic());
                        }

                        // ВЕСЬ БЛОК ВЫЗОВА БУФЕРА ОБМЕНА УДАЛЕН ОТСЮДА ДЛЯ РЕЛИЗА 1.1

                        if (_instance._hudCustomHotkey.Count > 0 && !_instance._isListeningForHudHotkey && _instance._hudCustomHotkey.All(k => _pressedVkKeys.Contains(KeyInterop.VirtualKeyFromKey(k))))
                        {
                            _pressedVkKeys.Clear();
                            _instance.Dispatcher.InvokeAsync(() => _instance.OnToggleHudInsideScreenClick(null, null));
                        }
                    }
                }
                else if (wmMessage == 0x0101 || wmMessage == 0x0105) _pressedVkKeys.Remove(vkCode);
            }
            return CallNextHookEx(_keyboardHookID, nCode, wParam, lParam);
        }

        // Импорты Win32 API для смены языка активного окна
        private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        private const uint INPUTLANGCHANGE_FORWARD = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        // Двунаправленные словари для мгновенного перевода раскладок
        private static readonly Dictionary<char, char> EnToRu = new Dictionary<char, char>();
        private static readonly Dictionary<char, char> RuToEn = new Dictionary<char, char>();

        // === ЛИМИТЫ МИКРОФОНА, HUD-ХОТКЕЙ И ДОНАТ ===
        private bool _isListeningForHudHotkey = false;
        private HashSet<System.Windows.Input.Key> _hudCustomHotkey = new HashSet<System.Windows.Input.Key> { System.Windows.Input.Key.LeftCtrl, System.Windows.Input.Key.H };

        public void IncrementMicUsage()
        {
            try
            {
                string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "mic_stats.json");
                int count = 0; string month = DateTime.Now.ToString("yyyy-MM");
                if (File.Exists(path)) { var doc = JsonDocument.Parse(File.ReadAllText(path)); if (doc.RootElement.TryGetProperty("Month", out var m) && m.GetString() == month) count = doc.RootElement.GetProperty("Count").GetInt32(); }
                count++;
                File.WriteAllText(path, JsonSerializer.Serialize(new { Month = month, Count = count }));
                UpdateMicUsageUI(count);
            }
            catch { }
        }

        public void UpdateMicUsageUI(int count = -1)
        {
            try
            {
                if (count == -1)
                {
                    string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "mic_stats.json");
                    if (File.Exists(path)) { var doc = JsonDocument.Parse(File.ReadAllText(path)); if (doc.RootElement.TryGetProperty("Month", out var m) && m.GetString() == DateTime.Now.ToString("yyyy-MM")) count = doc.RootElement.GetProperty("Count").GetInt32(); else count = 0; }
                    else count = 0;
                }
                if (this.FindName("MicUsageStatsText") is System.Windows.Controls.TextBlock tb) { tb.Text = $"Запросов: {count} (Лимит: ~14400 в день)"; tb.Foreground = count > 10000 ? Brushes.Orange : Brushes.LightGreen; }
            }
            catch { }
        }

        private void OnBuyMeACoffeeClick(object sender, RoutedEventArgs e) { try { Process.Start(new ProcessStartInfo("https://www.buymeacoffee.com/") { UseShellExecute = true }); } catch { } }

        private void OnChangeHudHotkeyClick(object sender, RoutedEventArgs e)
        {
            _isListeningForHudHotkey = true; _hudCustomHotkey.Clear();
            if (this.FindName("HudHotkeyBadgeContainer") is System.Windows.Controls.WrapPanel c) c.Children.Clear();
            if (this.FindName("ChangeHudHotkeyBtn") is System.Windows.Controls.Button btn) btn.Content = "⏳ Зажимайте...";
            this.Focus();
        }

        private void UpdateHudHotkeyBadgesUI()
        {
            if (this.FindName("HudHotkeyBadgeContainer") is System.Windows.Controls.WrapPanel c)
            {
                c.Children.Clear(); int index = 0;
                foreach (var key in _hudCustomHotkey)
                {
                    if (index > 0) c.Children.Add(new System.Windows.Controls.TextBlock { Text = "+", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8AB4F8")), FontSize = 16, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
                    Border badge = new Border { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2B2E")), BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#444746")), BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8, 12, 8) };
                    badge.Child = new System.Windows.Controls.TextBlock { Text = key.ToString(), Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 13 };
                    c.Children.Add(badge); index++;
                }
            }
        }

        static MainWindow()
        {
            string en = @"`1234567890-=qwertyuiop[]\asdfghjkl;'zxcvbnm,./~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:""ZXCVBNM<>?";
            string ru = @"ё1234567890-=йцукенгшщзхъ\фывапролджэячсмитьбю.Ё!""№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,";

            for (int i = 0; i < Math.Min(en.Length, ru.Length); i++)
            {
                if (!EnToRu.ContainsKey(en[i])) EnToRu[en[i]] = ru[i];
                if (!RuToEn.ContainsKey(ru[i])) RuToEn[ru[i]] = en[i];
            }
        }

        // --- НАВИГАЦИЯ МЕЖДУ ЭКРАНАМИ ---

        // 1. Обновляем метод HideAllScreens - добавляем скрытие ProfilesScreen
        private void HideAllScreens()
        {
            MainScreen.Visibility = Visibility.Collapsed;

            // Обязательно прячем профили, иначе они будут накладываться на другие экраны
            if (ProfilesScreen != null) ProfilesScreen.Visibility = Visibility.Collapsed;
            if (HudScreen != null) HudScreen.Visibility = Visibility.Collapsed;
            if (LanguageSwitcherScreen != null) LanguageSwitcherScreen.Visibility = Visibility.Collapsed;
            if (MicroScreen != null) MicroScreen.Visibility = Visibility.Collapsed;
            if (AddProfileScreen != null) AddProfileScreen.Visibility = Visibility.Collapsed;
            if (SettingsScreen != null) SettingsScreen.Visibility = Visibility.Collapsed;
        }

        // 2. Обновляем навигацию HUD
        private void NavigateToHud(object sender, RoutedEventArgs e)
        {
            HideAllScreens();
            MainScreen.Visibility = Visibility.Visible; // Возвращаем родительский контейнер с шапкой
            HudScreen.Visibility = Visibility.Visible;  // Показываем сам контент HUD
            ToggleSidebar(false);

            if (_hudWindow != null && _hudWindow.IsLoaded)
            {
                HudOpacitySlider.ValueChanged -= OnHudOpacityValueChanged;
                HudOpacitySlider.Value = _hudWindow.CurrentConfig.Opacity;
                HudOpacitySlider.ValueChanged += OnHudOpacityValueChanged;
            }
        }

        // 3. Обновляем навигацию языкового контроллера
        private void NavigateToLangSwitcher(object sender, RoutedEventArgs e)
        {
            HideAllScreens();
            MainScreen.Visibility = Visibility.Visible; // Возвращаем родительский контейнер с шапкой
            LanguageSwitcherScreen.Visibility = Visibility.Visible; // Показываем контент контроллера
            ToggleSidebar(false);
        }

        // 4. NavigateToProfiles остаётся почти без изменений, просто убедись, что он выглядит так:
        private void NavigateToProfiles(object sender, RoutedEventArgs e)
        {
            HideAllScreens();
            MainScreen.Visibility = Visibility.Visible;
            ProfilesScreen.Visibility = Visibility.Visible;
            ToggleSidebar(false);
        }

        // 5. 
        private void NavigateToMicro(object sender, RoutedEventArgs e)
        {
            HideAllScreens();
            MainScreen.Visibility = Visibility.Visible;
            MicroScreen.Visibility = Visibility.Visible;
            ToggleSidebar(false);
        }

        public void OnBackToMainClick(object sender, RoutedEventArgs e)
        {
            HideAllScreens();
            MainScreen.Visibility = Visibility.Visible;
            ProfilesScreen.Visibility = Visibility.Visible;
        }

        public void OnToggleHudInsideScreenClick(object sender, RoutedEventArgs e)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string hudStateFile = System.IO.Path.Combine(appData, "Devktop", "hud_state.txt");

            if (_hudWindow == null || !_hudWindow.IsLoaded)
            {
                _hudWindow = new KeyboardOverlayWindow();
                _hudWindow.Show();
                if (this.FindName("ToggleHudBtn") is System.Windows.Controls.Button btn) btn.Content = "Выключить HUD";

                if (this.FindName("HudOpacitySlider") is System.Windows.Controls.Slider slider)
                {
                    slider.ValueChanged -= OnHudOpacityValueChanged;
                    slider.Value = _hudWindow.CurrentConfig.Opacity;
                    slider.ValueChanged += OnHudOpacityValueChanged;
                }
                try { System.IO.File.WriteAllText(hudStateFile, "ON"); } catch { }
            }
            else
            {
                _hudWindow.Close();
                _hudWindow = null;
                if (this.FindName("ToggleHudBtn") is System.Windows.Controls.Button btn) btn.Content = "Включить HUD";
                if (this.FindName("EditHudBtn") is System.Windows.Controls.Button editBtn)
                {
                    editBtn.Content = "🛠 Изменить размер и позицию";
                    editBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3C4043"));
                }
                try { System.IO.File.WriteAllText(hudStateFile, "OFF"); } catch { }
            }
        }

        private void OnEditHudClick(object sender, RoutedEventArgs e)
        {
            if (_hudWindow == null || !_hudWindow.IsLoaded)
            {
                System.Windows.Forms.MessageBox.Show("Сначала включите HUD!", "Внимание", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
                return;
            }

            if (!_hudWindow.IsEditMode)
            {
                _hudWindow.ToggleEditMode(true);
                EditHudBtn.Content = "✅ Сохранить позицию и размер";
                EditHudBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#28A745"));
                ShowVisualHint("🛠 Режим редактирования: перетащите окно мышью или потяните за правый нижний угол.");
            }
            else
            {
                _hudWindow.ToggleEditMode(false);
                EditHudBtn.Content = "🛠 Изменить размер и позицию";
                EditHudBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3C4043"));
                ShowVisualHint("💾 Настройки позиции и размера HUD сохранены!");
            }
        }

        private void OnChangeHudColorClick(object sender, RoutedEventArgs e)
        {
            string color = (sender as System.Windows.Controls.Button)?.Tag?.ToString();

            if (_hudWindow != null && _hudWindow.IsLoaded)
            {
                _hudWindow.ApplyTheme(color);
            }
            else
            {
                // Если HUD выключен, сохраняем настройку "в стол", чтобы применилась при запуске
                try
                {
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string configFile = System.IO.Path.Combine(appData, "Devktop", "hud_config.json");
                    KeyboardOverlayWindow.HudConfig cfg = new KeyboardOverlayWindow.HudConfig();
                    if (System.IO.File.Exists(configFile))
                        cfg = System.Text.Json.JsonSerializer.Deserialize<KeyboardOverlayWindow.HudConfig>(System.IO.File.ReadAllText(configFile));

                    cfg.ThemeColor = color;
                    System.IO.File.WriteAllText(configFile, System.Text.Json.JsonSerializer.Serialize(cfg));
                }
                catch { }
            }

            string colorName = color switch
            {
                "Red" => "красная",
                "Green" => "зеленая",
                "Purple" => "фиолетовая",
                "None" => "без фона (полностью прозрачная)",
                _ => "синяя"
            };
            ShowVisualHint($"🎨 Применена тема: {colorName}. Настройки сохранены.");
        }

        private void OnHudOpacityValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_hudWindow != null && _hudWindow.IsLoaded)
            {
                _hudWindow.UpdateOpacity(e.NewValue);
            }
            else
            {
                try
                {
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string configFile = System.IO.Path.Combine(appData, "Devktop", "hud_config.json");
                    KeyboardOverlayWindow.HudConfig cfg = new KeyboardOverlayWindow.HudConfig();
                    if (System.IO.File.Exists(configFile))
                        cfg = System.Text.Json.JsonSerializer.Deserialize<KeyboardOverlayWindow.HudConfig>(System.IO.File.ReadAllText(configFile));

                    cfg.Opacity = e.NewValue;
                    System.IO.File.WriteAllText(configFile, System.Text.Json.JsonSerializer.Serialize(cfg));
                }
                catch { }
            }
        }

        private void UpdateHotkeyBadgesUI(HashSet<System.Windows.Input.Key> keys)
        {
            if (HotkeyBadgeContainer == null) return;
            HotkeyBadgeContainer.Children.Clear();

            int index = 0;
            foreach (var key in keys)
            {
                if (index > 0)
                {
                    // Добавляем красивый плюс между клавишами
                    TextBlock plusText = new TextBlock
                    {
                        Text = "+",
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8AB4F8")),
                        FontSize = 16,
                        FontWeight = FontWeights.Bold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 8, 0)
                    };
                    HotkeyBadgeContainer.Children.Add(plusText);
                }

                // Создаем красивый бэйдж для каждой клавиши
                Border badge = new Border
                {
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2B2E")),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#444746")),
                    BorderThickness = new Thickness(1, 1, 1, 3),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8, 12, 8)
                };

                TextBlock keyText = new TextBlock
                {
                    Text = key.ToString(),
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13
                };

                badge.Child = keyText;
                HotkeyBadgeContainer.Children.Add(badge);
                index++;
            }
        }

        private void OnChangeHotkeyClick(object sender, RoutedEventArgs e)
        {
            _isListeningForNewHotkey = true;
            _currentCustomHotkey.Clear(); // Очищаем старые перед вводом новых (хоть 10 штук)
            HotkeyBadgeContainer.Children.Clear();

            ChangeHotkeyBtn.Content = "⏳ Зажимайте клавиши...";
            HotkeyStatusHint.Visibility = Visibility.Visible;
            HotkeyStatusHint.Text = "Зажмите нужную комбинацию клавиш на клавиатуре...";

            this.Focus();
        }

        // Логика автоматического переключения языка и транслитерации выделенного текста
        private async void TriggerLanguageSwitchAction()
        {
            try
            {
                IntPtr activeWindow = GetForegroundWindow();

                // 1. Отправляем запрос на смену языка активному окну
                PostMessage(activeWindow, WM_INPUTLANGCHANGEREQUEST, (IntPtr)INPUTLANGCHANGE_FORWARD, IntPtr.Zero);

                // Отжимаем модификаторы, чтобы Ctrl/Shift из хоткея не мешали копированию
                keybd_event(0x11, 0, 2, 0); // Ctrl Up
                keybd_event(0x10, 0, 2, 0); // Shift Up
                keybd_event(0x12, 0, 2, 0); // Alt Up

                await Task.Delay(50);

                // 2. Симулируем Ctrl + C для копирования текста
                keybd_event(0x11, 0, 0, 0); // Ctrl Down
                keybd_event(0x43, 0, 0, 0); // C Down
                keybd_event(0x43, 0, 2, 0); // C Up
                keybd_event(0x11, 0, 2, 0); // Ctrl Up

                await Task.Delay(100);

                if (System.Windows.Forms.Clipboard.ContainsText())
                {
                    string selectedText = System.Windows.Forms.Clipboard.GetText();

                    if (!string.IsNullOrWhiteSpace(selectedText))
                    {
                        // 3. Конвертируем раскладку
                        string convertedText = ConvertLayoutText(selectedText);
                        System.Windows.Forms.Clipboard.SetText(convertedText);

                        // 4. Симулируем Ctrl + V для вставки
                        keybd_event(0x11, 0, 0, 0); // Ctrl Down
                        keybd_event(0x56, 0, 0, 0); // V Down
                        keybd_event(0x56, 0, 2, 0); // V Up
                        keybd_event(0x11, 0, 2, 0); // Ctrl Up
                    }
                }

                ShowVisualHint("🌐 Раскладка переключена и текст исправлен!");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Ошибка смены языка: " + ex.Message);
            }
        }

        private string ConvertLayoutText(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // Определяем, каких символов больше (RU или EN)
            int ruCount = input.Count(c => RuToEn.ContainsKey(c) && !char.IsAsciiDigit(c));
            int enCount = input.Count(c => EnToRu.ContainsKey(c) && !char.IsAsciiDigit(c));

            bool toRussian = enCount >= ruCount;
            var sb = new System.Text.StringBuilder(input.Length);

            foreach (char c in input)
            {
                if (toRussian && EnToRu.TryGetValue(c, out char ruChar))
                    sb.Append(ruChar);
                else if (!toRussian && RuToEn.TryGetValue(c, out char enChar))
                    sb.Append(enChar);
                else
                    sb.Append(c);
            }

            return sb.ToString();
        }

        // 1. Установка глобального хука
        private void SetKeyboardHook()
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                _keyboardHookID = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        // 2. Коллбэк (вызывается ОС при КАЖДОМ нажатии клавиши в системе)
        // Множество для глобального отслеживания зажатых виртуальных клавиш (VK) в Windows
        private static readonly HashSet<int> _pressedVkKeys = new HashSet<int>();

        // 3. Снятие хука при закрытии приложения (чтобы не забивать оперативную память ОС)
        protected override void OnClosed(EventArgs e)
        {
            if (_keyboardHookID != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyboardHookID);
            }
            _notifyIcon?.Dispose();
            base.OnClosed(e);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern short VkKeyScanEx(char ch, IntPtr dkl);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState, [Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pwszBuff, int cchBuff, uint wFlags, IntPtr dkl);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, IntPtr dkl);

        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int nBuff, [Out] IntPtr[] lpList);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        // Словарь для мгновенной конвертации раскладки клавиатуры (RU <-> EN)
        // Двунаправленная карта раскладок (RU <-> EN)
        private const string EnChars = @"`1234567890-=qwertyuiop[]\asdfghjkl;'zxcvbnm,./~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:""ZXCVBNM<>?";
        private const string RuChars = @"ё1234567890-=йцукенгшщзхъ\фывапролджэячсмитьбю.Ё!""№;%:?*()_+ЙЦУКЕНГШЩЗХЪ/ФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,";

        // Множество для отслеживания зажатых виртуальных клавиш (VK) через хук
        private static readonly HashSet<int> _currentlyPressedVkKeys = new HashSet<int>();
        // Универсальная конвертация выделенного текста в текущую включенную раскладку
        private string FixLayout(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // 1. Получаем все установленные раскладки в система
            int count = GetKeyboardLayoutList(0, null);
            if (count <= 0) return input;
            IntPtr[] installedLayouts = new IntPtr[count];
            GetKeyboardLayoutList(count, installedLayouts);

            // 2. Получаем текущую АКТИВНУЮ раскладку, в которую нужно перевести текст
            IntPtr activeWindow = GetForegroundWindow();
            uint threadId = GetWindowThreadProcessId(activeWindow, out _);
            IntPtr targetLayout = GetKeyboardLayout(threadId);
            if (targetLayout == IntPtr.Zero) targetLayout = GetKeyboardLayout(0);

            System.Text.StringBuilder result = new System.Text.StringBuilder(input.Length);

            foreach (char c in input)
            {
                result.Append(ConvertSingleChar(c, targetLayout, installedLayouts));
            }

            return result.ToString();
        }

        private char ConvertSingleChar(char ch, IntPtr targetLayout, IntPtr[] installedLayouts)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch)) return ch;

            foreach (var hkl in installedLayouts)
            {
                short vkState = VkKeyScanEx(ch, hkl);
                byte vk = (byte)(vkState & 0xFF);
                byte shift = (byte)((vkState >> 8) & 0xFF);

                if (vk != 0xFF && vk != 0) // Символ найден в этой раскладке
                {
                    byte[] keyState = new byte[256];
                    if ((shift & 1) != 0) keyState[0x10] = 0x80; // Shift
                    if ((shift & 2) != 0) keyState[0x11] = 0x80; // Ctrl
                    if ((shift & 4) != 0) keyState[0x12] = 0x80; // Alt

                    uint scanCode = MapVirtualKeyEx(vk, 0, hkl);
                    var sb = new System.Text.StringBuilder(5);
                    int res = ToUnicodeEx(vk, scanCode, keyState, sb, sb.Capacity, 0, targetLayout);

                    if (res > 0 && sb.Length > 0)
                    {
                        return sb[0];
                    }
                }
            }
            return ch;
        }

        public MainWindow()
        {
            InitializeComponent();
            _instance = this; // Сохраняем экземпляр

            SetKeyboardHook(); // Включаем системный перехват клавиш во всей Windows

            this.PreviewKeyDown += Window_PreviewKeyDown;
            this.PreviewKeyUp += Window_PreviewKeyUp;

            LoadHotkeys(); // Загружаем сохраненные хоткеи
            UpdateHotkeyBadgesUI(_currentCustomHotkey); // Отрисовка бэйджей языка
            UpdateMicHotkeyBadgesUI(); // Отрисовка бэйджей микрофона

            // Автоматически берем версию проекта и пишем её в текст снизу
            var currentVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            VersionTxt.Text = $"v{currentVersion?.ToString(3)}"; // Выведет красиво: v1.0.0

            RefreshProfiles(); // Читаем файл и обновляем меню трея при запуске программы

            // Создаем робота для трея
            _notifyIcon = new System.Windows.Forms.NotifyIcon();

            // Даем ему стандартную системную иконку (потом поменяем на логотип Devktop)
            _notifyIcon.Icon = System.Drawing.SystemIcons.Application;

            // Делаем её видимой в трее
            _notifyIcon.Visible = true;

            // Заставляем программу реагировать на двойной клик по иконке в трее
            _notifyIcon.DoubleClick += (s, args) =>
            {
                this.Show(); // Показать окно
                this.WindowState = WindowState.Normal; // Вернуть обычный размер
            };

            // 1. Создаем пустое меню
            System.Windows.Forms.ContextMenuStrip trayMenu = new System.Windows.Forms.ContextMenuStrip();


            foreach (AppProfile profile in _profilesList)
            {
                // 2. Добавляем в меню пункт для каждого профиля (OnGameModeClicked)
                trayMenu.Items.Add(profile.ProfileName, null, (s, e) => ExecuteProfile(profile));
            }

            // 3. Добавляем разделительную полоску для красоты (как у взрослых программ)
            if (_profilesList.Count > 0)
            {
                trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            }

            // 4. Добавляем пункт "Выход" (OnExitClicked)
            trayMenu.Items.Add("Выход", System.Drawing.SystemIcons.Error.ToBitmap(), OnExitClicked);

            // 5. Привязываем готовое меню к нашей иконке в трее!
            _notifyIcon.ContextMenuStrip = trayMenu;

            // Восстанавливаем состояние HUD (включен или выключен с прошлого раза)
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string hudStateFile = System.IO.Path.Combine(appData, "Devktop", "hud_state.txt");

            // Запускаем красивую проверку обновлений
            CheckForUpdatesAsync(currentVersion);
        }

        // Модифицированный клик по гамбургеру: теперь плавно выдвигает меню
        private void OnHamburgerMenuClick(object sender, RoutedEventArgs e)
        {
            SidebarMenu.Visibility = Visibility.Visible;
            ToggleSidebar(true);
        }

        // Плавная анимация выдвижения меню
        private void ToggleSidebar(bool open)
        {
            _isSidebarOpen = open;
            double targetX = open ? 0 : -260;
            double targetOpacity = open ? 1 : 0;

            if (open)
            {
                SidebarMenu.Visibility = Visibility.Visible;
                SidebarOverlay.Visibility = Visibility.Visible;
            }

            var menuAnim = new System.Windows.Media.Animation.DoubleAnimation
            {
                To = targetX,
                Duration = TimeSpan.FromSeconds(0.22),
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };

            var overlayAnim = new System.Windows.Media.Animation.DoubleAnimation
            {
                To = targetOpacity,
                Duration = TimeSpan.FromSeconds(0.22)
            };

            if (!open)
            {
                menuAnim.Completed += (s, e) =>
                {
                    if (!_isSidebarOpen)
                    {
                        SidebarMenu.Visibility = Visibility.Collapsed;
                        SidebarOverlay.Visibility = Visibility.Collapsed;
                    }
                };
            }

            SidebarTranslate.BeginAnimation(TranslateTransform.XProperty, menuAnim);
            SidebarOverlay.BeginAnimation(OpacityProperty, overlayAnim);
        }

        private void OnSidebarHudClick(object sender, RoutedEventArgs e)
        {
            ToggleSidebar(false);
            MainScreen.Visibility = Visibility.Collapsed;
            AddProfileScreen.Visibility = Visibility.Collapsed;
            SettingsScreen.Visibility = Visibility.Collapsed;
            LanguageSwitcherScreen.Visibility = Visibility.Collapsed;

            HudScreen.Visibility = Visibility.Visible; // Открываем вкладку HUD
            ShowVisualHint("⌨️ Открыта вкладка управления HUD клавиатуры.");
        }

        private void OnSidebarKeyReplaceClick(object sender, RoutedEventArgs e)
        {
            ToggleSidebar(false);
            MainScreen.Visibility = Visibility.Collapsed;
            AddProfileScreen.Visibility = Visibility.Collapsed;
            SettingsScreen.Visibility = Visibility.Collapsed;
            HudScreen.Visibility = Visibility.Collapsed;

            LanguageSwitcherScreen.Visibility = Visibility.Visible; // Открываем вкладку Исправления текста
            ShowVisualHint("🔄 Открыта вкладка исправления раскладки текста.");
        }

        private void OnSidebarOverlayMouseDown(object sender, MouseButtonEventArgs e)
        {
            ToggleSidebar(false);
        }

        // Система красивых интерактивных визуальных подсказок
        public async void ShowVisualHint(string message)
        {
            VisualHintText.Text = message;
            VisualHintCard.Visibility = Visibility.Visible;

            // Анимация плавного появления (Fade In)
            var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25));
            VisualHintCard.BeginAnimation(OpacityProperty, fadeIn);

            // Подсказка висит на экране 4 секунды
            await Task.Delay(4000);

            // Анимация затухания (Fade Out)
            var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.25));
            fadeOut.Completed += (s, e) => { VisualHintCard.Visibility = Visibility.Collapsed; };
            VisualHintCard.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void OnSidebarProfilesClick(object sender, RoutedEventArgs e)
        {
            ToggleSidebar(false);
            MainScreen.Visibility = Visibility.Visible;
            AddProfileScreen.Visibility = Visibility.Collapsed;
            SettingsScreen.Visibility = Visibility.Collapsed;

            ShowVisualHint("📂 Открыт список профилей запуска. Нажмите ▶ для активации нужного!");
        }

        private string GetProfileFilePath()
        {
            // Находим скрытую системную папку AppData (Roaming)
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            // Создаем путь к нашей личной папке Devktop
            string devktopFolder = System.IO.Path.Combine(appData, "Devktop");

            // Если такой папки еще нет — создаем её
            if (!System.IO.Directory.Exists(devktopFolder))
            {
                System.IO.Directory.CreateDirectory(devktopFolder);
            }

            // Склеиваем путь к папке с именем файла
            return System.IO.Path.Combine(devktopFolder, "profiles.json");
        }

        private async void CheckForUpdatesAsync(Version currentVersion)
        {
            await Task.Delay(1200); // Даем посмотреть на ракету

            // Запоминаем пути к файлам заранее
            string currentExePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            string newExePath = currentExePath + ".new";

            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.DefaultRequestHeaders.Add("User-Agent", "Devktop-Updater");

                    string url = $"https://api.github.com/repos/{GitHubUser}/{GitHubRepo}/releases/latest";
                    var response = await client.GetAsync(url);

                    if (!response.IsSuccessStatusCode)
                    {
                        ExitUpdateOverlay();
                        return;
                    }

                    string json = await response.Content.ReadAsStringAsync();

                    if (!json.Contains("\"tag_name\":\""))
                    {
                        ExitUpdateOverlay();
                        return;
                    }

                    var tagIndex = json.IndexOf("\"tag_name\":\"") + 12;
                    var tagEndIndex = json.IndexOf("\"", tagIndex);
                    string latestTag = json.Substring(tagIndex, tagEndIndex - tagIndex).Replace("v", "");
                    Version latestVersion = Version.Parse(latestTag);

                    // Если есть обновление
                    if (latestVersion > currentVersion)
                    {
                        var result = MessageBox.Show($"Найдена новая версия v{latestVersion}! Сейчас она будет скачана и установлена. \nТекущая версия: v{currentVersion}\n\nХотите продолжить?", "Обновление", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question);
                        if (result == System.Windows.Forms.DialogResult.No)
                        {
                            ExitUpdateOverlay();
                            return;
                        }
                        UpdateProgress.Visibility = System.Windows.Visibility.Visible;
                        UpdateStatusTxt.Text = $"Найдена версия v{latestVersion}! Скачиваем...";

                        var assetIndex = json.IndexOf("\"browser_download_url\":\"");
                        var assetEndIndex = json.IndexOf("\"", assetIndex + 24);
                        string downloadUrl = json.Substring(assetIndex + 24, assetEndIndex - (assetIndex + 24));

                        using (var downloadResponse = await client.GetAsync(downloadUrl, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
                        {
                            var totalBytes = downloadResponse.Content.Headers.ContentLength ?? -1;

                            using (var downloadStream = await downloadResponse.Content.ReadAsStreamAsync())
                            using (var fileStream = new System.IO.FileStream(newExePath, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
                            {
                                var buffer = new byte[8192];
                                long totalReadBytes = 0;
                                int readBytes;

                                while ((readBytes = await downloadStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                                {
                                    await fileStream.WriteAsync(buffer, 0, readBytes);
                                    totalReadBytes += readBytes;

                                    if (totalBytes != -1)
                                    {
                                        int percentage = (int)((totalReadBytes * 100) / totalBytes);
                                        UpdateProgress.Value = percentage;
                                        UpdateStatusTxt.Text = $"Загрузка обновления: {percentage}%";
                                    }
                                }
                            }
                        }

                        // ФИФТИ-ФИФТИ ЗАЩИТА: Проверяем, что файл реально скачался и существует, прежде чем убивать программу
                        if (System.IO.File.Exists(newExePath))
                        {
                            UpdateStatusTxt.Text = "Готово! Перезапускаем систему...";
                            await Task.Delay(1000);

                            // Скрипт замены: ждет секунду, удаляет старый, переименовывает новый, запускает
                            string cmdCommands = $"/c timeout /t 1 && del \"{currentExePath}\" && ren \"{newExePath}\" \"{System.IO.Path.GetFileName(currentExePath)}\" && start \"\" \"{currentExePath}\"";

                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "cmd.exe",
                                Arguments = cmdCommands,
                                CreateNoWindow = true,
                                UseShellExecute = false
                            });

                            System.Windows.Application.Current.Shutdown();
                            return;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Ошибка обновления: " + ex.Message);

                // ЕСЛИ СЛУЧИЛАСЬ ОШИБКА (пропал инет) — удаляем недокачанный мусорный файл!
                if (System.IO.File.Exists(newExePath))
                {
                    System.IO.File.Delete(newExePath);
                }
            }

            // Если обновлений нет или произошла ошибка — спокойно идем в программу
            ExitUpdateOverlay();
        }

        public void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Настройки открыты - ФИНАЛ) ---
            if (_currentTutorialStep == 5 || _currentTutorialStep == 4) // Добавил 4 на случай, если пользователь решит пропустить запуск
            {
                SettingsButton.Background = Brushes.Transparent; // Возвращаем шестерёнке прозрачность
                _currentTutorialStep = 0;
                TutorialOverlay.Visibility = Visibility.Collapsed; // Закрываем оверлей обучения

                try
                {
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(appData, "Devktop", "onboarding_done.txt"), "done");
                }
                catch { }

                MessageBox.Show("Обучение пройдено! Ты великолепен. Теперь программа полностью в твоем распоряжении.", "Успех", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
            }

            AutoStartCheckBox.IsChecked = Properties.Settings.Default.AutoStartEnabled;

            // Показать экран настроек и скрыть остальные
            MainScreen.Visibility = Visibility.Collapsed;
            AddProfileScreen.Visibility = Visibility.Collapsed;
            SettingsScreen.Visibility = Visibility.Visible;
            HudScreen.Visibility = Visibility.Collapsed;
            LanguageSwitcherScreen.Visibility = Visibility.Collapsed;
            SidebarMenu.Visibility = Visibility.Collapsed;
            SidebarOverlay.Visibility = Visibility.Collapsed;

            CheckAllVersions(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version);
        }

        public async void CheckAllVersions(Version currentVersion)
        {
            SelectVersion.Items.Clear();

            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.DefaultRequestHeaders.Add("User-Agent", "Devktop-Updater");

                    string url = $"https://api.github.com/repos/{GitHubUser}/{GitHubRepo}/releases";
                    var response = await client.GetAsync(url);

                    if (!response.IsSuccessStatusCode)
                    {
                        ExitUpdateOverlay();
                        return;
                    }

                    string json = await response.Content.ReadAsStringAsync();
                    string currentVerStr = currentVersion?.ToString(3);

                    using (var doc = System.Text.Json.JsonDocument.Parse(json))
                    {
                        bool isFirst = true;

                        foreach (var release in doc.RootElement.EnumerateArray())
                        {
                            if (release.TryGetProperty("tag_name", out var tagProperty))
                            {
                                string tag = tagProperty.GetString().Replace("v", "");

                                // Собираем красивые маркеры без лишней суматохи
                                List<string> markers = new List<string>();
                                if (isFirst) markers.Add("Рекомендуется");
                                if (tag == currentVerStr) markers.Add("Текущая");

                                string displayText = $"v{tag}";
                                if (markers.Count > 0)
                                {
                                    displayText += $" ({string.Join(", ", markers)})";
                                }

                                SelectVersion.Items.Add(displayText);
                                isFirst = false;
                            }
                        }
                    }

                    if (SelectVersion.Items.Count > 0)
                    {
                        SelectVersion.SelectedIndex = 0;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Ошибка загрузки версий: " + ex.Message);
            }
        }

        public async void OnInstallVersionClick(object sender, RoutedEventArgs e)
        {
            if (SelectVersion.SelectedItem == null) return;

            string selectedText = SelectVersion.SelectedItem.ToString();
            // Достаем чистую версию (например, из "v1.0.0 (Текущая)" вытащит "1.0.0")
            string targetTag = selectedText.Split(' ')[0].Replace("v", "");

            UpdateOverlay.Visibility = Visibility.Visible;
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateStatusTxt.Text = $"Подготовка к установке v{targetTag}...";

            string currentExePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            string newExePath = currentExePath + ".new";

            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.DefaultRequestHeaders.Add("User-Agent", "Devktop-Updater");

                    string url = $"https://api.github.com/repos/{GitHubUser}/{GitHubRepo}/releases";
                    var response = await client.GetAsync(url);
                    if (!response.IsSuccessStatusCode) { ExitUpdateOverlay(); return; }

                    string json = await response.Content.ReadAsStringAsync();
                    using (var doc = System.Text.Json.JsonDocument.Parse(json))
                    {
                        string downloadUrl = null;
                        foreach (var release in doc.RootElement.EnumerateArray())
                        {
                            if (release.TryGetProperty("tag_name", out var tagProperty) &&
                                tagProperty.GetString().Replace("v", "") == targetTag)
                            {
                                if (release.TryGetProperty("assets", out var assetsProperty) && assetsProperty.GetArrayLength() > 0)
                                {
                                    var firstAsset = assetsProperty.EnumerateArray().First();
                                    if (firstAsset.TryGetProperty("browser_download_url", out var downloadUrlProperty))
                                    {
                                        downloadUrl = downloadUrlProperty.GetString();
                                        break;
                                    }
                                }
                            }
                        }

                        if (string.IsNullOrEmpty(downloadUrl))
                        {
                            System.Windows.Forms.MessageBox.Show("Не удалось найти файл для скачивания этой версии.", "Ошибка");
                            ExitUpdateOverlay();
                            return;
                        }

                        using (var downloadResponse = await client.GetAsync(downloadUrl, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
                        {
                            var totalBytes = downloadResponse.Content.Headers.ContentLength ?? -1;
                            using (var downloadStream = await downloadResponse.Content.ReadAsStreamAsync())
                            using (var fileStream = new System.IO.FileStream(newExePath, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
                            {
                                var buffer = new byte[8192];
                                long totalReadBytes = 0;
                                int readBytes;

                                while ((readBytes = await downloadStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                                {
                                    await fileStream.WriteAsync(buffer, 0, readBytes);
                                    totalReadBytes += readBytes;

                                    if (totalBytes != -1)
                                    {
                                        int percentage = (int)((totalReadBytes * 100) / totalBytes);
                                        UpdateProgress.Value = percentage;
                                        UpdateStatusTxt.Text = $"Скачивание версии v{targetTag}: {percentage}%";
                                    }
                                }
                            }
                        }

                        if (System.IO.File.Exists(newExePath))
                        {
                            UpdateStatusTxt.Text = "Готово! Перезапуск на выбранную версию...";
                            await Task.Delay(1000);

                            string cmdCommands = $"/c timeout /t 1 && del \"{currentExePath}\" && ren \"{newExePath}\" \"{System.IO.Path.GetFileName(currentExePath)}\" && start \"\" \"{currentExePath}\"";
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "cmd.exe",
                                Arguments = cmdCommands,
                                CreateNoWindow = true,
                                UseShellExecute = false
                            });

                            System.Windows.Application.Current.Shutdown();
                            return;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (System.IO.File.Exists(newExePath)) System.IO.File.Delete(newExePath);
                System.Windows.Forms.MessageBox.Show("Ошибка при смене версии: " + ex.Message, "Ошибка");
            }
            ExitUpdateOverlay();
        }

        private void ExitUpdateOverlay()
        {
            UpdateOverlay.Visibility = System.Windows.Visibility.Collapsed;
            RefreshProfiles();

            // Запускаем проверку обучения сразу после закрытия заставки обновлений!
            CheckOnboarding();
        }

        private void CheckOnboarding()
        {
            // Находим путь к папке AppData/Devktop
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string markerFile = System.IO.Path.Combine(appData, "Devktop", "onboarding_done.txt");

            // Если файла-маркера НЕТ, значит пользователь еще не проходил обучение!
            if (!System.IO.File.Exists(markerFile))
            {
                // Покажи свое всплывающее WPF окно или системное сообщение:
                var result = MessageBox.Show(
                    "Добро пожаловать в Devktop! Хотите пройти краткое обучение по работе с профилями?",
                    "Обучение",
                    System.Windows.Forms.MessageBoxButtons.YesNo,
                    System.Windows.Forms.MessageBoxIcon.Question
                );

                if (result == System.Windows.Forms.DialogResult.Yes)
                {
                    // Запускаем интерактивный туториал!
                    _currentTutorialStep = 1;
                    TutorialOverlay.Visibility = Visibility.Visible;
                    TutorialText.Text = "Шаг 1: Нажми на кнопку ➕, чтобы создать профиль!";
                    // Чтобы подсветить кнопку (сделать её выше всех):
                    AddProfileButton.Background = new SolidColorBrush(Color.FromRgb(255, 215, 0));
                }
                else
                {
                    // Пользователь нажал "НЕТ" (или "Позже") -> мы НИЧЕГО не записываем в файл.
                    // Программа просто продолжится, а при следующем запуске снова проверит и спросит!
                }
            }
        }

        public void HideOnboardingClick(object sender, EventArgs e)
        {
            TutorialOverlay.Visibility = Visibility.Collapsed;
        }

        private void ResetOnboardingClick(object sender, RoutedEventArgs e)
        {
            string markerFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "onboarding_done.txt");

            if (System.IO.File.Exists(markerFile))
            {
                System.IO.File.Delete(markerFile);
            }
            MessageBox.Show("Обучение сброшено. При следующем запуске оно появится снова.");
        }

        // 1. СКАЧАТЬ (Экспорт) профили
        public void OnExportProfilesClick(object sender, RoutedEventArgs e)
        {
            string filePath = GetProfileFilePath();
            if (!File.Exists(filePath))
            {
                MessageBox.Show("Файл профилей еще не создан. Сохраните хотя бы один профиль!", "Внимание");
                return;
            }

            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog();
            dlg.FileName = "DevktopBackup";
            dlg.DefaultExt = ".json";
            dlg.Filter = "Файлы профилей (.json)|*.json";

            if (dlg.ShowDialog() == true)
            {
                System.IO.File.Copy(filePath, dlg.FileName, true);
                MessageBox.Show("Резервная копия профилей успешно сохранена!", "Экспорт");
            }
        }

        // 2. ЗАГРУЗИТЬ (Импорт) профили
        public void OnImportProfilesClick(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Filter = "Файлы профилей (.json)|*.json";

            if (dlg.ShowDialog() == true)
            {
                // Копируем выбранный файл с флешки с заменой нашего рабочего profiles.json
                System.IO.File.Copy(dlg.FileName, GetProfileFilePath(), true);

                RefreshProfiles(); // Обновляем списки на экране
                MessageBox.Show("Профили успешно загружены!", "Импорт");
            }
        }

        // Метод, который включает или выключает автозапуск
        private void SetAutoStart(bool enableAutoStart)
        {
            try
            {
                // Идем в системный реестр Windows, в папку автозагрузки
                Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey
                    ("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true);

                string appName = "Devktop";
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;

                if (enableAutoStart)
                {
                    // Если просят включить — добавляем путь к нашей программе
                    rk.SetValue(appName, exePath);
                }
                else
                {
                    // Если просят выключить — удаляем запись
                    rk.DeleteValue(appName, false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка настройки автозапуска: " + ex.Message);
            }
        }

        public void OnAutoStartChecked(object sender, RoutedEventArgs e)
        {
            Properties.Settings.Default.AutoStartEnabled = true;
            Properties.Settings.Default.Save(); // Обязательно сохраняем!
            SetAutoStart(true);
        }

        public void OnAutoStartUnchecked(object sender, RoutedEventArgs e)
        {
            Properties.Settings.Default.AutoStartEnabled = false;
            Properties.Settings.Default.Save();
            SetAutoStart(false);
        }

        // ==========================================
        // 1. УМНАЯ СМЕНА ТЕМЫ БЕЗ ПЕРЕЗАПИСИ XAML
        // ==========================================
        private bool _isDarkTheme = true;

        public void OnToggleThemeClick(object sender, RoutedEventArgs e)
        {
            _isDarkTheme = !_isDarkTheme;
            ApplyThemeColors(this, _isDarkTheme);
        }

        private void ApplyThemeColors(DependencyObject parent, bool isDark)
        {
            if (parent == null) return;

            if (parent is Window win)
            {
                win.Background = GetSolidBrush(isDark ? "#131314" : "#F3F4F6");
                win.Foreground = GetSolidBrush(isDark ? "#E3E3E3" : "#1F2937");
            }
            // ДОБАВЛЕНО: Теперь ловим Grid и StackPanel, чтобы не было заминок с фоном!
            else if (parent is Panel panel && panel.Background is SolidColorBrush pBrush)
            {
                string hex = pBrush.Color.ToString().ToUpper();
                if (hex == "#FF1E1F22" || hex == "#FFFFFFFF") panel.Background = GetSolidBrush(isDark ? "#1E1F22" : "#FFFFFF");
                if (hex == "#FF282A2D" || hex == "#FFE5E7EB") panel.Background = GetSolidBrush(isDark ? "#282A2D" : "#E5E7EB");
            }
            else if (parent is Border border && border.Background is SolidColorBrush bBrush)
            {
                string hex = bBrush.Color.ToString().ToUpper();
                if (hex == "#FF1E1F22" || hex == "#FFFFFFFF") border.Background = GetSolidBrush(isDark ? "#1E1F22" : "#FFFFFF");
                if (hex == "#FF282A2D" || hex == "#FFE5E7EB") border.Background = GetSolidBrush(isDark ? "#282A2D" : "#E5E7EB");
            }
            else if (parent is Control control)
            {
                if (control.Background is SolidColorBrush cBrush)
                {
                    string hex = cBrush.Color.ToString().ToUpper();
                    if (hex == "#FF1E1F22" || hex == "#FFFFFFFF") control.Background = GetSolidBrush(isDark ? "#1E1F22" : "#FFFFFF");
                    if (hex == "#FF282A2D" || hex == "#FFE5E7EB") control.Background = GetSolidBrush(isDark ? "#282A2D" : "#E5E7EB");
                }
                if (control.Foreground is SolidColorBrush fBrush)
                {
                    string hex = fBrush.Color.ToString().ToUpper();
                    if (hex == "#FFE3E3E3" || hex == "#FF1F2937") control.Foreground = GetSolidBrush(isDark ? "#E3E3E3" : "#1F2937");
                }
            }
            else if (parent is TextBlock textBlock && textBlock.Foreground is SolidColorBrush tBrush)
            {
                string hex = tBrush.Color.ToString().ToUpper();
                if (hex == "#FFE3E3E3" || hex == "#FF1F2937") textBlock.Foreground = GetSolidBrush(isDark ? "#E3E3E3" : "#1F2937");
                if (hex == "#FFA8C7FA" || hex == "#FF2563EB") textBlock.Foreground = GetSolidBrush(isDark ? "#A8C7FA" : "#2563EB");
                if (hex == "#FFA0A0A0" || hex == "#FF4B5563") textBlock.Foreground = GetSolidBrush(isDark ? "#A0A0A0" : "#4B5563");
            }

            // Рекурсивно перекрашиваем все вложенные элементы
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                if (child is DependencyObject depChild) ApplyThemeColors(depChild, isDark);
            }
        }

        private SolidColorBrush GetSolidBrush(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        public void RefreshProfiles()
        {
            if (File.Exists(GetProfileFilePath()))
            {
                try
                {
                    string savedText = File.ReadAllText(GetProfileFilePath());
                    _profilesList = JsonSerializer.Deserialize<List<AppProfile>>(savedText) ?? new List<AppProfile>();
                }
                catch
                {
                    _profilesList = new List<AppProfile>();
                }
            }

            ProfilesList.ItemsSource = null;
            ProfilesList.ItemsSource = _profilesList;

            System.Windows.Forms.ContextMenuStrip trayMenu = new System.Windows.Forms.ContextMenuStrip();

            foreach (AppProfile profile in _profilesList)
            {
                trayMenu.Items.Add(profile.ProfileName, null, (s, e) => ExecuteProfile(profile));
            }

            if (_profilesList.Count > 0)
            {
                trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            }

            trayMenu.Items.Add("Выход", System.Drawing.SystemIcons.Error.ToBitmap(), OnExitClicked);

            if (_notifyIcon != null)
            {
                _notifyIcon.ContextMenuStrip = trayMenu;
            }
        }

        // Рабочий, который принимает любую анкету (activeProfile)
        // Обрати внимание: добавлено слово async, чтобы можно было делать умные паузы Task.Delay
        private async void ExecuteProfile(AppProfile activeProfile)
        {
            foreach (string appName in activeProfile.AppsToClose)
            {
                foreach (Process proc in Process.GetProcessesByName(appName))
                {
                    try { proc.CloseMainWindow(); if (!proc.WaitForExit(5000)) proc.Kill(); }
                    catch { }
                }
            }

            foreach (string itemToOpen in activeProfile.AppsToOpen)
            {
                if (File.Exists(itemToOpen) || itemToOpen.StartsWith("http"))
                {
                    string lowerPath = itemToOpen.ToLower();

                    // === ФИЧА: ПРАВИЛЬНЫЙ ЗАПУСК БРАУЗЕРА БЕЗ ПУСТЫХ ОКОН ===
                    if (RestoreBrowserCheckBox != null && RestoreBrowserCheckBox.IsChecked == true &&
                       (lowerPath.Contains("chrome") || lowerPath.Contains("msedge") || lowerPath.Contains("opera") || lowerPath.Contains("brave") || lowerPath.Contains("yandex")))
                    {
                        SmartLaunchApp(itemToOpen, "--restore-last-session"); // Запускаем СРАЗУ с нужной командой
                    }
                    else
                    {
                        SmartLaunchApp(itemToOpen, "");
                    }

                    await Task.Delay(2500);

                    if (activeProfile.Macros != null && activeProfile.Macros.ContainsKey(itemToOpen))
                    {
                        string macroData = activeProfile.Macros[itemToOpen];
                        string[] clicks = macroData.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                        foreach (string click in clicks)
                        {
                            string[] parts = click.Split(',');
                            if (parts.Length == 3 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y) && int.TryParse(parts[2], out int delayMs))
                            {
                                await Task.Delay(delayMs);
                                SetCursorPos(x, y);
                                mouse_event(0x0002 | 0x0004, x, y, 0, UIntPtr.Zero);
                            }
                        }
                    }
                }
            }

            try { new System.Media.SoundPlayer(Properties.Resources.success).Play(); } catch { }
        }

        private void SmartLaunchApp(string path, string args)
        {
            try
            {
                string dir = "";
                try { dir = Path.GetDirectoryName(path); } catch { } // Защита от ссылок http://

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = path,
                    Arguments = args, // Передаем аргументы запуска
                    UseShellExecute = true,
                    WorkingDirectory = dir
                };
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                System.Windows.Forms.MessageBox.Show($"Ошибка запуска файла {path}:\n{ex.Message}");
            }
        }

        private void OnExitClicked(object? sender, EventArgs e)
        {
            // А вот тут нам нужно ПОЛНОСТЬЮ убить нашу программу
            App.Current.Shutdown(); // Говорим WPF: "Закрой всё, я ухожу!"
        }

        private void OnAddAppClick(object sender, RoutedEventArgs e)
        {
            // Тут мы будем добавлять название процесса в список ListBox

            // 1. Создаем окошко выбора файла
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();

            // 2. Настраиваем фильтр (разрешаем выбирать только программы .exe и ярлыки .lnk)
            dlg.Filter = "Программы|*.exe;*.lnk|Все файлы|*.*";

            // 3. Открываем окно и ждем, пока пользователь выберет файл
            if (dlg.ShowDialog() == true)
            {
                // В переменной dlg.FileName теперь лежит полный путь к файлу (например: "C:\Steam\steam.exe")

                // ТВОЯ ЗАДАЧА:
                // Как написать код, чтобы текст (Text) внутри нашего поля ввода (MainAppPathInput) 
                // стал равен этому пути (dlg.FileName)?

                string processName = Path.GetFileNameWithoutExtension(dlg.FileName);
                AppsToCloseList.Items.Add(processName);
            }
        }

        // Обрати внимание на слово async перед void — оно разрешает использовать паузы, не вешая интерфейс
        public async void ScanRunningProcessesToClose(object sender, RoutedEventArgs e)
        {
            System.Windows.Controls.Button scanButton = sender as System.Windows.Controls.Button;
            if (scanButton != null) { scanButton.Content = "⏳ Ищу..."; scanButton.IsEnabled = false; }
            AppsToCloseList.Items.Clear();

            var uniqueProcesses = Process.GetProcesses()
                .Where(p => !string.IsNullOrEmpty(p.MainWindowTitle) && !p.ProcessName.Equals("Devktop", StringComparison.OrdinalIgnoreCase))
                .Select(p => p.ProcessName).Distinct().ToList();

            foreach (string procName in uniqueProcesses)
            {
                AppsToCloseList.Items.Add(procName);
                await Task.Delay(30);
            }

            if (scanButton != null) { scanButton.Content = "🔍 Сканировать систему"; scanButton.IsEnabled = true; }
            AppsToCloseList.Items.Refresh();
        }

        public class AppConfig
        {
            public string Name { get; set; }        // "chrome"
            public string Path { get; set; }        // "C:\...\chrome.exe"
            public string WindowTitle { get; set; } // "YouTube - Google Chrome"
            public string Arguments { get; set; }   // Команды, например "--restore-last-session"
            public string WindowState { get; set; } // "Maximized" или "Normal"

            // Этот метод говорит WPF: "Когда будешь рисовать меня на экране, покажи этот текст"
            public override string ToString()
            {
                string magicTag = string.IsNullOrEmpty(Arguments) ? "" : " ✨ (Авто-настройка)";
                return $"{WindowTitle}{magicTag}";
            }
        }

        private List<AppConfig> GetSnapshotOfRunningApps()
        {
            List<AppConfig> list = new List<AppConfig>();
            foreach (Process p in Process.GetProcesses())
            {
                if (!string.IsNullOrEmpty(p.MainWindowTitle))
                {
                    try
                    {
                        // Создаем базовый профиль для найденной программы
                        AppConfig app = new AppConfig
                        {
                            Name = p.ProcessName,
                            Path = p.MainModule.FileName,
                            WindowTitle = p.MainWindowTitle,
                            Arguments = "", // Изначально пусто
                            WindowState = "Normal" // Изначально обычное окно
                        };

                        // === МАГИЯ АВТОМАТИЗАЦИИ ===
                        string lowerName = app.Name.ToLower();

                        // Если это браузер - восстанавлииваем вкладки и открываем на весь экран
                        if (lowerName == "chrome" || lowerName == "msedge" || lowerName == "brave" || lowerName == "opera")
                        {
                            app.Arguments = "--restore-last-session";
                            app.WindowState = "Maximized";
                        }
                        // Если это Visual Studio - просто открываем на весь экран
                        else if (lowerName == "devenv")
                        {
                            app.WindowState = "Maximized";
                        }
                        // ============================

                        list.Add(app);
                    }
                    catch { }
                }
            }
            return list;
        }

        public void OnMakeSnapshotClick(object sender, RoutedEventArgs e)
        {
            // 1. Собираем запущенные программы
            var activeApps = GetSnapshotOfRunningApps();

            // 2. Очищаем список на экране
            AppsToOpenList.Items.Clear();

            // 3. Добавляем в список СТРОКИ (пути), а не объекты
            foreach (var app in activeApps)
            {
                if (app != null && !string.IsNullOrEmpty(app.Path))
                {
                    AppsToOpenList.Items.Add(app.Path); // Вот тут мы исправили баг!
                }
            }
        }

        public void OnMacroClick(object sender, RoutedEventArgs e)
        {
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;

            if (clickedButton.DataContext is string appPath)
            {
                this.Hide();
                MacroRecordWindow recordWindow = new MacroRecordWindow(appPath, this);
                recordWindow.Show();
            }
        }

        public void OnRemoveOpenAppClick(object sender, RoutedEventArgs e)
        {
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;

            // ИСПРАВЛЕНО: Достаем строку (имя процесса), а не профиль!
            if (clickedButton.DataContext is string processName)
            {
                AppsToOpenList.Items.Remove(processName);
            }
        }

        public void OnRemoveCloseAppClick(object sender, RoutedEventArgs e)
        {
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;

            // ИСПРАВЛЕНО: Достаем строку (имя процесса), а не профиль!
            if (clickedButton.DataContext is string processName)
            {
                AppsToCloseList.Items.Remove(processName);
            }
        }

        private void OnOpenEmojiPickerClick(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Шаг 2 завершен) ---
            if (_currentTutorialStep == 2)
            {
                EmojiButton.Background = new SolidColorBrush(Color.FromRgb(224, 224, 224)); // Возвращаем смайлику стандартный серый

                _currentTutorialStep = 3;
                TutorialText.Text = "Шаг 3: Введите имя профиля и нажмите кнопку 💾 Сохранить!";

                // Слегка подсвечиваем поле ввода и ярко выделяем кнопку Сохранить
                ProfileNameInput.Background = new SolidColorBrush(Color.FromArgb(50, 255, 215, 0));
                SaveProfileButton.Background = new SolidColorBrush(Color.FromRgb(255, 215, 0));
            }

            // 1. Сначала возвращаем фокус на поле ввода имени...
            ProfileNameInput.Focus();

            // 2. Симулируем нажатие Win + . (период)
            keybd_event(0x5B, 0, 0, 0); // Нажали Win
            keybd_event(0xBE, 0, 0, 0); // Нажали точку (.)
            keybd_event(0xBE, 0, 2, 0); // Отпустили точку
            keybd_event(0x5B, 0, 2, 0); // Отпустили Win
        }

        public void OnBackToProfilesClick(object sender, RoutedEventArgs e)
        {
            // Прячем экран настройки, возвращаемся на Главную
            AddProfileScreen.Visibility = Visibility.Collapsed;
            MainScreen.Visibility = Visibility.Visible;
        }

        public void OnAddProfileClick(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Шаг 1 завершен) ---
            if (_currentTutorialStep == 1)
            {
                // Возвращаем исходный цвет кнопке Плюсик
                AddProfileButton.Background = new SolidColorBrush(Color.FromRgb(51, 65, 85));

                _currentTutorialStep = 2;
                TutorialText.Text = "Шаг 2: Выберите смайлик для профиля, нажав на кнопку 😀!";
                EmojiButton.Background = new SolidColorBrush(Color.FromRgb(255, 215, 0)); // Подсвечиваем смайлик золотым
            }

            TempMacros.Clear();
            ProfileNameInput.Text = "";
            AppsToOpenList.Items.Clear();
            AppsToCloseList.Items.Clear();

            MainScreen.Visibility = Visibility.Collapsed;
            AddProfileScreen.Visibility = Visibility.Visible;
        }

        private void OnSaveProfileClick(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Шаг 3 завершен) ---
            if (_currentTutorialStep == 3)
            {
                ProfileNameInput.Background = Brushes.Transparent; // Убираем подсветку с инпута
                SaveProfileButton.Background = Brushes.LightGreen; // Возвращаем кнопке исходный зеленый цвет

                _currentTutorialStep = 4;
                TutorialText.Text = "Шаг 4: Профиль создан! Теперь протестируем его — нажмите ▶ Запустить на созданном профиле.";
            }

            List<string> closeAppsList = new List<string>();
            foreach (var item in AppsToCloseList.Items) if (item != null) closeAppsList.Add(item.ToString());

            List<string> openAppsList = new List<string>();
            foreach (var item in AppsToOpenList.Items) if (item != null) openAppsList.Add(item.ToString());

            AppProfile newProfile = new AppProfile
            {
                ProfileName = string.IsNullOrWhiteSpace(ProfileNameInput.Text) ? "Без имени" : ProfileNameInput.Text,
                AppsToOpen = openAppsList.ToArray(),
                AppsToClose = closeAppsList.ToArray(),
                Macros = new Dictionary<string, string>(TempMacros)
            };

            var existingProfile = _profilesList.FirstOrDefault(p => p.ProfileName == newProfile.ProfileName);
            if (existingProfile != null)
            {
                existingProfile.AppsToOpen = newProfile.AppsToOpen;
                existingProfile.AppsToClose = newProfile.AppsToClose;
                existingProfile.Macros = newProfile.Macros;
            }
            else { _profilesList.Add(newProfile); }

            string jsonText = JsonSerializer.Serialize(_profilesList);
            File.WriteAllText(GetProfileFilePath(), jsonText);
            RefreshProfiles();

            AddProfileScreen.Visibility = Visibility.Collapsed;
            MainScreen.Visibility = Visibility.Visible;
        }

        private void OnRunProfileClick(object sender, RoutedEventArgs e)
        {
            // Тут мы будем считывать данные с экрана и запускать наш ExecuteProfile()
            ExecuteProfile(new AppProfile
            {
                ProfileName = ProfileNameInput.Text,
                AppsToOpen = AppsToOpenList.Items.Cast<string>().ToArray(),
                AppsToClose = AppsToCloseList.Items.Cast<string>().ToArray()
            });
        }

        public void OnAppSearchResultClick(object sender, RoutedEventArgs e)
        {
            // 1. Превращаем отправителя (sender) в кнопку
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;
            // 2. Достаем путь к файлу из кнопки (DataContext)
            if (clickedButton.DataContext is string filePath)
            {
                // 3. Добавляем путь к файлу в список для запуска
                AppsToOpenList.Items.Add(filePath);
            }
        }

        public void OnBrowseAppClick(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Filter = "Все файлы|*.*|Программы|*.exe;*.lnk";

            if (dlg.ShowDialog() == true)
            {
                // Берем полный путь файла (dlg.FileName) и добавляем в список для запуска
                AppsToOpenList.Items.Add(dlg.FileName);
            }
        }

        public void OnRunProfileFromList(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Шаг 4 завершен) ---
            if (_currentTutorialStep == 4)
            {
                _currentTutorialStep = 5;
                TutorialText.Text = "Шаг 5: Отлично! Профиль сработал. Последний шаг — откройте ⚙ Настройки для завершения.";
                SettingsButton.Background = new SolidColorBrush(Color.FromRgb(255, 215, 0)); // Подсвечиваем шестерёнку
            }

            // 1. Говорим системе: "Эй, я точно знаю, что sender - это кнопка (Button)!"
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;

            // 2. Достаем из "рюкзака" кнопки (DataContext) нашу анкету и говорим, что это AppProfile
            if (clickedButton.DataContext is AppProfile selectedProfile)
            {
                // 3. ТВОЙ КОД ЗДЕСЬ:
                // У тебя в руках оказалась нужная анкета - selectedProfile.
                // Вызови метод, который запускает профили, и передай её туда!
                ExecuteProfile(selectedProfile);
            }
        }

        public void OnEditProfileFromList(object sender, RoutedEventArgs e)
        {
            AppProfile selectedProfile = null;

            if (sender is System.Windows.Controls.Button btn)
            {
                selectedProfile = btn.DataContext as AppProfile;
            }
            else if (sender is System.Windows.Controls.MenuItem mi)
            {
                selectedProfile = mi.CommandParameter as AppProfile ?? mi.DataContext as AppProfile;
                if (selectedProfile == null && mi.Parent is System.Windows.Controls.ContextMenu cm &&
                    cm.PlacementTarget is System.Windows.FrameworkElement fe)
                {
                    selectedProfile = fe.DataContext as AppProfile;
                }
            }

            if (selectedProfile == null) return;

            // Сохраняем макросы во временный словарь, чтобы не потерять их при сохранении
            TempMacros = selectedProfile.Macros != null
                ? new Dictionary<string, string>(selectedProfile.Macros)
                : new Dictionary<string, string>();

            ProfileNameInput.Text = selectedProfile.ProfileName;
            AppsToOpenList.Items.Clear();
            foreach (string app in selectedProfile.AppsToOpen ?? Array.Empty<string>())
                AppsToOpenList.Items.Add(app);

            AppsToCloseList.Items.Clear();
            foreach (string app in selectedProfile.AppsToClose ?? Array.Empty<string>())
                AppsToCloseList.Items.Add(app);

            MainScreen.Visibility = Visibility.Collapsed;
            AddProfileScreen.Visibility = Visibility.Visible;
        }

        public void OnDeleteProfileFromList(object sender, RoutedEventArgs e)
        {
            AppProfile selectedProfile = null;

            if (sender is System.Windows.Controls.Button btn)
            {
                selectedProfile = btn.DataContext as AppProfile;
            }
            else if (sender is System.Windows.Controls.MenuItem mi)
            {
                // сначала попробуем CommandParameter, затем DataContext
                selectedProfile = mi.CommandParameter as AppProfile ?? mi.DataContext as AppProfile;
                // если ContextMenu отделено — поставка может быть у PlacementTarget
                if (selectedProfile == null && mi.Parent is System.Windows.Controls.ContextMenu cm &&
                    cm.PlacementTarget is System.Windows.FrameworkElement fe)
                {
                    selectedProfile = fe.DataContext as AppProfile;
                }
            }

            if (selectedProfile == null) return;

            // Удаляем выбранный профиль из списка
            _profilesList.Remove(selectedProfile);

            // Сохраняем обновленный список в файл
            string jsonText = JsonSerializer.Serialize(_profilesList);
            File.WriteAllText(GetProfileFilePath(), jsonText);

            RefreshProfiles(); // Обновляем меню трея и список профилей
        }

        private void OpenMenuClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.ContextMenu != null)
            {
                btn.ContextMenu.PlacementTarget = btn;
                btn.ContextMenu.IsOpen = true;
            }
        }

        // --- КНОПКИ ПЕРЕМЕЩЕНИЯ В ОЧЕРЕДИ ---

        private void OnMoveUpClick(object sender, RoutedEventArgs e)
        {
            // Узнаем, какая строчка сейчас выделена синим (индекс)
            int selectedIndex = AppsToOpenList.SelectedIndex;

            // Если ничего не выделено или мы уже на самом верху (индекс 0) — ничего не делаем
            if (selectedIndex <= 0) return;

            // Запоминаем текст программы
            string itemText = AppsToOpenList.Items[selectedIndex].ToString();

            // Удаляем её с текущего места
            AppsToOpenList.Items.RemoveAt(selectedIndex);

            // Вставляем на одну позицию ВЫШЕ
            AppsToOpenList.Items.Insert(selectedIndex - 1, itemText);

            // Снова выделяем её, чтобы пользователь мог кликать "Вверх" несколько раз подряд
            AppsToOpenList.SelectedIndex = selectedIndex - 1;
        }

        private void OnMoveDownClick(object sender, RoutedEventArgs e)
        {
            // Узнаем, какая строчка сейчас выделена
            int selectedIndex = AppsToOpenList.SelectedIndex;

            // Если ничего не выделено или мы уже в самом низу — ничего не делаем
            if (selectedIndex < 0 || selectedIndex >= AppsToOpenList.Items.Count - 1) return;

            // Запоминаем текст программы
            string itemText = AppsToOpenList.Items[selectedIndex].ToString();

            // Удаляем её с текущего места
            AppsToOpenList.Items.RemoveAt(selectedIndex);

            // Вставляем на одну позицию НИЖЕ
            AppsToOpenList.Items.Insert(selectedIndex + 1, itemText);

            // Снова выделяем её
            AppsToOpenList.SelectedIndex = selectedIndex + 1;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true; // Говорим Windows: "Стоп, не закрывай программу!"
            this.Hide();     // Просто прячем окно с экрана
            base.OnClosing(e);
        }

        private const int MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const int MOUSEEVENTF_LEFTUP = 0x0004;
    }

    public class AppProfile
    {
        public string ProfileName { get; set; }
        public string[] AppsToOpen { get; set; } = new string[0];
        public string[] AppsToClose { get; set; } = new string[0];
        // НОВАЯ СТРОКА: Словарь, где Ключ = путь к программе, а Значение = её макрос (координаты и время)
        public Dictionary<string, string> Macros { get; set; } = new Dictionary<string, string>();
    }

    public class MacroRecordWindow : Window
    {
        private string _appPath;
        private MainWindow _mainWindow;

        private System.Windows.Controls.TextBlock _counterText;
        private System.Windows.Controls.StackPanel _timelinePanel;
        private System.Windows.Controls.Button _toggleRecordButton;

        private bool _isRecording = true;
        private List<RecordedClick> _clicksList = new List<RecordedClick>();
        private IntPtr _lockedHwnd = IntPtr.Zero; // Намертво цепляемся к конкретному ОКНУ

        // Секундомер для записи времени между кликами
        private Stopwatch _timeBetweenClicks = new Stopwatch();

        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        private LowLevelMouseProc _mouseProc;
        private IntPtr _hookID = IntPtr.Zero;
        private uint targetProcessId;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point Point);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point lpPoint);
        [StructLayout(LayoutKind.Sequential)] public struct Point { public int X; public int Y; }

        // Добавьте этот импорт в начало файла, рядом с другими using и DllImport
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        private static IntPtr _keyboardHookID = IntPtr.Zero;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        public class RecordedClick
        {
            public int Number { get; set; }
            public int X { get; set; }
            public int Y { get; set; }
            public int DelayMs { get; set; } // Время, которое прошло перед этим кликом
        }

        public MacroRecordWindow(string appPath, MainWindow mainWindow)
        {
            _appPath = appPath;
            _mainWindow = mainWindow;

            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = System.Windows.Media.Brushes.Transparent;
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.Width = 400;
            this.Height = 185;

            this.Left = SystemParameters.WorkArea.Width - this.Width - 20;
            this.Top = (SystemParameters.WorkArea.Height - this.Height) / 2;

            System.Windows.Controls.Border mainCard = new System.Windows.Controls.Border { Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E1E1E")), CornerRadius = new CornerRadius(14), Padding = new Thickness(15), BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF007ACC")), BorderThickness = new Thickness(2) };
            System.Windows.Controls.StackPanel mainPanel = new System.Windows.Controls.StackPanel();

            System.Windows.Controls.TextBlock headerText = new System.Windows.Controls.TextBlock { Text = "🔴 РЕКОРДЕР МАКРОСОВ С ЗАДЕРЖКАМИ", Foreground = System.Windows.Media.Brushes.DarkGray, FontWeight = FontWeights.Bold, FontSize = 10, Margin = new Thickness(0, 0, 0, 2) };
            System.Windows.Controls.TextBlock appText = new System.Windows.Controls.TextBlock { Text = $"Файл: {System.IO.Path.GetFileName(_appPath)}", Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.Bold, FontSize = 12, Margin = new Thickness(0, 0, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis };
            _counterText = new System.Windows.Controls.TextBlock { Text = "Сделайте первый клик в нужной программе для привязки...", Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF007ACC")), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };

            System.Windows.Controls.ScrollViewer scrollTimeline = new System.Windows.Controls.ScrollViewer { HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled, Height = 48, Margin = new Thickness(0, 0, 0, 12) };
            _timelinePanel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            scrollTimeline.Content = _timelinePanel;

            System.Windows.Controls.Grid buttonsGrid = new System.Windows.Controls.Grid();
            buttonsGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttonsGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _toggleRecordButton = new System.Windows.Controls.Button { Content = "⏸ Пауза", Height = 28, Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#333333")), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 5, 0), Cursor = System.Windows.Input.Cursors.Hand };
            _toggleRecordButton.Click += OnToggleRecordClick;
            System.Windows.Controls.Grid.SetColumn(_toggleRecordButton, 0);

            System.Windows.Controls.Button doneButton = new System.Windows.Controls.Button { Content = "✅ Сохранить", Height = 28, Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#28A745")), Foreground = System.Windows.Media.Brushes.White, FontWeight = FontWeights.Bold, Margin = new Thickness(5, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand };
            doneButton.Click += OnDoneClick;
            System.Windows.Controls.Grid.SetColumn(doneButton, 1);

            buttonsGrid.Children.Add(_toggleRecordButton);
            buttonsGrid.Children.Add(doneButton);

            mainPanel.Children.Add(headerText);
            mainPanel.Children.Add(appText);
            mainPanel.Children.Add(_counterText);
            mainPanel.Children.Add(scrollTimeline);
            mainPanel.Children.Add(buttonsGrid);
            mainCard.Child = mainPanel;
            this.Content = mainCard;

            // ПЫТАЕМСЯ ЗАГРУЗИТЬ СТАРЫЙ МАКРОС ИЗ ПАМЯТИ
            if (_mainWindow.TempMacros.ContainsKey(_appPath))
            {
                LoadExistingMacro(_mainWindow.TempMacros[_appPath]);
            }

            _mouseProc = HookCallback;
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                _hookID = SetHook(_mouseProc);
            }

            _timeBetweenClicks.Start(); // Запускаем часы
            UpdateTimelineUI();

            // ФОРСИРУЕМ ОКНО ПОВЕРХ ВСЕХ ИГР И ПРОЦЕССОВ ПРИ ЗАГРУЗКЕ
            this.Loaded += (s, e) =>
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            };
        }

        private void LoadExistingMacro(string macroData)
        {
            if (string.IsNullOrEmpty(macroData)) return;
            string[] clicks = macroData.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            int num = 1;
            foreach (string click in clicks)
            {
                string[] parts = click.Split(',');
                if (parts.Length == 3)
                {
                    _clicksList.Add(new RecordedClick { Number = num++, X = int.Parse(parts[0]), Y = int.Parse(parts[1]), DelayMs = int.Parse(parts[2]) });
                }
            }
            _lockedHwnd = (IntPtr)1; // Имитируем, что мы залочены, раз макрос уже есть
        }

        private IntPtr SetHook(LowLevelMouseProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                return SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // 0x0201 = Левая кнопка мыши
            if (nCode >= 0 && wParam == (IntPtr)0x0201 && _isRecording)
            {
                MSLLHOOKSTRUCT hookStruct = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));

                int delay = (int)_timeBetweenClicks.ElapsedMilliseconds;
                _clicksList.Add(new RecordedClick
                {
                    Number = _clicksList.Count + 1,
                    X = hookStruct.pt.X,
                    Y = hookStruct.pt.Y,
                    DelayMs = delay
                });
                _timeBetweenClicks.Restart();
                Dispatcher.Invoke(() => UpdateTimelineUI());
            }

            return CallNextHookEx(_hookID, nCode, wParam, lParam);
        }

        private void UpdateTimelineUI()
        {
            if (_lockedHwnd == IntPtr.Zero) _counterText.Text = "Сделайте клик в нужном окне для привязки...";
            else _counterText.Text = $"Записано: {_clicksList.Count} кликов (С таймингами)";

            _timelinePanel.Children.Clear();
            foreach (var click in _clicksList)
            {
                System.Windows.Controls.Button clickItem = new System.Windows.Controls.Button { Width = 65, Height = 34, Margin = new Thickness(0, 0, 6, 0), Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2D2D30")), BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FF007ACC")), Foreground = System.Windows.Media.Brushes.White, Cursor = System.Windows.Input.Cursors.Hand };
                System.Windows.Controls.StackPanel btnContent = new System.Windows.Controls.StackPanel();
                btnContent.Children.Add(new System.Windows.Controls.TextBlock { Text = $"🖱 #{click.Number}", FontSize = 10, FontWeight = FontWeights.Bold, HorizontalAlignment = System.Windows.HorizontalAlignment.Center });
                btnContent.Children.Add(new System.Windows.Controls.TextBlock { Text = $"🕒 {click.DelayMs}ms", FontSize = 8, Foreground = System.Windows.Media.Brushes.Orange, HorizontalAlignment = System.Windows.HorizontalAlignment.Center });
                clickItem.Content = btnContent;
                clickItem.DataContext = click.Number;
                clickItem.Click += OnTimelineItemClick;
                _timelinePanel.Children.Add(clickItem);
            }
        }

        private void OnTimelineItemClick(object sender, RoutedEventArgs e)
        {
            System.Windows.Controls.Button btn = (System.Windows.Controls.Button)sender;
            int target = (int)btn.DataContext;
            if (target - 1 < _clicksList.Count)
            {
                _clicksList.RemoveRange(target - 1, _clicksList.Count - (target - 1));
                UpdateTimelineUI();
                _timeBetweenClicks.Restart(); // Обнуляем таймер после среза
            }
        }

        private void OnToggleRecordClick(object sender, RoutedEventArgs e)
        {
            _isRecording = !_isRecording;
            _toggleRecordButton.Content = _isRecording ? "⏸ Пауза" : "▶ Продолжить";
            _toggleRecordButton.Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_isRecording ? "#333333" : "#D8A300"));
            if (_isRecording) _timeBetweenClicks.Restart();
        }

        private void OnDoneClick(object sender, RoutedEventArgs e)
        {
            _isRecording = false; // Отключаем защиту OnClosing

            List<string> clickCommands = new List<string>();
            foreach (var c in _clicksList) clickCommands.Add($"{c.X},{c.Y},{c.DelayMs}"); // Формат: X,Y,Время

            // СОХРАНЯЕМ МАКРОС ВО ВРЕМЕННУЮ ПАМЯТЬ ГЛАВНОГО ОКНА!
            _mainWindow.TempMacros[_appPath] = string.Join(";", clickCommands);

            this.Close();
        }

        // РУТИНА: ЗАЩИТА ОТ СЛУЧАЙНОГО ЗАКРЫТИЯ (КРЕСТИКОМ ИЛИ ВНЕЗАПНО)
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_isRecording && _clicksList.Count > 0)
            {
                var res = System.Windows.Forms.MessageBox.Show("Запись не была сохранена (Вы не нажали 'Сохранить'). Уверены, что хотите закрыть окно и потерять данные?", "Внимание", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Warning);
                if (res == System.Windows.Forms.DialogResult.No)
                {
                    e.Cancel = true;
                    return;
                }
            }

            if (_hookID != IntPtr.Zero) UnhookWindowsHookEx(_hookID);
            _mainWindow.Show();
            base.OnClosing(e);
        }
    }

    public class AppInfo
    {
        public string Name { get; set; }
        public string Path { get; set; }
        public string WindowTitle { get; set; }
    }
}