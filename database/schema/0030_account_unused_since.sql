-- owner: Core.Accounts
-- The business date since which no customer has used an account (PE5), on its balance row: the latest of its
-- opening date, the booking date of its last credit, debit or transfer, and the business date on which it was
-- last made open again. A row that is there gets the latest of the two dates that this project holds: a credit,
-- a debit or a transfer from before this script is not in it.

ALTER TABLE core.AccountBalance ADD UnusedSince date NULL;

GO

UPDATE core.AccountBalance
SET UnusedSince = (
    SELECT MAX(since.SinceDate)
    FROM (
        SELECT account.OpenedOn AS SinceDate
        FROM core.Account AS account
        WHERE account.AccountId = AccountBalance.AccountId
        UNION ALL
        SELECT change.ChangedOn
        FROM core.AccountStateChange AS change
        WHERE change.AccountId = AccountBalance.AccountId AND change.ToState = N'open'
    ) AS since);

GO

ALTER TABLE core.AccountBalance ALTER COLUMN UnusedSince date NOT NULL;
