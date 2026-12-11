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

    private void Forgot_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(Window.GetWindow(this)!,
            "You can reset the ShortGuard password because you are signed in with a Windows administrator account.\n\n" +
            "Your children's limits and history are kept. You will then create a new password.\n\n" +
            "Reset the password now?",
            "Reset ShortGuard password", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
            ((LoginViewModel)DataContext).ResetPassword();
    }

    private void Password_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Unlock_Click(sender, e);
    }
}
