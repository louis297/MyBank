using System.Text;
using System.Text.Json.Nodes;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Migration.Tests.Support;

namespace MyBank.Migration.Tests;

/// <summary>MG5 R5, R6 and R8: a package as it is read: its files held to the control file, and each line to the form of its kind.</summary>
public sealed class PackageLinesTests : PackageFixture
{
    private const string Accounts = "accounts.jsonl";
    private const string Cleansing = "cleansing.txt";
    private const string Control = "control.json";
    private const string Customers = "customers.jsonl";
    private const string GlBalances = "gl-balances.jsonl";
    private const string Products = "products.jsonl";

    [Test]
    public async Task The_records_of_the_small_package_are_read()
    {
        var read = await Read(SmallPackage.Write());

        Assert.That(read.Name, Is.EqualTo(WrittenPackage.NameOf(Folder)));
        Assert.That((read.Customers.Count, read.Accounts.Count, read.GlBalances.Count, read.Products.Count), Is.EqualTo((6, 10, 6, 2)));
        Assert.That(
            read.Customers.Select(customer => $"{customer.CustomerNumber} {customer.Kind} {customer.Name} {customer.TaxData}").Skip(2).Take(3),
            Is.EqualTo(new[]
            {
                $"C000003 person Zoë O'Neil {new TaxDataMembers("49098576", 33m, false)}",
                $"C000004 organisation Demo Corporate 1 Limited {new TaxDataMembers("136410132", 28m, false)}",
                $"C000005 organisation Demo Trust {new TaxDataMembers("81492026", null, true)}",
            }));
        Assert.That(read.Customers[5].TaxData, Is.Null);

        var used = read.Accounts[0];
        Assert.That(
            (used.AccountNumber, used.CustomerNumber, used.ProductCode, used.Currency, used.FirstOpenedOn, used.UnusedSince, used.Balance, used.OpeningAccruedInterest, used.Freeze),
            Is.EqualTo((SmallPackage.Used, "C000001", "SNZD-OLD", "NZD", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 10), 801.69m, 1.23456789m, (FreezeMembers?)null)));
        Assert.That(used.Holds, Is.EqualTo(new[] { new HoldMembers(25m, "Taken on: hold of 2026-12-03"), new HoldMembers(10.5m, "Taken on: hold of 2026-12-04") }));
        Assert.That(read.Accounts[4].Freeze, Is.EqualTo(new FreezeMembers("debits", $"Taken on: block of {SmallPackage.FrozenForDebits}")));
        Assert.That(read.Accounts.Select(account => account.At.Line), Is.EqualTo(Enumerable.Range(1, 10)));

