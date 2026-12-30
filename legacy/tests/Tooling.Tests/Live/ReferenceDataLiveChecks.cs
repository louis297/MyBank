namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG2 R26: the live checks of LG2. They run after <c>load</c>, against the Fineract that <c>start</c> brought up,
/// only when <c>MYBANK_LEGACY_TEST_FINERACT</c> holds the address it listens at. Each uses the real client. None
/// writes.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class ReferenceDataLiveChecks
{
    private SocketsHttpHandler _network = null!;
    private FineractClient _client = null!;

    [SetUp]
    public void FindFineract()
    {
        var origin = LiveChecks.AddressOrSkip(LiveChecks.DefaultBank);
        _network = new SocketsHttpHandler();
        _client = new FineractClient(
            _network, TimeProvider.System, new Uri(origin, "/fineract-provider/api/v1"), "default", "mifos", LiveChecks.StoreApiPassword());
    }

    [TearDown]
    public void Close() => _network?.Dispose();

    [Test]
    public async Task The_reads_of_the_load_find_every_piece_as_ruled()
    {
        var reading = await ReferenceReader.Read(_client);

        Assert.That(
            reading.Pieces.Where(piece => piece.State != PieceState.AsRuled)
                .Select(piece => $"{piece.Kind} {piece.Key}: {piece.State} {string.Join("; ", piece.Differences)}"),
            Is.Empty);
    }

    [Test]
    public async Task Each_of_the_four_products_has_two_decimal_places_and_cash_accounting()
    {
        var reading = await ReferenceReader.Read(_client);

        foreach (var product in reading.Of(PieceKind.Product))
        {
            var answer = (Answer)await _client.Send(HttpMethod.Get, $"/savingsproducts/{product.Id}");

            Assert.That(answer.Body.GetProperty("currency").GetProperty("decimalPlaces").GetInt32(), Is.EqualTo(2), product.Key);
            Assert.That(answer.Body.GetProperty("accountingRule").GetProperty("id").GetInt32(), Is.EqualTo(2), product.Key);
        }

        Assert.That(reading.Of(PieceKind.Product).Count(), Is.EqualTo(4));
    }

    [Test]
    public async Task The_business_date_is_switched_on()
    {
        var answer = (Answer)await _client.Send(HttpMethod.Get, "/configurations/name/enable-business-date");

        Assert.That(answer.Body.GetProperty("enabled").GetBoolean(), Is.True);
    }

    [Test]
    public async Task An_external_id_no_account_can_have_is_a_refusal_404_resource_not_found()
    {
        Assert.That(AccountNumber.Read("99-0001-0000003-000").Problem, Is.EqualTo(AccountNumberProblem.Check));

        var result = await _client.Send(HttpMethod.Get, "/savingsaccounts/external-id/99-0001-0000003-000");

        var refusal = (Refusal)result;
        Assert.That(refusal.Status, Is.EqualTo(404));
        Assert.That(refusal.Code, Is.EqualTo("error.msg.resource.not.found"));
    }
}
