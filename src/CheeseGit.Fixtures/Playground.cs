using System.Text;

namespace CheeseGit.Fixtures;

/// <summary>
/// A small, made-up project with a bit of everything, to try the app's flows by hand
/// (<c>./playground.sh</c>). Every scenario in <see cref="Guide"/> is checked by
/// <c>PlaygroundTests</c>, so the guide stays true.
/// </summary>
/// <remarks>
/// Files that the conflict branches, the pull and the stashes touch are kept clean in the
/// working tree, so those flows are not blocked by local changes in the same files. git
/// refuses merges, reverts, cherry-picks and pulls while anything is staged, though: commit or
/// stash the staged changes first.
/// </remarks>
internal static class Playground
{
    public const string Guide = """
        CheeseGit playground: a made-up "cheese shop" project with a bit of everything.

        Working tree (on main):
          staged      README.md (modified), src/Helpers.cs -> src/Util/Helpers.cs (renamed)
          both        src/Cheese.cs (a staged and an unstaged hunk)
          unstaged    src/Shop.cs, src/Catalog.cs (5 hunks), docs/guide.md (deleted),
                      assets/logo.png (image, resized), scripts/build.cmd (CRLF -> LF on one line)
          untracked   notes/todo.md, assets/mascot.png
        git refuses merge, revert, cherry-pick and pull while anything is staged: commit or stash first.

        Branches:
          feature/gift-cards     merges cleanly; not on origin (Publish)
          conflict/one-file      merge conflicts in src/Pricing.cs
          conflict/every-kind    merge conflicts: content (src/Inventory.cs), modify/delete (docs/faq.md),
                                 add/add (src/Config.cs), binary (assets/banner.png)
          conflict/on-switch     switching with "Bring changes" conflicts on src/Shop.cs
          feature/tasting-notes  unmerged, 1 ahead of origin (Push); its commits cherry-pick cleanly
          feature/inventory      merged into main; fix/rounding was merged and deleted
          release/0.1            2 behind origin (Pull, fast-forward)
          main                   1 ahead, 2 behind origin (Pull merges; Push is rejected)
          origin/feature/loyalty-cards   remote only (creates a tracking branch)
        Tags: v0.1.0 (annotated), v0.2.0-beta (lightweight).

        History: reverting "Raise prices by 10%" conflicts; feature/inventory renamed Stock.cs.

        Stashes:
          stash@{0}  "Discount codes": a change and an untracked file, applies cleanly
          stash@{1}  "Try banker's rounding" (made on conflict/one-file): conflicts on apply

        Remote: origin is the bare repository next to the working tree (no credentials).
        """;

    private const string Main = "refs/heads/main";

    /// <summary>Commits that exist only on origin, pushed there and then removed from the repository.</summary>
    private const string OriginOnly = "refs/playground/";

