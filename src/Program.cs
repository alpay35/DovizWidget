using System;
using System.Threading;
using System.Windows;
using DovizWidget.UI;

namespace DovizWidget
{
    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "DovizWidget_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(
                    "Döviz & Altın Widget zaten çalışıyor. Sağ alt sistem tepsisinden (tray) pencereyi açabilirsiniz.",
                    "Döviz & Altın Widget",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            try
            {
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var window = new WidgetWindow();
                app.MainWindow = window;
                window.Show();
                app.Run();
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.ReleaseMutex();
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
