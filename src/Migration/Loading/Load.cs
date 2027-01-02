using System.Globalization;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.TakingOn;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Loading;

/// <summary>How much a load asks of the core at once (MG5 R15).</summary>
/// <param name="Customers">The most customers of a page.</param>
/// <param name="Accounts">The most accounts of a page.</param>
/// <param name="Holds">The most holds that the accounts of a page bring.</param>
internal sealed record PageSizes(int Customers, int Accounts, int Holds)
{
    /// <summary>As much as the core takes at once.</summary>
    public static PageSizes Usual { get; } = new(CustomersTakingOn.LongestPage, TakingOnAccounts.LongestPage, TakingOnAccounts.MostHolds);
}

/// <summary>How a load asks the core. A test puts something around the core, so that it can stop a load between two of its calls (MG5 R37).</summary>
/// <param name="Sizes">How much a page holds.</param>
/// <param name="Around">Gives the core that the load is to ask.</param>
internal sealed record LoadSetup(PageSizes Sizes, Func<ICoreOfALoad, ICoreOfALoad> Around)
{
    /// <summary>The core itself, with pages as large as it takes.</summary>
    public static LoadSetup Usual { get; } = new(PageSizes.Usual, core => core);
}

/// <summary>
/// MG5 R13 and R15 to R21: the load of a package into a core that has what it needs: it begins the batch, has the core take on the customers with their tax data,
/// then the accounts, then the balances of the GL accounts, ends the batch, and says what each migration transit account holds. It asks for every page from the
/// first, also when it goes on: what the core has already is answered so. It keeps no place of its own, and takes nothing back.
/// </summary>
internal sealed class Load(ICoreOfALoad core, GlAccountBalances balances, IReadOnlyDictionary<Currency, GlAccountNumber> transitAccounts, PageSizes sizes, TextWriter output, TextWriter error)
{
    /// <summary>Loads the package, and gives the exit code.</summary>
    public async Task<int> Run(Package package, CancellationToken cancellationToken)
    {
        try
        {
            await Say(await Begin(package, cancellationToken));
            await TakeCustomersOn(package, cancellationToken);
            await TakeAccountsOn(package, cancellationToken);
            await PostGlBalances(package, cancellationToken);
            await End(package, cancellationToken);
        }
        catch (LoadStopped stopped)
        {
            // The load that ended the batch may have been stopped before it said what the transit accounts hold: this one says it in its place.
            var balances = !stopped.ByABatchThatIsLoaded || await SayTransitAccounts(package, loadedBefore: true, cancellationToken);
            return await BankSide.Say(error, stopped.Why, balances ? ExitCode.Failed : ExitCode.DoesNotAgree);
        }

        return await SayTransitAccounts(package, loadedBefore: false, cancellationToken) ? ExitCode.Done : ExitCode.DoesNotAgree;
    }

    private async Task<string> Begin(Package package, CancellationToken cancellationToken) => await core.Begin(package, cancellationToken) switch
    {
        BeginBatchOutcome.Begun => "batch begun",
        BeginBatchOutcome.AlreadyBegun => "batch going-on",
        BeginBatchOutcome.Refused { Reason: var reason } => throw Refused(package, reason),
        _ => throw TryAgainLater("the beginning of the batch"),
    };

    /// <summary>R15 and R16: the customers page by page, and after each page the tax data of its customers.</summary>
    private async Task TakeCustomersOn(Package package, CancellationToken cancellationToken)
    {
        var (customers, taxData) = (new Tally(), new Tally());
        foreach (var page in Pages.Of(package.Customers, sizes.Customers))
        {
            var outcome = await core.TakeOn(package, [.. page.Select(customer => customer.Customer)], cancellationToken);
            var answers = (outcome as TakeCustomersOnOutcome.Answered)?.Answers ?? throw TryAgainLater("a page of customers");
            StopAt(page.Zip(answers).Select(its => its.Second is CustomerTakingOnAnswer.Refused { Reason.Word: var word } ? $"customer {its.First.Customer.Number}: {word}" : null));
            customers.Count(answers.Select(answer => answer is CustomerTakingOnAnswer.TakenOn));

            foreach (var customer in page.Where(customer => customer.TaxData is not null))
            {
                var number = customer.Customer.Number;
                taxData.Count(await core.Set(package, number, customer.TaxData!, cancellationToken) switch
                {
                    SetTaxDataOutcome.Set => true,
                    SetTaxDataOutcome.AlreadySet => false,
                    SetTaxDataOutcome.Refused { Reason.Word: var word } => throw new LoadStopped($"tax-data {number}: {word}"),
                    SetTaxDataOutcome.RequestIdReused => throw new LoadStopped($"tax-data {number}: requestIdReused"),
                    _ => throw TryAgainLater($"the tax data of the customer {number}"),
                });
            }
        }

        await Say($"customers {customers}");
        await Say($"tax-data {taxData}");
    }

