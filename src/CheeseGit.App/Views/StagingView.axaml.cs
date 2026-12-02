using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CheeseGit.App.ViewModels;

namespace CheeseGit.App.Views;

public partial class StagingView : UserControl
{
    private const int UnstagedRow = 1;
    private const int StagedRow = 3;
    private const int CommitFormRow = 5;

    // Header (32 px) plus about two file rows, so neither list can be dragged shut.
    private const double MinListHeight = 80;
    private const double MinListShare = 0.1;

    public StagingView()
    {
        this.InitializeComponent();
        this.Layout.RowDefinitions[UnstagedRow].MinHeight = MinListHeight;
        this.Layout.RowDefinitions[StagedRow].MinHeight = MinListHeight;
        this.CommitSplitter.DragCompleted += (_, _) =>
        {
            if (this.Main is not { } main) return;
            main.Settings.CommitFormHeight = this.Layout.RowDefinitions[CommitFormRow].ActualHeight;
            main.Store.Save();
        };
        this.ListsSplitter.DragCompleted += (_, _) =>
        {
            if (this.Main is not { } main) return;
            var unstaged = this.Layout.RowDefinitions[UnstagedRow].ActualHeight;
            var staged = this.Layout.RowDefinitions[StagedRow].ActualHeight;
            if (unstaged + staged <= 0) return;
            main.Settings.UnstagedListShare = unstaged / (unstaged + staged);
            this.ApplyListShare(main.Settings.UnstagedListShare);
            main.Store.Save();
        };
    }

    private MainViewModel? Main => (this.FindAncestorOfType<RepoView>()?.DataContext as RepoTabViewModel)?.Shell as MainViewModel;

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.Main is not { } main) return;
        this.Layout.RowDefinitions[CommitFormRow].Height = new GridLength(Math.Clamp(main.Settings.CommitFormHeight, 140, 480));
        this.ApplyListShare(main.Settings.UnstagedListShare);
    }

    // Star rows, not pixels: the lists keep their proportion when the window or the commit form is resized.
    private void ApplyListShare(double share)
    {
        share = double.IsFinite(share) ? Math.Clamp(share, MinListShare, 1 - MinListShare) : 0.5;
        this.Layout.RowDefinitions[UnstagedRow].Height = new GridLength(share, GridUnitType.Star);
        this.Layout.RowDefinitions[StagedRow].Height = new GridLength(1 - share, GridUnitType.Star);
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || this.DataContext is not StagingViewModel { Filter.Length: > 0 } vm) return;
        vm.Filter = "";
        e.Handled = true;
    }
}