    public static async Task<string> CreateAsync(FixtureGenerator.FixtureGit git, string directory, CancellationToken ct)
    {
        // Not "repo" as the other fixtures: the folder name is the app's tab title.
        var repo = Path.Combine(directory, "cheese-shop");
        var w = new FastImportWriter();

        var c1 = w.Commit(Main, "Initial commit", [
            T("README.md", Readme(running: false)),
            T(".gitignore", "bin/\nobj/\n*.log\n"),
            T("src/Shop.cs", Shop("Welcome to the cheese shop!")),
            T("src/Cheese.cs", Cheese(blue: false, describe: "milk, aged")),
            T("src/Pricing.cs", Pricing(MarkupConst("1.00m"), RoundTo2)),
            T("src/Stock.cs", Stock),
            T("src/Helpers.cs", Helpers),
            T("src/Catalog.cs", Catalog(edited: false)),
            T("docs/guide.md", "# Guide\n\nRun the shop with `dotnet run`. It prints the catalog with prices per 100 g.\n"),
            T("docs/faq.md", Faq(updated: false)),
            T("assets/logo.png", Logo(32, Gold)),
            T("assets/banner.png", Banner(Gold)),
            FileOp.Write("scripts/build.cmd", "@echo off\r\nrem Build the shop\r\ndotnet build -c Release\r\ndotnet test\r\n"),
            T("CHANGELOG.md", "# Changelog\n\n## Unreleased\n\n- The shop opens.\n"),
        ]);
        var c2 = w.Commit(Main, "Describe the project in the README", [T("README.md", Readme(running: false) + "\nPrices include a markup and are rounded for the till.\n")], c1);

        var i1 = w.Commit("refs/heads/feature/inventory", "Rename Stock to Inventory", [FileOp.Delete("src/Stock.cs"), T("src/Inventory.cs", Inventory(remove: null, low: false, add: AddPlain))], c2);
        var i2 = w.Commit("refs/heads/feature/inventory", "Take cheese out of the inventory", [T("src/Inventory.cs", Inventory(RemoveClamped, low: false, add: AddPlain))], i1);
        var i3 = w.Commit("refs/heads/feature/inventory", "Warn when a cheese runs low", [T("src/Inventory.cs", Inventory(RemoveClamped, low: true, add: AddPlain))], i2);

        var c3 = w.Commit(Main, "Raise prices by 10%", [T("src/Pricing.cs", Pricing(MarkupConst("1.10m"), RoundTo2))], c2);
        var m1 = w.Commit(Main, "Merge branch 'feature/inventory'", [], c3, i3);
        w.AnnotatedTag("v0.1.0", m1, "First release");

        var f1 = w.Commit("refs/heads/fix/rounding", "Round prices to 5 cents", [T("src/Pricing.cs", Pricing(MarkupConst("1.10m"), RoundTo5))], m1);
        var m2 = w.Commit(Main, "Merge branch 'fix/rounding'", [], m1, f1);
        var c4 = w.Commit(Main, "Make the markup configurable", [T("src/Pricing.cs", Pricing(MarkupProperty, RoundTo5))], m2);

        var t1 = w.Commit("refs/heads/feature/tasting-notes", "Add tasting notes", [T("src/TastingNotes.cs", TastingNotes(pairing: false))], c4);
        w.Commit("refs/heads/feature/tasting-notes", "Pair cheeses with wine", [T("src/TastingNotes.cs", TastingNotes(pairing: true)), T("docs/pairing.md", "# Pairing\n\nAged cheeses go with red wine, fresh ones with white.\n")], t1);
        w.Ref(OriginOnly + "feature/tasting-notes", t1);

        w.Commit("refs/heads/conflict/one-file", "Round prices to 10 cents", [T("src/Pricing.cs", Pricing(MarkupProperty, RoundTo10))], c4);
        var c5 = w.Commit(Main, "Round halves away from zero", [T("src/Pricing.cs", Pricing(MarkupProperty, RoundAwayFromZero))], c4);
        w.Ref("refs/tags/v0.2.0-beta", c5);

        w.Commit("refs/heads/conflict/on-switch", "Greet customers by name", [T("src/Shop.cs", Shop("Welcome back, {Environment.UserName}!"))], c5);

        var g1 = w.Commit("refs/heads/feature/gift-cards", "Add gift cards", [T("src/GiftCards.cs", GiftCards)], c5);
        w.Commit("refs/heads/feature/gift-cards", "Document gift cards", [T("docs/gift-cards.md", "# Gift cards\n\nA gift card holds a balance that pays for cheese.\n")], g1);

        w.Commit("refs/heads/conflict/every-kind", "Rework the inventory, config and docs", [
            T("src/Inventory.cs", Inventory(RemoveThrowing, low: true, add: AddPlain)),
            FileOp.Delete("docs/faq.md"),
            T("src/Config.cs", Config("Settings.json")),
            T("assets/banner.png", Banner(Blue)),
            T(".gitignore", "bin/\nobj/\n*.log\n.vs/\n"),
        ], c5);
        var c6 = w.Commit(Main, "Update the FAQ, banner and inventory", [
            T("src/Inventory.cs", Inventory(RemoveReturning, low: true, add: AddPlain)),
            T("docs/faq.md", Faq(updated: true)),
            T("src/Config.cs", Config("shop.config")),
            T("assets/banner.png", Banner(Red)),
        ], c5);

        var o1 = w.Commit(OriginOnly + "main", "Add contributing notes", [T("docs/contributing.md", "# Contributing\n\nOpen a pull request against main.\n")], c6);
        w.Commit(OriginOnly + "main", "Add an editorconfig", [T(".editorconfig", "root = true\n\n[*.cs]\nindent_size = 4\n")], o1);
        w.Commit(OriginOnly + "feature/loyalty-cards", "Add loyalty cards", [T("src/LoyaltyCards.cs", LoyaltyCards)], c6);
        w.Commit(Main, "Note gift cards in the changelog", [T("CHANGELOG.md", "# Changelog\n\n## Unreleased\n\n- The shop opens.\n- Gift cards are coming.\n")], c6);

        w.Ref("refs/heads/release/0.1", m1);
        var r1 = w.Commit(OriginOnly + "release/0.1", "Backport rounding to 5 cents", [T("src/Pricing.cs", Pricing(MarkupConst("1.10m"), RoundTo5))], m1);
        w.Commit(OriginOnly + "release/0.1", "Release 0.1.1", [T("CHANGELOG.md", "# Changelog\n\n## 0.1.1\n\n- Prices are rounded to 5 cents.\n")], r1);

        await git.ImportAsync(repo, w, ct);
        // Merged and deleted, so the graph's tooltip says "Merged into main" for its line.
        await git.RunAsync(repo, ["update-ref", "-d", "refs/heads/fix/rounding"], ct);
        await SetUpOriginAsync(git, directory, repo, ct);
        await StashAsync(git, repo, ct);
        await DirtyWorkingTreeAsync(git, repo, ct);
        await File.WriteAllTextAsync(Path.Combine(directory, "PLAYGROUND.txt"), Guide.ReplaceLineEndings("\n"), ct);
        return repo;
    }

