using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Licensing;
using Architecture4D.Core.Licensing;

namespace Architecture4D.App.Views;

/// <summary>
/// Help ▸ Suggest a Feature / Report a Problem: a note straight to the people who build Architecture 4D,
/// sent against this copy's licence. Nothing from the project goes with it.
/// </summary>
public sealed class FeedbackWindow : Window
{
    private readonly ComboBox _kind = new() { ItemsSource = new[] { "Suggestion — a feature or improvement", "Problem — something went wrong", "Question" } };
    private readonly TextBox _title = new() { MaxLength = 200 };
    private readonly TextBox _body = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 220, MaxLength = 10000 };
    private readonly TextBox _email = new() { MaxLength = 254 };
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _send = new() { Content = "Send", Padding = new Thickness(16, 4, 16, 4), IsDefault = true };

    public FeedbackWindow(Window owner, FeedbackKind kind)
    {
        Owner = owner;
        Title = kind == FeedbackKind.Problem ? "Report a Problem" : "Suggest a Feature";
        Width = 560; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");
        _kind.SelectedIndex = (int)kind;

        var form = new StackPanel { Margin = new Thickness(16) };
        form.Children.Add(new TextBlock
        {
            Text = kind == FeedbackKind.Problem
                ? "Tell us what you did, what you expected, and what happened instead."
                : "What would make Architecture 4D better for your work? Say what you're trying to do — the more real the example, the better.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        void Field(string label, UIElement c)
        {
            form.Children.Add(new TextBlock { Text = label, Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 8, 0, 2) });
            form.Children.Add(c);
        }
        Field("Kind", _kind);
        Field("Title", _title);
        Field("Details", _body);
        Field("Your email, if you'd like an answer (optional)", _email);
        form.Children.Add(new TextBlock
        {
            Text = $"Sent with it: Architecture 4D {ActivationClient.AppVersion} and your Windows version. Nothing from your project.",
            Foreground = subtle, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        buttons.Children.Add(cancel);
        buttons.Children.Add(_send);
        form.Children.Add(buttons);
        form.Children.Add(_message);
        Content = form;

        _send.Click += async (_, _) => await Send();
        Loaded += (_, _) => _title.Focus();
    }

    private async Task Send()
    {
        if (string.IsNullOrWhiteSpace(_title.Text) || string.IsNullOrWhiteSpace(_body.Text))
        {
            _message.Text = "Give it a title and a few words of detail.";
            return;
        }
        if (LicenceGate.Current is not { } pass)
        {
            _message.Text = "Notes are sent through an activated copy. This one isn't activated (a development build?), so email support@architecture-4d.com instead.";
            return;
        }
        _send.IsEnabled = false;
        _message.Text = "Sending…";
        string? problem = await FeedbackClient.SendAsync(pass.LicenseKey, (FeedbackKind)Math.Max(0, _kind.SelectedIndex), _title.Text.Trim(), _body.Text.Trim(), _email.Text);
        if (problem == null)
        {
            MessageBox.Show(this, "Thank you — it's been sent.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
            return;
        }
        _message.Text = problem;
        _send.IsEnabled = true;
    }
}
