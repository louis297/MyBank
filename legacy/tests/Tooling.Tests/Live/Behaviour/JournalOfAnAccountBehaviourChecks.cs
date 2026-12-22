namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG6 R67 and R68: the journal of one account, and what a journal entry says of its transaction.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class JournalOfAnAccountBehaviourChecks : BehaviourChecks
{
    private const string Deposits = "2010-NZD";

    [Test]
    public async Task R67_the_journal_of_one_account_on_one_GL_account_comes_by_id_is_cut_by_offset_and_limit_and_adds_up_to_the_balance()
    {
        var account = await OpenAccount("CNZD");
        await Deposit(account, 100.00m, November1);
        var second = NewTransactionId();
        await Deposit(account, 200.00m, new DateOnly(2026, 11, 2), second);
        await Deposit(account, 300.00m, new DateOnly(2026, 11, 3));
        await Withdraw(account, 50.00m, new DateOnly(2026, 11, 4));
        var hold = NewTransactionId();
        Answered(await TryHold(account, 10.00m, Today, hold), "hold");
        Answered(await TryRelease(account, hold, NewTransactionId()), "release");
        Answered(await TransactionCommand(account, second, "undo"), "undo");
        var gl = (await GlAccountIds())[Deposits];

        var (total, all) = await AccountJournal(account.Id, gl, 0, 200);

        var described = string.Join("; ", all);
        Assert.That(total, Is.EqualTo(5), described);
        Assert.That(all.Select(entry => entry.Signed), Is.EqualTo(new[] { 100.00m, 200.00m, 300.00m, -50.00m, -200.00m }), described);
        Assert.That(all.Select(entry => entry.Id), Is.Ordered.Ascending.And.Unique, described);
        Assert.That(
            all.Select(entry => (entry.EntityType, entry.EntityId, entry.GlAccountId, entry.GlCode)),
            Is.All.EqualTo(("SAVING", (long?)account.Id, gl, Deposits)),
            described);
        Assert.That(all.Sum(entry => entry.Signed), Is.EqualTo(await Balance(account)));

        for (var offset = 0; offset <= 6; offset++)
        {
            var (count, page) = await AccountJournal(account.Id, gl, offset, 2);
            Assert.That(count, Is.EqualTo(5), $"offset {offset}");
            Assert.That(page.Select(entry => entry.Id), Is.EqualTo(all.Skip(offset).Take(2).Select(entry => entry.Id)), $"offset {offset}");
        }

        var (none, empty) = await AccountJournal(999_999_999, gl, 0, 2);
        Assert.That((none, empty.Count), Is.EqualTo((0L, 0)));
    }

    [Test]
    public async Task R68_with_transactionDetails_a_journal_entry_names_its_transaction_and_its_type_and_so_do_the_entries_an_undo_adds()
    {
        var account = await OpenAccount();
        await Deposit(account, 10_000.00m, November1);
        var withdrawal = NewTransactionId();
        var withdrawalId = await Withdraw(account, 2_000.00m, new DateOnly(2026, 11, 21), withdrawal);
        await PostInterest(account);
        var gl = (await GlAccountIds())[Deposits];
        var before = (await AccountJournal(account.Id, gl, 0, 200, details: true)).Entries;

        Answered(await TransactionCommand(account, withdrawal, "undo"), "undo");

        var kinds = (await Listed(account)).ToDictionary(tx => tx.Id, tx => tx.Kind);
        var (total, entries) = await AccountJournal(account.Id, gl, 0, 200, details: true);
        var described = string.Join("; ", entries);
        Assert.That(total, Is.EqualTo(entries.Count), described);
        Assert.That(entries.Select(entry => entry.HasDetails), Is.All.True, described);
        Assert.That(entries.Select(entry => entry.TransactionId), Is.EqualTo(entries.Select(entry => $"S{entry.DetailsTransactionId}")), described);
        Assert.That(entries.Select(entry => entry.DetailsKind), Is.EqualTo(entries.Select(entry => kinds[entry.DetailsTransactionId!.Value])), described);

        // Before the undo: one entry for each of the four transactions, each on the side of its kind.
        Assert.That(
            before.Select(entry => (entry.DetailsKind, entry.Debit)),
            Is.EquivalentTo(new[] { ("deposit", false), ("withdrawal", true), ("interestPosting", false), ("withholdTax", true) }),
            described);

        // The undo: the withdrawal on the other side, the posting and the tax on the other side (R35), and both made anew.
        var added = entries.Where(entry => before.All(old => old.Id != entry.Id)).ToList();
        Assert.That(added.Select(entry => entry.Id), Has.All.GreaterThan(before.Max(entry => entry.Id)), described);
        Assert.That(
            added.Select(entry => (entry.DetailsKind, entry.Debit)),
            Is.EquivalentTo(new[]
            {
                ("withdrawal", false), ("interestPosting", true), ("withholdTax", false), ("interestPosting", false), ("withholdTax", true),
            }),
            described);
        Assert.That(
            added.Single(entry => entry.DetailsKind == "withdrawal"),
            Has.Property(nameof(Entry.DetailsTransactionId)).EqualTo(withdrawalId).And.Property(nameof(Entry.Amount)).EqualTo(2_000.00m));

        // Of the entries of one transaction, the one with the lowest id is on the side of its kind.
        Assert.That(
            entries.GroupBy(entry => entry.DetailsTransactionId).Select(group => group.MinBy(entry => entry.Id)!).Select(entry => (entry.DetailsKind, entry.Debit)),
            Is.All.Matches<(string? Kind, bool Debit)>(first => first.Debit == (first.Kind is "withdrawal" or "withholdTax")),
            described);
        Assert.That(entries.Sum(entry => entry.Signed), Is.EqualTo(await Balance(account)));

        var plain = (await AccountJournal(account.Id, gl, 0, 200)).Entries;
        Assert.That(plain.Select(entry => entry.Id), Is.EqualTo(entries.Select(entry => entry.Id)));
        Assert.That(plain.Select(entry => entry.HasDetails), Is.All.False);
    }
}