    private static async Task SetUpOriginAsync(FixtureGenerator.FixtureGit git, string directory, string repo, CancellationToken ct)
    {
        var origin = Path.Combine(directory, "origin.git");
        await git.RunAsync(directory, ["init", "-q", "--bare", "-b", "main", "--", origin], ct);
        string[] branches = ["main", "feature/tasting-notes", "feature/loyalty-cards", "release/0.1"];
        await git.RunAsync(repo, [
            "push", "-q", "--", origin,
            "refs/heads/feature/inventory:refs/heads/feature/inventory",
            "refs/tags/v0.1.0:refs/tags/v0.1.0",
            .. branches.Select(b => $"{OriginOnly}{b}:refs/heads/{b}"),
        ], ct);
        await git.RunAsync(repo, ["update-ref", "--stdin"], ct, Encoding.UTF8.GetBytes(string.Concat(branches.Select(b => $"delete {OriginOnly}{b}\n"))));
        await git.RunAsync(repo, ["remote", "add", "origin", origin], ct);
        await git.RunAsync(repo, ["fetch", "-q", "origin"], ct);
        await git.RunAsync(repo, ["remote", "set-head", "origin", "main"], ct);
        foreach (var b in (string[])["main", "feature/tasting-notes", "feature/inventory", "release/0.1"])
        {
            await git.RunAsync(repo, ["branch", "-q", $"--set-upstream-to=origin/{b}", b], ct);
        }
    }

    private static async Task StashAsync(FixtureGenerator.FixtureGit git, string repo, CancellationToken ct)
    {
        // Made on a branch whose rounding main changed differently, so applying it on main conflicts.
        await git.RunAsync(repo, ["switch", "-q", "conflict/one-file"], ct);
        await Write(repo, "src/Pricing.cs", Pricing(MarkupProperty, RoundBankers), ct);
        await git.RunAsync(repo, ["stash", "push", "-q", "-m", "Try banker's rounding"], ct);
        await git.RunAsync(repo, ["switch", "-q", "main"], ct);

        await Write(repo, "src/Inventory.cs", Inventory(RemoveReturning, low: true, add: AddWithDiscount), ct);
        await Write(repo, "src/Discounts.cs", Discounts, ct);
        // No pathspecs; under GIT_LITERAL_PATHSPECS, stash -u leaves untracked files in the tree.
        await git.RunAsync(repo, ["stash", "push", "-q", "-u", "-m", "Discount codes"], ct, literalPathspecs: false);
    }

    private static async Task DirtyWorkingTreeAsync(FixtureGenerator.FixtureGit git, string repo, CancellationToken ct)
    {
        await Write(repo, "README.md", Readme(running: true) + "\nPrices include a markup and are rounded for the till.\n", ct);
        await git.RunAsync(repo, ["add", "--", "README.md"], ct);
        Directory.CreateDirectory(Path.Combine(repo, "src", "Util"));
        await git.RunAsync(repo, ["mv", "--", "src/Helpers.cs", "src/Util/Helpers.cs"], ct);

        await Write(repo, "src/Cheese.cs", Cheese(blue: true, describe: "milk, aged"), ct);
        await git.RunAsync(repo, ["add", "--", "src/Cheese.cs"], ct);
        await Write(repo, "src/Cheese.cs", Cheese(blue: true, describe: "milk, matured for"), ct);

        await Write(repo, "src/Shop.cs", Shop("Welcome to the cheese shop! Today's special: Comté."), ct);
        await Write(repo, "src/Catalog.cs", Catalog(edited: true), ct);
        File.Delete(Path.Combine(repo, "docs", "guide.md"));
        await File.WriteAllBytesAsync(Path.Combine(repo, "assets", "logo.png"), Logo(48, Red), ct);
        await Write(repo, "scripts/build.cmd", "@echo off\r\nrem Build and test the shop\ndotnet build -c Release\r\ndotnet test\r\n", ct, keepLineEndings: true);

        await Write(repo, "notes/todo.md", "- Sell cheese by the wheel\n- Open on Sundays\n", ct);
        await File.WriteAllBytesAsync(Path.Combine(repo, "assets", "mascot.png"), Logo(24, Blue), ct);
    }

