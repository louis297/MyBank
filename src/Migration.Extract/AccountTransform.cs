using System.Text;
using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R21 and R24 to R29, and the cleansing rules CR1 to CR5 and CR7: the accounts that a package brings, and what becomes of the
/// others. With them the products that they name (MG9 R8).
/// </summary>
internal sealed class AccountTransform
{
    /// <summary>The most decimal places of an amount of interest of the new core (ADR 0004 point 19).</summary>
    private const int MostPlacesOfInterest = 8;

    private readonly DateOnly _asAt;
    private readonly IReadOnlyDictionary<string, ReadRecord> _products;
    private readonly ILookup<string, ReadRecord> _transactions;
    private readonly WhatWasDone _done;

    /// <summary>The products that the accounts name so far, by their codes.</summary>
    private readonly Dictionary<string, NamedProduct> _named = [];

    private AccountTransform(ExtractAsRead extract, WhatWasDone done)
    {
        _asAt = extract.AsAt;
        _products = extract.Records[DataFile.Products].ToDictionary(product => product.Text("shortName"));
        _transactions = extract.Records[DataFile.Transactions].ToLookup(transaction => transaction.Text("account"));
        _done = done;
    }

    /// <summary>The accounts that are taken on: the active ones. Any other is left out by a cleansing rule, or stops the transform.</summary>
    public static (IReadOnlyList<BroughtAccount> Accounts, IReadOnlyList<NamedProduct> Products) Of(ExtractAsRead extract, WhatWasDone done)
    {
        var transform = new AccountTransform(extract, done);
        var brought = new List<BroughtAccount>();
        foreach (var account in extract.Records[DataFile.Accounts])
        {
            switch (account.Text("status"))
            {
                case LegacyCodes.Active:
                    brought.Add(transform.TakeOn(account));
                    break;
                case LegacyCodes.Closed:
                    transform.LeaveOutClosed(account);
                    break;
                case LegacyCodes.Pending:
                    transform.LeaveOutPending(account);
                    break;
                case var status:
                    done.Stop("state-unknown", Number(account), LegacyCodes.Without(LegacyCodes.AccountStatusStart, status));
                    break;
            }
        }

        return (brought, [.. transform._named.Values]);
    }

    /// <summary>MG2 R21: an account is taken on when it is active.</summary>
    public static bool IsTakenOn(ReadRecord account) => account.Text("status") == LegacyCodes.Active;

    /// <summary>MG2 R25: a product that an account is taken on from is what the mapping was written for.</summary>
    public static void HoldProductsToTheMapping(ExtractAsRead extract, WhatWasDone done)
    {
        var takenFrom = extract.Records[DataFile.Accounts].Where(IsTakenOn).Select(account => account.Text("product")).ToHashSet(StringComparer.Ordinal);
        foreach (var product in extract.Records[DataFile.Products].Where(product => takenFrom.Contains(product.Text("shortName"))))
        {
            foreach (var member in Mapping.WhatDiffers(product))
            {
                done.Stop("product-not-as-mapped", product.Text("shortName"), member);
            }
        }
    }

    /// <summary>CR1 to CR3. A closed account may show both a figure of interest and a balance, and is then named by both rules.</summary>
    private void LeaveOutClosed(ReadRecord account)
    {
        var (number, balance, interest) = (Number(account), account.Figure("accountBalance"), account.Figure("interestNotPosted"));
        if (balance < 0 || !MappingCurrency.IsMoney(balance))
        {
            _done.Stop("closed-not-money", number, ReadAmount.Plain(balance));
        }

        if (interest < 0)
        {
            _done.Stop("closed-interest-below-zero", number, ReadAmount.Plain(interest));
        }

        if (AccountMoney.HoldsInPlace(_transactions[number]).Any())
        {
            _done.Stop("closed-with-hold", number);
        }

        if (balance == 0 && interest == 0)
        {
            _done.Named(1, number, ProfileText.Key(account.Text("currency")));
        }
        else if (MappingCurrency.Find(account.Text("currency")) is not { } currency)
        {
            _done.Stop("closed-currency-unknown", number, account.Text("currency"));
        }
        else
        {
            if (interest > 0)
            {
                _done.Moved(2, currency, interest, number, currency.Code, ReadAmount.Plain(interest), ProfileText.DateOrNone(account.DateOrNull("lastInterestCalculationDate")));
            }

            if (balance > 0)
            {
                _done.Moved(3, currency, balance, number, ProfileText.Key(account.Text("client")), currency.Code, ReadAmount.Plain(balance));
            }
        }
    }

