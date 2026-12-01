using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using OpenSteps.Core.Services;

namespace OpenSteps.App;

public partial class ExportResultWindow : Window
{
    private readonly ExportResult _result;

    public ExportResultWindow(ExportResult result)
    {
        _result = result;
        InitializeComponent();
        PathText.Text = result.OutputPaths.Count == 0
            ? result.ExportFolder
            : string.Join(Environment.NewLine, result.OutputPaths);
        WarningsTextBox.Text = result.Warnings.Count == 0
            ? AppText.Current.Text.Get("NoWarnings")
            : string.Join(Environment.NewLine, result.Warnings);
        WarningsCount.Text = result.Warnings.Count == 0
            ? string.Empty
            : $"({result.Warnings.Count})";
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var path = _result.SingleHtmlPath;
        var extension = Path.GetExtension(path);
        if (!(string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase))
            || !File.Exists(path))
        {
            OpenFileError.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            OpenFileError.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = _result.ExportFolder,
            UseShellExecute = true
        });
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        System.Windows.Clipboard.SetText(_result.SingleHtmlPath);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
