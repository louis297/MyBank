-- owner: Core.Accounts
-- Holds, account freezes and account states (CL5): what was placed, released, lifted and changed, each written
-- once, and on the balance row of each account its amount on hold, its state and the account freeze in place.

CREATE TABLE core.Hold
(
    HoldId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Reason nvarchar(280) NOT NULL,
    PlacedOn date NOT NULL,
    PlacedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PlacedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Hold PRIMARY KEY (HoldId),
    CONSTRAINT UQ_Hold_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_Hold_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_Hold_Amount CHECK (Amount > 0),
    CONSTRAINT CK_Hold_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(PlacedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_Hold_AccountId ON core.Hold (AccountId, HoldId);

CREATE TABLE core.HoldRelease
(
    HoldId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    ReleasedOn date NOT NULL,
    ReleasedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReleasedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_HoldRelease PRIMARY KEY (HoldId),
    CONSTRAINT FK_HoldRelease_Hold FOREIGN KEY (HoldId) REFERENCES core.Hold (HoldId),
    CONSTRAINT CK_HoldRelease_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(ReleasedBy) > 0)
);

CREATE TABLE core.AccountFreeze
(
    AccountFreezeId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    Blocks nvarchar(11) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) NOT NULL,
    PlacedOn date NOT NULL,
    PlacedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PlacedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountFreeze PRIMARY KEY (AccountFreezeId),
    CONSTRAINT UQ_AccountFreeze_RequestId UNIQUE (RequestId),
    CONSTRAINT UQ_AccountFreeze_AccountFreezeId_AccountId_Blocks UNIQUE (AccountFreezeId, AccountId, Blocks),
    CONSTRAINT FK_AccountFreeze_Account FOREIGN KEY (AccountId) REFERENCES core.Account (AccountId),
    CONSTRAINT CK_AccountFreeze_Blocks CHECK (Blocks IN (N'debits', N'allActivity')),
    CONSTRAINT CK_AccountFreeze_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(PlacedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_AccountFreeze_AccountId ON core.AccountFreeze (AccountId, AccountFreezeId);

CREATE TABLE core.AccountFreezeLift
(
    AccountFreezeId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    LiftedOn date NOT NULL,
    LiftedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    LiftedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_AccountFreezeLift PRIMARY KEY (AccountFreezeId),
    CONSTRAINT FK_AccountFreezeLift_AccountFreeze FOREIGN KEY (AccountFreezeId) REFERENCES core.AccountFreeze (AccountFreezeId),
    CONSTRAINT CK_AccountFreezeLift_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(LiftedBy) > 0)
);

CREATE TABLE core.AccountStateChange
(
    AccountStateChangeId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    FromState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ToState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) NOT NULL,
    ChangedOn date NOT NULL,
    ChangedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ChangedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountStateChange PRIMARY KEY (AccountStateChangeId),
    CONSTRAINT UQ_AccountStateChange_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_AccountStateChange_Account FOREIGN KEY (AccountId) REFERENCES core.Account (AccountId),
    CONSTRAINT CK_AccountStateChange_States CHECK (
        (FromState = N'open' AND ToState IN (N'dormant', N'closed'))
        OR (FromState = N'dormant' AND ToState IN (N'open', N'closed'))),
    CONSTRAINT CK_AccountStateChange_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(ChangedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_AccountStateChange_AccountId ON core.AccountStateChange (AccountId, AccountStateChangeId);

ALTER TABLE core.AccountBalance ADD
    AmountOnHold decimal(19,4) NOT NULL CONSTRAINT DF_AccountBalance_AmountOnHold DEFAULT 0,
    AccountState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_AccountBalance_AccountState DEFAULT N'open',
    AccountFreezeId bigint NULL,
    FreezeBlocks nvarchar(11) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_AccountBalance_AccountFreeze FOREIGN KEY (AccountFreezeId, AccountId, FreezeBlocks)
        REFERENCES core.AccountFreeze (AccountFreezeId, AccountId, Blocks),
    CONSTRAINT CK_AccountBalance_AmountOnHold CHECK (AmountOnHold >= 0),
    CONSTRAINT CK_AccountBalance_AccountState CHECK (AccountState IN (N'open', N'dormant', N'closed')),
    CONSTRAINT CK_AccountBalance_AccountFreeze CHECK (
        (AccountFreezeId IS NULL AND FreezeBlocks IS NULL) OR (AccountFreezeId IS NOT NULL AND FreezeBlocks IS NOT NULL)),
    CONSTRAINT CK_AccountBalance_Closed CHECK (
        AccountState <> N'closed' OR (KeptBalance = 0 AND AmountOnHold = 0 AND AccountFreezeId IS NULL));

ALTER TABLE core.AccountBalance DROP CONSTRAINT DF_AccountBalance_AmountOnHold, DF_AccountBalance_AccountState;

DENY UPDATE, DELETE ON core.Hold TO core_module;
DENY UPDATE, DELETE ON core.HoldRelease TO core_module;
DENY UPDATE, DELETE ON core.AccountFreeze TO core_module;
DENY UPDATE, DELETE ON core.AccountFreezeLift TO core_module;
DENY UPDATE, DELETE ON core.AccountStateChange TO core_module;
