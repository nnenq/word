// __TITLE__ — Windows Forms + Microsoft SQL Server 2014. База данных — __DB__ (скрипт __DB__.sql).
using System;
using System.Windows.Forms;

namespace __NS__
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var connect = new ConnectForm())
            {
                if (connect.ShowDialog() != DialogResult.OK) return;
            }
            Application.Run(new MainForm());
        }
    }
}
