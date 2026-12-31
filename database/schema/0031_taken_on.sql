-- owner: Core.Accounts
-- What the new core took on (MG3): for each customer the batch that brought it, and for each account the batch, the day as at which
-- it was taken on, the day on which it was first opened where it was kept before, and the day since which it was unused there.
-- Each row is written once, and none is ever updated or deleted.

ALTER TABLE core.Account ADD CONSTRAINT UQ_Account_AccountId_OpenedOn UNIQUE (AccountId, OpenedOn);

CREATE TABLE core.CustomerTakenOn
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BatchNumber int NOT NULL,
    CONSTRAINT PK_CustomerTakenOn PRIMARY KEY (CustomerNumber),
    CONSTRAINT FK_CustomerTakenOn_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT CK_CustomerTakenOn_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999)
);

CREATE TABLE core.AccountTakenOn
(
    AccountId bigint NOT NULL,
    BatchNumber int NOT NULL,
    AsAt date NOT NULL,
    OpenedOn AS DATEADD(day, 1, AsAt) PERSISTED NOT NULL,
    FirstOpenedOn date NOT NULL,
    UnusedSince date NOT NULL,
    CONSTRAINT PK_AccountTakenOn PRIMARY KEY (AccountId),
    CONSTRAINT UQ_AccountTakenOn_AccountId_AsAt UNIQUE (AccountId, AsAt),
    CONSTRAINT FK_AccountTakenOn_Account FOREIGN KEY (AccountId, OpenedOn) REFERENCES core.Account (AccountId, OpenedOn),
    CONSTRAINT CK_AccountTakenOn_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999),
    CONSTRAINT CK_AccountTakenOn_Days CHECK (FirstOpenedOn <= AsAt AND UnusedSince <= AsAt)
);

CREATE INDEX IX_CustomerTakenOn_BatchNumber ON core.CustomerTakenOn (BatchNumber, CustomerNumber);
CREATE INDEX IX_AccountTakenOn_BatchNumber ON core.AccountTakenOn (BatchNumber, AccountId);

DENY UPDATE, DELETE ON core.CustomerTakenOn TO core_module;
DENY UPDATE, DELETE ON core.AccountTakenOn TO core_module;
