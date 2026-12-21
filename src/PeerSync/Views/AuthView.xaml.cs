using System.Windows;
using System.Windows.Controls;
using PeerSync.ViewModels;

namespace PeerSync.Views;

public partial class AuthView : UserControl
{
    // Защита от зацикливания при синхронизации PasswordBox и TextBox
    private bool _sync;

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

    // пароль передаётся в ViewModel (и копируется в видимое поле)
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel vm) vm.Password = PasswordBox.Password;
        CopyToText(PasswordBox, PasswordText);
    }

    // Подтверждение пароля через ViewModel
    private void OnConfirmChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel vm) vm.ConfirmPassword = ConfirmBox.Password;
        CopyToText(ConfirmBox, ConfirmText);
    }

    // Пароль набирают в видимом поле - переносим в PasswordBox (он обновит ViewModel)
    private void OnPasswordTextChanged(object sender, TextChangedEventArgs e) => CopyToBox(PasswordText, PasswordBox);
    private void OnConfirmTextChanged(object sender, TextChangedEventArgs e) => CopyToBox(ConfirmText, ConfirmBox);

    // Глазик: показать или скрыть пароль
    private void OnEyeClick(object sender, RoutedEventArgs e) => Toggle(PasswordBox, PasswordText, EyeButton);
    private void OnConfirmEyeClick(object sender, RoutedEventArgs e) => Toggle(ConfirmBox, ConfirmText, ConfirmEyeButton);

    private void CopyToText(PasswordBox box, TextBox text)
    {
        if (_sync) return;
        _sync = true;
        text.Text = box.Password;
        _sync = false;
    }

    private void CopyToBox(TextBox text, PasswordBox box)
    {
        if (_sync) return;
        _sync = true;
        box.Password = text.Text;
        _sync = false;
        // PasswordChanged сработал при _sync = true, значение для ViewModel обновляем вручную
        if (DataContext is AuthViewModel vm)
        {
            if (box == PasswordBox) vm.Password = box.Password;
            else vm.ConfirmPassword = box.Password;
        }
    }

    // Переключает видимость: точки <-> обычный текст
    private static void Toggle(PasswordBox box, TextBox text, Button eye)
    {
        bool show = box.Visibility == Visibility.Visible;
        box.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        text.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        eye.Content = show ? "👁" : "👁";
        eye.ToolTip = show ? "Скрыть пароль" : "Показать пароль";
        if (show) text.Focus();
        else box.Focus();
    }
}
