using MyBank.Backends.Fineract;
using MyBank.Backends.NewCore;
using MyBank.Backends.Port;
using MyBank.Channels;
using MyBank.Channels.Backend;
using MyBank.Channels.Intake;
using MyBank.Core.Accounts;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Eod;
using MyBank.Core.Interest;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products;
using MyBank.Payments;
using MyBank.Payments.Clearing;
using MyBank.Payments.Completion;
using MyBank.Payments.Waiting;
using MyBank.SchemaApplicator;
using MyBank.ServiceDefaults;

// The host's name, written here once (SK3 R10).
const string name = "bank-worker";

// CH2 R48 and R49: bank-worker composes the work of Channels: the store, intake and the check channels:feeds. It
// maps no route of Channels. CH4 R47 and CH5 R33: it also composes the store of Payments, completion and clearing. With no
// backend none of the three runs a tick, and there is no backend watch. CL1 R27, CL2 R17, CL4 R15, CL5 R23, CL6 R17, PE1 R22, PE2 R34, PE3 R27 and MG1 R6: before them it composes the new
// core, with the postings to an account that its adapter asks for, and EOD, which needs no backend.
var channels = new HostComposition(
    builder =>
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddLedger(builder.Configuration);
        builder.Services.AddProducts(builder.Configuration);
        builder.Services.AddAccounts(builder.Configuration);
        builder.Services.AddAccountPostings();
        builder.Services.AddBooksProving();
        builder.Services.AddInterest(builder.Configuration);
        builder.Services.AddInterestReads();
        builder.Services.AddEod(builder.Configuration);
        builder.Services.AddEodWork(builder.Configuration);
        builder.Services.AddBooksHealthCheck();
        builder.Services.AddEodHealthCheck();
        builder.Services.AddChannelsStore(builder.Configuration);

        // CH9 R1 to R4 and MG1 R4 to R6: the backend that the configuration names. Whoever uses it asks for an interface of the port.
        var hasBackend = AddBackend(builder.Services, builder.Configuration);
        if (hasBackend)
        {
            // CO2 R18 and R20: the name that the health checks report, and the booking gate, which is closed while a feed is in another backend.
            builder.Services.AddChannelsHostBackend(BackendName(builder.Configuration)!);
        }

        builder.Services.AddChannelsIntake(
            builder.Configuration,
            hasBackend
                ? provider => new IntakeBackend(provider.GetRequiredService<IBackendActivity>(), provider.GetRequiredService<IBackendBusinessDate>())
                : null);
        builder.Services.AddChannelsBackendWatch(
            builder.Configuration,
            hasBackend ? provider => provider.GetRequiredService<IBackendBusinessDate>() : null);
        builder.Services.AddPayments(
            builder.Configuration,
            hasBackend ? provider => provider.GetRequiredService<IBackendBooking>() : null);
        builder.Services.AddPaymentsCompletion(builder.Configuration);
        builder.Services.AddPaymentsClearing(
            builder.Configuration,
            hasBackend ? provider => provider.GetRequiredService<IBackendBooking>() : null);
    },
    // The backend is made as the host composes, and says which it is and where.
    app => app.Services.GetService<IBackendBooking>());

return await BankHost.RunAsync(args, name, async (configuration, cancellationToken) =>
{
    // CH2 R50, CH4 R47, CH5 R33, CH7 R31, CH9 R2 and R27, and CL1 R28: settings that are wrong are configuration that is wrong, found before anything is connected.
    var problems = LedgerSettings.Check(configuration)
        .Concat(EodSettings.Check(configuration))
        .Concat(BackendProblems(configuration))
        .Concat(BackendWatchSettings.Check(configuration))
        .Concat(IntakeSettings.Check(configuration))
        .Concat(CompletionSettings.Check(configuration))
        .Concat(ClearingSettings.Check(configuration))
        .Concat(WaitingSettings.Check(configuration))
        .ToList();
    if (problems.Count > 0)
    {
        var wrong = new StartupCheckOutcome(StartupCheckResult.ConfigurationWrong, problems);
        return new StartGate(wrong.ExitCode, wrong.Problems, string.Empty);
    }

    var connectionStrings = configuration.GetSection("ConnectionStrings").GetChildren()
        .Select(child => KeyValuePair.Create(child.Key, child.Value));
    var outcome = await StartupCheck.RunAsync(connectionStrings, ScriptSet.Carried, cancellationToken);
    var count = ScriptSet.Carried.Count;
    return new StartGate(
        outcome.ExitCode,
        outcome.Problems,
        $"The schema journal matches this build: {count} script{(count == 1 ? string.Empty : "s")}.");
}, channels);

