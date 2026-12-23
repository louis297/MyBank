using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R5, CH6 R4 and CH10 R10: the code of ISO 20022 for each reason of the port, and of the bank.</summary>
public sealed class RejectionReasonTests
{
    [TestCase(RefusalReason.InsufficientFunds, "AM04")]
    [TestCase(RefusalReason.AccountClosed, "AC04")]
    [TestCase(RefusalReason.AccountBlocked, "AC06")]
    [TestCase(RefusalReason.UnknownAccount, "AC01")]
    [TestCase(RefusalReason.CurrencyDiffers, "AM03")]
    public void A_reason_for_which_a_backend_refuses_a_booking_has_its_code(RefusalReason reason, string code)
    {
        string? given = null;
        Assert.That(() => given = RejectionReason.CodeOf(reason), Throws.Nothing);
        Assert.That(given, Is.EqualTo(code));
    }

    [Test]
    public void Every_reason_of_the_port_has_a_code_of_its_own_of_1_to_4_letters_and_digits()
    {
        var codes = new List<string>();
        Assert.That(() => codes.AddRange(Enum.GetValues<RefusalReason>().Select(RejectionReason.CodeOf)), Throws.Nothing);
        Assert.That(codes, Has.All.Match("^[A-Za-z0-9]{1,4}$").And.Unique);
    }

    [Test]
    public void A_reason_that_the_table_lacks_is_a_fault() =>
        Assert.That(() => RejectionReason.CodeOf((RefusalReason)99), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [TestCase(NoReturn.NoInwardPayment, "AG09")]
    [TestCase(NoReturn.GoneBack, "FF12")]
    public void A_reason_for_which_the_bank_refuses_a_return_has_its_code(NoReturn reason, string code)
    {
        string? given = null;
        Assert.That(() => given = RejectionReason.CodeOf(reason), Throws.Nothing);
        Assert.That(given, Is.EqualTo(code));
    }
}
