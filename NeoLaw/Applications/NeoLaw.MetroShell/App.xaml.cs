using System.Windows;

namespace NeoLaw.MetroShell;
public partial class App : Application {
    private void TickXStartup(
    object sender,
    System.Windows.StartupEventArgs e)
    {
        TickXLogin.Start(this);
    }
}

