using System.ComponentModel;
using CheeseGit.App.ViewModels;
using CheeseGit.Core.Tests;

namespace CheeseGit.App.Tests;

/// <summary>The create and clone dialogs' target line and path check.</summary>
public class NewRepositoryDialogTests
{
    [Fact]
    public void A_parent_folder_chosen_after_the_url_updates_the_target_line()
    {
        using var parent = TempRepo.EmptyDirectory();
        var dialog = new CloneRepositoryDialogViewModel(null);
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dialog.Url = "https://example.com/team/project.git";
        Assert.Null(dialog.TargetPath);
        changed.Clear();
        dialog.ParentFolder = parent.Path;

        Assert.Contains(nameof(dialog.TargetPath), changed);
        Assert.Equal(Path.Combine(parent.Path, "project"), dialog.TargetPath);
        Assert.True(dialog.PathOk);
    }

    [Fact]
    public void The_folder_git_creates_while_cloning_is_not_reported_as_already_existing()
    {
        using var parent = TempRepo.EmptyDirectory();
        var dialog = new CloneRepositoryDialogViewModel(parent.Path) { Url = "https://example.com/team/project.git" };
        Assert.True(dialog.PathOk);

        dialog.Busy = true;
        // What git does first: the target appears with content.
        Directory.CreateDirectory(Path.Combine(parent.Path, "project", ".git"));
        Assert.Null(dialog.PathError);
        Assert.True(dialog.PathOk);

        // Once the clone is over (failed, dialog still open), the check reads the disk again.
        var changed = new List<string?>();
        dialog.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        dialog.Busy = false;
        Assert.Contains(nameof(dialog.PathError), changed);
        Assert.NotNull(dialog.PathError);
    }
}
