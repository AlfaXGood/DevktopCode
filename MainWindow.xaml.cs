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
using MessageBox = System.Windows.Forms.MessageBox; // Чтобы не путать окна сообщений

namespace Devktop
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private List<AppProfile> _profilesList = new List<AppProfile>();

        public Dictionary<string, string> TempMacros = new Dictionary<string, string>();

        private System.Windows.Forms.NotifyIcon _notifyIcon;

        // Укажи здесь СВОЙ ник на GitHub и имя СВОЕГО репозитория
        private const string GitHubUser = "AlfaXGood";
        private const string GitHubRepo = "Devktop";

        // Внутрь класса MainWindow:
        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, uint dwExtraInfo);

        // Добавленный метод
        [DllImport("user32.dll", SetLastError = true)]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        private int _currentTutorialStep = 0; // Счетчик шагов обучения

        public MainWindow()
        {
            InitializeComponent();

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

            // Запускаем красивую проверку обновлений
            CheckForUpdatesAsync(currentVersion);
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
                        if(result == System.Windows.Forms.DialogResult.No)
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
            if (_currentTutorialStep == 3)
            {
                _currentTutorialStep = 0;
                TutorialOverlay.Visibility = Visibility.Collapsed; // Прячем темный экран

                try
                {
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(appData, "Devktop", "onboarding_done.txt"), "done");
                }
                catch { }

                MessageBox.Show("Обучение пройдено! Ты великолепен. Теперь программа полностью в твоем распоряжении.", "Успех", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Information);
            }

            AutoStartCheckBox.IsChecked = Properties.Settings.Default.AutoStartEnabled;
            SettingsScreen.Visibility = System.Windows.Visibility.Visible;
            AddProfileScreen.Visibility = System.Windows.Visibility.Collapsed;
            MainScreen.Visibility = System.Windows.Visibility.Collapsed;

            CheckAllVersions(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version);
        }

        public async void CheckAllVersions(Version currentVersion)
        {
            // Обязательно очищаем список перед загрузкой, чтобы версии не дублировались
            SelectVersion.Items.Clear();

            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.DefaultRequestHeaders.Add("User-Agent", "Devktop-Updater");

                    // Убрали слово /latest в конце, теперь получаем ВЕСЬ список
                    string url = $"https://api.github.com/repos/{GitHubUser}/{GitHubRepo}/releases";
                    var response = await client.GetAsync(url);

                    if (!response.IsSuccessStatusCode)
                    {
                        ExitUpdateOverlay();
                        return;
                    }

                    string json = await response.Content.ReadAsStringAsync();

                    // Безопасно читаем весь JSON массив с помощью встроенного инструмента
                    using (var doc = System.Text.Json.JsonDocument.Parse(json))
                    {
                        bool isFirst = true; // Флаг для самой верхней (последней) версии

                        foreach (var release in doc.RootElement.EnumerateArray())
                        {
                            // Ищем название тега в каждом релизе
                            if (release.TryGetProperty("tag_name", out var tagProperty))
                            {
                                string tag = tagProperty.GetString().Replace("v", "");

                                // Если это первый элемент в списке — он самый новый
                                string displayText = isFirst ? $"v{tag} (Рекомендуется)" : $"v{tag}";

                                SelectVersion.Items.Add(displayText);
                                isFirst = false;
                            }
                        }
                    }

                    // Если нашли хоть одну версию, автоматически выбираем самую первую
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
                    TutorialText.Text = "Шаг 1: Нажми на зеленую кнопку ➕, чтобы создать профиль!";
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

        // Этот метод срабатывает, когда юзер жмет кнопку "Далее" на черном экране обучения
        private void NextTutorialStep_Click(object sender, RoutedEventArgs e)
        {
            _currentTutorialStep++; // Увеличиваем шаг на 1

            switch (_currentTutorialStep)
            {
                case 1:
                    TutorialText.Text = "Шаг 1: Нажми на кнопку ➕ в правом верхнем углу, чтобы создать новый профиль.";
                    break;
                case 2:
                    TutorialText.Text = "Шаг 2: Введи прикольное имя и выбери смайлик для профиля.";
                    break;
                case 3:
                    TutorialText.Text = "Шаг 3: Добавь программы для запуска и закрытия, а затем нажми 💾 Сохранить.";
                    break;
                default:
                    // Если шаги закончились (сработал default) — прячем обучение
                    TutorialOverlay.Visibility = Visibility.Collapsed;

                    // И ТОЛЬКО ТЕПЕРЬ создаем файл-маркер, что обучение пройдено!
                    string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string markerFile = System.IO.Path.Combine(appData, "Devktop", "onboarding_done.txt");
                    System.IO.File.WriteAllText(markerFile, "done");

                    MessageBox.Show("Обучение завершено! Можешь повторить его в Настройках.", "Успех");
                    break;
            }
        }

        // 1. СКАЧАТЬ (Экспорт) профили
        public void OnExportProfilesClick(object sender, RoutedEventArgs e)
        {
            // Открываем стандартное окно Windows для сохранения файла
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog();
            dlg.FileName = "DevktopBackup"; // Имя по умолчанию
            dlg.DefaultExt = ".json";
            dlg.Filter = "Файлы профилей (.json)|*.json";

            if (dlg.ShowDialog() == true)
            {
                // Копируем наш рабочий файл profiles.json туда, куда указал пользователь
                System.IO.File.Copy(GetProfileFilePath(), dlg.FileName, true);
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

        public void RefreshProfiles()
        {
            // БЫЛО:
            // if (File.Exists("profiles.json"))
            // string savedText = File.ReadAllText("profiles.json");

            // СТАЛО:
            if (File.Exists(GetProfileFilePath()))
            {
                string savedText = File.ReadAllText(GetProfileFilePath());
                _profilesList = JsonSerializer.Deserialize<List<AppProfile>>(savedText);
            }

            // 1. Обновляем список в окне программы
            // Вместо создания списка имен, просто отдаем весь список профилей
            ProfilesList.ItemsSource = _profilesList;

            // 2. СОБИРАЕМ МЕНЮ ТРЕЯ ЗАНОВО!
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
            // Привязываем новое меню к иконке
            if (_notifyIcon != null)
            {
                _notifyIcon.ContextMenuStrip = trayMenu;
            }
        }

        // Рабочий, который принимает любую анкету (activeProfile)
        // Обрати внимание: добавлено слово async, чтобы можно было делать умные паузы Task.Delay
        private async void ExecuteProfile(AppProfile activeProfile)
        {
            // ... закрытие программ оставляем как было (первый твой цикл) ...
            foreach (string appName in activeProfile.AppsToClose)
            {
                Process[] processes = Process.GetProcessesByName(appName);
                foreach (Process proc in processes)
                {
                    try { proc.CloseMainWindow(); if (!proc.WaitForExit(5000)) proc.Kill(); }
                    catch { }
                }
            }

            // ОТКРЫТИЕ И ВЫПОЛНЕНИЕ МАКРОСОВ
            foreach (string itemToOpen in activeProfile.AppsToOpen)
            {
                if (File.Exists(itemToOpen) || itemToOpen.StartsWith("http"))
                {
                    SmartLaunchApp(itemToOpen);

                    // РУТИНА: Ждем 2.5 секунды, чтобы окно успело появиться
                    await Task.Delay(2500);

                    // ОБУЧЕНИЕ: Если для этой программы есть записанный макрос — выполняем его физически!
                    if (activeProfile.Macros != null && activeProfile.Macros.ContainsKey(itemToOpen))
                    {
                        string macroData = activeProfile.Macros[itemToOpen];
                        string[] clicks = macroData.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                        foreach (string click in clicks)
                        {
                            string[] parts = click.Split(',');
                            if (parts.Length == 3 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y) && int.TryParse(parts[2], out int delayMs))
                            {
                                await Task.Delay(delayMs); // Ждем записанное время между кликами
                                SetCursorPos(x, y);        // Перемещаем курсор
                                mouse_event(MOUSEEVENTF_LEFTDOWN |  MOUSEEVENTF_LEFTUP, x, y, 0, 0); // Кликаем!
                            }
                        }
                    }
                }
            }

            try { new System.Media.SoundPlayer(Properties.Resources.success).Play(); } catch { }
        }

        // РУТИННЫЙ ХЕЛПЕР ДЛЯ БЕЗОПАСНОГО ЗАПУСКА ЯРЛЫКОВ И ПРОГРАММ
        private void SmartLaunchApp(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {   
                    FileName = path,
                    UseShellExecute = true, // ОБЯЗАТЕЛЬНО для работы ярлыков .lnk
                    WorkingDirectory = System.IO.Path.GetDirectoryName(path)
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
            // 1. Пытаемся превратить отправителя (sender) в кнопку, которая запустила сканирование
            System.Windows.Controls.Button scanButton = sender as System.Windows.Controls.Button;

            if (scanButton != null)
            {
                scanButton.Content = "⏳ Ищу..."; // Меняем текст на кнопке
                scanButton.IsEnabled = false;      // Выключаем ее, чтобы пользователь не спамил кликами
            }

            // 2. Очищаем старый список
            AppsToCloseList.Items.Clear();

            // 3. Получаем массив процессов
            Process[] allProcesses = Process.GetProcesses();

            foreach (Process proc in allProcesses)
            {
                if (!string.IsNullOrEmpty(proc.MainWindowTitle) && !proc.ProcessName.Equals("Devktop", StringComparison.OrdinalIgnoreCase))
                {
                    // Добавляем процесс в список
                    AppsToCloseList.Items.Add(proc.ProcessName);

                    // МАГИЯ ЗАДЕРЖКИ: Приостанавливаем этот цикл на 500 миллисекунд.
                    // За это время WPF успеет красиво отрисовать анимацию выплывания для этого элемента!
                    await System.Threading.Tasks.Task.Delay(500);
                }
            }

            // 4. Когда всё закончилось — возвращаем кнопку в исходный вид
            if (scanButton != null)
            {
                scanButton.Content = "Сканировать";
                scanButton.IsEnabled = true;
            }

            // Обновляем список на всякий случай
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
            // 1. Определяем, на какую кнопку нажали
            System.Windows.Controls.Button clickedButton = (System.Windows.Controls.Button)sender;

            // 2. Вытаскиваем путь к приложению
            if (clickedButton.DataContext is string appPath)
            {
                // Прячем главное окно, чтобы оно не мешалось на экране
                this.Hide();

                // Создаем и открываем наше новое красивое мини-окно (виджет записи)
                // Передаем внутрь: путь к приложению и ссылку на текущее главное окно (this), чтобы потом вернуться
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
            // 1. Сначала возвращаем фокус на поле ввода имени, чтобы смайлик прыгнул туда
            ProfileNameInput.Focus();

            // 2. Симулируем нажатие Win + . (период)
            keybd_event(0x5B, 0, 0, 0); // Нажали Win
            keybd_event(0xBE, 0, 0, 0); // Нажали точку (.)
            keybd_event(0xBE, 0, 2, 0); // Отпустили точку
            keybd_event(0x5B, 0, 2, 0); // Отпустили Win
        }

        public void OnBackToMainClick(object sender, RoutedEventArgs e)
        {
            // Прячем экран настройки, возвращаемся на Главную
            SettingsScreen.Visibility = Visibility.Collapsed;
            MainScreen.Visibility = Visibility.Visible;
        }

        public void OnBackToProfilesClick(object sender, RoutedEventArgs e)
        {
            // Прячем экран настройки, возвращаемся на Главную
            AddProfileScreen.Visibility = Visibility.Collapsed;
            MainScreen.Visibility = Visibility.Visible;
        }

        public void OnAddProfileClick(object sender, RoutedEventArgs e)
        {
            // --- ЛОГИКА ОБУЧЕНИЯ (Плюсик нажат) ---
            if (_currentTutorialStep == 1)
            {
                _currentTutorialStep = 2;
                TutorialText.Text = "Шаг 2: Введи имя профиля, выбери смайлик и нажми 💾 Сохранить!";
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
            // --- ЛОГИКА ОБУЧЕНИЯ (Профиль сохранен) ---
            if (_currentTutorialStep == 2)
            {
                _currentTutorialStep = 3;
                TutorialText.Text = "Шаг 3: Отлично! Теперь открой ⚙ Настройки (шестерёнку) на главном экране.";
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
            // 1. Говорим системе: "Эй, я точно знаю, что sender - это кнопка (Button)!"
            // Превращаем object в Button:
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

            ProfileNameInput.Text = selectedProfile.ProfileName;
            AppsToOpenList.Items.Clear();
            foreach (string app in selectedProfile.AppsToOpen ?? Array.Empty<string>())
                AppsToOpenList.Items.Add(app);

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
            // Исправлено: получаем контекстное меню из свойства ContextMenu кнопки
            if (sender is System.Windows.Controls.Button btn && btn.ContextMenu != null)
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

        // Добавьте этот импорт в начало файла, рядом с другими using и DllImport
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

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
            if (nCode >= 0 && wParam == (IntPtr)WM_LBUTTONDOWN && _isRecording)
            {
                MSLLHOOKSTRUCT hookStruct = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                IntPtr hwnd = GetForegroundWindow();

                if (hwnd != IntPtr.Zero)
                {
                    // Если клик по самой программе Devktop - пропускаем
                    GetWindowThreadProcessId(hwnd, out uint pid);
                    if (Process.GetProcessById((int)pid).ProcessName.ToLower() != "devktop")
                    {
                        // Лочимся намертво на ОДНО КОНКРЕТНОЕ ОКНО
                        if (_lockedHwnd == IntPtr.Zero || _lockedHwnd == (IntPtr)1)
                        {
                            _lockedHwnd = hwnd;
                            _timeBetweenClicks.Restart(); // Начинаем отсчет с первого клика
                        }

                        if (hwnd == _lockedHwnd)
                        {
                            int delay = (int)_timeBetweenClicks.ElapsedMilliseconds;
                            _clicksList.Add(new RecordedClick { Number = _clicksList.Count + 1, X = hookStruct.pt.X, Y = hookStruct.pt.Y, DelayMs = delay });
                            _timeBetweenClicks.Restart(); // Сброс таймера для следующего клика

                            Dispatcher.Invoke(() => UpdateTimelineUI());
                        }
                    }
                }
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