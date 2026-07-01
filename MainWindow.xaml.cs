using System;
using System.Collections.Generic; // Чтобы компьютер понял, что такое List
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MessageBox = System.Windows.Forms.MessageBox;

namespace Devktop
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private List<AppProfile> _profilesList = new List<AppProfile>();

        private System.Windows.Forms.NotifyIcon _notifyIcon;

        // Укажи здесь СВОЙ ник на GitHub и имя СВОЕГО репозитория
        private const string GitHubUser = "AlfaXGood";
        private const string GitHubRepo = "Devktop";

        // Внутрь класса MainWindow:
        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, uint dwExtraInfo);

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
            await Task.Delay(1200); // Даем 1.2 секунды пользователю посмотреть на красивую ракету

            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.DefaultRequestHeaders.Add("User-Agent", "Devktop-Updater");

                    string url = $"https://api.github.com/repos/{GitHubUser}/{GitHubRepo}/releases/latest";
                    var response = await client.GetAsync(url);

                    if (!response.IsSuccessStatusCode)
                    {
                        // Если репозиторий пустой или нет интернета — просто выходим к программе
                        ExitUpdateOverlay();
                        return;
                    }

                    string json = await response.Content.ReadAsStringAsync();

                    // Безопасная проверка: а есть ли вообще релизы?
                    if (!json.Contains("\"tag_name\":\""))
                    {
                        UpdateStatusTxt.Text = "Релизов на сервере пока нет";
                        await Task.Delay(800);
                        ExitUpdateOverlay();
                        return;
                    }

                    // Парсим версию
                    var tagIndex = json.IndexOf("\"tag_name\":\"") + 12;
                    var tagEndIndex = json.IndexOf("\"", tagIndex);
                    string latestTag = json.Substring(tagIndex, tagEndIndex - tagIndex).Replace("v", "");
                    Version latestVersion = Version.Parse(latestTag);

                    // ПРОВЕРКА: Если на Гитхабе версия НОВЕЕ
                    if (latestVersion > currentVersion)
                    {
                        // Включаем полосу прогресса!
                        UpdateProgress.Visibility = System.Windows.Visibility.Visible;
                        UpdateStatusTxt.Text = $"Найдена версия v{latestVersion}! Скачиваем...";

                        // Ищем ссылку на файл
                        var assetIndex = json.IndexOf("\"browser_download_url\":\"");
                        var assetEndIndex = json.IndexOf("\"", assetIndex + 24);
                        string downloadUrl = json.Substring(assetIndex + 24, assetEndIndex - (assetIndex + 24));

                        // ПОЧАСОВОЕ СКАЧИВАНИЕ ДЛЯ ИНДИКАТОРА ПРОГРЕССА
                        using (var downloadResponse = await client.GetAsync(downloadUrl, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
                        {
                            var totalBytes = downloadResponse.Content.Headers.ContentLength ?? -1;

                            using (var downloadStream = await downloadResponse.Content.ReadAsStreamAsync())
                            using (var fileStream = new System.IO.FileStream(
                                System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName + ".new",
                                System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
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
                                        // Считаем процент скачивания
                                        int percentage = (int)((totalReadBytes * 100) / totalBytes);

                                        // Обновляем шкалу и текст прямо на лету!
                                        UpdateProgress.Value = percentage;
                                        UpdateStatusTxt.Text = $"Загрузка обновления: {percentage}%";
                                    }
                                }
                            }
                        }

                        // Финал: файл скачан!
                        UpdateStatusTxt.Text = "Готово! Перезапускаем систему...";
                        await Task.Delay(1000); // Даем прочитать надпись

                        string currentExePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                        string newExePath = currentExePath + ".new";

                        // Командный скрипт: ждет секунду, трет старый exe, переименовывает новый и запускает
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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            }

            // Если обновлений нет, просто идем в программу
            ExitUpdateOverlay();
        }

        public void OnSettingsClick(object sender, RoutedEventArgs e)
        {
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
            RefreshProfiles(); // Твой метод загрузки профилей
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
        private void ExecuteProfile(AppProfile activeProfile)
        {
            // 1. ЗАПУСК ЦИКЛА
            // Раньше ты писал: foreach (string appName in closeApps)
            // Как нужно написать сейчас, чтобы цикл брал список из переданной анкеты activeProfile?
            // НАПИШИ СВОЙ ЦИКЛ ЗДЕСЬ:
            // 2. Запускаем цикл: достаем имена по одному
            foreach (string appName in activeProfile.AppsToClose)
            {
                // (Внутри цикла логика с try-catch и proc.Kill() остается абсолютно такой же, 
                // ты просто скопируешь её из старого метода)


                // 3. Просим саму Windows: "Найди мне все процессы с таким именем!"
                Process[] processes = Process.GetProcessesByName(appName);

                // 4. Запускаем ВТОРОЙ цикл
                foreach (Process proc in processes)
                {
                    try
                    {
                        proc.CloseMainWindow(); // Пытаемся закрыть процесс "мягко" (как если бы мы нажали на крестик)

                        if (!proc.WaitForExit(5000)) // Ждем 5 секунд, чтобы процесс закрылся
                        {
                            proc.Kill(); // Если процесс не закрылся, убиваем его "жестко"
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Не удалось закрыть {appName}: {ex.Message}");
                    }
                }
            }

            // 2. ЗАПУСК ГЛАВНОЙ ПРОГРАММЫ
            // Раньше ты писал: string gamePath = @"C:\...";
            // Теперь путь хранится внутри activeProfile.
            // Как нужно написать проверку if (File.Exists(...)) и Process.Start(...), используя анкету?
            // НАПИШИ ЗАПУСК ЗДЕСЬ:


            // 5. После того как всё закрыли, запускаем игру
            // 5. После того как всё закрыли, запускаем игру
            string gamePath = activeProfile.AppsToOpen.Length > 0 ? activeProfile.AppsToOpen[0] : string.Empty;

            if (File.Exists(gamePath))
            {
                // Указываем системе, что нужно использовать встроенную оболочку Windows (UseShellExecute)
                System.Diagnostics.ProcessStartInfo startInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = gamePath,
                    UseShellExecute = true
                };
                System.Diagnostics.Process.Start(startInfo);
            }
            else
            {
                MessageBox.Show("Бро, путь к игре неверный! Проверь настройки.");
            }

            try
            {
                // Программа сама подставит правильный поток байтов
                new System.Media.SoundPlayer(Properties.Resources.success).Play();
            }
            catch
            {
                System.Media.SystemSounds.Asterisk.Play(); // Если что-то пошло не так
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
        public async void ScanRunningProcesses(object sender, RoutedEventArgs e)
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

        public async void ScanRunningProcessesToAdd(object sender, RoutedEventArgs e)
        {
            // 1. Пытаемся превратить отправителя (sender) в кнопку, которая запустила сканирование
            System.Windows.Controls.Button scanButton = sender as System.Windows.Controls.Button;

            if (scanButton != null)
            {
                scanButton.Content = "⏳ Ищу..."; // Меняем текст на кнопке
                scanButton.IsEnabled = false;      // Выключаем ее, чтобы пользователь не спамил кликами
            }

            // 2. Очищаем старый список
            AppsToOpenList.Items.Clear();

            // 3. Получаем массив процессов
            Process[] allProcesses = Process.GetProcesses();

            foreach (Process proc in allProcesses)
            {
                if (!string.IsNullOrEmpty(proc.MainWindowTitle) && !proc.ProcessName.Equals("Devktop", StringComparison.OrdinalIgnoreCase))
                {
                    // Добавляем процесс в список
                    AppsToOpenList.Items.Add(proc.ProcessName);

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
            AppsToOpenList.Items.Refresh();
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

        private void OnSaveProfileClick(object sender, RoutedEventArgs e)
        {
            List<string> allItems = new List<string>();

            foreach (var item in AppsToCloseList.Items)
            {
                allItems.Add(item.ToString());
            }

            // 1. Создаем новый профиль из того, что ввел пользователь в поля ввода
            AppProfile newProfile = new AppProfile
            {
                ProfileName = ProfileNameInput.Text,
                AppsToOpen = AppsToOpenList.Items.Cast<string>().ToArray(),
                // Сюда пока временно закинем одну программу из поля ввода
                AppsToClose = allItems.ToArray()
            };

            // 2. Кладем этот профиль в наш общий "мешок"
            _profilesList.Add(newProfile);

            // 3. ТВОЯ ЗАДАЧА (Сериализация):
            // Используя пример выше, преврати НАШ СПИСОК `_profilesList` в JSON-строку 
            // и запиши её в файл под именем "profiles.json".
            // НАПИШИ ЭТИ ДВЕ СТРОЧКИ ТУТ:
            // 3. Превращаем весь наш список _profilesList в текст формата JSON
            string jsonText = JsonSerializer.Serialize(_profilesList);

            // Сохраняем этот текст в файл profiles.json рядом с нашей программой

            // БЫЛО:
            // File.WriteAllText("profiles.json", jsonText);

            // СТАЛО:
            File.WriteAllText(GetProfileFilePath(), jsonText);

            RefreshProfiles(); // И не забудь обновить меню трея, чтобы там тоже появился новый профиль!

            // Прячем экран настройки, возвращаемся на Главную
            AddProfileScreen.Visibility = Visibility.Collapsed;
            MainScreen.Visibility = Visibility.Visible;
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
            MainScreen.Visibility = Visibility.Collapsed; // Скрываем основной экран
            AddProfileScreen.Visibility = Visibility.Visible; // Показываем экран добавления профиля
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

        // 1. Создадим временный список программ для теста (в будущем заменим на поиск ярлыков)
        private List<string> _installedApps = new List<string> { "Telegram", "Discord", "Steam", "Visual Studio", "Google Chrome" };

        // 2. Этот метод вызывается КАЖДЫЙ РАЗ, когда ты меняешь текст в поиске
        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            string query = AppSearchBox.Text.ToLower().Trim();

            // Если поле пустое — прячем выпадающий список и выходим
            if (string.IsNullOrEmpty(query))
            {
                SearchResultsList.Visibility = Visibility.Collapsed;
                return;
            }

            // Фильтруем наш список: оставляем только то, что содержит введенные буквы
            var filtered = _installedApps
                .Where(app => app.ToLower().Contains(query))
                .ToList();

            // Если что-то нашли — показываем список результатов, если нет — прячем
            if (filtered.Any())
            {
                SearchResultsList.ItemsSource = filtered;
                SearchResultsList.Visibility = Visibility.Visible;
            }
            else
            {
                SearchResultsList.Visibility = Visibility.Collapsed;
            }
        }

        // 3. Этот метод вызывается, когда ты кликнул на результат поиска
        private void OnAppSearchResultClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBlock clickedTextBlock)
            {
                string chosenApp = clickedTextBlock.Text;

                // Добавляем программу в твой основной список (AppsToOpenList)
                // Примечание: если у тебя там привязка данных (Binding), то добавлять нужно в твою ObservableCollection
                AppsToOpenList.Items.Add(chosenApp);

                // Очищаем поиск и прячем результаты
                AppSearchBox.Text = string.Empty;
                SearchResultsList.Visibility = Visibility.Collapsed;
            }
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
            dlg.Filter = "Программы|*.exe;*.lnk|Все файлы|*.*";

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

        private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {

        }
    }

    // НАШ НОВЫЙ ЧЕРТЕЖ ПРОФИЛЯ
    public class AppProfile
    {
        // 1. Имя профиля (например: "Режим Rust" или "Работа")
        public string ProfileName { get; set; }

        // 2. Сюда нужно добавить переменную, которая будет хранить ПУТЬ к главной программе (например: "C:\Steam\steam.exe").
        // Какой тип данных для этого нужен? Напиши эту строчку сам.
        public string[] AppsToOpen { get; set; } = new string[0];
        // 3. Сюда нужно добавить массив (список) программ, которые нужно ЗАКРЫТЬ. 
        // Вспомни, какой тип данных был у твоего "гардероба" (closeApps) в методе PlayMode. Напиши эту строчку сам.
        public string[] AppsToClose { get; set; } = new string[0];
    }
}