using TaskbarWidget;

namespace SystemWidget;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        new SystemApp().Start();
        Widget.Run();
    }
}
