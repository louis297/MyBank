using MyBank.Backends.Fineract;
using MyBank.Channels;
using MyBank.Channels.Backend;
using MyBank.Channels.Intake;
using MyBank.Core.Accounts;
using MyBank.Core.Eod;
using MyBank.Core.Interest;
using MyBank.Core.Ledger;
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
// backend none of the three runs a tick, and there is no backend watch. CL1 R27, CL2 R17, CL4 R15, CL5 R23, CL6 R17, PE1 R22, PE2 R34 and PE3 R27: before them it composes the new
// core and EOD, which needs no backend.
var channels = new HostComposition(
    builder =>
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddLedger(builder.Configuration);
        builder.Services.AddProducts(builder.Configuration);
        builder.Services.AddAccounts(builder.Configuration);
        builder.Services.AddBooksProving();
        builder.Services.AddInterest(builder.Configuration);
        builder.Services.AddInterestReads();
        builder.Services.AddEod(builder.Configuration);
        builder.Services.AddEodWork(builder.Configuration);
        builder.Services.AddBooksHealthCheck();
        builder.Services.AddEodHealthCheck();
        builder.Services.AddChannelsStore(builder.Configuration);

        // CH9 R1 to R4: the backend that the configuration names. With a problem in its settings there is none to
        // compose, and the check below ends the host.
        if (HasBackend(builder.Configuration))
        {
            var settings = FineractSettings.From(key => builder.Configuration[key]);
            builder.Services.AddSingleton(provider =>
            {
                var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger<FineractBackend>();
                logger.LogInformation("{Host} has the backend {Backend} at {BaseAddress}.", name, FineractBackend.BackendName, settings.BaseAddress);
                return new FineractBackend(
                    settings,
                    provider.GetRequiredService<TimeProvider>(),
                    line => logger.LogWarning("{Message}", line),
                    line => logger.LogError("{Message}", line));
            });
        }

        builder.Services.AddChannelsIntake(
            builder.Configuration,
            HasBackend(builder.Configuration)
                ? provider => new IntakeBackend(provider.GetRequiredService<FineractBackend>(), provider.GetRequiredService<FineractBackend>())
                : null);
        builder.Services.AddChannelsBackendWatch(
            builder.Configuration,
            HasBackend(builder.Configuration) ? provider => provider.GetRequiredService<FineractBackend>() : null);
        builder.Services.AddPayments(
            builder.Configuration,
            HasBackend(builder.Configuration) ? provider => provider.GetRequiredService<FineractBackend>() : null);
        builder.Services.AddPaymentsCompletion(builder.Configuration);
        builder.Services.AddPaymentsClearing(
            builder.Configuration,
            HasBackend(builder.Configuration) ? provider => provider.GetRequiredService<FineractBackend>() : null);
    },
    // The backend is made as the host composes, and says which it is and where.
    app => app.Services.GetService<FineractBackend>());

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

// CH9 R1 and R2: the problems of the backend's name, and of its settings when it has one.
static IReadOnlyList<string> BackendProblems(IConfiguration configuration) =>
[
    .. BackendSetting.Check(configuration, FineractBackend.BackendName),
    .. BackendSetting.Name(configuration, FineractBackend.BackendName) is null ? [] : FineractSettings.Check(key => configuration[key]),
];

static bool HasBackend(IConfiguration configuration) =>
    BackendSetting.Name(configuration, FineractBackend.BackendName) is not null && BackendProblems(configuration).Count == 0;
