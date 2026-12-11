using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ShortGuard.Dashboard.ViewModels;

namespace ShortGuard.Dashboard.Views;

public partial class SetupView : UserControl
{
    public SetupView()
    {
        InitializeComponent();
        Loaded += (_, _) => Password.Focus();
    }

    // Passwords are passed straight from the boxes (never stored in a bindable property).
    private void Create_Click(object sender, RoutedEventArgs e) =>
        ((SetupViewModel)DataContext).Create(Password.Password, Confirm.Password);

    private void Confirm_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Create_Click(sender, e);
    }
}
