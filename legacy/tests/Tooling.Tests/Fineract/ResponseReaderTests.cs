using System.Text;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG1 R16, R17: reading a response. Each test is one canned response and what is made of it.</summary>
public sealed class ResponseReaderTests
{
    private const string Get = "GET";
    private const string Path = "/users/999";

    private static FineractResult Read(int status, byte[] body, bool holdsPassword = false) =>
        ResponseReader.Read(Get, Path, status, body, holdsPassword);

    private static FineractFailure Fails(int status, byte[] body) =>
        Assert.Throws<FineractFailure>(() => Read(status, body))!;

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    [Test]
    public void Status_200_with_a_JSON_body_is_an_answer_with_that_body()
    {
        var result = Read(200, Canned.Body("users"));

        var answer = (Answer)result;
        Assert.That(answer.Body.GetArrayLength(), Is.EqualTo(3));
        Assert.That(answer.Body[0].GetProperty("username").GetString(), Is.EqualTo("interopUser"));
    }

    [Test]
    public void Status_401_in_the_other_shape_is_a_failure_credential_refused()
    {
        var failure = Fails(401, Canned.Body("other-shape-401"));

        Assert.That(failure.Kind, Is.EqualTo(FailureKind.CredentialRefused));
    }

    [Test]
    public void Status_401_in_Fineracts_shape_is_a_failure_credential_refused_because_the_status_decides_first()
    {
        var failure = Fails(401, Canned.Body("authentication-refused"));

        Assert.That(failure.Kind, Is.EqualTo(FailureKind.CredentialRefused));
    }

    [Test]
    public void Status_404_with_resource_not_found_is_a_refusal_with_one_entry_for_the_parameter_id()
    {
        var refusal = (Refusal)Read(404, Canned.Body("resource-not-found"));

        Assert.That(refusal.Status, Is.EqualTo(404));
        Assert.That(refusal.Code, Is.EqualTo("error.msg.resource.not.found"));
        Assert.That(refusal.Entries.Select(entry => (entry.Code, entry.ParameterName)),
            Is.EqualTo(new[] { ("error.msg.user.id.invalid", (string?)"id") }));
        Assert.That(refusal.Message, Is.EqualTo("The requested resource is not available."));
    }

    [Test]
    public void Status_404_in_the_other_shape_is_a_failure_unexpected_with_the_status()
    {
        var failure = Fails(404, Canned.Body("other-shape-404"));

        Assert.That(failure.Kind, Is.EqualTo(FailureKind.Unexpected));
        Assert.That(failure.Status, Is.EqualTo(404));
        Assert.That(failure.Method, Is.EqualTo(Get));
        Assert.That(failure.RequestPath, Is.EqualTo(Path));
    }

    [Test]
    public void Status_400_with_validation_errors_is_a_refusal_with_the_password_entry()
    {
        var refusal = (Refusal)Read(400, Canned.Body("password-policy-refused"));

        Assert.That(refusal.Code, Is.EqualTo("validation.msg.validation.errors.exist"));
        Assert.That(refusal.Entries.Select(entry => (entry.Code, entry.ParameterName)),
            Is.EqualTo(new[] { ("validation.msg.user.password.does.not.match.regexp", (string?)"password") }));
    }

    [Test]
    public void Status_400_with_invalid_request_body_and_no_errors_is_a_refusal_with_no_entry()
    {
        var refusal = (Refusal)Read(400, Canned.Body("invalid-request-body"));

        Assert.That(refusal.Code, Is.EqualTo("error.msg.invalid.request.body"));
        Assert.That(refusal.Entries, Is.Empty);
    }

    [Test]
    public void Status_400_in_the_other_shape_is_a_failure_unexpected()
    {
        Assert.That(Fails(400, Canned.Body("other-shape-400")).Kind, Is.EqualTo(FailureKind.Unexpected));
    }

    [Test]
    public void Statuses_403_and_409_give_refusals_told_apart_by_their_error_codes_alone()
    {
        var forbidden = Bytes("""{"userMessageGlobalisationCode":"error.msg.made.up.forbidden","errors":[]}""");
        var conflict = Bytes("""{"userMessageGlobalisationCode":"error.msg.made.up.conflict"}""");

        Assert.That(((Refusal)Read(403, forbidden)).Code, Is.EqualTo("error.msg.made.up.forbidden"));
        Assert.That(((Refusal)Read(409, conflict)).Code, Is.EqualTo("error.msg.made.up.conflict"));
        Assert.That(((Refusal)Read(409, forbidden)).Code, Is.EqualTo("error.msg.made.up.forbidden"));
        Assert.That(((Refusal)Read(403, conflict)).Code, Is.EqualTo("error.msg.made.up.conflict"));
    }

    [Test]
    public void Status_500_in_Fineracts_shape_and_503_with_no_body_are_failures_unexpected()
    {
        var withCode = Bytes("""{"userMessageGlobalisationCode":"error.msg.platform.internal","errors":[]}""");

        Assert.That(Fails(500, withCode).Kind, Is.EqualTo(FailureKind.Unexpected));
        Assert.That(Fails(503, []).Kind, Is.EqualTo(FailureKind.Unexpected));
    }

    [TestCase("not JSON at all")]
    [TestCase("""["error.msg.resource.not.found"]""")]
    [TestCase("""{"userMessageGlobalisationCode":404}""")]
    public void Status_400_with_a_body_that_is_not_Fineracts_shape_is_a_failure_unexpected(string body)
    {
        Assert.That(Fails(400, Bytes(body)).Kind, Is.EqualTo(FailureKind.Unexpected));
    }

    [Test]
    public void A_refusal_holds_no_text_of_an_args_value()
    {
        var refusal = Read(400, Canned.Body("password-policy-refused"));

        Assert.That(refusal.ToString(), Does.Not.Contain("Sent-Password-1").And.Not.Contain("{12,50}"));
        Assert.That(((Refusal)refusal).Entries[0].Message, Does.StartWith("Password must be"));
    }

    [Test]
    public void A_refusal_for_a_request_that_holds_a_password_holds_no_default_user_message_either()
    {
        var refusal = (Refusal)Read(400, Canned.Body("password-policy-refused"), holdsPassword: true);

        Assert.That(refusal.Message, Is.Null);
        Assert.That(refusal.Entries.Select(entry => entry.Message), Is.All.Null);
        Assert.That(refusal.Entries.Select(entry => entry.Code), Is.EqualTo(new[] { "validation.msg.user.password.does.not.match.regexp" }));
    }
}
