using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.States;

/// <summary>
/// The operator route that changes the state of an account (PE2 R33), which is part of <see cref="OperatorRoutes.Table"/>. It has a request id, and is harmless
/// to repeat by it.
/// </summary>
internal static class StateRoutes
{
    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R26: makes an account dormant, makes it open again, or closes it.
        new(
            "POST",
            "/operator/core/account-state-changes",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.AccountStateField, required: true, OperatorFieldType.String),
                new(RouteValues.ReasonField, required: true, OperatorFieldType.String),
            ],
            ChangeState),
    ];

    private static async Task<OperatorAnswer> ChangeState(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out var id))
        {
            return RouteValues.NoRequestId();
        }

        // PE5 R12: EOD makes an account dormant under a request id that names its date and the account, so no operator may take one first.
        if (id.IsOfEod)
        {
            return RouteValues.RequestIdOfEod();
        }

        if (RouteValues.AccountProblem(request, out var account) is { } problem)
        {
            return problem;
        }

        if (!AccountStates.TryOf(RouteValues.TextOf(request, RouteValues.AccountStateField), out var state))
        {
            return RouteValues.NoAccountState();
        }

        if (!StatedReason.TryOf(RouteValues.TextOf(request, RouteValues.ReasonField), out var reason))
        {
            return RouteValues.NoReason();
        }

        var changing = request.Services.GetRequiredService<StateChanging>();
        return await changing.Change(id, new AccountStateChangeAsked(account!, state, reason), AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            StateChangeOutcome.AccruedInterest its => new OperatorAnswer.Result(RefusalBody.Of(its)),
            StateChangeOutcome.Answered { Answer: var answer } => Answer(answer),
            var other => throw new InvalidOperationException($"No answer is written for {other}."),
        };
    }

    private static OperatorAnswer Answer(ChangeAccountStateOutcome answer) => answer switch
    {
        ChangeAccountStateOutcome.Changed changed => Changed("changed", changed.From, changed.To),
        ChangeAccountStateOutcome.AlreadyChanged changed => Changed("alreadyChanged", changed.From, changed.To),
        ChangeAccountStateOutcome.Refused refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
        ChangeAccountStateOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
        _ => new OperatorAnswer.TryAgainLater(),
    };

    private static OperatorAnswer.Result Changed(string outcome, AccountState from, AccountState to) =>
        new(new { outcome, fromAccountState = from.Word(), accountState = to.Word() });

    /// <summary>A refusal on the wire: the reason, and what was found, with no field that says nothing. Every reason is one of the bank's business.</summary>
    private sealed record RefusalBody(string Outcome, string Reason)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountFreezeId { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Blocks { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountState { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? Balance { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? AmountOnHold { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BusinessDate { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? UnusedSinceDate { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? AccruedInterest { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public AmountBody? RoundedAccruedInterest { get; init; }

        public static RefusalBody Of(StateChangeOutcome.AccruedInterest found) =>
            new("refused", "accruedInterest") { AccruedInterest = AmountBody.Of(found.Accrued), RoundedAccruedInterest = AmountBody.Of(found.Rounded) };

        public static RefusalBody Of(RestraintRefusal reason)
        {
            var body = new RefusalBody("refused", reason.Word);
            return reason switch
            {
                RestraintRefusal.UnknownAccount its => body with { AccountNumber = its.Account.Value },
                RestraintRefusal.AccountClosed its => body with { AccountNumber = its.Account.Value },
                RestraintRefusal.AccountFrozen its => body with { AccountNumber = its.Account.Value, AccountFreezeId = its.Freeze.ToString(), Blocks = its.Blocks.Word() },
                RestraintRefusal.SameState its => body with { AccountState = its.State.Word() },
                RestraintRefusal.HoldsInPlace its => body with { AmountOnHold = AmountBody.Of(its.OnHold) },
                RestraintRefusal.BalanceNotZero its => body with { Balance = AmountBody.Of(its.Balance) },
                RestraintRefusal.BackDatedToday its => body with { BusinessDate = its.BusinessDate.ToString() },
                RestraintRefusal.UnusedSinceLaterDate its => body with { AccountNumber = its.Account.Value, UnusedSinceDate = its.UnusedSince.ToString() },
                _ => body,
            };
        }
    }
}
