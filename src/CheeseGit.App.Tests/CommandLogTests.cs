using CheeseGit.App.ViewModels;

namespace CheeseGit.App.Tests;

public class CommandLogTests
{
    private static CommandCall Call(string command, DateTimeOffset started, int ms) =>
        new(command.Split(' '), command, 0, started, TimeSpan.FromMilliseconds(ms), "");

    /// <summary>A report showed "Refresh ×9" with one fast run; the slow runs were the story.</summary>
    [Fact]
    public void A_folded_row_keeps_its_slowest_earlier_run()
    {
        var t0 = DateTimeOffset.Now;
        var entry = new OperationEntry(1, "Refresh", "repo", background: true, t0);
        entry.Add(Call("status --slow", t0, 11_000));
        entry.Repeat(2, t0.AddSeconds(20));
        entry.Add(Call("status --medium", t0.AddSeconds(20), 2_000));
        entry.Repeat(3, t0.AddSeconds(30));
        entry.Add(Call("status --fast", t0.AddSeconds(30), 200));

        Assert.Equal(["status --fast"], entry.Calls.Select(c => c.CommandLine));
        Assert.Contains("slowest run 11 s", entry.Summary);
        var text = entry.ToExportText();
        Assert.Contains("$ status --fast", text);
        Assert.Contains("slowest earlier run", text);
        Assert.Contains("$ status --slow", text);
        Assert.DoesNotContain("--medium", text);
    }

    [Fact]
    public void A_latest_run_that_is_the_slowest_needs_no_second_listing()
    {
        var t0 = DateTimeOffset.Now;
        var entry = new OperationEntry(1, "Refresh", "repo", background: true, t0);
        entry.Add(Call("status --fast", t0, 200));
        entry.Repeat(2, t0.AddSeconds(5));
        entry.Add(Call("status --slow", t0.AddSeconds(5), 3_000));

        Assert.DoesNotContain("slowest", entry.Summary);
        Assert.DoesNotContain("slowest", entry.ToExportText());
    }
}
