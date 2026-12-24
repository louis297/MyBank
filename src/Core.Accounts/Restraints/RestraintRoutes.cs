using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Platform.Operator;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>
/// The operator routes of holds, account freezes and account states (CL5 R22), which are part of <see cref="OperatorRoutes.Table"/>. A POST
/// that places a hold or an account freeze, or that changes a state, has a request id and is harmless to repeat by it. One that releases a
/// hold or lifts an account freeze is harmless by what it asks for.
/// </summary>
internal static class RestraintRoutes
{
    private const string ReasonField = "reason";
    private const string HoldIdField = "holdId";
    private const string AccountFreezeIdField = "accountFreezeId";
    private const string BlocksField = "blocks";
    private const string AccountStateField = "accountState";

    public static IReadOnlyList<OperatorRoute> Table { get; } =
    [
        // R11, R12 and R20: sets money of an account aside, gives it back, and reads what is set aside.
        new(
            "POST",
            "/operator/core/holds",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
                new(RouteValues.AmountField, required: true, OperatorFieldType.Object),
                new(ReasonField, required: true, OperatorFieldType.String),
            ],
            PlaceHold),
        new(
            "POST",
            "/operator/core/released-holds",
            [new(HoldIdField, required: true, OperatorFieldType.String), new(ReasonField, required: true, OperatorFieldType.String)],
            ReleaseHold),
        new("GET", "/operator/core/accounts/{accountNumber}/holds", [], ReadHolds),

