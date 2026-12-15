using System.Windows;
using System.Windows.Threading;

namespace Kt600Manager;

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
            "KT600 虚拟机管理器",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
