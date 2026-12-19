using System.Windows;

namespace Torray.App;

public partial class RemoveTorrentWindow : Window
{
    public sealed record TargetItem(string Name, string Size);

    public RemoveTorrentWindow(string torrentName, string size)
    {
        InitializeComponent();
        NameText.Text = torrentName;
        SizeText.Text = size;
    }

    public RemoveTorrentWindow(IReadOnlyList<TargetItem> targets)
    {
        InitializeComponent();
        QuestionText.Text = Strings.Format("RemoveManyQuestion", targets.Count);
        SingleInfo.Visibility = Visibility.Collapsed;
        TargetList.ItemsSource = targets;
        TargetList.Visibility = Visibility.Visible;
    }

    private void OnDeleteData(object sender, RoutedEventArgs e) => DialogResult = true;
}
