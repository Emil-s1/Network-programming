using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using CurrencyCore;

namespace CurrencyClient
{
    public class ClientForm : Form
    {
        TextBox hostBox, portBox, loginBox, passwordBox, fromBox, toBox, resultBox;
        Button connectButton, disconnectButton, rateButton;
        CurrencyClientConnection connection;
        bool connected;

        public ClientForm()
        {
            Text = "Клиент — Курс валют";
            Width = 700; Height = 520; MinimumSize = new Size(600, 430);
            StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
        }

        void BuildUi()
        {
            var p = new Panel { Dock = DockStyle.Top, Height = 180, Padding = new Padding(12) };
            Controls.Add(p);
            p.Controls.Add(L("IP сервера:", 12, 12)); hostBox = T("127.0.0.1", 95, 9, 140); p.Controls.Add(hostBox);
            p.Controls.Add(L("Порт:", 250, 12)); portBox = T("5055", 295, 9, 75); p.Controls.Add(portBox);
            p.Controls.Add(L("Логин:", 12, 50)); loginBox = T("", 95, 47, 140); p.Controls.Add(loginBox);
            p.Controls.Add(L("Пароль:", 250, 50)); passwordBox = T("", 310, 47, 150); passwordBox.UseSystemPasswordChar = true; p.Controls.Add(passwordBox);
            connectButton = new Button { Text = "Подсоединиться", Location = new Point(12, 88), Width = 150 };
            connectButton.Click += async (s,e) => await Connect(); p.Controls.Add(connectButton);
            disconnectButton = new Button { Text = "Отключиться", Location = new Point(175, 88), Width = 120, Enabled = false };
            disconnectButton.Click += async (s,e) => await Disconnect(); p.Controls.Add(disconnectButton);
            p.Controls.Add(L("Из валюты:", 12, 135)); fromBox = T("USD", 95, 132, 100); p.Controls.Add(fromBox);
            p.Controls.Add(L("В валюту:", 220, 135)); toBox = T("EUR", 295, 132, 100); p.Controls.Add(toBox);
            rateButton = new Button { Text = "Получить курс", Location = new Point(415, 129), Width = 140, Enabled = false };
            rateButton.Click += async (s,e) => await GetRate(); p.Controls.Add(rateButton);
            resultBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Segoe UI", 11) };
            Controls.Add(resultBox);
            FormClosing += (s,e) => { connection?.Dispose(); };
        }

        static Label L(string text,int x,int y) { return new Label { Text=text, AutoSize=true, Location=new Point(x,y+4) }; }
        static TextBox T(string text,int x,int y,int width) { return new TextBox { Text=text, Location=new Point(x,y), Width=width }; }

        async Task Connect()
        {
            int port;
            if (!int.TryParse(portBox.Text, out port) || port < 1 || port > 65535)
            { MessageBox.Show("Укажите корректный порт."); return; }
            try
            {
                connectButton.Enabled = false;
                connection = await CurrencyClientConnection.ConnectAsync(hostBox.Text.Trim(), port);
                string hello = await connection.ReceiveAsync();
                if (hello == null) throw new Exception("Сервер закрыл соединение.");
                await connection.SendAsync("AUTH|" + loginBox.Text.Trim() + "|" + passwordBox.Text);
                string answer = await connection.ReceiveAsync();
                if (answer == null || !answer.StartsWith("OK|"))
                {
                    resultBox.AppendText("Подключение отклонено: " + answer + Environment.NewLine);
                    connection.Dispose(); connection = null; connectButton.Enabled = true; return;
                }
                connected = true; rateButton.Enabled = true; disconnectButton.Enabled = true;
                resultBox.AppendText(answer.Substring(3) + Environment.NewLine);
                resultBox.AppendText("Подключено к серверу. Запрашивайте валютные пары." + Environment.NewLine);
            }
            catch (Exception ex)
            {
                resultBox.AppendText("Ошибка подключения: " + ex.Message + Environment.NewLine);
                connection?.Dispose(); connection = null; connectButton.Enabled = true;
            }
        }

        async Task GetRate()
        {
            if (!connected || connection == null) return;
            string from = fromBox.Text.Trim().ToUpperInvariant();
            string to = toBox.Text.Trim().ToUpperInvariant();
            if (from.Length != 3 || to.Length != 3)
            { MessageBox.Show("Введите трёхбуквенные коды валют, например USD и EUR."); return; }
            try
            {
                await connection.SendAsync("RATE|" + from + "|" + to);
                string response = await connection.ReceiveAsync();
                if (response == null) { resultBox.AppendText("Сервер закрыл соединение." + Environment.NewLine); ResetConnection(); return; }
                var parts = response.Split('|');
                if (parts[0] == "RATEOK" && parts.Length >= 4)
                {
                    resultBox.AppendText("1 " + parts[1] + " = " + parts[3] + " " + parts[2] + Environment.NewLine);
                    if (parts.Length >= 6) resultBox.AppendText("Запросов использовано: " + parts[4] + " из " + parts[5] + Environment.NewLine);
                }
                else
                {
                    resultBox.AppendText(response.Replace("|", " ") + Environment.NewLine);
                    if (parts[0] == "LIMIT" || parts[0] == "BUSY" || parts[0] == "LOCKED") ResetConnection();
                }
            }
            catch (Exception ex) { resultBox.AppendText("Ошибка: " + ex.Message + Environment.NewLine); ResetConnection(); }
        }

        async Task Disconnect()
        {
            if (connection != null)
            {
                try { await connection.SendAsync("QUIT"); string answer = await connection.ReceiveAsync(); if (answer != null) resultBox.AppendText(answer.Replace("|", " ") + Environment.NewLine); }
                catch { }
                connection.Dispose(); connection = null;
            }
            ResetConnection();
        }

        void ResetConnection()
        {
            connected = false; rateButton.Enabled = false; disconnectButton.Enabled = false; connectButton.Enabled = true;
            try { connection?.Dispose(); } catch { } connection = null;
        }
    }
}
