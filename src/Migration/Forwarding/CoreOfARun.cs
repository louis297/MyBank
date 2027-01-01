using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Restraints;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.States;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>
/// The use cases of the core that carry out a step (MG8 R17), asked for in the name <c>parallel-run</c>. The posting reference and the request id of what a step asks
/// is its generator reference, unchanged, so each is asked once however often a run is taken up.
/// </summary>
internal sealed class CoreOfARun(
    MigrationSettings settings,
    AccountPostings postings,
    PostingReading posted,
    PostingReversing reversing,
    HoldPlacing holdPlacing,
    HoldReleasing holdReleasing,
    AccountHoldsReading holds,
    AccountFreezePlacing freezing,
    PayingOffCycle paying,
    AccountReading accounts,
    StateChanging changing,
    CloseRequesting closing) : ICoreOfARun
{
    private const string AskedAgain = "requestIdReused";

    private static readonly AskedBy Run = AskedBy.Of("parallel-run");

    public async Task<AnswerToAStep> Ask(StepOfARun step, CancellationToken cancellationToken)
    {
        var (reference, date) = (step.Step.Reference, step.Step.BookedOn);
        return step.Asked switch
        {
            AskedOfTheCore.Credit asked => Answer(
                await postings.Credit(ReferenceOf(reference), asked.Account, asked.Amount, SettlementAccountOf(asked.Amount), asked.ValueDate, null, Run, cancellationToken), date),
            AskedOfTheCore.Debit asked => Answer(
                await postings.Debit(ReferenceOf(reference), asked.Account, asked.Amount, SettlementAccountOf(asked.Amount), asked.ValueDate, null, Run, cancellationToken), date),
            AskedOfTheCore.Reverse asked => await Reverse(reference, asked.Posting, date, cancellationToken),
            AskedOfTheCore.PlaceHold asked => Answer(await holdPlacing.Place(RequestOf(reference), asked.Account, asked.Amount, ReasonOf(reference), Run, cancellationToken)),
            AskedOfTheCore.ReleaseHold asked => await Release(reference, asked, cancellationToken),
            AskedOfTheCore.Freeze asked => Answer(await freezing.Place(RequestOf(reference), asked.Account, asked.Blocks, ReasonOf(reference), Run, cancellationToken)),
            AskedOfTheCore.Close asked => await Close(reference, asked.Account, cancellationToken),
            AskedOfTheCore.PayOutAndClose asked => await PayOutAndClose(reference, asked.Account, date, cancellationToken),
            _ => throw new InvalidOperationException($"The step {reference} is asked nothing."),
        };
    }

    public async Task<AnswerToAStep> RequestClose(BusinessDate date, CancellationToken cancellationToken) => await closing.Request(date, Run.Name, cancellationToken) switch
    {
        RequestCloseOutcome.Recorded => new AnswerToAStep.Done(),
        RequestCloseOutcome.AlreadyRequested or RequestCloseOutcome.AlreadyClosed => new AnswerToAStep.Found(),
        RequestCloseOutcome.TryAgainLater => new AnswerToAStep.TryAgainLater(),
        RequestCloseOutcome.NotTheBusinessDate { BusinessDate: var current } => new AnswerToAStep.Refused($"notTheBusinessDate, which is {current}"),
        RequestCloseOutcome.TooFarAhead => new AnswerToAStep.Refused("tooFarAhead"),
        _ => new AnswerToAStep.Refused("noBusinessDate"),
    };

    private async Task<AnswerToAStep> Reverse(GeneratorReference reference, GeneratorReference reversed, BusinessDate date, CancellationToken cancellationToken) =>
        await posted.Read(ReferenceOf(reversed), cancellationToken) is { } posting
            ? Answer(await reversing.Reverse(ReferenceOf(reference), posting.Id, null, Run, cancellationToken), date)
            : new AnswerToAStep.Refused($"no posting has the reference {reversed}");

    /// <summary>
    /// A hold of this run and a hold that was taken on both name the legacy bank's by the end of their stated reason (MG2 R27). When none in place does, an earlier
    /// start released it, or it never came: then what is on hold differs at the end, and the comparison says so.
    /// </summary>
    private async Task<AnswerToAStep> Release(GeneratorReference reference, AskedOfTheCore.ReleaseHold asked, CancellationToken cancellationToken)
    {
        var account = await holds.Read(asked.Account, cancellationToken);
        if (account?.Holds.FirstOrDefault(hold => hold.Reason.Value.EndsWith($" {asked.Hold}", StringComparison.Ordinal)) is not { } named)
        {
            return new AnswerToAStep.Found();
        }

        return await holdReleasing.Release(named.Id, ReasonOf(reference), Run, cancellationToken) switch
        {
            ReleaseHoldOutcome.Released => new AnswerToAStep.Done(),
            ReleaseHoldOutcome.AlreadyReleased => new AnswerToAStep.Found(),
            ReleaseHoldOutcome.TryAgainLater => new AnswerToAStep.TryAgainLater(),
            _ => new AnswerToAStep.Refused("unknownHold"),
        };
    }

    private async Task<AnswerToAStep> Close(GeneratorReference reference, AccountNumber account, CancellationToken cancellationToken) =>
        await changing.Change(RequestOf(reference), new AccountStateChangeAsked(account, AccountState.Closed, ReasonOf(reference)), Run, cancellationToken) switch
        {
            StateChangeOutcome.Answered { Answer: ChangeAccountStateOutcome.Changed } => new AnswerToAStep.Done(),
            StateChangeOutcome.Answered { Answer: ChangeAccountStateOutcome.AlreadyChanged } => new AnswerToAStep.Found(),
            StateChangeOutcome.Answered { Answer: ChangeAccountStateOutcome.TryAgainLater } => new AnswerToAStep.TryAgainLater(),
            StateChangeOutcome.Answered { Answer: ChangeAccountStateOutcome.Refused { Reason.Word: var word } } => new AnswerToAStep.Refused(word),
            StateChangeOutcome.AccruedInterest => new AnswerToAStep.Refused("accruedInterest"),
            _ => new AnswerToAStep.Refused(AskedAgain),
        };

    /// <summary>
    /// The interest, the balance, and the state, each in a transaction of its own. An earlier start may have ended between any two: the interest is then paid, the
    /// account holds nothing or is closed already, and what is left is asked. The change of the state says whether the step was done before.
    /// </summary>
    private async Task<AnswerToAStep> PayOutAndClose(GeneratorReference reference, AccountNumber account, BusinessDate date, CancellationToken cancellationToken)
    {
        switch (await paying.Pay(account, Run, cancellationToken))
        {
            case PayOffCycleOutcome.TryAgainLater:
                return new AnswerToAStep.TryAgainLater();
            case PayOffCycleOutcome.BackDatedToday:
                return new AnswerToAStep.Refused("backDatedToday");
            case PayOffCycleOutcome.UnknownAccount:
                return new AnswerToAStep.Refused("unknownAccount");
        }

        if (await accounts.Read(account, cancellationToken) is { Balance.Kept: { Amount: > 0 } balance }
            && Answer(await postings.Debit(ReferenceOf(reference), account, balance, SettlementAccountOf(balance), null, null, Run, cancellationToken), date)
                is var answer and not (AnswerToAStep.Done or AnswerToAStep.Found))
        {
            return answer;
        }

        return await Close(reference, account, cancellationToken);
    }

    /// <summary>A posting of this run is booked on the date of its plan (R19).</summary>
    private static AnswerToAStep Answer(AccountPostingOutcome outcome, BusinessDate date) => outcome switch
    {
        AccountPostingOutcome.Posted { BookingDate: var booked } when booked == date => new AnswerToAStep.Done(),
        AccountPostingOutcome.AlreadyPosted { BookingDate: var booked } when booked == date => new AnswerToAStep.Found(),
        AccountPostingOutcome.Posted { BookingDate: var booked } => OnAnotherDate(booked),
        AccountPostingOutcome.AlreadyPosted { BookingDate: var booked } => OnAnotherDate(booked),
        AccountPostingOutcome.Refused { Reason.Word: var word } => new AnswerToAStep.Refused(word),
        AccountPostingOutcome.RefusedByTheLedger { Reason.Word: var word } => new AnswerToAStep.Refused(word),
        _ => new AnswerToAStep.TryAgainLater(),
    };

    private static AnswerToAStep Answer(PlaceHoldOutcome outcome) => outcome switch
    {
        PlaceHoldOutcome.Placed => new AnswerToAStep.Done(),
        PlaceHoldOutcome.AlreadyPlaced => new AnswerToAStep.Found(),
        PlaceHoldOutcome.Refused { Reason.Word: var word } => new AnswerToAStep.Refused(word),
        PlaceHoldOutcome.RequestIdReused => new AnswerToAStep.Refused(AskedAgain),
        _ => new AnswerToAStep.TryAgainLater(),
    };

    private static AnswerToAStep Answer(PlaceAccountFreezeOutcome outcome) => outcome switch
    {
        PlaceAccountFreezeOutcome.Placed => new AnswerToAStep.Done(),
        PlaceAccountFreezeOutcome.AlreadyPlaced => new AnswerToAStep.Found(),
        PlaceAccountFreezeOutcome.Refused { Reason.Word: var word } => new AnswerToAStep.Refused(word),
        PlaceAccountFreezeOutcome.RequestIdReused => new AnswerToAStep.Refused(AskedAgain),
        _ => new AnswerToAStep.TryAgainLater(),
    };

    private static AnswerToAStep.Refused OnAnotherDate(BusinessDate booked) => new($"it is booked on {booked}, and not on the date of its plan");

    private static PostingReference ReferenceOf(GeneratorReference reference) => PostingReference.Of(reference.ToString());

    private static RequestId RequestOf(GeneratorReference reference) => RequestId.Of(reference.ToString());

    private static StatedReason ReasonOf(GeneratorReference reference) => StatedReason.Of($"Parallel run: {reference}");

    /// <summary>One is named for each currency of an account of the package (R16).</summary>
    private GlAccountNumber SettlementAccountOf(Money money) => settings.SettlementAccounts[money.Currency];
}
