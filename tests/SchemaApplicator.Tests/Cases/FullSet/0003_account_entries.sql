-- owner: Core.Accounts
-- A table with a foreign key to the table of Core.Ledger, and a view over its own table.

CREATE TABLE core.AccountEntry
(
    Id bigint NOT NULL,
    LedgerEntryId bigint NOT NULL,
    CONSTRAINT PK_AccountEntry PRIMARY KEY (Id),
    CONSTRAINT FK_AccountEntry_LedgerEntry FOREIGN KEY (LedgerEntryId) REFERENCES core.LedgerEntry (Id)
);
GO

CREATE VIEW core.AccountEntryView
AS
SELECT Id, LedgerEntryId FROM core.AccountEntry;
