using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R5: the code of ISO 20022 for each reason of the port.</summary>
public sealed class RejectionReasonTests
{
    [Test]
    public void Insufficient_funds_is_AM04() => Assert.That(RejectionReason.CodeOf(RefusalReason.InsufficientFunds), Is.EqualTo("AM04"));

    [Test]
    public void Every_reason_of_the_port_has_a_code_of_1_to_4_letters_and_digits() =>
        Assert.That(Enum.GetValues<RefusalReason>().Select(RejectionReason.CodeOf), Has.All.Match("^[A-Za-z0-9]{1,4}$"));
}
