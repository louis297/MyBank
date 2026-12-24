-- owner: Core.Ledger
-- A second key of a GL account by its number, with its currency and whether accounts stand under it,
-- for the foreign key of an account to point to (CL2).

ALTER TABLE core.GlAccount ADD CONSTRAINT UQ_GlAccount_GlAccountNumber_Currency_HasSubledger
    UNIQUE (GlAccountNumber, Currency, HasSubledger);