    /// <summary>CR4: the new core has no account that is not opened.</summary>
    private void LeaveOutPending(ReadRecord account)
    {
        var number = Number(account);
        if (_transactions[number].Any() || account.Figure("accountBalance") != 0 || account.Figure("interestNotPosted") != 0)
        {
            _done.Stop("pending-not-empty", number);
        }

        _done.Named(4, number, ProfileText.Key(account.Text("currency")));
    }

    private BroughtAccount TakeOn(ReadRecord account)
    {
        var number = Number(account);
        if (AccountNumber.Read(number) is not { } read)
        {
            _done.Stop("account-number-unread", number);
        }
        else if (!read.IsFree)
        {
            _done.Stop("account-number-issued", number);
        }

        if (account.FlagOrNull("allowOverdraft") == true)
        {
            _done.Stop("overdraft-allowed", number);
        }

        // A product that the mapping does not have a currency for has a stop of its own.
        var product = _products[account.Text("product")];
        if (account.Text("currency") != product.Text("currency"))
        {
            _done.Stop("currency-not-products", number);
        }

        var balance = BalanceOf(account, product);
        return new BroughtAccount(
            number,
            account.Text("client"),
            ProductOf(account, product),
            product.Text("currency"),
            DayOf(account, "activatedOnDate", "opened-on-unread"),
            LastUseOf(account),
            balance,
            InterestOf(account),
            FreezeOf(account),
            HoldsOf(account, balance));
    }

    /// <summary>
    /// MG2 R25: the code of the product that pays the rate that the account has. CR5 names an account whose rate is not its product's.
    /// It names the code too that the control total counts the account under (MG5 R35). The product is named with that rate, but for one
    /// of which the mapping asks none (R8).
    /// </summary>
    private string ProductOf(ReadRecord account, ReadRecord product)
    {
        var (shortName, own, products) = (product.Text("shortName"), account.Figure("nominalAnnualInterestRate"), product.Figure("nominalAnnualInterestRate"));

        // The control totals count the account under the code of the first table, whatever its rate (MG9 R23).
        var counted = Mapping.FindProduct(shortName);
        var named = own != products ? Mapping.FindProductOfRate(shortName, own) is { } old ? new NamedProduct(old.ProductCode, product.Text("currency"), own) : null
            : counted is not null ? new NamedProduct(counted.ProductCode, product.Text("currency"), counted.AsksARate ? own : null)
            : null;
        if (counted is null || named is null)
        {
            _done.Stop("product-unknown", Number(account), shortName, ReadAmount.Plain(own));
            return string.Empty;
        }

        if (own != products)
        {
            _done.Named(5, Number(account), ReadAmount.Plain(own), ReadAmount.Plain(products), counted.ProductCode, named.ProductCode);
        }

        _named.TryAdd(named.ProductCode, named);
        return named.ProductCode;
    }

    /// <summary>One of the two days that an account brings, which is not after the date that the extract is as at.</summary>
    private DateOnly DayOf(ReadRecord account, string member, string word)
    {
        if (account.DateOrNull(member) is { } day && day <= _asAt)
        {
            return day;
        }

        _done.Stop(word, Number(account));
        return default;
    }

    /// <summary>MG2 R29: the date since which the account is unused. No rule says which is right when its transactions give another.</summary>
    private DateOnly LastUseOf(ReadRecord account)
    {
        var (shown, given) = (DayOf(account, "lastActiveTransactionDate", "last-use-unread"), AccountUse.LastGiven(account, _transactions[Number(account)]));
        if (shown != default && given != shown)
        {
            _done.Stop("last-use-not-transactions", Number(account), ProfileText.DateOrNone(shown), ProfileText.DateOrNone(given));
        }

        return shown;
    }