    /// <summary>A text file with LF endings: raw strings take the source file's, which differ in a Windows checkout.</summary>
    private static FileOp T(string path, string content) => FileOp.Write(path, content.ReplaceLineEndings("\n"));

    private static FileOp T(string path, byte[] content) => FileOp.Write(path, content);

    private static Task Write(string repo, string path, string content, CancellationToken ct, bool keepLineEndings = false)
    {
        var full = Path.Combine(repo, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        return File.WriteAllBytesAsync(full, Encoding.UTF8.GetBytes(keepLineEndings ? content : content.ReplaceLineEndings("\n")), ct);
    }

    // ── Images ────────────────────────────────────────────────────────

    private static readonly (byte, byte, byte) Gold = (0xF2, 0xC1, 0x4E);
    private static readonly (byte, byte, byte) Red = (0xD9, 0x4F, 0x3D);
    private static readonly (byte, byte, byte) Blue = (0x3D, 0x7E, 0xD9);

    /// <summary>A cheese wedge with holes on a transparent background.</summary>
    private static byte[] Logo(int size, (byte R, byte G, byte B) color) => TinyPng.Encode(size, size, (x, y) =>
    {
        var inWedge = y >= size / 4 && x >= size / 8 && x < size - (size / 8) && y < size - (size / 8) && x - (size / 8) <= (y - (size / 4)) * 2;
        var hole = ((x - (size / 2)) * (x - (size / 2))) + ((y - (size * 2 / 3)) * (y - (size * 2 / 3))) < size * size / 64;
        return inWedge && !hole ? (color.R, color.G, color.B, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)0);
    });

    private static byte[] Banner((byte R, byte G, byte B) color) => TinyPng.Encode(96, 24, (x, y) =>
        (x / 8 + y / 8) % 2 == 0 ? (color.R, color.G, color.B, (byte)255) : ((byte)0xFA, (byte)0xF3, (byte)0xE0, (byte)255));

    // ── Sources ───────────────────────────────────────────────────────

    private static string Readme(bool running) => "# Cheese Shop\n\nA small shop that sells cheese by weight.\n" +
        (running ? "\n## Running\n\n```sh\ndotnet run --project src\n```\n" : "");

    private static string Shop(string welcome) => $$"""
        namespace CheeseShop;

        public static class Shop
        {
            public static void Main()
            {
                Console.WriteLine($"{{welcome}}");
                foreach (var cheese in Catalog.All)
                {
                    Console.WriteLine($"  {cheese.Describe()}: {cheese.PriceFor(100)} per 100 g");
                }
            }
        }

        """;

    private static string Cheese(bool blue, string describe) => $$"""
        namespace CheeseShop;

        /// <summary>A cheese on the shop's shelves.</summary>
        public sealed record Cheese(string Name, string Country, Milk Milk, int AgedMonths, decimal PricePerKg)
        {
            public bool IsAged => this.AgedMonths >= 12;
        {{(blue ? "\n    public bool IsBlue { get; init; }\n" : "")}}
            public string Label => $"{this.Name} ({this.Country})";
        }

        public enum Milk
        {
            Cow,
            Goat,
            Sheep,
            Buffalo,
        }

        public static class CheeseExtensions
        {
            public static decimal PriceFor(this Cheese cheese, decimal grams) =>
                Pricing.Round(cheese.PricePerKg * grams / 1000m * Pricing.Markup);

            public static string Describe(this Cheese cheese) =>
                $"{cheese.Label}: {cheese.Milk.ToString().ToLowerInvariant()} {{describe}} {cheese.AgedMonths} months";
        }

        """;

    private static string MarkupConst(string value) => $"    public const decimal Markup = {value};";

    private const string MarkupProperty = "    public static decimal Markup { get; set; } = 1.10m;";

