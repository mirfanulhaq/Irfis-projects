using System.Windows;
using System.Windows.Controls;
using ShortGuard.Dashboard.ViewModels;

namespace ShortGuard.Dashboard.Views;

public partial class ShellView : UserControl
{
    public ShellView() => InitializeComponent();
}

public partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();
}

public partial class UsersView : UserControl
{
    public UsersView() => InitializeComponent();
}

public partial class ReportsView : UserControl
{
    public ReportsView() => InitializeComponent();
}

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var vm = (SettingsViewModel)DataContext;
        if (vm.ChangePassword(Current.Password, NewPassword.Password, Confirm.Password))
        {
            Current.Clear();
            NewPassword.Clear();
            Confirm.Clear();
        }
    }
}
