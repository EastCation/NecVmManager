using System.Windows;
using System.Windows.Threading;

namespace Pc98Manager;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "管理器发生了未处理的错误：\n\n" + e.Exception.Message,
            "PC-98 虚拟机管理器",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