    private const string RoundTo2 = "        return Math.Round(price, 2);";
    private const string RoundTo5 = "        // To 5 cents: nobody wants 1 cent coins.\n        return Math.Round(price * 20m) / 20m;";
    private const string RoundTo10 = "        // To 10 cents.\n        return Math.Round(price * 10m) / 10m;";
    private const string RoundAwayFromZero = "        // To 5 cents, halves away from zero.\n        return Math.Round(price * 20m, MidpointRounding.AwayFromZero) / 20m;";
    private const string RoundBankers = "        // Banker's rounding to 10 cents.\n        return Math.Round(price * 10m, MidpointRounding.ToEven) / 10m;";

    private static string Pricing(string markup, string round) =>
        $"namespace CheeseShop;\n\npublic static class Pricing\n{{\n{markup}\n\n    public const decimal VatRate = 0.20m;\n\n" +
        $"    public static decimal WithVat(decimal net) => net * (1 + VatRate);\n\n    public static decimal Round(decimal price)\n    {{\n{round}\n    }}\n}}\n";

    private const string Stock = """
        namespace CheeseShop;

        /// <summary>Grams of each cheese in the shop.</summary>
        public sealed class Stock
        {
            private readonly Dictionary<string, int> grams = new();

            public int this[string cheese] => this.grams.GetValueOrDefault(cheese);

            public void Add(string cheese, int grams) => this.grams[cheese] = this[cheese] + grams;
        }

        """;

    private const string AddPlain = "    public void Add(string cheese, int grams) => this.grams[cheese] = this[cheese] + grams;";
    private const string AddWithDiscount = "    public void Add(string cheese, int grams, string? discountCode = null) =>\n        this.grams[cheese] = this[cheese] + Discounts.Bonus(grams, discountCode);";
    private const string RemoveClamped = "    public void Remove(string cheese, int grams) =>\n        this.grams[cheese] = Math.Max(0, this[cheese] - grams);";
    private const string RemoveThrowing = "    public void Remove(string cheese, int grams) =>\n        this.grams[cheese] = this[cheese] >= grams ? this[cheese] - grams : throw new InvalidOperationException($\"Not enough {cheese}\");";
    private const string RemoveReturning = "    public bool Remove(string cheese, int grams)\n    {\n        if (this[cheese] < grams) return false;\n        this.grams[cheese] -= grams;\n        return true;\n    }";

    private static string Inventory(string? remove, bool low, string add) =>
        "namespace CheeseShop;\n\n/// <summary>Grams of each cheese in the shop.</summary>\npublic sealed class Inventory\n{\n" +
        "    private readonly Dictionary<string, int> grams = new();\n\n" +
        "    public int this[string cheese] => this.grams.GetValueOrDefault(cheese);\n\n" +
        $"{add}\n" +
        (remove is null ? "" : $"\n{remove}\n") +
        (low ? "\n    public IEnumerable<string> RunningLow(int threshold = 500) =>\n        this.grams.Where(g => g.Value < threshold).Select(g => g.Key);\n" : "") +
        "}\n";

    private const string Helpers = """
        namespace CheeseShop;

        public static class Helpers
        {
            public static string Grams(int grams) => grams >= 1000 ? $"{grams / 1000m:0.##} kg" : $"{grams} g";
        }

        """;

    private static string Faq(bool updated) => "# FAQ\n\n## Can I taste before buying?\n\n" +
        (updated ? "Yes, ask at the counter. Up to three cheeses per visit.\n" : "Yes, ask at the counter.\n") +
        "\n## Do you deliver?\n\nNot yet.\n";

    private static string Config(string file) => $$"""
        namespace CheeseShop;

        public static class Config
        {
            public const string FileName = "{{file}}";
        }

        """;

    private static string TastingNotes(bool pairing) => $$"""
        namespace CheeseShop;

        public sealed record TastingNote(string Cheese, string Aroma, string Texture{{(pairing ? ", string? Wine = null" : "")}});

        """;

    private const string GiftCards = """
        namespace CheeseShop;

        public sealed class GiftCard(string code, decimal balance)
        {
            public string Code => code;

            public decimal Balance { get; private set; } = balance;

            public bool Pay(decimal amount)
            {
                if (amount > this.Balance) return false;
                this.Balance -= amount;
                return true;
            }
        }

        """;

    private const string LoyaltyCards = """
        namespace CheeseShop;

        public sealed record LoyaltyCard(string Customer, int Points);

        """;

