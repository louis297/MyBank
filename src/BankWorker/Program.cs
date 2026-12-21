using MyBank.Channels;
using MyBank.Channels.Intake;
using MyBank.SchemaApplicator;
using MyBank.ServiceDefaults;

// The host's name, written here once (SK3 R10).
const string name = "bank-worker";

// CH2 R48 and R49: bank-worker composes the work of Channels: the store, intake and the check channels:feeds. It
// maps no route of Channels. No backend is given to it before CH9, so intake runs no tick.
var channels = new HostComposition(
    builder =>
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddChannelsStore(builder.Configuration);
        builder.Services.AddChannelsIntake(builder.Configuration, backend: null);
    },
    _ => { });

return await BankHost.RunAsync(args, name, async (configuration, cancellationToken) =>
{
    // CH2 R50: settings of intake that are wrong are configuration that is wrong, found before anything is connected.
    var intakeProblems = IntakeSettings.Check(configuration);
    if (intakeProblems.Count > 0)
    {
        var wrong = new StartupCheckOutcome(StartupCheckResult.ConfigurationWrong, intakeProblems);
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
