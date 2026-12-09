// Поликлиника — Windows Forms + Microsoft SQL Server 2014. База данных — Clinic (скрипт Clinic.sql).
using System;
using System.Windows.Forms;

namespace ClinicApp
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
