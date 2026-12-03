using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WeatherMovie
{
    public class MainForm : Form
    {
        private static readonly HttpClient Http = new HttpClient();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();

        private TextBox weatherKey, cityBox, weatherOutput;
        private TextBox omdbKey, movieBox, movieOutput;
        private TextBox smtpHost, smtpPort, smtpUser, smtpPassword, fromAddress;
        private TextBox recipient, mailSubject, mailBody;
        private Button sendButton;
        private string lastMovieReport = "";

        public MainForm()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            Text = "Погода и информация о фильмах";
            Width = 1050;
            Height = 820;
            MinimumSize = new System.Drawing.Size(850, 650);
            StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
        }

        private void BuildUi()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill };
            Controls.Add(tabs);

            var weatherTab = new TabPage("Погода");
            tabs.TabPages.Add(weatherTab);
            var weatherPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), AutoScroll = true };
            weatherTab.Controls.Add(weatherPanel);

            int y = 15;
            weatherPanel.Controls.Add(MakeLabel("API-ключ OpenWeatherMap:", 15, y));
            weatherKey = MakeTextBox(205, y - 3, 500);
            weatherKey.UseSystemPasswordChar = true;
            weatherPanel.Controls.Add(weatherKey);
            y += 38;
            weatherPanel.Controls.Add(MakeLabel("Город:", 15, y));
            cityBox = MakeTextBox(205, y - 3, 350);
            cityBox.Text = "Moscow";
            weatherPanel.Controls.Add(cityBox);
            var weatherButton = new Button { Text = "Показать погоду", Location = new System.Drawing.Point(570, y - 5), Width = 150, Height = 29 };
            weatherButton.Click += async (s, e) => await LoadWeather();
            weatherPanel.Controls.Add(weatherButton);
            y += 42;
            weatherPanel.Controls.Add(MakeLabel("Текущая погода и прогноз:", 15, y));
            y += 27;
            weatherOutput = new TextBox { Location = new System.Drawing.Point(15, y), Width = 950, Height = 570, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new System.Drawing.Font("Consolas", 10), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            weatherPanel.Controls.Add(weatherOutput);

            var movieTab = new TabPage("Фильмы и отправка по почте");
            tabs.TabPages.Add(movieTab);
            var moviePanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), AutoScroll = true };
            movieTab.Controls.Add(moviePanel);
            y = 12;
            moviePanel.Controls.Add(MakeLabel("API-ключ OMDb:", 15, y));
            omdbKey = MakeTextBox(170, y - 3, 400);
            omdbKey.UseSystemPasswordChar = true;
            moviePanel.Controls.Add(omdbKey);
            y += 36;
            moviePanel.Controls.Add(MakeLabel("Название фильма:", 15, y));
            movieBox = MakeTextBox(170, y - 3, 400);
            moviePanel.Controls.Add(movieBox);
            var movieButton = new Button { Text = "Найти фильм", Location = new System.Drawing.Point(585, y - 5), Width = 120, Height = 28 };
            movieButton.Click += async (s, e) => await LoadMovie();
            moviePanel.Controls.Add(movieButton);
            y += 38;
            moviePanel.Controls.Add(MakeLabel("Результат поиска:", 15, y));
            y += 25;
            movieOutput = new TextBox { Location = new System.Drawing.Point(15, y), Width = 950, Height = 220, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            moviePanel.Controls.Add(movieOutput);

            y += 230;
            moviePanel.Controls.Add(MakeLabel("Настройки SMTP (для отправки письма):", 15, y));
            y += 28;
            AddLabeledInput(moviePanel, "SMTP-сервер:", 15, y, out smtpHost, "smtp.gmail.com", 130, 180);
            AddLabeledInput(moviePanel, "Порт:", 360, y, out smtpPort, "587", 410, 70);
            y += 34;
            AddLabeledInput(moviePanel, "Почта отправителя:", 15, y, out fromAddress, "", 150, 260);
            AddLabeledInput(moviePanel, "Пароль приложения:", 450, y, out smtpPassword, "", 585, 250);
            smtpPassword.UseSystemPasswordChar = true;
            y += 34;
            AddLabeledInput(moviePanel, "Адресат:", 15, y, out recipient, "", 90, 320);
            AddLabeledInput(moviePanel, "Тема:", 450, y, out mailSubject, "Информация о фильме", 500, 335);
            y += 34;
            moviePanel.Controls.Add(MakeLabel("Текст письма:", 15, y));
            y += 23;
            mailBody = new TextBox { Location = new System.Drawing.Point(15, y), Width = 950, Height = 75, Multiline = true, ScrollBars = ScrollBars.Vertical, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            mailBody.Text = "Отправляю результаты поиска фильма во вложенном файле.";
            moviePanel.Controls.Add(mailBody);
            y += 82;
            sendButton = new Button { Text = "Отправить письмо с файлом", Location = new System.Drawing.Point(15, y), Width = 220, Height = 32 };
            sendButton.Click += async (s, e) => await SendMovieEmail();
            moviePanel.Controls.Add(sendButton);
            var note = new Label
            {
                Text = "Для Gmail используйте пароль приложения, а не обычный пароль от аккаунта.",
                AutoSize = true,
                Location = new System.Drawing.Point(250, y + 8)
            };
            moviePanel.Controls.Add(note);
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            return new Label { Text = text, AutoSize = true, Location = new System.Drawing.Point(x, y + 4) };
        }

        private static TextBox MakeTextBox(int x, int y, int width)
        {
            return new TextBox { Location = new System.Drawing.Point(x, y), Width = width, Anchor = AnchorStyles.Top | AnchorStyles.Left };
        }

        private static void AddLabeledInput(Control parent, string label, int labelX, int y, out TextBox box, string value, int boxX, int width)
        {
            parent.Controls.Add(MakeLabel(label, labelX, y));
            box = MakeTextBox(boxX, y, width);
            box.Text = value;
            parent.Controls.Add(box);
        }

        private async Task LoadWeather()
        {
            string key = weatherKey.Text.Trim();
            string city = cityBox.Text.Trim();
            if (key.Length == 0 || city.Length == 0)
            {
                MessageBox.Show("Введите API-ключ OpenWeatherMap и название города.");
                return;
            }

            weatherOutput.Text = "Загрузка данных...";
            try
            {
                string currentUrl = "https://api.openweathermap.org/data/2.5/weather?q=" + Uri.EscapeDataString(city) + "&appid=" + Uri.EscapeDataString(key) + "&units=metric&lang=ru";
                var current = json.Deserialize<Dictionary<string, object>>(await Http.GetStringAsync(currentUrl));
                var main = AsDict(current["main"]);
                var wind = AsDict(current["wind"]);
                var weather = AsList(current["weather"]);
                var description = Convert.ToString(AsDict(weather[0])["description"]);
                double temp = Convert.ToDouble(main["temp"], CultureInfo.InvariantCulture);
                double feels = Convert.ToDouble(main["feels_like"], CultureInfo.InvariantCulture);

                var sb = new StringBuilder();
                sb.AppendLine("ПОГОДА СЕГОДНЯ");
                sb.AppendLine("Город: " + current["name"]);
                sb.AppendLine("Состояние: " + CultureInfo.CurrentCulture.TextInfo.ToTitleCase(description));
                sb.AppendLine("Температура: " + temp.ToString("0.0") + " °C");
                sb.AppendLine("Ощущается как: " + feels.ToString("0.0") + " °C");
                sb.AppendLine("Влажность: " + main["humidity"] + "%");
                sb.AppendLine("Ветер: " + wind["speed"] + " м/с");
                sb.AppendLine();

                // OpenWeatherMap One Call 3.0 provides the daily forecast for 8 days.
                // Coordinates are taken from the current-weather response.
                var coord = AsDict(current["coord"]);
                string lat = Convert.ToString(coord["lat"], CultureInfo.InvariantCulture);
                string lon = Convert.ToString(coord["lon"], CultureInfo.InvariantCulture);
                string forecastUrl = "https://api.openweathermap.org/data/3.0/onecall?lat=" + lat + "&lon=" + lon + "&appid=" + Uri.EscapeDataString(key) + "&units=metric&lang=ru&exclude=minutely,hourly,alerts";
                try
                {
                    var forecast = json.Deserialize<Dictionary<string, object>>(await Http.GetStringAsync(forecastUrl));
                    var daily = AsList(forecast["daily"]);
                    sb.AppendLine("ПРОГНОЗ НА 7 ДНЕЙ");
                    foreach (var item in daily.Take(7))
                    {
                        var day = AsDict(item);
                        var dayWeather = AsDict(AsList(day["weather"])[0]);
                        DateTime date = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(day["dt"])).ToLocalTime().DateTime;
                        var tempData = AsDict(day["temp"]);
                        double min = Convert.ToDouble(tempData["min"], CultureInfo.InvariantCulture);
                        double max = Convert.ToDouble(tempData["max"], CultureInfo.InvariantCulture);
                        sb.AppendLine(date.ToString("dd.MM.yyyy (dddd)") + ": " + dayWeather["description"] +
                            ", " + min.ToString("0") + "…"+ max.ToString("0") + " °C, влажность " + day["humidity"] + "%");
                    }
                }
                catch (Exception ex)
                {
                    sb.AppendLine("Не удалось получить прогноз на 7 дней через One Call API 3.0.");
                    sb.AppendLine("Проверьте доступ к One Call 3.0 для вашего ключа OpenWeatherMap.");
                    sb.AppendLine("Подробности: " + ex.Message);
                }
                weatherOutput.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                weatherOutput.Text = "Ошибка получения погоды: " + ex.Message +
                    Environment.NewLine + "Проверьте название города и API-ключ.";
            }
        }

        private async Task LoadMovie()
        {
            string key = omdbKey.Text.Trim();
            string title = movieBox.Text.Trim();
            if (key.Length == 0 || title.Length == 0)
            {
                MessageBox.Show("Введите API-ключ OMDb и название фильма.");
                return;
            }

            movieOutput.Text = "Поиск фильма...";
            lastMovieReport = "";
            try
            {
                string url = "https://www.omdbapi.com/?apikey=" + Uri.EscapeDataString(key) + "&t=" + Uri.EscapeDataString(title) + "&plot=full";
                var data = json.Deserialize<Dictionary<string, object>>(await Http.GetStringAsync(url));
                if (data.ContainsKey("Response") && Convert.ToString(data["Response"]) == "False")
                {
                    string error = data.ContainsKey("Error") ? Convert.ToString(data["Error"]) : "Фильм не найден.";
                    movieOutput.Text = error;
                    return;
                }

                string[] fields = { "Title", "Year", "Rated", "Released", "Runtime", "Genre", "Director", "Writer", "Actors", "Plot", "Language", "Country", "Awards", "imdbRating", "imdbVotes", "Type" };
                var sb = new StringBuilder();
                sb.AppendLine("ИНФОРМАЦИЯ О ФИЛЬМЕ");
                foreach (string field in fields)
                {
                    if (data.ContainsKey(field) && data[field] != null && Convert.ToString(data[field]) != "N/A")
                        sb.AppendLine(field + ": " + data[field]);
                }
                lastMovieReport = sb.ToString();
                movieOutput.Text = lastMovieReport;
            }
            catch (Exception ex)
            {
                movieOutput.Text = "Ошибка поиска: " + ex.Message + Environment.NewLine + "Проверьте API-ключ OMDb и подключение к интернету.";
            }
        }

        private async Task SendMovieEmail()
        {
            if (string.IsNullOrWhiteSpace(lastMovieReport))
            {
                MessageBox.Show("Сначала найдите фильм, чтобы получить результаты для вложения.");
                return;
            }

            int port;
            if (!int.TryParse(smtpPort.Text.Trim(), out port))
            {
                MessageBox.Show("Неверно указан SMTP-порт.");
                return;
            }

            try
            {
                sendButton.Enabled = false;
                string attachment = Path.Combine(Path.GetTempPath(), "MovieSearchResult.txt");
                File.WriteAllText(attachment, lastMovieReport, new UTF8Encoding(true));

                using (var message = new MailMessage())
                {
                    message.From = new MailAddress(fromAddress.Text.Trim());
                    message.To.Add(new MailAddress(recipient.Text.Trim()));
                    message.Subject = mailSubject.Text.Trim();
                    message.Body = mailBody.Text;
                    message.Attachments.Add(new Attachment(attachment));
                    using (var client = new SmtpClient(smtpHost.Text.Trim(), port))
                    {
                        client.EnableSsl = true;
                        client.Credentials = new NetworkCredential(fromAddress.Text.Trim(), smtpPassword.Text);
                        await client.SendMailAsync(message);
                    }
                }
                MessageBox.Show("Письмо успешно отправлено.", "Готово", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось отправить письмо: " + ex.Message, "Ошибка отправки", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                sendButton.Enabled = true;
            }
        }

        private static Dictionary<string, object> AsDict(object value)
        {
            return (Dictionary<string, object>)value;
        }

        private static List<object> AsList(object value)
        {
            return (List<object>)value;
        }
    }
}
