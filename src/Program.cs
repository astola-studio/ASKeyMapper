using System;
using System.IO;
using System.Windows.Forms;

namespace ASKeyMapper
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.ThreadException += (s, e) =>
            {
                File.WriteAllText("crash.log", e.Exception.ToString());
                MessageBox.Show(e.Exception.ToString(), "Unhandled Exception");
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                File.WriteAllText("crash.log", e.ExceptionObject.ToString());
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
