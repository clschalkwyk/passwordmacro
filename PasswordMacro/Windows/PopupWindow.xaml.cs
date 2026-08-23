using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PasswordMacro.Models;
using PasswordMacro.Services;

namespace PasswordMacro.Windows;

public partial class PopupWindow : Window
{
    private readonly IReadOnlyList<PasswordEntry> _entries;
    private readonly TargetWindow _target;
    private readonly CredentialStore _store;
    private readonly TargetGuard _guard;
    private bool _committing;

    public PopupWindow(IReadOnlyList<PasswordEntry> entries, TargetWindow target,
        CredentialStore store, TargetGuard guard)
    {
        InitializeComponent();
        _entries = entries;
        _target = target;
        _store = store;
        _guard = guard;
        TargetText.Text = $"Target: {target.Title}";
        RefreshEntries(string.Empty);

        Loaded += (_, _) =>
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            Left = Math.Max(0, cursor.X - Width / 2);
            Top = Math.Max(0, cursor.Y - 40);
            SearchBox.Focus();
        };
    }

    private void RefreshEntries(string query)
    {
        EntryList.ItemsSource = _entries
            .Where(entry => entry.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();
        EntryList.DisplayMemberPath = nameof(PasswordEntry.Label);
        if (EntryList.Items.Count > 0)
            EntryList.SelectedIndex = 0;
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        RefreshEntries(SearchBox.Text);

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            MoveSelection(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            MoveSelection(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            CommitSelection();
            e.Handled = true;
        }
    }

    private void MoveSelection(int offset)
    {
        if (EntryList.Items.Count == 0)
            return;
        var current = Math.Max(0, EntryList.SelectedIndex);
        EntryList.SelectedIndex = Math.Clamp(current + offset, 0, EntryList.Items.Count - 1);
        EntryList.ScrollIntoView(EntryList.SelectedItem);
    }

    private void EntryList_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        var item = source is null ? null : ItemsControl.ContainerFromElement(EntryList, source) as ListBoxItem;
        if (item is null)
            return;
        EntryList.SelectedItem = item.DataContext;
        e.Handled = true;
        CommitSelection();
    }

    private void TypeSelected_Click(object sender, RoutedEventArgs e) => CommitSelection();

    private async void CommitSelection()
    {
        if (_committing || EntryList.SelectedItem is not PasswordEntry entry)
            return;
        _committing = true;

        string? secret = null;
        try
        {
            secret = _store.ReadSecret(entry);
            Hide();
            await Task.Delay(120);
            if (!_guard.RestoreAndVerify(_target))
                throw new InvalidOperationException("The original target window could not be restored safely.");
            await Task.Delay(80);
            KeyboardTyper.TypeUnicode(secret);
            Close();
        }
        catch (Exception exception)
        {
            Show();
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
            _committing = false;
        }
        finally
        {
            secret = null;
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_committing)
            Close();
    }
}
