using System.Windows;

namespace PiDF.App.Views;

/// <summary>Diálogo sencillo para pedir un texto corto, como el contenido de una nota.</summary>
public partial class TextPromptDialog : Window
{
    public TextPromptDialog(string title, string message, string initialText = "")
    {
        InitializeComponent();

        Title = title;
        MessageText.Text = message;
        InputBox.Text = initialText;

        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.CaretIndex = InputBox.Text.Length;
        };
    }

    public string Text => InputBox.Text.Trim();

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (Text.Length == 0)
        {
            DialogResult = false;
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
