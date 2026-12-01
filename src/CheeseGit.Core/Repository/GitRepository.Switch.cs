using CheeseGit.Core.Git;
using System.Runtime.ExceptionServices;

namespace CheeseGit.Core.Repository;

/// <summary>What happened to local changes around a branch switch (#52).</summary>
/// <param name="LeftChanges">The changes were stashed for the branch that was left.</param>
/// <param name="RestoredChanges">Changes left earlier on the new branch were put back.</param>
/// <param name="WaitingChanges">Changes left on the new branch are still in the stash: the working tree was not clean, or applying them failed.</param>
/// <param name="RestoreFailed">Applying the left changes failed (they stay in the stash).</param>
/// <param name="Brought">How changes brought along fared when git refused to carry them itself.</param>
public sealed record SwitchOutcome(bool LeftChanges, bool RestoredChanges, bool WaitingChanges, bool RestoreFailed, BringOutcome Brought = BringOutcome.Direct)
{
    public static readonly SwitchOutcome Nothing = new(false, false, false, false);
}

/// <summary>Changes brought to the new branch (#52).</summary>
public enum BringOutcome
{
    /// <summary>git switched with them (or there were none).</summary>
    Direct,
    /// <summary>git refused, so they went through the stash and came back cleanly.</summary>
    Merged,
    /// <summary>As <see cref="Merged"/>, but the staged changes did not apply to the new branch: they came back unstaged.</summary>
    MergedUnstaged,
    /// <summary>They came back with conflicts to resolve; the stash entry is kept, as git does.</summary>
    Conflicts,
    /// <summary>They could not (all) be put back; the stash entry keeps them.</summary>
    Kept,
}

/// <summary>Switching branches with local changes: bring them along, or leave them on the branch (#52).</summary>
public sealed partial class GitRepository
{
    /// <summary>The stash message that marks changes left on a branch; git prefixes it with "On &lt;branch&gt;: ".</summary>
    public const string LeftChangesMessage = "CheeseGit: changes left on ";

    /// <summary>The stash message of changes on their way to another branch, kept when they could not all be put back.</summary>
    public const string BroughtChangesMessage = "CheeseGit: changes brought from ";

    /// <summary>
    /// Runs <paramref name="switchOperation"/> (any switch to a branch). With
    /// <paramref name="leaveChanges"/>, local changes (untracked files too) are stashed first, marked
    /// with the branch they were left on; if the switch fails they are put back. After the switch,
    /// changes left earlier on the new branch come back when the working tree is clean.
    /// Without it, the switch runs as git does; when git refuses because the changes touch files the
    /// new branch changes too, they go through the stash instead and are merged into the new branch.
    /// </summary>
    public async Task<SwitchOutcome> SwitchKeepingChangesAsync(bool leaveChanges, Func<CancellationToken, Task> switchOperation, CancellationToken ct = default)
    {
        var from = await this.CurrentBranchAsync(ct);
        var left = false;
        if (leaveChanges && from is not null)
        {
            // Whether a stash was made is read from refs/stash, not from git's "No local changes" message.
            var before = await this.StashTipAsync(ct);
            // Not GIT_LITERAL_PATHSPECS: under it, git 2.56 stores untracked files in the stash but
            // leaves them in the tree, so they would follow the switch and then block the restore.
            // This command takes no pathspecs, so the variable protects nothing here.
            await this.WriteAsync(
                "Leave changes",
                ["stash", "push", "--quiet", "--include-untracked", "--message", LeftChangesMessage + from],
                ct: ct,
                literalPathspecs: false);
            left = await this.StashTipAsync(ct) is { } after && after != before;
        }

        GitException? refused = null;
        try
        {
            await switchOperation(ct);
        }
        catch when (left)
        {
            // Not cancellable: the changes must not stay hidden in the stash.
            await this.TryWriteAsync(["stash", "pop", "--quiet", "--index"], ct: CancellationToken.None);
            throw;
        }
        catch (GitException e) when (!leaveChanges && from is not null)
        {
            refused = e;
        }

        var brought = BringOutcome.Direct;
        if (refused is not null)
        {
            // Whether local changes were in the way is judged from the repository (still on the old
            // branch, with changes), not from git's message. When something else failed, the retry
            // below fails the same way and the changes are put back.
            if (await this.CurrentBranchAsync(ct) != from || !await this.HasLocalChangesAsync(ct)) ExceptionDispatchInfo.Throw(refused);
            brought = await this.BringThroughStashAsync(from!, switchOperation, ct);
        }

        var to = await this.CurrentBranchAsync(ct);
        if (to is null || to == from) return new SwitchOutcome(left, false, false, false, brought);
        var entry = (await this.ListStashesAsync(ct)).FirstOrDefault(s => s.Message.EndsWith(": " + LeftChangesMessage + to, StringComparison.Ordinal));
        if (entry is null) return new SwitchOutcome(left, false, false, false, brought);

        // Restoring over other changes could mix the two or conflict; then they wait in the stash.
        if (await this.HasLocalChangesAsync(ct)) return new SwitchOutcome(left, false, true, false, brought);
        var apply = await this.TryWriteAsync(["stash", "apply", "--quiet", "--index", entry.Ref], ct: ct);
        if (!apply.Success) return new SwitchOutcome(left, false, true, true, brought);
        await this.WriteAsync("Drop stash", ["stash", "drop", "--quiet", entry.Ref], ct: ct);
        return new SwitchOutcome(left, true, false, false, brought);
    }