    /// <summary>
    /// MG2 R26: the balance, which is what the account's transactions give. Where the legacy bank shows another, CR7 names both. When
    /// they give an amount that is no money, nothing says what the account holds.
    /// </summary>
    private decimal BalanceOf(ReadRecord account, ReadRecord product)
    {
        var (number, shown, given) = (Number(account), account.Figure("accountBalance"), AccountMoney.Given(_transactions[Number(account)]));
        if (given < 0 || !MappingCurrency.IsMoney(given))
        {
            _done.Stop("balance-not-money", number, ReadAmount.Plain(shown), ReadAmount.Plain(given));
        }

        if (shown != given)
        {
            if (_transactions[number].Any(AccountMoney.MovesMoneyNeitherWay))
            {
                _done.Stop("entry-type-unknown", number);
            }

            if (MappingCurrency.Find(product.Text("currency")) is { } currency)
            {
                _done.Moved(7, currency, given - shown, number, currency.Code, ReadAmount.Plain(shown), ReadAmount.Plain(given), ReadAmount.Plain(given - shown));
            }
        }

        return given;
    }

    /// <summary>MG2 R28: the figure as the extract has it, as at its date. No interest is worked out here.</summary>
    private decimal InterestOf(ReadRecord account)
    {
        var (number, interest, date) = (Number(account), account.Figure("interestNotPosted"), account.DateOrNull("lastInterestCalculationDate"));
        if (interest < 0)
        {
            _done.Stop("interest-below-zero", number, ReadAmount.Plain(interest));
        }
        else if (ReadAmount.Places(interest) > MostPlacesOfInterest || !MappingCurrency.IsHeld(interest))
        {
            _done.Stop("interest-not-taken", number, ReadAmount.Plain(interest));
        }

        if (date != _asAt && (date is not null || interest != 0))
        {
            _done.Stop("interest-not-as-at", number, ProfileText.DateOrNone(date));
        }

        return interest;
    }

    /// <summary>MG2 R27: a block becomes an account freeze. CR6 names an account whose freeze blocks more than its block did.</summary>
    private AccountFreeze? FreezeOf(ReadRecord account)
    {
        var subStatus = account.Text("subStatus");
        if (subStatus == LegacyCodes.NotBlocked)
        {
            return null;
        }

        if (Mapping.FindBlock(subStatus) is not { } block)
        {
            _done.Stop("block-unknown", Number(account), LegacyCodes.Without(LegacyCodes.AccountSubStatusStart, subStatus));
            return null;
        }

        if (block.Blocks != block.Freeze.Blocks)
        {
            _done.Named(6, Number(account));
        }

        return block.Freeze;
    }

    /// <summary>MG2 R27: the holds in place, in the order of their lines in the extract (R8). They are the amount on hold, and no more than the balance.</summary>
    private IReadOnlyList<BroughtHold> HoldsOf(ReadRecord account, decimal balance)
    {
        var (number, onHold) = (Number(account), account.Figure("savingsAmountOnHold"));
        var holds = AccountMoney.HoldsInPlace(_transactions[number]).Select(hold => new BroughtHold(hold.Figure("amount"), ReasonOf(hold))).ToList();
        if (holds.Any(hold => hold.StatedReason.EnumerateRunes().Any(Rune.IsControl)))
        {
            _done.Stop("hold-reference-not-taken", number);
        }

        foreach (var hold in holds.Where(hold => hold.Amount <= 0 || !MappingCurrency.IsMoney(hold.Amount)))
        {
            _done.Stop("hold-not-money", number, ReadAmount.Plain(hold.Amount));
        }

        var sum = holds.Sum(hold => hold.Amount);
        if (sum != onHold)
        {
            _done.Stop("holds-not-on-hold", number, ReadAmount.Plain(onHold), ReadAmount.Plain(sum));
        }

        // An account that is brought with no money has a stop of its own, and there is nothing to set its holds against.
        if (balance >= 0 && sum > balance)
        {
            _done.Stop("holds-above-balance", number, ReadAmount.Plain(sum), ReadAmount.Plain(balance));
        }

        return holds;
    }

    /// <summary>Why the hold is there, as far as the extract says it: its date, and its reference where there is one and room for it.</summary>
    private static string ReasonOf(ReadRecord hold)
    {
        var reason = $"Taken on: hold of {ProfileText.DateOrNone(hold.DateOrNull("date"))}";
        var whole = $"{reason}, reference {hold.TextOrNull("externalId")}";
        return string.IsNullOrEmpty(hold.TextOrNull("externalId")) || whole.EnumerateRunes().Count() > Mapping.LongestText ? reason : whole;
    }

    private static string Number(ReadRecord account) => account.Text("externalId");
}
