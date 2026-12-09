// Фитнес-центр SportLife — Windows Forms + Microsoft SQL Server 2014. База данных — SportLife (скрипт SportLife.sql).
using System;
using System.Windows.Forms;

namespace SportLifeApp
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
