using System;
using System.Drawing;
using System.Net;
using System.Windows.Forms;
using CurrencyCore;

namespace CurrencyServer
{
    public class ServerForm : Form
    {
        CurrencyServerEngine engine;
        TextBox ipBox, portBox, maxClientsBox, maxRequestsBox, loginBox, passwordBox, logBox;
        Button startButton, stopButton, addUserButton;
        ListBox usersList;

        public ServerForm()
        {
            Text = "Сервер — Курс валют";
            Width = 900; Height = 680; MinimumSize = new Size(760, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
            engine = new CurrencyServerEngine();
            engine.Log += msg => OnUi(() => { logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); });
        }

        void BuildUi()
        {
            var settings = new Panel { Dock = DockStyle.Top, Height = 165, Padding = new Padding(10) };
            Controls.Add(settings);
            settings.Controls.Add(L("IP:", 10, 12)); ipBox = T("127.0.0.1", 45, 9, 125); settings.Controls.Add(ipBox);
            settings.Controls.Add(L("Порт:", 185, 12)); portBox = T("5055", 230, 9, 70); settings.Controls.Add(portBox);
            settings.Controls.Add(L("Макс. клиентов:", 315, 12)); maxClientsBox = T("10", 425, 9, 55); settings.Controls.Add(maxClientsBox);
            settings.Controls.Add(L("Макс. запросов:", 495, 12)); maxRequestsBox = T("10", 610, 9, 55); settings.Controls.Add(maxRequestsBox);
            startButton = new Button { Text = "Запустить", Location = new Point(685, 7), Width = 90 };
            startButton.Click += (s,e) => StartServer(); settings.Controls.Add(startButton);
            stopButton = new Button { Text = "Остановить", Location = new Point(785, 7), Width = 90, Enabled = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            stopButton.Click += (s,e) => StopServer(); settings.Controls.Add(stopButton);

            settings.Controls.Add(L("Добавление пользователя:", 10, 55));
            settings.Controls.Add(L("Логин:", 10, 88)); loginBox = T("", 65, 85, 145); settings.Controls.Add(loginBox);
            settings.Controls.Add(L("Пароль:", 225, 88)); passwordBox = T("", 280, 85, 145); passwordBox.UseSystemPasswordChar = true; settings.Controls.Add(passwordBox);
            addUserButton = new Button { Text = "Добавить / изменить", Location = new Point(440, 82), Width = 150 };
            addUserButton.Click += (s,e) => AddUser(); settings.Controls.Add(addUserButton);
            usersList = new ListBox { Location = new Point(610, 55), Width = 260, Height = 95, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            settings.Controls.Add(usersList);

            logBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9) };
            Controls.Add(logBox);
            FormClosing += (s,e) => { engine?.Dispose(); };
        }

        static Label L(string text, int x, int y) { return new Label { Text = text, AutoSize = true, Location = new Point(x,y+4) }; }
        static TextBox T(string value, int x, int y, int width) { return new TextBox { Text = value, Location = new Point(x,y), Width = width }; }

        void AddUser()
        {
            try
            {
                engine.AddOrUpdateUser(loginBox.Text, passwordBox.Text);
                if (!usersList.Items.Contains(loginBox.Text.Trim())) usersList.Items.Add(loginBox.Text.Trim());
                passwordBox.Clear();
                Log("Добавлен или обновлён пользователь: " + loginBox.Text.Trim());
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        void StartServer()
        {
            int port, maxClients, maxRequests;
            if (!int.TryParse(portBox.Text, out port) || port < 1 || port > 65535 ||
                !int.TryParse(maxClientsBox.Text, out maxClients) || maxClients < 1 ||
                !int.TryParse(maxRequestsBox.Text, out maxRequests) || maxRequests < 1)
            { MessageBox.Show("Проверьте порт и ограничения: должны быть положительными числами."); return; }
            if (usersList.Items.Count == 0) { MessageBox.Show("Сначала добавьте хотя бы одного пользователя и пароль."); return; }
            try
            {
                engine.Configure(maxClients, maxRequests);
                engine.Start(ipBox.Text.Trim(), port);
                startButton.Enabled = false; stopButton.Enabled = true;
                Log("Настройки: максимум клиентов = " + maxClients + ", запросов за сессию = " + maxRequests);
            }
            catch (Exception ex) { MessageBox.Show("Не удалось запустить сервер: " + ex.Message); }
        }

        void StopServer()
        {
            engine.Stop(); startButton.Enabled = true; stopButton.Enabled = false;
        }
        void Log(string msg) { logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); }
        void OnUi(Action action) { if (IsDisposed) return; if (InvokeRequired) BeginInvoke(action); else action(); }
    }
}
