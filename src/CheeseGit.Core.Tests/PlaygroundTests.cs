using CheeseGit.Core.Git;
using CheeseGit.Core.Repository;
using CheeseGit.Fixtures;

namespace CheeseGit.Core.Tests;

/// <summary>
/// The playground is for trying flows by hand, so each scenario its guide promises
/// (<see cref="FixtureGenerator.PlaygroundGuide"/>) is checked here: a playground whose
/// "conflict" branch merges cleanly would only waste the time of whoever tries it.
/// </summary>
public class PlaygroundTests
{
    [Fact]
    public async Task Working_tree_refs_and_stashes_are_as_the_guide_says()
    {
        using var dir = TempRepo.EmptyDirectory();
        using var git = await OpenAsync(dir);
        var status = await git.StatusAsync();

        string[] Paths(IEnumerable<FileChange> changes) => [.. changes.Select(c => c.Path.ToString()).Order(StringComparer.Ordinal)];
        Assert.Contains("README.md", Paths(status.Staged));
        Assert.Contains("src/Cheese.cs", Paths(status.Staged));
        Assert.Equal(
            ["assets/logo.png", "docs/guide.md", "scripts/build.cmd", "src/Catalog.cs", "src/Cheese.cs", "src/Shop.cs"],
            Paths(status.Unstaged.Where(c => c.Status != FileStatus.Untracked)));
        if (!TestEnvironment.Has("status.renames=false")) Assert.Contains(status.Staged, c => c.Status == FileStatus.Renamed && c.Path.ToString() == "src/Util/Helpers.cs");
        if (!TestEnvironment.Has("status.showUntrackedFiles=no")) Assert.Contains(status.Unstaged, c => c.Path.ToString() == "assets/mascot.png");
        Assert.Equal(5, (await git.DiffFileAsync(GitPath.FromString("src/Catalog.cs"), DiffArea.Unstaged)).Hunks.Count);

        Assert.Equal((1, 2), (status.Branch.Ahead, status.Branch.Behind));
        var branches = await AheadBehindAsync(dir, git);
        Assert.Equal("1 0", branches["feature/tasting-notes"]);
        Assert.Equal("0 2", branches["release/0.1"]);
        Assert.Equal("0 0", branches["feature/inventory"]);
        Assert.Equal("", branches["feature/gift-cards"]);
        var refs = (await git.ListRefsAsync()).Select(r => r.FullName).ToHashSet();
        Assert.Contains("refs/remotes/origin/feature/loyalty-cards", refs);
        Assert.DoesNotContain("refs/heads/feature/loyalty-cards", refs);
        Assert.Contains("refs/tags/v0.1.0", refs);
        Assert.Contains("refs/tags/v0.2.0-beta", refs);

        Assert.Equal(["Discount codes", "Try banker's rounding"], (await git.ListStashesAsync()).Select(s => s.Message.Split(": ", 2)[^1]));
    }

    [Fact]
    public async Task Merges_conflict_or_not_as_the_branches_are_named()
    {
        using var dir = TempRepo.EmptyDirectory();
        using var git = await OpenAsync(dir);
        // git refuses to merge with staged changes, as the guide warns.
        await dir.Git.RunAsync(git.Root, ["reset", "-q"], GitAccess.Write);

        var one = Assert.IsType<MergeResult.Conflict>(await git.MergeAsync("conflict/one-file"));
        Assert.Equal(["src/Pricing.cs"], one.Info.ConflictedFiles.Select(p => p.ToString()));
        await git.MergeAbortAsync();

        var every = Assert.IsType<MergeResult.Conflict>(await git.MergeAsync("conflict/every-kind"));
        Assert.Equal(["assets/banner.png", "docs/faq.md", "src/Config.cs", "src/Inventory.cs"], every.Info.ConflictedFiles.Select(p => p.ToString()).Order(StringComparer.Ordinal));
        await git.MergeAbortAsync();

        Assert.True(await git.PullAsync("origin") == false, "the pull merges without conflicts");
        Assert.IsType<MergeResult.Success>(await git.MergeAsync("feature/gift-cards"));
    }

    [Fact]
    public async Task Revert_conflicts_and_cherry_picks_apply()
    {
        using var dir = TempRepo.EmptyDirectory();
        using var git = await OpenAsync(dir);
        await dir.Git.RunAsync(git.Root, ["reset", "-q"], GitAccess.Write);

        var raise = await CommitWithSubjectAsync(dir, git, "Raise prices by 10%");
        Assert.IsType<RevertResult.Conflict>(await git.RevertAsync(raise));
        await git.RevertAbortAsync();

        var picks = (await dir.Git.RunAsync(git.Root, ["rev-list", "--reverse", "main..feature/tasting-notes"])).StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Oid.ParseHex).ToList();
        Assert.Equal(new CherryPickResult.Success(2), await git.CherryPickAsync(picks, "main", createBranch: false));
    }

    [Fact]
    public async Task One_stash_applies_and_the_other_conflicts()
    {
        using var dir = TempRepo.EmptyDirectory();
        using var git = await OpenAsync(dir);
        Assert.Equal(StashApplyResult.Applied, await git.StashApplyAsync(0));
        Assert.True(File.Exists(Path.Combine(git.Root, "src", "Discounts.cs")));
        Assert.Equal(StashApplyResult.Conflicts, await git.StashApplyAsync(1));
        Assert.Equal(["src/Pricing.cs"], (await git.ConflictedFilesAsync()).Select(p => p.ToString()));
    }

    [Fact]
    public async Task Bringing_the_changes_to_the_switch_branch_conflicts()
    {
        using var dir = TempRepo.EmptyDirectory();
        using var git = await OpenAsync(dir);
        var outcome = await git.SwitchKeepingChangesAsync(false, ct => git.SwitchBranchAsync("conflict/on-switch", ct));
        Assert.Equal(BringOutcome.Conflicts, outcome.Brought);
        Assert.Equal(["src/Shop.cs"], (await git.ConflictedFilesAsync()).Select(p => p.ToString()));
    }

    private static async Task<GitRepository> OpenAsync(TempRepo dir)
    {
        var fixture = await FixtureGenerator.CreateAsync(FixtureKind.Playground, dir.Path);
        return await GitRepository.OpenAsync(fixture.Path, dir.Git);
    }

    /// <summary>Branch → "ahead behind" against its upstream, or "" without one.</summary>
    private static async Task<Dictionary<string, string>> AheadBehindAsync(TempRepo dir, GitRepository git)
    {
        var output = await dir.Git.RunAsync(git.Root, ["for-each-ref", "--format=%(refname:short)%00%(upstream:track,nobracket)%00%(upstream)", "refs/heads/"]);
        var result = new Dictionary<string, string>();
        foreach (var line in output.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\0');
            if (parts[2].Length == 0)
            {
                result[parts[0]] = "";
                continue;
            }
            int Count(string word) => parts[1].Split(", ").FirstOrDefault(p => p.StartsWith(word, StringComparison.Ordinal)) is { } p ? int.Parse(p[(word.Length + 1)..]) : 0;
            result[parts[0]] = $"{Count("ahead")} {Count("behind")}";
        }
        return result;
    }

    private static async Task<Oid> CommitWithSubjectAsync(TempRepo dir, GitRepository git, string subject)
    {
        var log = await dir.Git.RunAsync(git.Root, ["log", "--format=%H%x00%s", "main"]);
        return Oid.ParseHex(log.StdoutText.Split('\n').Select(l => l.Split('\0')).First(p => p.Length == 2 && p[1] == subject)[0]);
    }
}
