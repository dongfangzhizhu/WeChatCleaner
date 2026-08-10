using System.Windows;

namespace WeChatCleaner;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // 设置全局未处理异常处理
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show($"程序遇到未处理的错误：\n{ex.Exception.Message}",
                "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
    }
}
