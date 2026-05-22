using System.Windows;

namespace Sigil.Views;

public partial class LegacyAccountDialog : Window
{
    public LegacyAccountDialog()
    {
        InitializeComponent();
        DisplayNameBox.Focus();
    }

    public string? DisplayName { get; private set; }
    public string? Username { get; private set; }
    public string? Password { get; private set; }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UsernameBox.Text))
        {
            MessageBox.Show("Username is required.", "Sigil");
            return;
        }

        if (PasswordBox.SecurePassword.Length == 0)
        {
            MessageBox.Show("Password is required.", "Sigil");
            return;
        }

        DisplayName = DisplayNameBox.Text.Trim();
        Username = UsernameBox.Text.Trim();
        Password = PasswordBox.Password;
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