// CH9 R1 and MG1 R4: the name of the backend, or null for none.
static string? BackendName(IConfiguration configuration) => BackendSetting.Name(configuration, FineractBackend.BackendName, NewCoreBackend.BackendName);

// CH9 R1 and R2, MG1 R4 and R5: the problems of the backend's name, and of the settings of the backend that it names.
static IReadOnlyList<string> BackendProblems(IConfiguration configuration) =>
[
    .. BackendSetting.Check(configuration, FineractBackend.BackendName, NewCoreBackend.BackendName),
    .. BackendName(configuration) switch
    {
        FineractBackend.BackendName => FineractSettings.Check(key => configuration[key]),
        NewCoreBackend.BackendName => NewCoreSettings.Check(Below(configuration)),
        _ => [],
    },
];

// The settings directly below a key.
static Func<string, IEnumerable<KeyValuePair<string, string?>>> Below(IConfiguration configuration) =>
    key => configuration.GetSection(key).GetChildren().Select(child => KeyValuePair.Create(child.Key, child.Value));

// Composes the backend that the configuration names, one or none, and says whether there is one. With a problem in its settings there is none to compose, and
// the check of the configuration ends the host.
static bool AddBackend(IServiceCollection services, IConfiguration configuration)
{
    if (BackendProblems(configuration).Count > 0)
    {
        return false;
    }

    switch (BackendName(configuration))
    {
        case FineractBackend.BackendName:
            var fineract = FineractSettings.From(key => configuration[key]);
            services.AddSingleton(provider =>
            {
                var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger<FineractBackend>();
                logger.LogInformation("{Host} has the backend {Backend} at {BaseAddress}.", name, FineractBackend.BackendName, fineract.BaseAddress);
                return new FineractBackend(
                    fineract,
                    provider.GetRequiredService<TimeProvider>(),
                    line => logger.LogWarning("{Message}", line),
                    line => logger.LogError("{Message}", line));
            });
            AddThePort<FineractBackend>(services);
            return true;

        case NewCoreBackend.BackendName:
            var newCore = NewCoreSettings.From(Below(configuration));
            services.AddSingleton(provider =>
            {
                var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger<NewCoreBackend>();
                logger.LogInformation(
                    "{Host} has the backend {Backend} with the settlement accounts {SettlementAccounts}.", name, NewCoreBackend.BackendName, newCore.ToLogText());
                return new NewCoreBackend(
                    provider.GetRequiredService<AccountLinesReading>(),
                    provider.GetRequiredService<AccountReading>(),
                    provider.GetRequiredService<AccountPostings>(),
                    provider.GetRequiredService<IAccountNumberRule>(),
                    provider.GetRequiredService<BusinessDateReading>(),
                    newCore,
                    line => logger.LogError("{Message}", line));
            });
            AddThePort<NewCoreBackend>(services);
            return true;

        default:
            return false;
    }
}

// The one backend, under each interface of the port.
static void AddThePort<TBackend>(IServiceCollection services)
    where TBackend : class, IBackendActivity, IBackendBusinessDate, IBackendBooking => services
    .AddSingleton<IBackendActivity>(provider => provider.GetRequiredService<TBackend>())
    .AddSingleton<IBackendBusinessDate>(provider => provider.GetRequiredService<TBackend>())
    .AddSingleton<IBackendBooking>(provider => provider.GetRequiredService<TBackend>());
