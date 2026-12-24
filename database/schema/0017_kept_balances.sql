-- owner: Core.Accounts
-- The kept balance of each account, and the number of its last posting line (CL7).
-- A row is moved by every posting that names its account, and is never deleted.

ALTER TABLE core.Account ADD CONSTRAINT UQ_Account_AccountId_Currency UNIQUE (AccountId, Currency);

CREATE TABLE core.AccountBalance
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptBalance decimal(19,4) NOT NULL,
    LastLineNumber bigint NOT NULL,
    CONSTRAINT PK_AccountBalance PRIMARY KEY (AccountId),
    CONSTRAINT FK_AccountBalance_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_AccountBalance_LastLineNumber CHECK (LastLineNumber >= 0)
);

INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber)
SELECT AccountId, Currency, 0, 0 FROM core.Account;

DENY DELETE ON core.AccountBalance TO core_module;
