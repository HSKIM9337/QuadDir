using System.IO;
using System.Windows;

namespace QuadDir.Dialogs;

public partial class InputDialog : Window
{
    public string InputValue => ValueTextBox.Text.Trim();

    public InputDialog(string title, string prompt, string initialValue = "", bool selectWithoutExtension = false)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        ValueTextBox.Text = initialValue;

        Loaded += (_, _) =>
        {
            ValueTextBox.Focus();
            if (selectWithoutExtension && !string.IsNullOrEmpty(initialValue))
            {
                var dotIdx = initialValue.LastIndexOf('.');
                if (dotIdx > 0)
                {
                    ValueTextBox.Select(0, dotIdx);
                    return;
                }
            }
            ValueTextBox.SelectAll();
        };
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    public static string? Show(Window? owner, string title, string prompt, string initialValue = "", bool selectWithoutExtension = false)
    {
        var dlg = new InputDialog(title, prompt, initialValue, selectWithoutExtension)
        {
            Owner = owner
        };
        return dlg.ShowDialog() == true ? dlg.InputValue : null;
    }
}