    /// <summary>
    /// git refuses to switch when local changes touch files that differ on the new branch ("would be
    /// overwritten by checkout"): a user moving a fix to the right branch hit exactly that. Stash
    /// everything (untracked files too, which can block a switch as well), switch, then pop: git
    /// merges the changes into the new branch, leaving conflicts to resolve where they clash.
    /// </summary>
    private async Task<BringOutcome> BringThroughStashAsync(string from, Func<CancellationToken, Task> switchOperation, CancellationToken ct)
    {
        var before = await this.StashTipAsync(ct);
        // Not GIT_LITERAL_PATHSPECS: see the stash in SwitchKeepingChangesAsync.
        await this.WriteAsync(
            "Bring changes",
            ["stash", "push", "--quiet", "--include-untracked", "--message", BroughtChangesMessage + from],
            ct: ct,
            literalPathspecs: false);
        if (await this.StashTipAsync(ct) is not { } stash || stash == before)
        {
            // Nothing was stashed (only ignored changes?): let git report why it refuses.
            await switchOperation(ct);
            return BringOutcome.Direct;
        }

        try
        {
            await switchOperation(ct);
        }
        catch
        {
            await this.TryWriteAsync(["stash", "pop", "--quiet", "--index"], ct: CancellationToken.None);
            throw;
        }

        // From here on not cancellable: the changes are in the stash until this finishes.
        var none = CancellationToken.None;
        if ((await this.TryWriteAsync(["stash", "pop", "--quiet", "--index"], ct: none)).Success) return BringOutcome.Merged;
        if ((await this.ConflictedFilesAsync(none)).Count > 0) return await this.PauseSwitchAsync(stash, from);
        if (await this.HasLocalChangesAsync(none)) return BringOutcome.Kept;
        // --index changes nothing when the staged changes do not apply to the new branch; without it the
        // whole change is merged into the working tree.
        if ((await this.TryWriteAsync(["stash", "pop", "--quiet"], ct: none)).Success) return BringOutcome.MergedUnstaged;
        return (await this.ConflictedFilesAsync(none)).Count > 0 ? await this.PauseSwitchAsync(stash, from) : BringOutcome.Kept;
    }

    /// <summary>
    /// The git-dir file that marks a stash paused on conflicts (brought along a switch, or applied or
    /// popped from the Stash tab): "&lt;kind&gt;\n&lt;stash oid&gt;\n&lt;HEAD oid&gt;\n&lt;detail&gt;\n", the detail being the
    /// branch a switch left, or "clean"/"dirty" for the tracked files before an apply. git keeps no state
    /// for a stash that stops on conflicts, so without it the conflicts were only an alert: a user missed
    /// it and found markers in their files with no way to resolve them or go back.
    /// </summary>
    public const string StashStateFile = "CHEESEGIT_STASH";

    private const string Clean = "clean";

    private async Task<BringOutcome> PauseSwitchAsync(string stash, string from)
    {
        await this.PauseStashAsync("switch", stash, from);
        return BringOutcome.Conflicts;
    }

