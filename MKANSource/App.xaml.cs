using System.Windows;
using System.Windows.Threading;

namespace MKAN;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "MKAN beklenmeyen bir hata ile karşılaştı:\n\n" + e.Exception,
            "MKAN Hatası",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            MessageBox.Show(
                "MKAN kritik hata:\n\n" + ex,
                "MKAN Kritik Hatası",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
