using System.Windows;

namespace AntiAfk;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var application = new Application();

        application.Run(new MainWindow());
    }
}