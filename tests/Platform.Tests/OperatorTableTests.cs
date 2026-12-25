using MyBank.Platform.Tests.Checks;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R61 and R63: the tables of operator routes and the note that lists them.</summary>
public class OperatorTableTests
{
    private const string Note = """
        ---
        title: Operator routes
        status: note
        language: en
        created: 2026-12-22
        updated: 2026-12-22
        related: []
        ---

        # Operator routes

        | Method | Path | What it does | Spec |
        |---|---|---|---|
        | `POST` | `/operator/channels/things` | Adds a thing. | CH2 |
        """;

    private static readonly TableRoute Sound = new("Channels", "POST", "/operator/channels/things");

    [Test]
    public void The_real_tables_and_the_real_note_pass_and_the_table_of_each_module_is_found_by_itself()
    {
        var note = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "operator-routes.md"));

        Assert.That(OperatorTables.ProjectsWithTables(), Is.EquivalentTo(new[] { "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Eod", "Channels", "Payments" }));
        Assert.That(OperatorTables.Discover().Select(route => route.Project).Distinct(), Is.EquivalentTo(new[] { "Core.Ledger", "Core.Products", "Core.Accounts", "Core.Eod", "Channels", "Payments" }), "no table is empty");
        Assert.That(OperatorTables.Check(OperatorTables.Discover(), note), Is.Empty);
    }

    [Test]
    public void A_sound_table_and_its_note_pass()
    {
        Assert.That(OperatorTables.Check([Sound], Note), Is.Empty);
    }

    [TestCase("POST", "/operator/payments/things")]
    [TestCase("POST", "/operators/channels/things")]
    [TestCase("DELETE", "/operator/channels/things")]
    [TestCase("POST", "/operator/channels/My_Things")]
    [TestCase("GET", "/operator/channels/things/{account_number}")]
    public void A_route_of_Channels_outside_the_rules_is_a_failure_that_names_it(string method, string path)
    {
        var route = new TableRoute("Channels", method, path);
        var note = Note.Replace("| `POST` | `/operator/channels/things` |", $"| `{method}` | `{path}` |", StringComparison.Ordinal);

        Assert.That(OperatorTables.Check([route], note), Has.Some.Contains(route.ToString()));
    }

    [Test]
    public void Two_routes_with_one_method_and_one_path_are_a_failure()
    {
        Assert.That(OperatorTables.Check([Sound, Sound], Note), Has.Some.Contains(Sound.ToString()));
    }

    [Test]
    public void A_route_with_no_row_in_the_note_is_a_failure_that_names_the_route()
    {
        var other = new TableRoute("Channels", "GET", "/operator/channels/things");

        Assert.That(OperatorTables.Check([Sound, other], Note), Is.EqualTo(new[] { $"{other}: the route has no row in docs/operator-routes.md" }));
    }

    [Test]
    public void A_row_with_no_route_is_a_failure_that_names_the_row()
    {
        Assert.That(OperatorTables.Check([], Note), Is.EqualTo(new[] { "POST /operator/channels/things: the row of docs/operator-routes.md has no route" }));
    }

    [Test]
    public void A_method_in_the_note_that_differs_from_the_table_is_a_failure()
    {
        var note = Note.Replace("| `POST` |", "| `GET` |", StringComparison.Ordinal);

        Assert.That(OperatorTables.Check([Sound], note), Is.Not.Empty);
    }

    [Test]
    public void A_note_without_front_matter_is_a_failure()
    {
        var note = Note[Note.IndexOf("# Operator routes", StringComparison.Ordinal)..];

        Assert.That(OperatorTables.Check([Sound], note), Has.Some.Contains("front matter"));
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "MyBank.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("No folder above the tests holds MyBank.slnx.");
    }
}
