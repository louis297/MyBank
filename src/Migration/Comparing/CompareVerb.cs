using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Interest.Domain;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.Migration.Plans;
using MyBank.Migration.Reconciling;

namespace MyBank.Migration.Comparing;

/// <summary>MG8 R23: the verb <c>compare</c>, which sets what the new core did in a parallel run against what the legacy bank did.</summary>
internal static class CompareVerb
{
    private const string Name = "compare";

    private const string NothingWritten = "No parallel run report was written.";

    public static Verb Verb { get; } = new(
        Name, $"{Name} <package> <plans> <legacy figures> <file>", WhatIsWrong, run => BankSide.Run(Name, NamedGlAccounts.None, run, (core, _) => Compare(core, run)));

    private static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [_, _, _, _] => null,
        [_, _, _, _, var fifth, ..] => $"One argument too many: {fifth}.",
        _ => $"The verb {Name} needs the folder of a package, the folder of the plans, the file of the legacy figures and a file.",
    };

    /// <summary>Where the report is to lie is looked at first, and the file is written last, once everything is worked out (MG5 R25).</summary>
    private static async Task<int> Compare(IServiceProvider core, VerbRun run)
    {
        string[] paths = [.. run.Arguments.Select(Path.GetFullPath)];
        if (ReportFile.WhyNot(paths[3], "A parallel run report") is { } why)
        {
            return await BankSide.Say(run.Error, [why], ExitCode.Failed);
        }

        try
        {
            var package = await core.GetRequiredService<PackageReading>().Read(paths[0], CancellationToken.None);
            var plans = await core.GetRequiredService<PlansReading>().Read(paths[1], package.AsAt, CancellationToken.None);
            var figures = await core.GetRequiredService<LegacyFiguresReading>().Read(paths[2], CancellationToken.None);
            HoldToTheRun(figures, package, plans.Dates);
            var report = await Report(core.GetRequiredService<CoreAfterARun>(), package, plans, figures);
            await ReportFile.Write(paths[3], report.Lines);
            return await BankSide.Say(
                run.Output,
                [$"package {package.Name}", $"legacy-figures {figures.Sha256}", .. report.LinesOfTheFigures, report.Result],
                report.Passes ? ExitCode.Done : ExitCode.DoesNotAgree);
        }
        catch (RunRefused refused)
        {
            return await BankSide.Say(run.Error, [refused.Message, NothingWritten], ExitCode.Failed);
        }
    }

    /// <summary>The legacy figures are of this run: from the day of the package to the last date of the plans, with a line for each account that was taken on.</summary>
    private static void HoldToTheRun(LegacyFigures figures, Package package, DatesOfARun dates)
    {
        if (figures.Since != package.AsAt || figures.AsAt != dates.Last)
        {
            throw new RunRefused(
                $"The legacy figures are of another run: since {figures.Since} and as at {figures.AsAt}. The package is as at {package.AsAt}, and the last date of the plans is {dates.Last}.");
        }

        foreach (var account in package.Accounts.Select(its => its.Account))
        {
            if (!figures.Accounts.TryGetValue(account.Number, out var legacy))
            {
                throw new RunRefused($"account {account.Number}: the package brings it, and the legacy figures have no line for it.");
            }

            if (legacy.Currency != account.Balance.Currency)
            {
                throw new RunRefused($"account {account.Number}: the package has it in {account.Balance.Currency}, and the legacy figures in {legacy.Currency}.");
            }
        }
    }

    private static async Task<ParallelRunReport> Report(CoreAfterARun core, Package package, PlansOfARun plans, LegacyFigures figures)
    {
        if (await core.WhyNot(package, plans.Dates, CancellationToken.None) is { } why)
        {
            throw new RunRefused(why);
        }

        var business = BusinessOfARun.Of(package.Accounts.Select(account => account.Account.Number), plans);
        var left = business.Left.Select(its => its.Account).ToHashSet();
        var (rates, customers) = (package.Products.ToDictionary(product => product.Code, product => product.Rate), package.Customers.ToDictionary(customer => customer.Customer.Number));
        var periods = await core.DormancyPeriods(CancellationToken.None);
        var ratesOfTheCore = await core.Rates([.. rates.Where(its => its.Value is null).Select(its => its.Key)], plans.Dates, CancellationToken.None);
        var compared = new List<ComparedAccount>();
        foreach (var brought in package.Accounts.Where(its => !left.Contains(its.Account.Number)).OrderBy(its => its.Account.Number.Value, StringComparer.Ordinal))
        {
            var account = brought.Account;
            var (customer, taxData) = customers[account.Customer];
            compared.Add(ComparedAccount.Of(new AccountOfARun
            {
                Number = account.Number,
                Currency = account.Balance.Currency,
                Rate = rates[account.Product]?.Value,
                InterestOfItsOwn = rates[account.Product] is null ? InterestOfItsOwn(brought) : null,
                HasTaxData = taxData is not null,
                ChosenRate = taxData?.ChosenRate?.Value,
                RateOfTax = RateOfTax.Of(customer.Content.Kind, taxData),
                FirstOpenedOn = account.FirstOpenedOn,
                HasToBeDormant = DormancyInARun.Comes(account.UnusedSince, business.UsesOf(account.Number), periods[account.Product], plans.Dates),
                Dates = plans.Dates,
                Core = await core.Of(account.Number, package.AsAt, CancellationToken.None),
                Legacy = figures.Accounts[account.Number].Side,
            }));
        }

        return new ParallelRunReport
        {
            Package = package.Name,
            LegacyFigures = figures.Sha256,
            Business = business,
            Accounts = compared,
            Own = await core.OwnBooks(CancellationToken.None),
            Tax = await core.Tax(plans.Dates, CancellationToken.None),
        };

        decimal InterestOfItsOwn(AccountWithInterest brought)
        {
            var (account, ofItsProduct) = (brought.Account, ratesOfTheCore.GetValueOrDefault(brought.Account.Product));
            return InterestOfARun.Earned(
                brought.OpeningAccruedInterest.Amount, account.Balance.Amount, business.MovementsOf(account.Number), date => ofItsProduct?.GetValueOrDefault(date) ?? 0, plans.Dates);
        }
    }
}