    private const string Discounts = """
        namespace CheeseShop;

        public static class Discounts
        {
            public static int Bonus(int grams, string? code) => code == "CHEESE10" ? grams * 11 / 10 : grams;
        }

        """;

    private static readonly (string Name, string Country, string Milk, int Months, decimal Price)[] Cheeses =
    [
        ("Brie de Meaux", "France", "Cow", 2, 24.90m), ("Camembert", "France", "Cow", 1, 19.50m),
        ("Comté", "France", "Cow", 18, 32.00m), ("Roquefort", "France", "Sheep", 5, 38.40m),
        ("Reblochon", "France", "Cow", 2, 26.10m), ("Époisses", "France", "Cow", 2, 41.00m),
        ("Mimolette", "France", "Cow", 12, 27.80m), ("Crottin de Chavignol", "France", "Goat", 1, 45.00m),
        ("Parmigiano Reggiano", "Italy", "Cow", 24, 34.90m), ("Pecorino Romano", "Italy", "Sheep", 8, 29.00m),
        ("Gorgonzola", "Italy", "Cow", 3, 22.50m), ("Taleggio", "Italy", "Cow", 2, 23.70m),
        ("Mozzarella di Bufala", "Italy", "Buffalo", 0, 21.00m), ("Fontina", "Italy", "Cow", 3, 25.40m),
        ("Asiago", "Italy", "Cow", 9, 20.80m), ("Grana Padano", "Italy", "Cow", 16, 24.00m),
        ("Manchego", "Spain", "Sheep", 12, 30.50m), ("Idiazabal", "Spain", "Sheep", 6, 33.00m),
        ("Mahón", "Spain", "Cow", 10, 21.90m), ("Cabrales", "Spain", "Cow", 4, 42.00m),
        ("Gouda", "Netherlands", "Cow", 12, 18.90m), ("Edam", "Netherlands", "Cow", 4, 14.50m),
        ("Leerdammer", "Netherlands", "Cow", 3, 16.00m), ("Boerenkaas", "Netherlands", "Cow", 18, 28.00m),
        ("Emmentaler", "Switzerland", "Cow", 8, 26.00m), ("Gruyère", "Switzerland", "Cow", 14, 31.20m),
        ("Appenzeller", "Switzerland", "Cow", 6, 29.40m), ("Tête de Moine", "Switzerland", "Cow", 4, 36.00m),
        ("Raclette", "Switzerland", "Cow", 4, 22.00m), ("Vacherin Mont-d'Or", "Switzerland", "Cow", 1, 39.00m),
        ("Cheddar", "England", "Cow", 15, 19.90m), ("Stilton", "England", "Cow", 3, 34.00m),
        ("Red Leicester", "England", "Cow", 6, 17.50m), ("Wensleydale", "England", "Cow", 2, 18.00m),
        ("Feta", "Greece", "Sheep", 3, 15.90m), ("Halloumi", "Cyprus", "Goat", 0, 17.00m),
        ("Gjetost", "Norway", "Goat", 0, 27.00m), ("Havarti", "Denmark", "Cow", 3, 16.40m),
        ("Danablu", "Denmark", "Cow", 2, 20.00m), ("Tilsiter", "Germany", "Cow", 4, 18.30m),
        ("Limburger", "Germany", "Cow", 3, 21.00m), ("Cambozola", "Germany", "Cow", 2, 23.00m),
        ("Trappista", "Hungary", "Cow", 2, 12.90m), ("Liptauer", "Hungary", "Sheep", 0, 16.50m),
        ("Oscypek", "Poland", "Sheep", 0, 25.00m), ("Queso Oaxaca", "Mexico", "Cow", 0, 14.00m),
        ("Paneer", "India", "Cow", 0, 11.00m), ("Kashkaval", "Bulgaria", "Sheep", 6, 19.00m),
    ];

    /// <summary>Edited: every ninth price changes, so the diff has five separate hunks.</summary>
    private static string Catalog(bool edited) =>
        "namespace CheeseShop;\n\npublic static class Catalog\n{\n    public static readonly IReadOnlyList<Cheese> All =\n    [\n" +
        string.Concat(Cheeses.Select((c, i) =>
        {
            var price = edited && i % 9 == 4 ? c.Price + 1.50m : c.Price;
            return $"        new(\"{c.Name}\", \"{c.Country}\", Milk.{c.Milk}, {c.Months}, {price.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}m),\n";
        })) +
        "    ];\n}\n";
}
