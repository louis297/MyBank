using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>CH8 R30: a document is held to ISO's schema of its message.</summary>
public sealed class Iso20022SchemaTests
{
    private const string Message = "camt.053.001.08";
    private const string Balance = "<Amt Ccy=\"NZD\">392259.25</Amt>";

    private static readonly string Examples = Path.Combine(RepositoryRoot.Find(), "docs", "contracts", "v1", "examples", "getStatement");
    private static readonly string Payments = File.ReadAllText(Path.Combine(Examples, "dayWithPayments.response.xml"));

    /// <summary>The file is ISO's and not ours to edit: a change to it would change what "valid" means.</summary>
    [Test]
    public void The_schema_file_is_unchanged()
    {
        var file = File.ReadAllBytes(Path.Combine(RepositoryRoot.Find(), "tests", "Testing", "Iso20022", Message + ".xsd"));

        Assert.That(
            Convert.ToHexStringLower(SHA256.HashData(file)),
            Is.EqualTo("338e9cb0c9989b5181802a7b773eece070d6815fc9d6483ac0579117bc24ccba"));
    }

    [Test]
    public void The_schema_of_the_message_is_here_and_that_of_another_is_not()
    {
        Assert.That(Iso20022Schema.Holds(Message), Is.True);
        Assert.That(Iso20022Schema.Holds("camt.999.001.01"), Is.False);
    }

    [Test]
    public void Each_example_of_the_statement_is_valid()
    {
        var files = Directory.GetFiles(Examples, "*.response.xml");

        Assert.That(files, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            foreach (var file in files)
            {
                Assert.That(Iso20022Schema.Faults(Message, File.ReadAllBytes(file)), Is.Empty, Path.GetFileName(file));
            }
        });
    }

    [Test]
    public void A_balance_below_zero_is_not_valid_and_the_reason_names_the_element() =>
        Refused(Payments.Replace(Balance, "<Amt Ccy=\"NZD\">-1.00</Amt>", StringComparison.Ordinal), "Amt", "-1.00");

    [Test]
    public void An_entry_with_no_status_is_not_valid_and_the_reason_names_the_element()
    {
        var status = Payments.IndexOf("<Sts>", StringComparison.Ordinal);
        var end = Payments.IndexOf("</Sts>", StringComparison.Ordinal) + "</Sts>".Length;

        Refused(Payments[..status] + Payments[end..], "Sts");
    }

    [Test]
    public void An_element_that_the_schema_does_not_have_is_not_valid_and_the_reason_names_it() =>
        Refused(Payments.Replace("<Acct>", "<Nonsense>1</Nonsense><Acct>", StringComparison.Ordinal), "Nonsense");

    [Test]
    public void A_document_cut_off_in_the_middle_is_not_valid_and_the_reason_names_an_element_left_open() =>
        Refused(Payments[..(Payments.IndexOf("<Ntry>", StringComparison.Ordinal) + "<Ntry>".Length)], "Ntry");

    [Test]
    public void Two_things_wrong_give_two_reasons()
    {
        var faults = Faults(Payments
            .Replace("<Cd>AC04</Cd>", "<Cd>AC04-TOO-LONG</Cd>", StringComparison.Ordinal)
            .Replace("2026-11-17", "17/11/2026", StringComparison.Ordinal));

        Assert.That(faults, Has.Some.Contains("AC04-TOO-LONG").And.Some.Contains("17/11/2026"));
    }

    /// <summary>No schema says anything of it, so a reader that only looks for errors would take it.</summary>
    [Test]
    public void A_document_of_another_namespace_is_not_valid_and_the_reason_names_its_root() =>
        Refused(Payments.Replace("camt.053.001.08", "camt.053.001.99", StringComparison.Ordinal), "camt.053.001.99", "Document");

    [Test]
    public void A_document_type_declaration_is_refused_and_nothing_is_read_from_outside()
    {
        using var outside = new TcpListener(IPAddress.Loopback, 0);
        outside.Start();
        var place = $"http://127.0.0.1:{((IPEndPoint)outside.LocalEndpoint).Port}/statement.dtd";

        Refused(Payments.Replace("<Document ", $"<!DOCTYPE Document SYSTEM \"{place}\">\n<Document ", StringComparison.Ordinal), "DTD");

        Assert.That(outside.Pending(), Is.False);
    }

    [Test]
    public void A_message_whose_schema_is_not_here_is_a_failure_that_names_the_message() =>
        Assert.That(Iso20022Schema.Faults("camt.999.001.01", Encoding.UTF8.GetBytes(Payments)), Has.One.Contains("camt.999.001.01"));

    private static void Refused(string document, params string[] words)
    {
        Assert.That(document, Is.Not.EqualTo(Payments), "The test changed nothing.");
        var faults = Faults(document);
        Assert.That(
            faults.Any(fault => words.All(word => fault.Contains(word, StringComparison.Ordinal))),
            Is.True,
            $"No reason names {string.Join(" and ", words)}. The reasons:\n" + string.Join("\n", faults));
    }

    private static IReadOnlyList<string> Faults(string document) => Iso20022Schema.Faults(Message, Encoding.UTF8.GetBytes(document));
}
