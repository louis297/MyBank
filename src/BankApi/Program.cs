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
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products;
using MyBank.Payments;
using MyBank.Payments.Waiting;
using MyBank.Platform.Operator;
using MyBank.SchemaApplicator;
using MyBank.ServiceDefaults;

// The host's name, written here once (SK3 R10).
const string name = "bank-api";

// CH1 R13 and CH2 R48: bank-api composes Channels: the frame of the outward contract, the store and the check
// channels:feeds. It runs no intake. CH4 R47: it also composes the store of Payments and the taking of an instruction,
// which the payment route hands to. CL1 R27, CL2 R17, CL4 R15, CL5 R23, CL7 R22, PE1 R22, PE2 R34 and PE3 R27: before them it composes the new core, and
// what an operator asks of it, whichever backend stands behind the port. It has the read of a run of EOD, and makes none.
var channels = new HostComposition(
    builder =>
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddLedger(builder.Configuration);
        builder.Services.AddLedgerOperatorUseCases();
        builder.Services.AddProducts(builder.Configuration);
        builder.Services.AddProductsOperatorUseCases();
        builder.Services.AddAccounts(builder.Configuration);
        builder.Services.AddBooksHealthCheck();
        builder.Services.AddInterest(builder.Configuration);
        builder.Services.AddInterestReads();
        builder.Services.AddEod(builder.Configuration);
        builder.Services.AddEodHealthCheck();
        builder.Services.AddAccountsOperatorUseCases();
        builder.Services.AddAccountPostings();
        builder.Services.AddAccountRestraints();
        builder.Services.AddInterestOperatorUseCases();
        builder.Services.AddBooksProving();
        builder.Services.AddChannelsStore(builder.Configuration);
        builder.Services.AddChannelsCredentials();
        builder.AddChannels();

        // CH2 R53 to R56, CH5 R24, CL1 R25, CL2 R16, CL4 R14, CL5 R22, CL6 R16, CL7 R21, PE1 R21, PE2 R33 and PE3 R26: the operator frame, at the operator listener, before the frame of the outward contract.
        builder.AddOperatorFrame(
        [
            .. MyBank.Core.Ledger.OperatorRoutes.Table,
            .. MyBank.Core.Products.OperatorRoutes.Table,
            .. MyBank.Core.Accounts.OperatorRoutes.Table,
            .. MyBank.Core.Interest.OperatorRoutes.Table,
            .. MyBank.Core.Eod.OperatorRoutes.Table,
            .. MyBank.Channels.OperatorRoutes.Table,
            .. MyBank.Payments.OperatorRoutes.Table,
        ]);

        // CH9 R1 to R4 and MG1 R4 to R6: the backend that the configuration names. Whoever uses it asks for an interface of the port.
        var hasBackend = AddBackend(builder.Services, builder.Configuration);
        if (hasBackend)
        {
            // CO2 R18 and R20: the name that the health checks report, and the booking gate, which is closed while a feed is in another backend.
            builder.Services.AddChannelsHostBackend(BackendName(builder.Configuration)!);
        }

        builder.Services.AddChannelsBackendWatch(
            builder.Configuration,
            hasBackend ? provider => provider.GetRequiredService<IBackendBusinessDate>() : null);
        builder.Services.AddPayments(
            builder.Configuration,
            hasBackend ? provider => provider.GetRequiredService<IBackendBooking>() : null);
        builder.Services.AddPaymentsTaking();

        // CH5 R33 and R34: what an operator asks of simulated clearing is recorded here, with a backend or with none, and
        // bank-worker carries it out. A recall (CH6 R35 and R36) is answered here, and needs a backend.
        builder.Services.AddPaymentsOperatorUseCases();

        // CO2 R11 and R13: the carry-over of the feeds to this host's backend, and its check, which asks that backend when the feeds are to go on in it.
        builder.Services.AddChannelsCarryingOver(hasBackend
            ? provider => new IntakeBackend(provider.GetRequiredService<IBackendActivity>(), provider.GetRequiredService<IBackendBusinessDate>())
            : null);
    },
    app =>
    {
        app.MapOperatorFrame();
        app.MapChannels();

        // The backend is made as the host composes, and says which it is and where. With none, the host says what it does
        // not do (CH4 R48, CH6 R36).
        if (app.Services.GetService<IBackendBooking>() is null)
        {
            app.Logger.LogWarning("There is no backend: until one is configured, {Host} takes no payment instruction, and no return instruction.", name);
        }
    });

return await BankHost.RunAsync(args, name, async (configuration, cancellationToken) =>
{
    // CH2 R54 and R56, with the name that EOD goes by, CH7 R31, CH9 R2 and R27, and CL1 R28: the operator listener, the operator credentials, the bank's time
    // zone and the EOD start time, the backend, its watch and the limit of waiting work, checked before anything is connected. A problem in any of them is configuration
    // that is wrong.
    var problems = OperatorListener.Check(configuration)
        .Concat(OperatorCredentials.Check(configuration, AskedBy.Eod.Name))
        .Concat(LedgerSettings.Check(configuration))
        .Concat(BackendProblems(configuration))
        .Concat(BackendWatchSettings.Check(configuration))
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
