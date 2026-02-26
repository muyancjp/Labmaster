using System.IO;
using System.Windows;
using System.Windows.Threading;
using Serilog;

namespace Labmaster;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "app-.log");
        
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(logPath, 
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        
        Log.Information("=== 程序启动 ===");
        
        AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
        {
            Log.Fatal(ex.ExceptionObject as Exception, "未处理的异常");
            Log.CloseAndFlush();
        };

        DispatcherUnhandledException += (s, ex) =>
        {
            Log.Error(ex.Exception, "UI线程未处理的异常");
            MessageBox.Show(
                $"发生错误: {ex.Exception.Message}\n\n详细信息已记录到日志文件。",
                "错误",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            ex.Handled = true;
        };
        
        base.OnStartup(e);
    }
    
    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("=== 程序退出 ===");
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
