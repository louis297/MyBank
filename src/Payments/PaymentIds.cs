using System.Security.Cryptography;
using MyBank.Backends.Port.Domain;

namespace MyBank.Payments;

/// <summary>
/// Payment ids and booking references (CH4 R16): each from 16 bytes of the operating system's random number generator,
/// and from nothing else.
/// </summary>
public static class PaymentIds
{
    /// <summary>A payment id: 32 hexadecimal digits in lower case.</summary>
    public static string NewPaymentId() => SixteenBytes();

    /// <summary>A booking reference: <c>MB-</c> and 32 hexadecimal digits in lower case.</summary>
    public static BookingReference NewBookingReference() => BookingReference.Of(BookingReference.Prefix + SixteenBytes());

    private static string SixteenBytes() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}
