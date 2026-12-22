using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R26: Fineract's business date on the port, and the answers of R24.</summary>
public sealed class BusinessDateTests : AdapterFixture
{
    [Test]
    public async Task It_is_the_date_of_the_business_date_and_not_of_the_COB_date()
    {
        Handler.ThenCanned(200, Canned.BusinessDate);

        Assert.That(await CannedBackend().CurrentBusinessDate(CancellationToken.None), Is.EqualTo(new BusinessDateAnswer.Found(BusinessDate.Of(2026, 12, 6))));
    }

    [TestCase("[]")]
    [TestCase("[{\"type\":\"COB_DATE\",\"date\":[2026,12,5]}]")]
    public async Task With_none_the_answer_is_unreachable_and_says_so(string body)
    {
        Handler.Then(200, body);

        Assert.That(await Reason(CannedBackend()), Does.Contain("Fineract has no business date"));
    }

    [TestCase("{}")]
    [TestCase("[{\"type\":\"BUSINESS_DATE\"}]")]
    [TestCase("[{\"type\":\"BUSINESS_DATE\",\"date\":[2026,2,30]}]")]
    [TestCase("[{\"type\":\"BUSINESS_DATE\",\"date\":\"2026-12-06\"}]")]
    public async Task An_answer_that_lacks_it_or_has_it_in_another_form_is_unusable(string body)
    {
        Handler.Then(200, body);

        Assert.That(await Reason(CannedBackend()), Does.Contain("GET /businessdate").And.Contain("unusable").And.Contain("200"));
    }

    [Test]
    public async Task A_refusal_and_a_refused_credential_are_unreachable()
    {
        Handler.Then(403, "{\"userMessageGlobalisationCode\":\"error.msg.not.authorized\",\"defaultUserMessage\":\"The requested resource is closed.\"}");
        Handler.ThenCanned(401, Canned.WrongPassword);
        var backend = CannedBackend();

        Assert.That(await Reason(backend), Does.Contain("403").And.Contain("error.msg.not.authorized"));
        Assert.That(await Reason(backend), Does.Contain("credential was refused"));
    }

    [Test]
    public async Task It_is_read_anew_at_every_call_and_unreachable_while_Fineract_gives_no_answer()
    {
        var standIn = await StartStandIn();
        var backend = BackendOf(standIn.BaseAddress);

        var first = await backend.CurrentBusinessDate(CancellationToken.None);
        standIn.BusinessDate = new DateOnly(2026, 12, 7);
        var second = await backend.CurrentBusinessDate(CancellationToken.None);
        standIn.GoAway();
        var gone = await Reason(backend);

        Assert.That(first, Is.EqualTo(new BusinessDateAnswer.Found(BusinessDate.Of(2026, 12, 6))));
        Assert.That(second, Is.EqualTo(new BusinessDateAnswer.Found(BusinessDate.Of(2026, 12, 7))));
        Assert.That(gone, Does.Contain("no answer"));
    }

    [Test]
    public async Task With_no_response_it_is_unreachable_after_30_seconds()
    {
        var standIn = await StartStandIn();
        standIn.GiveNoResponse();

        var asked = Reason(BackendOf(standIn.BaseAddress));
        await Until(() => standIn.Requests.Count == 1 || asked.IsCompleted);
        Time.Advance(TimeSpan.FromSeconds(30));

        Assert.That(await asked, Does.Contain("no answer"));
    }

    private static async Task<string> Reason(FineractBackend backend)
    {
        var answer = await backend.CurrentBusinessDate(CancellationToken.None);
        Assert.That(answer, Is.TypeOf<BusinessDateAnswer.Unreachable>());
        var reason = ((BusinessDateAnswer.Unreachable)answer).Reason;
        AssertClean(reason);
        return reason;
    }
}
