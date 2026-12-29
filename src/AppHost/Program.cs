using Aspire.Hosting.Dotnet;
using Aspire.Hosting.ApplicationModel;

// The local run (SK3 R15 to R19): the bank on a developer's machine. Never published or deployed.

// SK3 R17: with --reset, one step drops the database and builds it again, in place of provisioning and applying.
var reset = args.Contains("--reset", StringComparer.Ordinal);

// CH9 R40 and MG1 R37: with --fineract, the hosts have the Fineract of the legacy bank as their backend, and with --newcore the bank's new core. With neither
// they have none.
var fineract = args.Contains("--fineract", StringComparer.Ordinal);
var newCore = args.Contains("--newcore", StringComparer.Ordinal);
if (fineract && newCore)
{
    Console.Error.WriteLine("A bank has one backend: give --fineract or --newcore, and not both.");
    return 2;
}

var builder = DistributedApplication.CreateBuilder([.. args.Where(arg => arg is not ("--reset" or "--fineract" or "--newcore"))]);

// SK3 R19: the ports of the local run, written here once. The dashboard's three are in Properties/launchSettings.json.
const int SqlServerPort = 14433;
const int BankApiPort = 14410;
const int BankWorkerPort = 14411;
const int OperatorPort = 14412;

const string Database = "MyBank";

// SK3 R18: five passwords, made at random on first use and kept in this project's user-secrets store.
var passwords = new[] { "sqlserver-sa", "mybank-owner", "mybank-core", "mybank-channels", "mybank-payments" }
    .ToDictionary(name => name, name => builder.AddParameter(
        $"{name}-password",
        new GenerateParameterDefault
        {
            MinLength = 22,
            Lower = true,
            Upper = true,
            Numeric = true,
            Special = false,
            MinLower = 1,
            MinUpper = 1,
            MinNumeric = 1,
        },
        secret: true,
        persist: true));

// CH2 R64: the secret of bank-api's one operator credential, named local: 32 letters and digits, made at random on first
// use and kept in the same store as the passwords. The AppHost makes no credential of a corporate customer: an operator
// issues one (CH7 R41).
var localOperatorCredential = builder.AddParameter(
    "operator-credential-local",
    new GenerateParameterDefault
    {
        MinLength = 32,
        Lower = true,
        Upper = true,
        Numeric = true,
        Special = false,
    },
    secret: true,
    persist: true);

// SK3 R16 (1): SQL Server from the image that database/sqlserver-image names (SK2 R24).
var image = File.ReadAllText(Path.Combine(builder.AppHostDirectory, "..", "..", "database", "sqlserver-image")).Trim();
var registry = image[..image.IndexOf('/')];
var tagAt = image.LastIndexOf(':');
var sqlserver = builder.AddSqlServer("sqlserver", passwords["sqlserver-sa"], port: SqlServerPort)
    .WithImageRegistry(registry)
    .WithImage(image[(registry.Length + 1)..tagAt], image[(tagAt + 1)..])
    .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "4096")
    .WithDataVolume("mybank-sqlserver-data");

var endpoint = sqlserver.Resource.PrimaryEndpoint;
ReferenceExpression ConnectionString(string user, IResourceBuilder<ParameterResource> password) => ReferenceExpression.Create(
    $"Server={endpoint.Property(EndpointProperty.Host)},{endpoint.Property(EndpointProperty.Port)};Database={Database};User ID={user};Password={password};TrustServerCertificate=true");

var admin = ConnectionString("sa", passwords["sqlserver-sa"]);
var owner = ConnectionString("mybank_owner", passwords["mybank-owner"]);
var core = ConnectionString("mybank_core", passwords["mybank-core"]);
var channels = ConnectionString("mybank_channels", passwords["mybank-channels"]);
var payments = ConnectionString("mybank_payments", passwords["mybank-payments"]);

IResourceBuilder<DotnetProjectResource> SchemaStep(string name, string verb) =>
    builder.AddDotnetProject(name, "../SchemaApplicator/MyBank.SchemaApplicator.csproj", options => options.ExcludeLaunchProfile = true)
        .WithArgs(verb)
        .WithEnvironment("ConnectionStrings__Owner", owner);

IResourceBuilder<DotnetProjectResource> WithAllFive(IResourceBuilder<DotnetProjectResource> step) => step
    .WithEnvironment("ConnectionStrings__Admin", admin)
    .WithEnvironment("ConnectionStrings__Core", core)
    .WithEnvironment("ConnectionStrings__Channels", channels)
    .WithEnvironment("ConnectionStrings__Payments", payments);

// SK3 R16 (2, 3), or R17: the schema steps, each once the one before it has exited with 0.
IResourceBuilder<DotnetProjectResource> lastSchemaStep;
if (reset)
{
    lastSchemaStep = WithAllFive(SchemaStep("schema-reset", "reset")).WaitFor(sqlserver);
}
else
{
    var provision = WithAllFive(SchemaStep("schema-provision", "provision")).WaitFor(sqlserver);
    lastSchemaStep = SchemaStep("schema-apply", "apply").WaitForCompletion(provision);
}

// SK3 R16 (4): the hosts, with the three module connection strings and neither the owner's nor the administrator's,
// and with the bank's time zone, which has no default (CL1 R34).
IResourceBuilder<DotnetProjectResource> Host(string name, string path, int port) =>
    builder.AddDotnetProject(name, path, options => options.ExcludeLaunchProfile = true)
        .WithHttpEndpoint(port: port, isProxied: false)
        .WithEnvironment("ConnectionStrings__Core", core)
        .WithEnvironment("ConnectionStrings__Channels", channels)
        .WithEnvironment("ConnectionStrings__Payments", payments)
        .WithEnvironment("Bank__TimeZone", "Pacific/Auckland")
        .WithHttpHealthCheck("/health")
        .WaitForCompletion(lastSchemaStep);

// CH2 R64: bank-api gets the operator listener on the loopback interface, and the operator credential local; bank-worker
// gets neither.
var bankApi = Host("bank-api", "../BankApi/MyBank.BankApi.csproj", BankApiPort)
    .WithEnvironment("Operator__Url", "http://127.0.0.1:" + OperatorPort.ToString(System.Globalization.CultureInfo.InvariantCulture))
    .WithEnvironment("Operator__Credentials__local", localOperatorCredential);
var bankWorker = Host("bank-worker", "../BankWorker/MyBank.BankWorker.csproj", BankWorkerPort);

// CH9 R40: the address and the password are a person's to give: they are set once, and kept in the same store as the
// passwords above. The AppHost makes neither up, does not start Fineract, and does not wait for it.
if (fineract)
{
    var baseUrl = builder.AddParameter("fineract-base-url");
    var password = builder.AddParameter("fineract-password", secret: true);
    foreach (var host in new[] { bankApi, bankWorker })
    {
        host.WithEnvironment("Backend__Name", "fineract")
            .WithEnvironment("Fineract__BaseUrl", baseUrl)
            .WithEnvironment("Fineract__Tenant", "default")
            .WithEnvironment("Fineract__User", "mifos")
            .WithEnvironment("Fineract__Password", password);
    }
}

// MG1 R37: the settlement accounts of the local bank's chart, which an operator makes once the bank runs (CL3 R29).
if (newCore)
{
    foreach (var host in new[] { bankApi, bankWorker })
    {
        host.WithEnvironment("Backend__Name", "newcore")
            .WithEnvironment("NewCore__SettlementAccounts__NZD", "1010-NZD")
            .WithEnvironment("NewCore__SettlementAccounts__USD", "1010-USD");
    }
}

builder.Build().Run();
return 0;
