using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SearchApp
{
    public class MainForm : Form
    {
        private TextBox queryBox;
        private CheckBox googleBox, bingBox, duckBox;
        private RadioButton textMode, imageMode;
        private TabControl resultsTabs;
        private Label statusLabel;

        public MainForm()
        {
            Text = "Поиск информации и изображений";
            Width = 1200;
            Height = 800;
            MinimumSize = new Size(850, 600);
            StartPosition = FormStartPosition.CenterScreen;
            BuildInterface();
        }

        private void BuildInterface()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 150, Padding = new Padding(12), BackColor = Color.FromArgb(242, 246, 250) };
            Controls.Add(top);

            var title = new Label
            {
                Text = "ПОИСКОВОЕ ПРИЛОЖЕНИЕ",
                Font = new Font("Segoe UI", 16, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(14, 10)
            };
            top.Controls.Add(title);

            top.Controls.Add(new Label { Text = "Введите запрос:", AutoSize = true, Location = new Point(16, 55) });
            queryBox = new TextBox { Location = new Point(120, 51), Width = 520, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            queryBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; StartSearch(); } };
            top.Controls.Add(queryBox);

            var searchButton = new Button { Text = "Найти", Location = new Point(650, 49), Width = 100, Height = 28, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            searchButton.Click += (s, e) => StartSearch();
            top.Controls.Add(searchButton);

            var enginesLabel = new Label { Text = "Поисковые системы (можно выбрать несколько):", AutoSize = true, Location = new Point(16, 91) };
            top.Controls.Add(enginesLabel);

            googleBox = new CheckBox { Text = "Google", Checked = true, AutoSize = true, Location = new Point(315, 90) };
            bingBox = new CheckBox { Text = "Bing", Checked = true, AutoSize = true, Location = new Point(395, 90) };
            duckBox = new CheckBox { Text = "DuckDuckGo", Checked = false, AutoSize = true, Location = new Point(465, 90) };
            top.Controls.Add(googleBox);
            top.Controls.Add(bingBox);
            top.Controls.Add(duckBox);

            textMode = new RadioButton { Text = "Поиск информации", Checked = true, AutoSize = true, Location = new Point(16, 120) };
            imageMode = new RadioButton { Text = "Поиск изображений", AutoSize = true, Location = new Point(170, 120) };
            top.Controls.Add(textMode);
            top.Controls.Add(imageMode);

            resultsTabs = new TabControl { Dock = DockStyle.Fill };
            Controls.Add(resultsTabs);
            resultsTabs.BringToFront();

            statusLabel = new Label { Dock = DockStyle.Bottom, Height = 24, Text = "Готово. Выберите режим, поисковые системы и введите запрос.", TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
            Controls.Add(statusLabel);
        }

        private void StartSearch()
        {
            string query = queryBox.Text.Trim();
            if (query.Length == 0)
            {
                MessageBox.Show("Введите текст для поиска.", "Нет запроса", MessageBoxButtons.OK, MessageBoxIcon.Information);
                queryBox.Focus();
                return;
            }

            var engines = new List<KeyValuePair<string, string>>();
            if (googleBox.Checked) engines.Add(new KeyValuePair<string, string>("Google", "https://www.google.com/search?q="));
            if (bingBox.Checked) engines.Add(new KeyValuePair<string, string>("Bing", "https://www.bing.com/search?q="));
            if (duckBox.Checked) engines.Add(new KeyValuePair<string, string>("DuckDuckGo", "https://duckduckgo.com/?q="));

            if (engines.Count == 0)
            {
                MessageBox.Show("Выберите хотя бы одну поисковую систему.", "Нет поисковой системы", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool images = imageMode.Checked;
            resultsTabs.TabPages.Clear();

            foreach (var engine in engines)
            {
                string url = engine.Value + Uri.EscapeDataString(query);
                if (images)
                {
                    if (engine.Key == "Google") url = "https://www.google.com/search?tbm=isch&q=" + Uri.EscapeDataString(query);
                    else if (engine.Key == "Bing") url = "https://www.bing.com/images/search?q=" + Uri.EscapeDataString(query);
                    else url = "https://duckduckgo.com/?q=" + Uri.EscapeDataString(query) + "&iax=images&ia=images";
                }

                var page = new TabPage(engine.Key + (images ? " — изображения" : " — сайты"));
                var browser = new WebBrowser
                {
                    Dock = DockStyle.Fill,
                    ScriptErrorsSuppressed = true,
                    AllowWebBrowserDrop = false,
                    WebBrowserShortcutsEnabled = true,
                    IsWebBrowserContextMenuEnabled = true
                };
                browser.Navigating += (s, e) => statusLabel.Text = "Загрузка: " + e.Url;
                browser.DocumentCompleted += (s, e) =>
                {
                    if (browser.ReadyState == WebBrowserReadyState.Complete)
                        statusLabel.Text = "Загружено: " + engine.Key;
                };
                page.Controls.Add(browser);
                resultsTabs.TabPages.Add(page);
                browser.Navigate(url);
            }

            statusLabel.Text = "Открыты результаты поиска: " + query;
        }
    }
}
