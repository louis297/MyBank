using System.Reflection;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R15 and R16: the ids the payments module makes, and that it knows no business date.</summary>
public sealed class PaymentIdsTests
{
    [Test]
    public void A_thousand_payment_ids_are_different_and_each_is_32_hexadecimal_digits()
    {
        var ids = Enumerable.Range(0, 1000).Select(_ => PaymentIds.NewPaymentId()).ToList();

        Assert.That(ids, Has.All.Match("^[0-9a-f]{32}$"));
        Assert.That(ids, Is.Unique);
    }

    [Test]
    public void A_thousand_booking_references_are_different_and_each_is_MB_and_32_hexadecimal_digits()
    {
        var references = Enumerable.Range(0, 1000).Select(_ => PaymentIds.NewBookingReference().Text).ToList();

        Assert.That(references, Has.All.Match("^MB-[0-9a-f]{32}$"));
        Assert.That(references, Is.Unique);
    }

    [Test]
    public void No_public_member_of_Payments_takes_or_gives_a_business_date()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var named = typeof(PaymentIds).Assembly.GetExportedTypes()
            .SelectMany(type => type.GetMembers(All).Select(member => (type, member)))
            .Where(of => Types(of.member).Any(Names))
            .Select(of => $"{of.type.Name}.{of.member.Name}");

        Assert.That(named, Is.Empty);

        static bool Names(Type type) => type == typeof(BusinessDate) || type.GetGenericArguments().Any(Names) || (type.HasElementType && Names(type.GetElementType()!));

        static IEnumerable<Type> Types(MemberInfo member) => member switch
        {
            MethodBase method => method.GetParameters().Select(parameter => parameter.ParameterType).Append((method as MethodInfo)?.ReturnType ?? typeof(void)),
            PropertyInfo property => [property.PropertyType],
            FieldInfo field => [field.FieldType],
            _ => [],
        };
    }
}
