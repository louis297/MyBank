using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Accounts.Tests.Support;

namespace MyBank.Core.Accounts.Tests;

/// <summary>PE4 R5: the customers of a list.</summary>
public sealed class CustomersReadingTests : AccountsFixture
{
    [Test]
    public async Task The_customers_of_a_list_are_given_in_the_order_of_their_numbers_each_with_its_kind_and_its_name()
    {
        await InFastForward();
        var (person, organisation, _) = (await Customer(Aroha), await Customer(Kauri), await Customer());

        Assert.That(await These(organisation, CustomerNumber.Of("C000004"), person), Is.EqualTo(new[]
        {
            new CustomerOfAList(person, Aroha.Kind, Aroha.Name), new CustomerOfAList(organisation, Kauri.Kind, Kauri.Name),
        }));
        Assert.That(await These(CustomerNumber.Of("C000004")), Is.Empty, "nobody has the number");
    }

    [Test]
    public async Task A_list_is_of_1_to_1000_customers()
    {
        await OnTheSharedDatabase();

        Assert.That(() => These(), Throws.ArgumentException);
        Assert.That(() => These([.. Enumerable.Range(1, 1_001).Select(Unknown)]), Throws.ArgumentException);
        Assert.That(await These([.. Enumerable.Range(1, 1_000).Select(Unknown)]), Is.Empty);
    }

    [Test]
    public async Task The_read_answers_as_before_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var customer = await Customer(Kauri);
        await StartAlone();

        Assert.That(await These(customer), Is.EqualTo(new[] { new CustomerOfAList(customer, Kauri.Kind, Kauri.Name) }));
    }

    /// <summary>A customer number that the core does not issue.</summary>
    private static CustomerNumber Unknown(int number) => CustomerNumber.Of($"C{number:D6}");

    private Task<IReadOnlyList<CustomerOfAList>> These(params CustomerNumber[] customers) =>
        new CustomersReading(AccountsStore.Contexts(Database.Core)).Read(customers, CancellationToken.None);
}
