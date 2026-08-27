using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Devktop
{
    public partial class VoiceOverlayWindow : Window
    {
        [DllImport("winmm.dll", EntryPoint = "mciSendStringA", CharSet = CharSet.Ansi)]
        private static extern int mciSendString(string lpstrCommand, StringBuilder lpstrReturnString, int uReturnLength, IntPtr hwndCallback);

        private string _tempFile;
        public bool IsListening { get; private set; } = false;
        private const string ApiKey = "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";

        private DispatcherTimer _timer;
        private double _elapsedMs = 0;
        private const double MaxMs = 60000; // 60 секунд
        private DateTime _lastToggleTime = DateTime.MinValue; // Защита от двойного нажатия

        public VoiceOverlayWindow()
        {
            InitializeComponent();
            _tempFile = Path.Combine(Path.GetTempPath(), "devktop_mic.wav");

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _timer.Tick += Timer_Tick;

            LoadPosition();
        }

        // Защита окна от уничтожения при закрытии
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true;
            this.Hide();
            base.OnClosing(e);
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            _elapsedMs += 50;
            int seconds = (int)(_elapsedMs / 1000);
            TimeText.Text = $"00:{seconds:D2} / 01:00";

            // ПРАВИЛЬНАЯ МАТЕМАТИКА КОЛЬЦА (WPF считает длину относительно толщины линии)
            // Радиус = 36.5, Толщина линии = 3
            double maxDash = (2 * Math.PI * 36.5) / 3.0;
            double fill = (_elapsedMs / MaxMs) * maxDash;
            ProgressCircle.StrokeDashArray = new DoubleCollection { fill, 1000 };

            if (_elapsedMs >= MaxMs) StopAndTranscribe();
        }

        public async void ToggleListening()
        {
            // Защита от случайного двойного срабатывания хоткея (пауза 500 мс)
            if ((DateTime.Now - _lastToggleTime).TotalMilliseconds < 500) return;
            _lastToggleTime = DateTime.Now;

            if (IsListening) await StopAndTranscribe();
            else StartRecording();
        }

        private void StartRecording()
        {
            try
            {
                if (File.Exists(_tempFile)) File.Delete(_tempFile);

                // Принудительно закрываем старый канал
                mciSendString("close recsound", null, 0, IntPtr.Zero);
                mciSendString("open new Type waveaudio Alias recsound", null, 0, IntPtr.Zero);
                mciSendString("record recsound", null, 0, IntPtr.Zero);

                _elapsedMs = 0;
                TimeText.Text = "00:00 / 01:00";
                ProgressCircle.StrokeDashArray = new DoubleCollection { 0, 1000 };

                IsListening = true;
                this.Show();
                _timer.Start();

                // Включаем анимацию пульсации
                var storyboard = (System.Windows.Media.Animation.Storyboard)this.Resources["PulseAnimation"];
                storyboard.Begin();
            }
            catch (Exception ex) { System.Windows.Forms.MessageBox.Show("Ошибка: " + ex.Message); }
        }

        private async Task StopAndTranscribe()
        {
            IsListening = false;
            _timer.Stop();

            // Выключаем анимацию
            var storyboard = (System.Windows.Media.Animation.Storyboard)this.Resources["PulseAnimation"];
            storyboard.Stop();
            PulseGlow.Opacity = 0; // Прячем свечение

            this.Hide();

            mciSendString($"save recsound \"{_tempFile}\"", null, 0, IntPtr.Zero);
            mciSendString("close recsound", null, 0, IntPtr.Zero);

            if (ApiKey == "СЮДА_ВСТАВЬ_КЛЮЧ" || string.IsNullOrWhiteSpace(ApiKey))
            {
                System.Windows.Forms.MessageBox.Show("Вставь API ключ Groq в код!");
                return;
            }

            if (File.Exists(_tempFile))
            {
                // Защита от пустых аудиофайлов (если нажал вкл/выкл за 0.1 сек)
                if (new FileInfo(_tempFile).Length < 1000) return;

                string text = await TranscribeAudioAsync(_tempFile);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    System.Windows.Application.Current.Dispatcher.Invoke(() => {
                        SendKeys.SendWait(text.Trim() + " ");
                    });
                }
            }
        }

        private async Task<string> TranscribeAudioAsync(string filePath)
        {
            try
            {
                using (var client = new HttpClient())
                using (var form = new MultipartFormDataContent())
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
                    var fileContent = new ByteArrayContent(File.ReadAllBytes(filePath));
                    fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("audio/wav");

                    form.Add(fileContent, "file", Path.GetFileName(filePath));
                    form.Add(new StringContent("whisper-large-v3"), "model");
                    form.Add(new StringContent("ru"), "language"); // Форсируем русский язык для скорости

                    var response = await client.PostAsync("https://api.groq.com/openai/v1/audio/transcriptions", form);
                    if (response.IsSuccessStatusCode)
                    {
                        System.Windows.Application.Current.Dispatcher.Invoke(() => {
                            if (System.Windows.Application.Current.MainWindow is MainWindow mw) mw.IncrementMicUsage();
                        });

                        string json = await response.Content.ReadAsStringAsync();
                        using (var doc = JsonDocument.Parse(json)) return doc.RootElement.GetProperty("text").GetString();
                    }
                    else
                    {
                        string err = await response.Content.ReadAsStringAsync();
                        System.Windows.Application.Current.Dispatcher.Invoke(() => {
                            System.Windows.Forms.MessageBox.Show("Ошибка API Groq: " + err, "Микрофон");
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() => {
                    System.Windows.Forms.MessageBox.Show("Ошибка сети: " + ex.Message, "Микрофон");
                });
            }
            return "";
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                this.DragMove();
                SavePosition();
            }
        }

        private void SavePosition()
        {
            try { System.IO.File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "mic_pos.txt"), $"{this.Left};{this.Top}"); } catch { }
        }

        private void LoadPosition()
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Devktop", "mic_pos.txt");
                if (File.Exists(p)) { var parts = File.ReadAllText(p).Split(';'); this.Left = double.Parse(parts[0]); this.Top = double.Parse(parts[1]); this.WindowStartupLocation = WindowStartupLocation.Manual; }
            }
            catch { }
        }
    }
}