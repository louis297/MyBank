using MyBank.Channels;
using MyBank.SchemaApplicator;
using MyBank.ServiceDefaults;

// The host's name, written here once (SK3 R10).
const string name = "bank-api";

// CH1 R13 and CH2 R48: bank-api composes Channels: the frame of the outward contract, the store and the check
// channels:feeds. It runs no intake.
var channels = new HostComposition(
    builder =>
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddChannelsStore(builder.Configuration);
        builder.AddChannels();
    },
    app => app.MapChannels());

return await BankHost.RunAsync(args, name, async (configuration, cancellationToken) =>
{
    // CH1 R20: stand-in credentials that are wrong are configuration that is wrong, found before anything is connected.
    var credentialProblems = StandInCredentials.Check(configuration);
    if (credentialProblems.Count > 0)
    {
        var wrong = new StartupCheckOutcome(StartupCheckResult.ConfigurationWrong, credentialProblems);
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