    private async Task PauseStashAsync(string kind, string stash, string detail)
    {
        var none = CancellationToken.None;
        var head = await this.ResolveAsync("HEAD", none);
        await File.WriteAllTextAsync(await this.GitPathAsync(StashStateFile, none), $"{kind}\n{stash}\n{head?.ToHex()}\n{detail}\n", none);
    }

    /// <summary>A stash paused on conflicts: what put it there, its entry and the state file's detail.</summary>
    private sealed record PausedStash(string Kind, Oid Stash, string Message, string Detail, string StatePath)
    {
        public OperationKind Operation => this.Kind == "switch" ? OperationKind.Switch : OperationKind.StashApply;

        public bool CanAbort => this.Kind == "switch" || this.Detail == Clean;
    }

    /// <summary>
    /// The stash paused on conflicts, judged from the repository: the state file, with its stash entry
    /// still there and HEAD where it was. A commit or a switch made since (in a terminal too) ends it, and
    /// so does dropping the entry. An apply also ends once no conflicts are left (unless
    /// <paramref name="finishing"/>): its entry stays either way, so resolving in a terminal finishes it.
    /// A switch waits for Complete, which drops the copy of the changes it kept.
    /// </summary>
    private async Task<PausedStash?> PausedStashAsync(CancellationToken ct, bool finishing = false)
    {
        var path = await this.GitPathAsync(StashStateFile, ct);
        if (!File.Exists(path)) return null;
        string[] lines;
        try
        {
            lines = (await File.ReadAllTextAsync(path, ct)).Split('\n');
        }
        catch (IOException)
        {
            return null;
        }
        if (lines.Length < 4 || lines[0] is not ("switch" or "apply" or "pop")) return null;
        if (!Oid.TryParseHex(lines[1].Trim(), out var stash) || !Oid.TryParseHex(lines[2].Trim(), out var head)) return null;
        var detail = lines[3].TrimEnd('\r');
        if (detail.Length == 0 || await this.ResolveAsync("HEAD", ct) != head) return null;
        if ((await this.ListStashesAsync(ct)).FirstOrDefault(e => e.Oid == stash) is not { } entry) return null;
        if (lines[0] != "switch" && !finishing && (await this.ConflictedFilesAsync(ct)).Count == 0) return null;
        return new PausedStash(lines[0], stash, entry.Message, detail, path);
    }

    /// <summary>The paused switch or stash apply, for <see cref="OperationStateAsync"/>; null when none is.</summary>
    private async Task<OperationState?> PausedStashStateAsync(CancellationToken ct)
    {
        if (await this.PausedStashAsync(ct) is not { } paused) return null;
        var incoming = paused.Operation == OperationKind.Switch ? paused.Detail : paused.Message;
        return new OperationState(paused.Operation, incoming, (await this.ConflictedFilesAsync(ct)).Count) { CanAbort = paused.CanAbort };
    }

    private async Task<PausedStash> RequirePausedAsync(OperationKind kind, CancellationToken ct) =>
        await this.PausedStashAsync(ct, finishing: true) is { } paused && paused.Operation == kind
            ? paused
            : throw new GitOperationException(GitErrorCode.NotInProgress, kind == OperationKind.Switch ? "No switch is in progress." : "No stash apply is in progress.");

    /// <summary>
    /// Finishes a switch or stash apply paused on conflicts once none are left: the changes stay as
    /// resolved. The copy a switch kept in the stash is dropped, and so is a popped entry (git keeps it
    /// on conflicts); an applied one stays, as applying means.
    /// </summary>
    public async Task CompletePausedStashAsync(OperationKind kind, CancellationToken ct = default)
    {
        var paused = await this.RequirePausedAsync(kind, ct);
        if ((await this.ConflictedFilesAsync(ct)).Count > 0) throw new GitOperationException(GitErrorCode.UnresolvedConflicts, "Resolve every conflicted file first.");
        if (paused.Kind != "apply" && (await this.ListStashesAsync(ct)).FirstOrDefault(e => e.Oid == paused.Stash) is { } entry)
        {
            await this.WriteAsync("Drop stash", ["stash", "drop", "--quiet", $"stash@{{{entry.Index}}}"], ct: ct);
        }
        File.Delete(paused.StatePath);
    }

