using Avalonia.Controls;
using Kokiri_Save_Manager.ViewModels;

namespace Kokiri_Save_Manager.Views;

public partial class SettingsWindow : Window
{
    private bool _closeConfirmed;

    public SettingsWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    /// <summary>Closes after the view model saved or the user agreed to discard changes.</summary>
    public void CloseConfirmed()
    {
        _closeConfirmed = true;
        Close();
    }

    // Closing with the title bar's X behaves like Cancel: unsaved changes are not lost silently.
    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || DataContext is not SettingsViewModel { HasChanges: true } vm)
            return;
        e.Cancel = true;
        vm.CancelCommand.Execute(null);
    }
}