    private async Task TakeAccountsOn(Package package, CancellationToken cancellationToken)
    {
        var accounts = new Tally();
        foreach (var page in Pages.Of(package.Accounts, sizes.Accounts, account => account.Account.Holds.Count, sizes.Holds))
        {
            // A currency in which a page brings no money may have none.
            MigrationTransitAccount[] transit =
            [
                .. page.Select(account => account.Account.Balance.Currency).Distinct().Where(transitAccounts.ContainsKey).Select(currency => new MigrationTransitAccount(currency, transitAccounts[currency])),
            ];
            var answers = await core.TakeOn(package, transit, page, cancellationToken) switch
            {
                TakeAccountsOnOutcome.Answered answered => answered.Answers,
                TakeAccountsOnOutcome.NotTheDayBefore other => throw new LoadStopped($"accounts: {NotTheDayBefore(package, other.BusinessDate)}"),
                _ => throw TryAgainLater("a page of accounts"),
            };
            StopAt(page.Zip(answers).Select(its => its.Second is TakeAccountOnAnswer.Refused { Reason.Word: var word } ? $"account {its.First.Account.Number}: {word}" : null));
            accounts.Count(answers.Select(answer => answer is TakeAccountOnAnswer.TakenOn));
        }

        await Say($"accounts {accounts}");
    }

    private async Task PostGlBalances(Package package, CancellationToken cancellationToken)
    {
        var posted = new Tally();
        foreach (var balance in package.GlBalances)
        {
            posted.Count(await core.Post(package, balance, transitAccounts[balance.Balance.Currency], cancellationToken) switch
            {
                GlOpeningPostingOutcome.Posted => true,
                GlOpeningPostingOutcome.AlreadyPosted => false,
                GlOpeningPostingOutcome.Refused { Reason: GlOpeningRefusal.NotTheDayBefore other } => throw new LoadStopped($"gl-account {balance.GlAccount}: {NotTheDayBefore(package, other.BusinessDate)}"),
                GlOpeningPostingOutcome.Refused { Reason.Word: var word } => throw new LoadStopped($"gl-account {balance.GlAccount}: {word}"),
                GlOpeningPostingOutcome.RefusedByTheLedger { Reason.Word: var word } => throw new LoadStopped($"gl-account {balance.GlAccount}: {word}"),
                _ => throw TryAgainLater($"the balance of the GL account {balance.GlAccount}"),
            });
        }

        await Say($"gl-balances {posted}");
    }

    private async Task End(Package package, CancellationToken cancellationToken)
    {
        switch (await core.End(package, cancellationToken))
        {
            case EndBatchOutcome.Ended or EndBatchOutcome.AlreadyEnded:
                await Say("batch ended");
                break;
            case EndBatchOutcome.Refused { Reason: var reason }:
                throw Refused(package, reason);
            default:
                throw TryAgainLater("the end of the batch");
        }
    }

    /// <summary>
    /// R20: what each migration transit account holds, and whether each is at zero. No posting is made to bring one there. For a batch that was loaded before, the settings
    /// were not held to the core, and an account that they do not name rightly is left out.
    /// </summary>
    private async Task<bool> SayTransitAccounts(Package package, bool loadedBefore, CancellationToken cancellationToken)
    {
        var allAtZero = true;
        foreach (var currency in WhatALoadNeeds.CurrenciesOf(package))
        {
            if (!transitAccounts.TryGetValue(currency, out var transit) || await balances.AsTheBooksStand(transit, cancellationToken) is not GlAccountBalanceAnswer.Found { Balance.Amount: var held })
            {
                if (loadedBefore)
                {
                    continue;
                }

                throw new InvalidOperationException($"The chart has no GL account {transit} for {currency.Code}, and had one before the load.");
            }

            await Say($"transit {currency.Code} {transit} {PlainAmount.Text(held)}");
            allAtZero &= held == 0;
        }

        return allAtZero;
    }

    private Task Say(string line) => output.WriteLineAsync(line);

    /// <summary>R18: every answer of a page was taken in, and each record that was refused is a line.</summary>
    private static void StopAt(IEnumerable<string?> refusals)
    {
        if (refusals.OfType<string>().ToList() is { Count: > 0 } lines)
        {
            throw new LoadStopped([.. lines]);
        }
    }

    private static LoadStopped Refused(Package package, BatchRefusal reason) => new(string.Create(CultureInfo.InvariantCulture, $"batch {package.Batch.Value}: ") + reason switch
    {
        BatchRefusal.BatchLoaded { EndedOn: var on } => $"{reason.Word}. It ended on {on}: a batch number loads once. As long as that date is not closed, reconcile says whether the package came whole.",
        BatchRefusal.OtherPackage => $"{reason.Word}. It was begun with another package.",
        BatchRefusal.NotTheDayBefore { BusinessDate: var date } => NotTheDayBefore(package, date),
        _ => reason.Word,
    })
    {
        ByABatchThatIsLoaded = reason is BatchRefusal.BatchLoaded,
    };

    private static string NotTheDayBefore(Package package, BusinessDate businessDate) =>
        $"notTheDayBefore. The package is as at {package.AsAt}, and the business date is {businessDate}: the load cannot go on.";

    private static LoadStopped TryAgainLater(string what) => new($"The core is taking no business, or did not grant a lock, at {what}. What was taken on stays: run the load again.");

    /// <summary>How many the core did in this run, and how many it had done before.</summary>
    private sealed class Tally
    {
        private int _now;
        private int _before;

        public void Count(bool isNew) => _ = isNew ? _now++ : _before++;

        public void Count(IEnumerable<bool> areNew)
        {
            foreach (var isNew in areNew)
            {
                Count(isNew);
            }
        }

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{_now} {_before}");
    }

    /// <summary>An answer that stops the load (R18): what was taken on stays, and nothing more is asked for.</summary>
    private sealed class LoadStopped(params string[] why) : Exception(string.Join(' ', why))
    {
        public IReadOnlyList<string> Why { get; } = why;

        /// <summary>Whether the package was taken on by an earlier load, to its end.</summary>
        public bool ByABatchThatIsLoaded { get; init; }
    }
}
