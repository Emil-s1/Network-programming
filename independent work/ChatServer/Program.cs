using System;
using System.Windows.Forms;
namespace ChatServer
{
    internal static class Program
    {
        [STAThread] private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ServerForm());
        }
    }
}
