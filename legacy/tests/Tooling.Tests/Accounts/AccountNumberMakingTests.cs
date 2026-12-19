namespace MyBank.Legacy.Tooling.Tests;

/// <summary>LG2 R23: making an account number from a serial and a suffix.</summary>
public sealed class AccountNumberMakingTests
{
    private static readonly int[] EightSerials = [0, 1, 2, 3, 4, 5, 6, 8];

    [Test]
    public void The_serials_000000_to_000006_and_000008_with_the_suffix_000_give_the_eight_numbers()
    {
        var made = EightSerials.Select(serial => AccountNumber.Make(serial, 0)?.ToString());

        Assert.That(made, Is.EqualTo(AccountNumberTests.Eight));
    }

    [TestCase(7)]
    [TestCase(98999)]
    public void A_serial_whose_check_digit_would_be_ten_gives_no_number(int serial)
    {
        Assert.That(AccountNumber.Make(serial, 0), Is.Null);
    }

    [TestCase(1)]
    [TestCase(999)]
    public void The_suffix_does_not_change_the_base(int suffix)
    {
        foreach (var serial in EightSerials)
        {
            var plain = AccountNumber.Make(serial, 0)!;
            var other = AccountNumber.Make(serial, suffix);

            Assert.That(other, Is.Not.Null);
            Assert.That(other!.Base, Is.EqualTo(plain.Base));
            Assert.That(other.Suffix, Is.EqualTo(suffix.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    [Test]
    public void Every_serial_gives_a_number_that_passes_and_reads_back_or_none_and_90000_give_one()
    {
        var given = 0;
        var none = 0;
        for (var serial = 0; serial <= AccountNumber.LastSerial; serial++)
        {
            var made = AccountNumber.Make(serial, 0);
            if (made is null)
            {
                none++;
                continue;
            }

            given++;
            var reading = AccountNumber.Read(made.ToString());
            if (reading.Number != made)
            {
                Assert.Fail($"The serial {serial} made {made}, which reads back as {reading.Problem}: {reading.Reason}");
            }
        }

        Assert.That(given, Is.EqualTo(90000));
        Assert.That(none, Is.EqualTo(9000));
    }

    [TestCase(99000, 0, TestName = "A serial above 098999")]
    [TestCase(-1, 0, TestName = "A serial below zero")]
    [TestCase(0, 1000, TestName = "A suffix above 999")]
    [TestCase(0, -1, TestName = "A suffix below zero")]
    public void A_serial_or_suffix_out_of_range_is_refused(int serial, int suffix)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AccountNumber.Make(serial, suffix));
    }
}
