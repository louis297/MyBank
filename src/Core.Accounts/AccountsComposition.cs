using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Health;
using MyBank.Core.Accounts.Openings;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.TakingOn;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Accounts;

/// <summary>
/// What a host adds of customers and accounts (CL2 R17, PE1 R22), after the ledger and the products: the runner of module transactions and the
/// taking of the business date are the ledger's, and the read of a product is that of Core.Products. The host registers the clock.
/// </summary>
public static class AccountsComposition
{
    /// <summary>
    /// Adds the store of Core.Accounts, over the module connection string of the new core; the account number rule of the new core; and the reads of a
    /// customer, of the customers of a list, of the customers with their accounts (PE7 R1), of an account, with and without its dormancy date (PE5 R14), of the accounts with their products, of the customers and the accounts that a batch brought (MG5 R22 and R23), of the lines
    /// of an account, of its balance on a value date, of its holds and of its changes of state (PE5 R14), the comparison of the subledger with the GL, the
    /// reads of the last proof run and of the proof runs in pages, the way in for the bank's own postings (PE2 R11), the use case that takes customers on and the operation that takes accounts on (MG3 R13 and R19), and the operation that makes dormant the
    /// accounts of a business date (PE5 R10). The host has checked its settings.
    /// </summary>
    public static IServiceCollection AddAccounts(this IServiceCollection services, IConfiguration configuration) => services
        .AddSingleton(_ => AccountsStore.Contexts(configuration.GetConnectionString(LedgerStore.ConnectionStringName) ?? string.Empty))
        .AddSingleton<IAccountNumberRule>(NewZealandAccountNumberRule.OfTheNewCore)
        .AddSingleton<CustomerReading>()
        .AddSingleton<CustomersReading>()
        .AddSingleton<CustomersWithAccountsReading>()
        .AddSingleton<AccountReading>()
        .AddSingleton<AccountWithDormancyDateReading>()
        .AddSingleton<AccountsWithProductsReading>()
        .AddSingleton<CustomersOfABatchReading>()
        .AddSingleton<AccountsOfABatchReading>()
        .AddSingleton<AccountLinesReading>()
        .AddSingleton<ValueDateBalanceReading>()
        .AddSingleton<AccountHoldsReading>()
        .AddSingleton<AccountStateChangesReading>()
        .AddSingleton<SubledgerComparing>()
        .AddSingleton<LastProofRunReading>()
        .AddSingleton<ProofRunsReading>()
        .AddSingleton<BankPostings>()
        .AddSingleton<CustomersTakingOn>()
        .AddSingleton<AccountsTakingOn>()
        .AddSingleton<MakingDormant>();

    /// <summary>
    /// Adds the health check core:books (CL6 R14), beside <see cref="AddAccounts"/> and after the checks that the host added before: that of the
    /// ledger is one of them.
    /// </summary>
    public static IServiceCollection AddBooksHealthCheck(this IServiceCollection services)
    {
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            BooksHealthCheck.Name,
            provider => ActivatorUtilities.CreateInstance<BooksHealthCheck>(provider),
            HealthStatus.Unhealthy,
            tags: null,
            timeout: BooksHealthCheck.Timeout));
        return services;
    }

    /// <summary>
    /// Adds what an operator asks of Core.Accounts and no other work does (R7 and R12; CL7 R16), beside <see cref="AddAccounts"/>: what the
    /// routes of <see cref="OperatorRoutes"/> call in bank-api.
    /// </summary>
    public static IServiceCollection AddAccountsOperatorUseCases(this IServiceCollection services) => services
        .AddSingleton<CustomerOpening>()
        .AddSingleton<AccountOpening>()
        .AddSingleton<PostingReversing>();

    /// <summary>
    /// Adds the use cases of a credit, a debit and a transfer (CL7 R13), beside <see cref="AddAccounts"/>: what the routes of account
    /// postings call in bank-api, and the new-core adapter in both hosts (MG1 R6 and R22).
    /// </summary>
    public static IServiceCollection AddAccountPostings(this IServiceCollection services) => services.AddSingleton<AccountPostings>();

    /// <summary>
    /// Adds the use cases that restrain an account (CL5 R23), beside <see cref="AddAccounts"/>: a hold and its release, an account freeze and
    /// its lifting, whose routes are in <see cref="OperatorRoutes"/>; and the operation that changes a state (PE2 R13), which the use case of Core.Interest
    /// calls in bank-api.
    /// </summary>
    public static IServiceCollection AddAccountRestraints(this IServiceCollection services) => services
        .AddSingleton<HoldPlacing>()
        .AddSingleton<HoldReleasing>()
        .AddSingleton<AccountFreezePlacing>()
        .AddSingleton<AccountFreezeLifting>()
        .AddSingleton<AccountStateChanging>();

    /// <summary>
    /// Adds the use case that proves the books (CL6 R17, PE3 R27), beside <see cref="AddAccounts"/>: what a route of <see cref="OperatorRoutes"/>
    /// calls in bank-api, and the last step of EOD in bank-worker.
    /// </summary>
    public static IServiceCollection AddBooksProving(this IServiceCollection services) => services.AddSingleton<BooksProving>();
}
