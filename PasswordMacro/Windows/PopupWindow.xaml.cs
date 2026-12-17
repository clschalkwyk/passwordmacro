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
    private bool _closed;
    private readonly System.Windows.Threading.DispatcherTimer _expiry = new()
    {
        Interval = TimeSpan.FromSeconds(30)
    };

    public PopupWindow(IReadOnlyList<PasswordEntry> entries, TargetWindow target,
        CredentialStore store, TargetGuard guard)
    {
        InitializeComponent();
        _entries = entries.Where(entry => entry.Allows(target.ProcessName)).ToArray();
        if (_entries.Count == 0)
            EmptyText.Text = "No passwords approved for this app";
        _target = target;
        _store = store;
        _guard = guard;
        TargetText.Text = $"{target.ProcessName}.exe   ·   {target.Title}";
        TargetText.ToolTip = TargetText.Text;
        _expiry.Tick += (_, _) => Close();
        Closed += (_, _) =>
        {
            _closed = true;
            _expiry.Stop();
        };
        RefreshEntries(string.Empty);

        Loaded += (_, _) =>
        {
            var cursor = System.Windows.Forms.Cursor.Position;
            var area = System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
            var transform = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var origin = transform.Transform(new System.Windows.Point(area.Left, area.Top));
            var end = transform.Transform(new System.Windows.Point(area.Right, area.Bottom));
            var point = transform.Transform(new System.Windows.Point(cursor.X, cursor.Y));
            Left = Math.Clamp(point.X - ActualWidth / 2, origin.X, Math.Max(origin.X, end.X - ActualWidth));
            Top = Math.Clamp(point.Y - 40, origin.Y, Math.Max(origin.Y, end.Y - ActualHeight));
            _expiry.Start();
            SearchBox.Focus();
        };
    }

    private void RefreshEntries(string query)
    {
        EntryList.ItemsSource = PasswordEntry.Filter(_entries, query);
        var hasResults = EntryList.Items.Count > 0;
        TypeButton.IsEnabled = hasResults;
        EmptyText.Visibility = hasResults ? Visibility.Collapsed : Visibility.Visible;
        if (hasResults)
        {
            EntryList.SelectedIndex = 0;
            EntryList.ScrollIntoView(EntryList.SelectedItem);
        }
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

        try
        {
            Topmost = false;
            if (!entry.Allows(_target.ProcessName) ||
                !await WindowsHello.VerifyAsync(this, $"Type a password into {_target.ProcessName}.exe") || _closed)
                return;
            Hide();
            // Let Windows return focus naturally. Never pull focus back from another app.
            await Task.Delay(120);
            if (_closed)
                return;
            _guard.VerifyForeground(_target);
            KeyboardTyper.TypeUnicode(_store.ReadSecret(entry), _guard, _target);
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "Password Macro",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (!_closed)
                Close();
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_committing)
            Close();
    }
}
