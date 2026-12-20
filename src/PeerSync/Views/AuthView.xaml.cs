using System.Windows;
using System.Windows.Controls;
using PeerSync.ViewModels;

namespace PeerSync.Views;

public partial class AuthView : UserControl
{
    public AuthView()
    {
        // Окно авторизации
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is AuthViewModel vm)
                vm.PasswordsCleared += () =>
                {
                    PasswordBox.Clear();
                    ConfirmBox.Clear();
                };
        };
    }

    // пароль передаётся в ViewModel
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel vm) vm.Password = PasswordBox.Password;
    }

    // Подтверждение пароля через ViewModel
    private void OnConfirmChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel vm) vm.ConfirmPassword = ConfirmBox.Password;
    }
}
