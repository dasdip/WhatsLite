using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("WhatsLite")]
[assembly: AssemblyDescription("Lightweight WhatsApp Desktop Client")]
[assembly: AssemblyProduct("WhatsLite")]
[assembly: AssemblyCompany("WhatsLite")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
[assembly: AssemblyInformationalVersion("1.4")]

namespace WhatsLite
{
    static class Program
    {
        private const string MutexId = @"Local\WhatsLite_SingleInstance_App_Mutex_98a72b1c";
        private const string EventId = @"Local\WhatsLite_SingleInstance_Show_Event_98a72b1c";

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private const int ASFW_ANY = -1;
        private static readonly IntPtr HWND_BROADCAST = (IntPtr)0xffff;

        public static string PendingUriFilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WhatsLite");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "pending_uri.txt");
            }
        }

        private static string ExtractWhatsAppProtocolArg(string[] args)
        {
            if (args == null) return null;
            foreach (string arg in args)
            {
                if (!string.IsNullOrEmpty(arg) &&
                    arg.StartsWith("whatsapp://", StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Trim();
                }
            }
            return null;
        }

        [STAThread]
        static void Main(string[] args)
        {
            string protocolUrl = ExtractWhatsAppProtocolArg(args);

            bool isNewInstance;
            using (Mutex mutex = new Mutex(true, MutexId, out isNewInstance))
            {
                if (!isNewInstance)
                {
                    // Pass any whatsapp:// protocol link to the running instance before waking it up
                    if (!string.IsNullOrEmpty(protocolUrl))
                    {
                        try
                        {
                            File.WriteAllText(PendingUriFilePath, protocolUrl);
                        }
                        catch {}
                    }

                    // An instance is already running!
                    try
                    {
                        // Allow running instance to become foreground
                        AllowSetForegroundWindow(ASFW_ANY);

                        // Signal existing instance via kernel EventWaitHandle
                        using (EventWaitHandle showEvent = EventWaitHandle.OpenExisting(EventId))
                        {
                            showEvent.Set();
                        }
                    }
                    catch {}

                    // Fallback broadcast message
                    try
                    {
                        PostMessage(HWND_BROADCAST, MainForm.WM_SHOW_WHATSLITE, IntPtr.Zero, IntPtr.Zero);
                    }
                    catch {}

                    return;
                }

                bool startHidden = false;
                if (string.IsNullOrEmpty(protocolUrl))
                {
                    foreach (string arg in args)
                    {
                        if (arg.Equals("--tray", StringComparison.OrdinalIgnoreCase) ||
                            arg.Equals("--minimized", StringComparison.OrdinalIgnoreCase) ||
                            arg.Equals("/tray", StringComparison.OrdinalIgnoreCase))
                        {
                            startHidden = true;
                            break;
                        }
                    }
                }

                // First instance: create the EventWaitHandle to listen for secondary launches
                EventWaitHandle eventHandle = new EventWaitHandle(false, EventResetMode.AutoReset, EventId);

                // Listen for signals on a dedicated thread pool thread
                ThreadPool.QueueUserWorkItem(delegate {
                    while (true)
                    {
                        try
                        {
                            eventHandle.WaitOne();
                            if (MainForm.Instance != null && !MainForm.Instance.IsDisposed)
                            {
                                MainForm.Instance.BeginInvoke(new Action(delegate {
                                    MainForm.Instance.ShowFromTray();
                                    MainForm.Instance.ConsumePendingProtocolUri();
                                }));
                            }
                        }
                        catch {}
                    }
                });

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(startHidden, protocolUrl));
            }
        }
    }
}
