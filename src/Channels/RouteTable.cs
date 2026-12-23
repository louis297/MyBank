using MyBank.Channels.Feeds;
using MyBank.Channels.Instructions;
using MyBank.Channels.Statements;

namespace MyBank.Channels;

/// <summary>
/// The routes of the outward contract that Channels maps (CH1 R25): for each, its method and its path. A later item
/// adds a route here and nowhere else.
/// </summary>
public static class RouteTable
{
    public static IReadOnlyList<ContractRoute> Routes { get; } =
    [
        // CH3 R2: one page of an account's statement feed.
        FeedRoute.ListEntries,

        // CH4 R2: a payment instruction.
        PaymentRoute.SendPaymentInstruction,

        // CH6 R2: a return instruction.
        ReturnRoute.SendReturnInstruction,

        // CH8 R2: the end-of-day statement of a date.
        StatementRoute.GetStatement,
    ];
}