        // R14 and R15: freezes an account, and lifts the freeze.
        new(
            "POST",
            "/operator/core/account-freezes",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
                new(BlocksField, required: true, OperatorFieldType.String),
                new(ReasonField, required: true, OperatorFieldType.String),
            ],
            PlaceAccountFreeze),
        new(
            "POST",
            "/operator/core/lifted-account-freezes",
            [new(AccountFreezeIdField, required: true, OperatorFieldType.String), new(ReasonField, required: true, OperatorFieldType.String)],
            LiftAccountFreeze),

        // R17: makes an account dormant, makes it open again, or closes it.
        new(
            "POST",
            "/operator/core/account-state-changes",
            [
                new(RouteValues.RequestIdField, required: true, OperatorFieldType.String),
                new(RouteValues.AccountNumberField, required: true, OperatorFieldType.String),
                new(AccountStateField, required: true, OperatorFieldType.String),
                new(ReasonField, required: true, OperatorFieldType.String),
            ],
            ChangeAccountState),
    ];

    private static async Task<OperatorAnswer> PlaceHold(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var id, out var account) is { } problem)
        {
            return problem;
        }

        if (RouteValues.AmountProblem(request, out var amount) is { } ofTheAmount)
        {
            return ofTheAmount;
        }

        if (ReasonProblem(request, out var reason) is { } ofTheReason)
        {
            return ofTheReason;
        }

        var placing = request.Services.GetRequiredService<HoldPlacing>();
        return await placing.Place(id!, account!, amount!, reason!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            PlaceHoldOutcome.Placed placed => new OperatorAnswer.Result(new { outcome = "placed", holdId = placed.Id.ToString() }),
            PlaceHoldOutcome.AlreadyPlaced placed => new OperatorAnswer.Result(new { outcome = "alreadyPlaced", holdId = placed.Id.ToString() }),
            PlaceHoldOutcome.Refused refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
            PlaceHoldOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReleaseHold(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!HoldId.TryRead(RouteValues.TextOf(request, HoldIdField), out var hold))
        {
            return NoId(HoldIdField, "hold id");
        }

        if (ReasonProblem(request, out var reason) is { } problem)
        {
            return problem;
        }

        var releasing = request.Services.GetRequiredService<HoldReleasing>();
        return await releasing.Release(hold, reason!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            ReleaseHoldOutcome.Released => new OperatorAnswer.Result(new { outcome = "released", holdId = hold.ToString() }),
            ReleaseHoldOutcome.AlreadyReleased => new OperatorAnswer.Result(new { outcome = "alreadyReleased", holdId = hold.ToString() }),
            ReleaseHoldOutcome.UnknownHold => new OperatorAnswer.Result(new { outcome = "unknownHold" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ReadHolds(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (request.Services.GetRequiredService<IAccountNumberRule>().Read(request.Values[RouteValues.AccountNumberField]) is not { } number)
        {
            return RouteValues.NoAccountNumber(RouteValues.InPath(RouteValues.AccountNumberField));
        }

        return await request.Services.GetRequiredService<AccountHoldsReading>().Read(number, cancellationToken) is { } account
            ? new OperatorAnswer.Result(new
            {
                outcome = "found",
                accountNumber = account.Number.Value,
                currency = account.Currency.Code,
                balance = AmountBody.Of(account.Balance.Kept),
                amountOnHold = AmountBody.Of(account.Balance.OnHold),
                availableBalance = AmountBody.Of(account.Balance.Available),
                holds = account.Holds.Select(hold => new
                {
                    holdId = hold.Id.ToString(),
                    amount = AmountBody.Of(hold.Money),
                    reason = hold.Reason.Value,
                    placedDate = hold.PlacedOn.ToString(),
                    placedBy = hold.PlacedBy,
                    placedDateTime = InstantText.Of(hold.PlacedAt),
                }),
            })
            : new OperatorAnswer.Result(new { outcome = "unknownAccount" });
    }

    private static async Task<OperatorAnswer> PlaceAccountFreeze(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var id, out var account) is { } problem)
        {
            return problem;
        }

        if (!FreezeBlocksWords.TryOf(RouteValues.TextOf(request, BlocksField), out var blocks))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.Field(BlocksField)} is nothing that an account freeze blocks: it is one of {Words<FreezeBlocks>(its => its.Word())}.");
        }

        if (ReasonProblem(request, out var reason) is { } ofTheReason)
        {
            return ofTheReason;
        }

        var placing = request.Services.GetRequiredService<AccountFreezePlacing>();
        return await placing.Place(id!, account!, blocks, reason!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            PlaceAccountFreezeOutcome.Placed placed => new OperatorAnswer.Result(new { outcome = "placed", accountFreezeId = placed.Id.ToString() }),
            PlaceAccountFreezeOutcome.AlreadyPlaced placed => new OperatorAnswer.Result(new { outcome = "alreadyPlaced", accountFreezeId = placed.Id.ToString() }),
            PlaceAccountFreezeOutcome.Refused refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
            PlaceAccountFreezeOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> LiftAccountFreeze(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (!AccountFreezeId.TryRead(RouteValues.TextOf(request, AccountFreezeIdField), out var freeze))
        {
            return NoId(AccountFreezeIdField, "account freeze id");
        }

        if (ReasonProblem(request, out var reason) is { } problem)
        {
            return problem;
        }

        var lifting = request.Services.GetRequiredService<AccountFreezeLifting>();
        return await lifting.Lift(freeze, reason!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            LiftAccountFreezeOutcome.Lifted => new OperatorAnswer.Result(new { outcome = "lifted", accountFreezeId = freeze.ToString() }),
            LiftAccountFreezeOutcome.AlreadyLifted => new OperatorAnswer.Result(new { outcome = "alreadyLifted", accountFreezeId = freeze.ToString() }),
            LiftAccountFreezeOutcome.UnknownAccountFreeze => new OperatorAnswer.Result(new { outcome = "unknownAccountFreeze" }),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static async Task<OperatorAnswer> ChangeAccountState(OperatorRequest request, CancellationToken cancellationToken)
    {
        if (Problem(request, out var id, out var account) is { } problem)
        {
            return problem;
        }

        if (!AccountStates.TryOf(RouteValues.TextOf(request, AccountStateField), out var state))
        {
            return new OperatorAnswer.Invalid($"{RouteValues.Field(AccountStateField)} is no account state: it is one of {Words<AccountState>(its => its.Word())}.");
        }

        if (ReasonProblem(request, out var reason) is { } ofTheReason)
        {
            return ofTheReason;
        }

        var changing = request.Services.GetRequiredService<AccountStateChanging>();
        return await changing.Change(id!, account!, state, reason!, AskedBy.Of(request.OperatorName), cancellationToken) switch
        {
            ChangeAccountStateOutcome.Changed changed => Changed("changed", changed.From, changed.To),
            ChangeAccountStateOutcome.AlreadyChanged changed => Changed("alreadyChanged", changed.From, changed.To),
            ChangeAccountStateOutcome.Refused refused => new OperatorAnswer.Result(RefusalBody.Of(refused.Reason)),
            ChangeAccountStateOutcome.RequestIdReused => new OperatorAnswer.RequestIdReused(),
            _ => new OperatorAnswer.TryAgainLater(),
        };
    }

    private static OperatorAnswer.Result Changed(string outcome, AccountState from, AccountState to) =>
        new(new { outcome, fromAccountState = from.Word(), accountState = to.Word() });

    /// <summary>What is wrong with the two fields that every request with a request id has, or null and their values.</summary>
    private static OperatorAnswer.Invalid? Problem(OperatorRequest request, out RequestId? id, out AccountNumber? account)
    {
        account = null;
        return RequestId.TryOf(RouteValues.TextOf(request, RouteValues.RequestIdField), out id)
            ? RouteValues.AccountProblem(request, RouteValues.AccountNumberField, out account)
            : RouteValues.NoRequestId();
    }

    private static OperatorAnswer.Invalid? ReasonProblem(OperatorRequest request, out StatedReason? reason) =>
        StatedReason.TryOf(RouteValues.TextOf(request, ReasonField), out reason)
            ? null
            : new($"{RouteValues.Field(ReasonField)} is no text of 1 to {StatedReason.Longest} characters on one line.");

    private static OperatorAnswer.Invalid NoId(string field, string what) =>
        new($"{RouteValues.Field(field)} is no {what}: it is a whole number from 1, in digits, with no zero before it.");

    private static string Words<T>(Func<T, string> word)
        where T : struct, Enum => string.Join(", ", Enum.GetValues<T>().Select(word));

    /// <summary>A refusal on the wire: the reason, and what was found, with no field that says nothing. Every reason is one of the bank's business.</summary>
    private sealed record RefusalBody(string Outcome, string Reason)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? AccountNumber { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Currency { get; init; }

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
        public AmountBody? AvailableBalance { get; init; }

        public static RefusalBody Of(RestraintRefusal reason)
        {
            var body = new RefusalBody("refused", reason.Word);
            return reason switch
            {
                RestraintRefusal.UnknownAccount its => body with { AccountNumber = its.Account.Value },
                RestraintRefusal.WrongCurrency its => body with { AccountNumber = its.Account.Value, Currency = its.Currency.Code },
                RestraintRefusal.AccountClosed its => body with { AccountNumber = its.Account.Value },
                RestraintRefusal.AccountFrozen its => body with { AccountNumber = its.Account.Value, AccountFreezeId = its.Freeze.ToString(), Blocks = its.Blocks.Word() },
                RestraintRefusal.AccountDormant its => body with { AccountNumber = its.Account.Value },
                RestraintRefusal.AlreadyFrozen its => body with { AccountFreezeId = its.Freeze.ToString(), Blocks = its.Blocks.Word() },
                RestraintRefusal.SameState its => body with { AccountState = its.State.Word() },
                RestraintRefusal.HoldsInPlace its => body with { AmountOnHold = AmountBody.Of(its.OnHold) },
                RestraintRefusal.BalanceNotZero its => body with { Balance = AmountBody.Of(its.Balance) },
                RestraintRefusal.InsufficientFunds its => body with { AvailableBalance = AmountBody.Of(its.Available) },
                _ => body,
            };
        }
    }
}