    /// <summary>
    /// Undoes a switch or stash apply paused on conflicts. The working tree goes back to HEAD (untracked
    /// files the stash brought are removed, or they would block applying it again); the entry is still
    /// there, as git keeps it on conflicts. A switch then checks the branch it left out again and pops
    /// the entry there: it was made on that commit, so it applies as it was, staged changes included.
    /// An apply can only be undone when the tracked files had no changes before it: resetting would
    /// throw those away too.
    /// </summary>
    public async Task AbortPausedStashAsync(OperationKind kind, CancellationToken ct = default)
    {
        var paused = await this.RequirePausedAsync(kind, ct);
        if (!paused.CanAbort) throw new GitOperationException(GitErrorCode.Unsupported, "The stash was applied over other changes, so it cannot be undone: resolve the conflicts instead.");
        var stash = paused.Stash.ToHex();
        var untracked = new List<GitPath>();
        if ((await this.TryReadAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", stash + "^3^{tree}"], ct: ct)).Success)
        {
            var tree = await this.ReadAsync("List stashed untracked files", ["ls-tree", "-r", "-z", "--name-only", "--full-tree", "--end-of-options", stash + "^3"], ct: ct);
            var records = new Records(tree.Stdout, 0);
            while (records.Next(out var record)) untracked.Add(GitPath.FromBytes(record));
        }

        // From here on not cancellable: the tree is half way back.
        var none = CancellationToken.None;
        await this.WriteAsync(kind == OperationKind.Switch ? "Abort switch" : "Abort stash apply", ["reset", "--hard", "-q", "HEAD"], ct: none);
        if (untracked.Count > 0)
        {
            // Only files HEAD does not track are the stash's; reset restored the others. ls-files takes no
            // pathspecs on stdin, so the whole index is listed once and only these paths looked up.
            var tracked = await this.ReadAsync("List tracked files", ["ls-files", "-z"], ct: none);
            var remove = untracked.ToHashSet();
            var records = new Records(tracked.Stdout, 0);
            while (records.Next(out var record) && remove.Count > 0) remove.Remove(GitPath.FromBytes(record));
            foreach (var path in remove)
            {
                var full = path.ToFullPath(this.Root);
                if (File.Exists(full)) File.Delete(full);
            }
        }
        File.Delete(paused.StatePath);
        if (kind != OperationKind.Switch) return;
        await this.SwitchBranchAsync(paused.Detail, none);
        var entry = (await this.ListStashesAsync(none)).First(e => e.Oid == paused.Stash);
        (await this.TryWriteAsync(["stash", "pop", "--quiet", "--index", $"stash@{{{entry.Index}}}"], ct: none))
            .EnsureSuccess($"Put the changes back on {paused.Detail} (they are kept in the stash)");
    }

    /// <summary>Staged or unstaged changes to tracked files (untracked ones survive an undo).</summary>
    private async Task<bool> HasTrackedChangesAsync(CancellationToken ct)
    {
        var status = await this.ReadAsync("Read status", ["status", "--porcelain=v2", "-z", "--untracked-files=no", "--ignored=no"], ct: ct);
        return HasEntries(status.Stdout);
    }

    /// <summary>Tracked or untracked changes in the working tree or index (ignored files do not count).</summary>
    private async Task<bool> HasLocalChangesAsync(CancellationToken ct)
    {
        var status = await this.ReadAsync("Read status", ["status", "--porcelain=v2", "-z", "--untracked-files=all", "--ignored=no"], ct: ct);
        return HasEntries(status.Stdout);
    }

    /// <summary>Porcelain v2 records other than "# ..." headers (status.showStash=true adds "# stash N").</summary>
    private static bool HasEntries(byte[] porcelain)
    {
        var records = new Records(porcelain, 0);
        while (records.Next(out var record))
        {
            if (record.Length > 0 && record[0] != (byte)'#') return true;
        }
        return false;
    }

    private async Task<string?> StashTipAsync(CancellationToken ct)
    {
        var tip = await this.TryReadAsync(["rev-parse", "--quiet", "--verify", "refs/stash"], ct: ct);
        return tip.Success ? tip.StdoutText.Trim() : null;
    }
}
