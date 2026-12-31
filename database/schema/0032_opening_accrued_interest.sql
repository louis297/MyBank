-- owner: Core.Interest
-- The opening accrued interest of an account that was taken on (MG3, ADR 0010 point 27): what it had earned and had not been paid, as at
-- the day as at which it was taken on. A row is written once, and is never updated or deleted.

CREATE TABLE core.OpeningAccruedInterest
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    AsAt date NOT NULL,
    CONSTRAINT PK_OpeningAccruedInterest PRIMARY KEY (AccountId),
    CONSTRAINT FK_OpeningAccruedInterest_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_OpeningAccruedInterest_AccountTakenOn FOREIGN KEY (AccountId, AsAt) REFERENCES core.AccountTakenOn (AccountId, AsAt),
    CONSTRAINT CK_OpeningAccruedInterest_Amount CHECK (Amount >= 0)
);

DENY UPDATE, DELETE ON core.OpeningAccruedInterest TO core_module;
