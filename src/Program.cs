using System;
using System.Threading;
using System.Windows.Forms;

namespace TouchpadBooster
{
    internal static class Program
    {
        private const string MutexName = "Local\\TouchpadBooster.SingleInstance";
        private const string ShowEventName = "Local\\TouchpadBooster.Show";

        [STAThread]
        private static void Main(string[] args)
        {
            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // Already running: ask that copy to show its window.
                    try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch (Exception) { }
                    return;
                }

                bool startHidden = false;
                foreach (var a in args)
                    if (string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase)) startHidden = true;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var settings = Settings.Load();
                using (var booster = new Booster())
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    booster.Apply(settings.ToConfig());
                    booster.Start();

                    var form = new MainForm(settings, booster, startHidden);
                    ThreadPool.RegisterWaitForSingleObject(showEvent, delegate
                    {
                        try { form.BeginInvoke((MethodInvoker)form.ShowFromTray); } catch (Exception) { }
                    }, null, Timeout.Infinite, false);

                    Application.Run(form);
                }
                GC.KeepAlive(mutex);
            }
        }
    }
}
