using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ShortGuard.Dashboard.ViewModels;

namespace ShortGuard.Dashboard.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        Loaded += (_, _) => Password.Focus();
    }

    private void Unlock_Click(object sender, RoutedEventArgs e)
    {
        ((LoginViewModel)DataContext).Login(Password.Password);
        Password.Clear();
        Password.Focus();
    }

    private void Password_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Unlock_Click(sender, e);
    }
}
