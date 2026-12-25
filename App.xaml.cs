using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Windows;
using System.Windows.Threading;
using PCEkspertiz.UI;

namespace PCEkspertiz
{
    public partial class App : Application
    {
        public const string NoElevate = "--yukseltme-yok", Elevated = "--yukseltildi";

        public static string ShotPath => Env("PCEKSPERTIZ_SHOT");
        public static bool Demo => Env("PCEKSPERTIZ_DEMO") == "1";
        public static string Env(string n)
        {
            var v = Environment.GetEnvironmentVariable(n);
            return string.IsNullOrWhiteSpace(v) ? null : v;
        }

        public static bool IsAdmin
        {
            get
            {
                try { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
                catch (Exception) { return false; }
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUiError;
            AppDomain.CurrentDomain.UnhandledException += (s, a) => MainWindow_StopHook();

            bool skip = ShotPath != null || Demo || e.Args.Contains(NoElevate) || e.Args.Contains(Elevated);
            if (!skip && !IsAdmin && Elevate()) { Shutdown(); return; }

            var w = new MainWindow();
            MainWindow = w;
            w.Show();
        }

        /// <returns>Yönetici kopyası başladıysa true; kullanıcı UAC'yi reddettiyse false.</returns>
        public static bool Elevate()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, Elevated) { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        void MainWindow_StopHook()
        {
            try { UI.MainWindow.ActiveHook?.Dispose(); } catch (Exception) { }
        }

        void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MainWindow_StopHook();
            if (ShotPath != null)
            {
                Console.Error.WriteLine(e.Exception);
                try { System.IO.File.WriteAllText(ShotPath + ".hata.txt", e.Exception.ToString()); } catch (Exception) { }
                e.Handled = true;
                Shutdown(2);
                return;
            }
            e.Handled = true;
            MessageBox.Show("Beklenmeyen bir hata oluştu, klavye testi açıksa kapatıldı.\n\n" + e.Exception.Message, "PC Ekspertiz", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            MainWindow_StopHook();
            base.OnExit(e);
        }
    }
}
