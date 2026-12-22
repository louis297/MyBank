using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R5 and CH6 R4: the code of ISO 20022 for each reason of the port, and of the bank.</summary>
public sealed class RejectionReasonTests
{
    [Test]
    public void Insufficient_funds_is_AM04() => Assert.That(RejectionReason.CodeOf(RefusalReason.InsufficientFunds), Is.EqualTo("AM04"));

    [Test]
    public void Every_reason_of_the_port_has_a_code_of_1_to_4_letters_and_digits() =>
        Assert.That(Enum.GetValues<RefusalReason>().Select(RejectionReason.CodeOf), Has.All.Match("^[A-Za-z0-9]{1,4}$"));

    [TestCase(NoReturn.NoInwardPayment, "AG09")]
    [TestCase(NoReturn.GoneBack, "FF12")]
    public void A_reason_for_which_the_bank_refuses_a_return_has_its_code(NoReturn reason, string code)
    {
        string? given = null;
        Assert.That(() => given = RejectionReason.CodeOf(reason), Throws.Nothing);
        Assert.That(given, Is.EqualTo(code));
    }
}
