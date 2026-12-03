using System;
using System.Drawing;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;
using ChatCore;

namespace ChatClient
{
    public class ClientForm : Form
    {
        TextBox ipBox, portBox, logBox, messageBox;
        ComboBox modeBox;
        Button connectButton, sendButton;
        ChatPeer peer;
        readonly Random random = new Random();
        readonly string[] phrases = { "Здравствуйте!", "Как настроение?", "Чем занимаешься?", "Понятно.", "Спасибо за беседу!", "До свидания!" };
        bool connected;

        public ClientForm()
        {
            Text = "Чат — Клиент";
            Width = 760; Height = 570; StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
        }

        void BuildUi()
        {
            var p = new Panel { Dock = DockStyle.Top, Height = 110 };
            Controls.Add(p);
            p.Controls.Add(new Label { Text = "IP сервера:", Location = new Point(12, 15), AutoSize = true });
            ipBox = new TextBox { Text = "127.0.0.1", Location = new Point(100, 12), Width = 160 };
            p.Controls.Add(ipBox);
            p.Controls.Add(new Label { Text = "Порт:", Location = new Point(280, 15), AutoSize = true });
            portBox = new TextBox { Text = "5000", Location = new Point(325, 12), Width = 75 };
            p.Controls.Add(portBox);
            connectButton = new Button { Text = "Подсоединиться", Location = new Point(420, 10), Width = 150 };
            connectButton.Click += async (s,e) => await Connect();
            p.Controls.Add(connectButton);
            p.Controls.Add(new Label { Text = "Режим клиента:", Location = new Point(12, 55), AutoSize = true });
            modeBox = new ComboBox { Location = new Point(120, 51), Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            modeBox.Items.AddRange(new object[] { "Человек", "Компьютер" }); modeBox.SelectedIndex = 0;
            p.Controls.Add(modeBox);
            logBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
            Controls.Add(logBox);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 48 };
            Controls.Add(bottom);
            messageBox = new TextBox { Location = new Point(10, 10), Width = 570, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            bottom.Controls.Add(messageBox);
            sendButton = new Button { Text = "Отправить", Location = new Point(590, 8), Width = 130, Anchor = AnchorStyles.Right | AnchorStyles.Top, Enabled = false };
            sendButton.Click += async (s,e) => await SendHuman();
            bottom.Controls.Add(sendButton);
            FormClosing += (s,e) => { try { peer?.Dispose(); } catch {} };
        }

        async Task Connect()
        {
            int port;
            if (!int.TryParse(portBox.Text, out port) || port < 1 || port > 65535)
            { MessageBox.Show("Укажите корректный порт."); return; }
            try
            {
                connectButton.Enabled = false;
                var tcp = new TcpClient();
                await tcp.ConnectAsync(ipBox.Text.Trim(), port);
                peer = new ChatPeer(tcp);
                peer.MessageReceived += msg => OnUi(() => { Log("Сервер: " + msg); if (IsBye(msg)) EndChat(); else if (modeBox.SelectedIndex == 1) _ = SendComputer(); });
                peer.Disconnected += () => OnUi(() => { Log("Сервер отключился."); EndChat(); });
                connected = true; sendButton.Enabled = modeBox.SelectedIndex == 0;
                Log("Подключение установлено.");
                _ = peer.ReadLoopAsync();
                if (modeBox.SelectedIndex == 1) await SendComputer();
            }
            catch (Exception ex) { Log("Не удалось подключиться: " + ex.Message); connectButton.Enabled = true; }
        }

        async Task SendHuman()
        {
            if (!connected || peer == null) return;
            string msg = messageBox.Text.Trim();
            if (msg.Length == 0) return;
            messageBox.Clear(); await Send(msg);
        }

        async Task SendComputer()
        {
            if (!connected || peer == null) return;
            await Task.Delay(500);
            await Send(phrases[random.Next(phrases.Length)]);
        }

        async Task Send(string msg)
        {
            try
            {
                await peer.SendAsync(msg); Log("Клиент: " + msg);
                if (IsBye(msg)) EndChat();
            }
            catch (Exception ex) { Log("Ошибка отправки: " + ex.Message); EndChat(); }
        }

        void EndChat()
        {
            if (!connected && peer == null) return;
            connected = false; sendButton.Enabled = false; connectButton.Enabled = true;
            try { peer?.Dispose(); } catch {}
            peer = null;
            Log("Соединение завершено.");
        }

        static bool IsBye(string s) { return string.Equals(s.Trim(), "Bye", StringComparison.OrdinalIgnoreCase); }
        void Log(string s) { if (!IsDisposed) logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + " " + s + Environment.NewLine); }
        void OnUi(Action a) { if (IsDisposed) return; if (InvokeRequired) BeginInvoke(a); else a(); }
    }
}