        Assert.That(read.GlBalances.Select(gl => $"{gl.GlAccountNumber} {gl.Type} {gl.Currency} {gl.Balance}").First(), Is.EqualTo("1010-NZD asset NZD 122093.29"));
        Assert.That(read.Products.Select(product => (product.ProductCode, product.Currency, product.Rate)), Is.EqualTo(new[] { ("SNZD-OLD", "NZD", (decimal?)3.65m), ("SUSD", "USD", 1.825m) }));
    }

    [Test]
    public async Task The_control_file_and_its_totals_are_read()
    {
        var control = (await Read(SmallPackage.Write())).Control;

        Assert.That((control.BatchNumber, control.AsAt, control.Extract, control.ControlReport), Is.EqualTo((1, new DateOnly(2026, 12, 5), new string('e', 64), new string('c', 64))));
        var totals = control.Totals;
        Assert.That(totals.Customers, Is.EqualTo(new NumbersTotal(8, WrittenPackage.Sha256OfNumbers(Enumerable.Range(1, 8).Select(number => $"C00000{number}")))));
        Assert.That((totals.TaxNumbersHeld, totals.Accounts.Count), Is.EqualTo((7, 15)));
        Assert.That(totals.AccountsInUse, Is.EqualTo(new[] { new AccountsInUseTotal("SNZD", "NZD", 5), new AccountsInUseTotal("SUSD", "USD", 5) }));
        Assert.That(totals.Blocks, Is.EqualTo(new[] { new BlocksTotal("allActivity", 1), new BlocksTotal("credits", 1), new BlocksTotal("debits", 1) }));
        Assert.That(totals.Balances, Is.EqualTo(new[] { new AccountsAmountTotal("NZD", 9, 122095.49m), new AccountsAmountTotal("USD", 6, 30585.245m) }));
        Assert.That(totals.OnHold, Is.EqualTo(new[] { new AccountsAmountTotal("NZD", 2, 134.50m), new AccountsAmountTotal("USD", 1, 1.25m) }));
        Assert.That(totals.InterestNotPosted, Is.EqualTo(new[] { new AmountTotal("NZD", 316.23856789m), new AmountTotal("USD", 0.14845678m) }));
        Assert.That(totals.GlBalances[2], Is.EqualTo(new GlBalanceTotal("2010-NZD", "credit", 122095.48m)));
        Assert.That(totals.TrialBalance, Is.EqualTo(new[] { new TrialBalanceTotal("NZD", 122095.95m, 122095.95m), new TrialBalanceTotal("USD", 30585.25m, 30585.25m) }));
    }

    [Test]
    public async Task The_cleansing_report_is_read_rule_by_rule()
    {
        var small = SmallPackage.Write();
        small.Named[2].Add("99\\u00201 USD 0.79 none");
        small.Named[2].Add("99\\u005cu00201 USD 0 none");

        var cleansing = (await Read(small)).Cleansing;

        Assert.That(cleansing.Rules.Select(rule => $"{rule.Id} {rule.Named.Count}"), Is.EqualTo(new[] { "CR1 2", "CR2 3", "CR3 1", "CR4 1", "CR5 5", "CR6 1", "CR7 2", "CR8 2", "CR9 1", "CR10 1", "CR11 0" }));
        Assert.That(cleansing["CR1"].Named.Select(named => $"{named.Number}: {string.Join(',', named.Beside)}"), Is.EqualTo(new[] { "99-0001-0000061-004: NZD", "99-0001-0000061-005: USD" }));
        Assert.That(cleansing["CR2"].Named[1].Number, Is.EqualTo("99 1"), "a number is what it was before a space in it was escaped");
        Assert.That(cleansing["CR2"].Named[2].Number, Is.EqualTo(@"99\u00201"), "and before a backslash was");
        Assert.That(cleansing["CR5"].Named[0].Beside, Is.EqualTo(new[] { "3.65", "4.38", "SNZD", "SNZD-OLD" }));
        Assert.That((cleansing["CR2"].Sum("USD"), cleansing["CR3"].Sum("NZD"), cleansing["CR3"].Sum("USD"), cleansing["CR7"].Sum("NZD"), cleansing["CR1"].Sum("NZD")), Is.EqualTo((0.79m, 0.87m, 0m, -0.01m, 0m)));
        Assert.That(cleansing["CR9"].Sums, Is.Empty);
    }

    /// <summary>A data file with no record is an empty file, and is there (MG9 R10).</summary>
    [Test]
    public async Task A_package_of_nobody_is_read()
    {
        var read = await Read(new WrittenPackage());

        Assert.That(read.Customers.Count + read.Accounts.Count + read.GlBalances.Count + read.Products.Count, Is.Zero);
        Assert.That(read.Cleansing.Rules, Has.Count.EqualTo(11));
    }

    private static IEnumerable<TestCaseData> FoldersThatAreNoPackage()
    {
        yield return Of("no control file", Control, folder => File.Delete(Path.Combine(folder, Control)));
        yield return Of("a seventh file", "notes.txt", folder => File.WriteAllText(Path.Combine(folder, "notes.txt"), "mine"));
        yield return Of("a folder in it", "more", folder => Directory.CreateDirectory(Path.Combine(folder, "more")));
        yield return Of("no products", Products, folder => File.Delete(Path.Combine(folder, Products)));
        yield return Of("a folder for a file", Products, folder => { File.Delete(Path.Combine(folder, Products)); Directory.CreateDirectory(Path.Combine(folder, Products)); });
        yield return Of("one byte changed", Accounts, folder => Change(Path.Combine(folder, Accounts), text => text.Replace("801.69", "801.68", StringComparison.Ordinal)));
        yield return Of("a line taken off", Customers, folder => Change(Path.Combine(folder, Customers), text => text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..]));
        yield return Of("one byte of the cleansing report changed", Cleansing, folder => Change(Path.Combine(folder, Cleansing), text => text.Replace("rule CR9 1", "rule CR9 2", StringComparison.Ordinal)));

        static TestCaseData Of(string name, string file, Action<string> change) => new TestCaseData(file, change).SetArgDisplayNames(name);
        static void Change(string file, Func<string, string> change) => File.WriteAllText(file, change(File.ReadAllText(file)));
    }

    /// <summary>R5: the control file is as it was, so one byte is enough.</summary>
    [TestCaseSource(nameof(FoldersThatAreNoPackage))]
    public async Task A_folder_that_does_not_hold_the_files_of_its_control_file_is_refused_and_the_file_is_named(string file, Action<string> change)
    {
        change(SmallPackage.Write().Write(Folder));

        Assert.That(await RefusalOf(() => PackageLines.Read(Folder, CancellationToken.None)), Does.StartWith(file));
    }

    [Test]
    public async Task A_folder_that_is_not_there_is_refused() =>
        Assert.That(await RefusalOf(() => PackageLines.Read(Folder, CancellationToken.None)), Does.Contain(Folder));

    private static IEnumerable<TestCaseData> ControlFilesOfAnotherForm()
    {
        yield return Of("form 1", "form", control => control["form"] = 1);
        yield return Of("form 3", "form", control => control["form"] = 3);
        yield return Of("no form", "form", control => control.Remove("form"));
        yield return Of("a member more", "controlTotals", control => control["more"] = 1);
        yield return Of("two members in another order", "batchNumber", control => { var number = control["batchNumber"]!.DeepClone(); control.Remove("batchNumber"); control.Insert(2, "batchNumber", number); });
        yield return Of("a batch number as a text", "batchNumber", control => control["batchNumber"] = "1");
        yield return Of("a SHA-256 in capital letters", "extract", control => control["extract"] = new string('E', 64));
        yield return Of("a SHA-256 cut short", "controlReport", control => control["controlReport"] = new string('c', 63));
        yield return Of("a file less", "files", control => control["files"]!.AsArray().RemoveAt(4));
        yield return Of("two files in another order", "files", control => { var files = control["files"]!.AsArray(); var first = files[0]; files.RemoveAt(0); files.Insert(1, first); });
        yield return Of("a count written as a text", "controlTotals.customers.count", control => control["controlTotals"]!["customers"]!["count"] = "8");
        yield return Of("a count below zero", "controlTotals.taxNumbersHeld", control => control["controlTotals"]!["taxNumbersHeld"] = -1);
        yield return Of("an amount written as a number", "controlTotals.balances[0].amount", control => control["controlTotals"]!["balances"]![0]!["amount"] = 1.5);
        yield return Of("a side that is none", "controlTotals.glBalances[0].side", control => control["controlTotals"]!["glBalances"]![0]!["side"] = "left");
        yield return Of("a block that is none", "controlTotals.blocks[0].blocks", control => control["controlTotals"]!["blocks"]![0]!["blocks"] = "nothing");
        yield return Of("a currency twice", "controlTotals.onHold[1]", control => control["controlTotals"]!["onHold"]![1]!["currency"] = "NZD");
        yield return Of("a control total less", "controlTotals.trialBalance", control => control["controlTotals"]!.AsObject().Remove("trialBalance"));

        static TestCaseData Of(string name, string member, Action<JsonObject> change) => new TestCaseData(change, member).SetArgDisplayNames(name);
    }

    [TestCaseSource(nameof(ControlFilesOfAnotherForm))]
    public async Task A_control_file_that_is_not_in_the_form_is_refused_and_the_member_is_named(Action<JsonObject> change, string member)
    {
        var small = SmallPackage.Write();
        small.Control = change;

        Assert.That(await Refusal(small), Does.StartWith($"{Control}, line 1, {member}:"));
    }

    [Test]
    public async Task A_control_file_of_form_1_is_refused_with_what_to_do()
    {
        var small = SmallPackage.Write();
        small.Control = control => control["form"] = 1;

        Assert.That(await Refusal(small), Does.Contain("form 2").And.Contain("anew"));
    }

    [Test]
    public async Task A_control_file_of_two_lines_is_refused()
    {
        SmallPackage.Write().Write(Folder);
        await File.AppendAllTextAsync(Path.Combine(Folder, Control), "{}\n");

        Assert.That(await RefusalOf(() => PackageLines.Read(Folder, CancellationToken.None)), Does.StartWith(Control));
    }

    private static IEnumerable<TestCaseData> LinesOfAnotherForm()
    {
        // The data files. An index is that of the line, from 0.
        yield return Of("a member that is missing", $"{Accounts}, line 2, currency:", Accounts, lines => lines[1] = lines[1].Replace("\"currency\":\"USD\",", string.Empty, StringComparison.Ordinal));
        yield return Of("two members in another order", $"{Products}, line 1, currency:", Products, lines => lines[0] = """{"productCode":"SNZD-OLD","rate":"3.65","currency":"NZD"}""");
        yield return Of("a member more", $"{Products}, line 1, rate:", Products, lines => lines[0] = """{"productCode":"SNZD-OLD","currency":"NZD","rate":"3.65","name":"Old"}""");
        yield return Of("a member more inside", $"{Customers}, line 1, taxData.exempt:", Customers, lines => lines[0] = lines[0].Replace("\"exempt\":false", "\"exempt\":false,\"more\":1", StringComparison.Ordinal));
        yield return Of("a balance as a JSON number", $"{Accounts}, line 1, balance:", Accounts, lines => lines[0] = lines[0].Replace("\"balance\":\"801.69\"", "\"balance\":801.69", StringComparison.Ordinal));
        yield return Of("zeros at the end of an amount", $"{Accounts}, line 1, balance:", Accounts, lines => lines[0] = lines[0].Replace("801.69", "801.690000", StringComparison.Ordinal));
        yield return Of("an amount with a plus", $"{Accounts}, line 1, balance:", Accounts, lines => lines[0] = lines[0].Replace("801.69", "+801.69", StringComparison.Ordinal));
        yield return Of("a zero below zero", $"{Accounts}, line 4, balance:", Accounts, lines => lines[3] = lines[3].Replace("\"balance\":\"0\"", "\"balance\":\"-0\"", StringComparison.Ordinal));
        yield return Of("more digits than a decimal keeps", $"{Accounts}, line 1, balance:", Accounts, lines => lines[0] = lines[0].Replace("801.69", "0.12345678901234567890123456789012", StringComparison.Ordinal));
        yield return Of("a date in another form", $"{Accounts}, line 3, unusedSince:", Accounts, lines => lines[2] = lines[2].Replace("2026-11-04", "2026-12-5", StringComparison.Ordinal));
        yield return Of("a day that is none", $"{Accounts}, line 3, unusedSince:", Accounts, lines => lines[2] = lines[2].Replace("2026-11-04", "2026-11-31", StringComparison.Ordinal));
        yield return Of("a hold with an amount that is null", $"{Accounts}, line 1, holds[1].amount:", Accounts, lines => lines[0] = lines[0].Replace("\"10.5\"", "null", StringComparison.Ordinal));
        yield return Of("holds that are null", $"{Accounts}, line 2, holds:", Accounts, lines => lines[1] = lines[1].Replace("\"holds\":[]", "\"holds\":null", StringComparison.Ordinal));
        yield return Of("a flag as a text", $"{Customers}, line 1, taxData.exempt:", Customers, lines => lines[0] = lines[0].Replace("\"exempt\":false", "\"exempt\":\"false\"", StringComparison.Ordinal));
        yield return Of("half of a character", $"{Customers}, line 1, name:", Customers, lines => lines[0] = lines[0].Replace("David White", "\\ud800", StringComparison.Ordinal));
        yield return Of("no JSON", $"{GlBalances}, line 2:", GlBalances, lines => lines[1] = "nothing");
        yield return Of("a JSON array", $"{GlBalances}, line 2:", GlBalances, lines => lines[1] = "[]");
        yield return Of("an empty line", $"{GlBalances}, line 7:", GlBalances, lines => lines.Add(string.Empty));
        yield return Of("two lines in another order", $"{Customers}, line 2, customerNumber:", Customers, lines => (lines[0], lines[1]) = (lines[1], lines[0]));
        yield return Of("one account number twice", $"{Accounts}, line 2, accountNumber:", Accounts, lines => lines.Insert(1, lines[0].Replace("SNZD-OLD", "SUSD", StringComparison.Ordinal)));
        yield return Of("one GL account number twice", $"{GlBalances}, line 7, glAccountNumber:", GlBalances, lines => lines.Add(lines[5].Replace("0.25", "0.26", StringComparison.Ordinal)));

        // The cleansing report.
        yield return Of("a report of form 1", $"{Cleansing}, line 1:", Cleansing, lines => lines[0] = "cleansing-report 1");
        yield return Of("a number that is not that of its lines", $"{Cleansing}, line 2,", Cleansing, lines => lines[1] = "rule CR1 3");
        yield return Of("a rule less", $"{Cleansing}, line {LastRule - 1}:", Cleansing, lines => lines.RemoveAt(lines.Count - 1));
        yield return Of("a rule in another place", $"{Cleansing}, line 2:", Cleansing, lines => lines[1] = "rule CR2 2");
        yield return Of("a line more", $"{Cleansing}, line {LastRule + 1}:", Cleansing, lines => lines.Add("rule CR12 0"));
        yield return Of("two spaces", $"{Cleansing}, line 2:", Cleansing, lines => lines[1] = "rule  CR1 2");
        yield return Of("a sum that is not that of its lines", $"{Cleansing}, line {LineOf("sum CR7 NZD")}, amount:", Cleansing, lines => Swap(lines, "sum CR7 NZD -0.01", "sum CR7 NZD 0.01"));
        yield return Of("a sum less", $"{Cleansing}, line {LineOf("sum CR7 USD")}:", Cleansing, lines => lines.RemoveAt(LineOf("sum CR7 USD") - 1));
        yield return Of("a line of CR5 with one field less", $"{Cleansing}, line {LineOf("named CR5")}:", Cleansing, lines => lines[LineOf("named CR5") - 1] = $"named CR5 {SmallPackage.Used} 3.65 4.38 SNZD-OLD");
        yield return Of("a line of CR1 of form 1", $"{Cleansing}, line 3:", Cleansing, lines => lines[2] = "named CR1 99-0001-0000061-004");
        yield return Of("a word of CR8 that is none", $"{Cleansing}, line {LineOf("named CR8")}, taxNumber:", Cleansing, lines => Swap(lines, $"named CR8 {SmallPackage.LeftOutHeld} held", $"named CR8 {SmallPackage.LeftOutHeld} some"));
        yield return Of("a figure of CR2 that is no amount", $"{Cleansing}, line {LineOf("named CR2")}, figure:", Cleansing, lines => Swap(lines, "named CR2 99-0001-0000061-006 NZD 1.53 2026-11-26", "named CR2 99-0001-0000061-006 NZD 1.530 2026-11-26"));
        yield return Of("one record twice", $"{Cleansing}, line 4,", Cleansing, lines => lines[3] = "named CR1 99-0001-0000061-004 USD");
        yield return Of("two records in another order", $"{Cleansing}, line 4,", Cleansing, lines => (lines[2], lines[3]) = (lines[3], lines[2]));
    }

    /// <summary>R6: the control file is made over the file as the test changed it, so the line alone is wrong.</summary>
    [TestCaseSource(nameof(LinesOfAnotherForm))]
    public async Task A_line_that_is_not_in_the_form_is_refused_with_its_file_its_number_and_its_member(string file, Action<List<string>> change, string starts)
    {
        var small = SmallPackage.Write();
        small.Lines[file] = change;

        var message = await Refusal(small);

        Assert.That(message, Does.StartWith(starts));
        foreach (var held in new[] { "David White", "49091850", "801.69" })
        {
            Assert.That(message, Does.Not.Contain(held));
        }
    }

    [TestCase("﻿", "", "line 1")]
    [TestCase("", "\n", "line 7")]
    public async Task A_byte_order_mark_and_an_empty_last_line_are_refused(string before, string after, string line)
    {
        var small = SmallPackage.Write();
        small.Lines[Customers] = lines => (lines[0], lines[^1]) = (before + lines[0], lines[^1] + after);

        Assert.That(await Refusal(small), Does.StartWith($"{Customers}, {line}"));
    }

    [Test]
    public async Task A_file_that_is_no_UTF_8_and_one_with_no_line_feed_at_its_end_are_refused()
    {
        foreach (var bytes in new[] { new byte[] { 0x7b, 0xff, 0x7d, 0x0a }, Encoding.UTF8.GetBytes("{}") })
        {
            SmallPackage.Write().Write(Folder);
            var (file, control) = (Path.Combine(Folder, Products), Path.Combine(Folder, Control));
            await File.WriteAllBytesAsync(file, bytes);
            var json = JsonNode.Parse(await File.ReadAllTextAsync(control))!;
            (json["files"]![4]!["bytes"], json["files"]![4]!["sha256"]) = (bytes.Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
            await File.WriteAllTextAsync(control, json.ToJsonString() + "\n");

            Assert.That(await RefusalOf(() => PackageLines.Read(Folder, CancellationToken.None)), Does.StartWith($"{Products}, line 1:"));
        }
    }

    /// <summary>R8: a package says nothing of whether it will pass.</summary>
    [Test]
    public async Task Nothing_of_a_package_is_set_against_another_part_of_it()
    {
        var small = SmallPackage.Write();
        small.Totals = totals => totals["customers"]!["count"] = 13;
        small.Named[1].Add($"{SmallPackage.OfTheExempt} NZD");

        var read = await Read(small);

        Assert.That(read.Control.Totals.Customers.Count, Is.EqualTo(13));
        Assert.That(read.Cleansing["CR1"].Named.Select(named => named.Number), Does.Contain(SmallPackage.OfTheExempt));
        Assert.That(read.Accounts.Select(account => account.AccountNumber), Does.Contain(SmallPackage.OfTheExempt));
    }

    [Test]
    public async Task A_reading_writes_nothing_into_the_folder()
    {
        SmallPackage.Write().Write(Folder);
        var before = Held();

        await Read();

        Assert.That(Held(), Is.EqualTo(before));

        string[] Held() => [.. Directory.EnumerateFileSystemEntries(Folder).Order().Select(file => $"{file} {File.GetLastWriteTimeUtc(file):O} {new FileInfo(file).Length}")];
    }

    [TestCase("0", "0")]
    [TestCase("0.00", "0")]
    [TestCase("1050", "1050")]
    [TestCase("801.690000", "801.69")]
    [TestCase("-0.01", "-0.01")]
    [TestCase("0.00000001", "0.00000001")]
    public void An_amount_is_written_with_no_zero_at_its_end_and_is_read_from_that_form_alone(string amount, string written)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        Assert.That(PlainAmount.Text(value), Is.EqualTo(written));
        Assert.That(PlainAmount.TryRead(written, out var read) ? read : null, Is.EqualTo(value));
        Assert.That(PlainAmount.TryRead(amount, out _), Is.EqualTo(amount == written));
    }

    /// <summary>The number of the last line of the cleansing report of the small package.</summary>
    private static int LastRule => CleansingLines.Count;

    /// <summary>The number of the first line of the cleansing report of the small package that begins so.</summary>
    private static int LineOf(string start) => CleansingLines.FindIndex(line => line.StartsWith(start, StringComparison.Ordinal)) + 1;

    private static List<string> CleansingLines { get; } = LinesOfTheSmallCleansingReport();

    private static List<string> LinesOfTheSmallCleansingReport()
    {
        var folder = Directory.CreateTempSubdirectory("mybank-load-").FullName;
        try
        {
            return [.. File.ReadAllLines(Path.Combine(SmallPackage.Write().Write(Path.Combine(folder, "package")), Cleansing))];
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static TestCaseData Of(string name, string starts, string file, Action<List<string>> change) => new TestCaseData(file, change, starts).SetArgDisplayNames(name);

    private static void Swap(List<string> lines, string old, string changed)
    {
        var at = lines.IndexOf(old);
        lines[at >= 0 ? at : throw new InvalidOperationException($"The small cleansing report has no line {old}.")] = changed;
    }

    private async Task<PackageLines> Read(WrittenPackage package)
    {
        package.Write(Folder);
        return await Read();
    }

    private async Task<PackageLines> Read()
    {
        PackageLines? read = null;
        Assert.That(async () => read = await PackageLines.Read(Folder, CancellationToken.None), Throws.Nothing);
        return read!;
    }

    private Task<string> Refusal(WrittenPackage package)
    {
        package.Write(Folder);
        return RefusalOf(() => PackageLines.Read(Folder, CancellationToken.None));
    }
}
