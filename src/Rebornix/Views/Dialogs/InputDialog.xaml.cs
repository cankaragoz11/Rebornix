using System.Windows;
using System.Windows.Input;
using Rebornix.Controls;

namespace Rebornix.Views.Dialogs;

public partial class InputDialog : Window
{
    public string Value { get; private set; } = "";

    public InputDialog(string title, string prompt, string initial)
    {
        InitializeComponent();
        Loaded += (_, _) => Ui.Play(Shell, 0, 10);
        TitleText.Text = title;
        PromptText.Text = prompt;
        ValueBox.TextChanged += (_, _) => OkButton.IsEnabled = ValueBox.Text.Trim().Length > 0;
        ValueBox.Text = initial;
        OkButton.IsEnabled = ValueBox.Text.Trim().Length > 0;
        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var v = ValueBox.Text.Trim();
        if (v.Length == 0) return;
        Value = v;
        DialogResult = true;
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
