-- owner: Channels
-- What an operator puts right, and the backend's business date: a feed that is withdrawn and the feed that
-- replaces it, a corporate customer's use of an account that is ended and the one that follows it, the
-- business dates that the bank took as right, and the jumps that it did not (CH10).

ALTER TABLE channels.Feed DROP CONSTRAINT UQ_Feed_AccountNumber;

ALTER TABLE channels.Feed ADD
    Replaces int NULL,
    CONSTRAINT UQ_Feed_AccountNumber_FeedId UNIQUE (AccountNumber, FeedId),
    CONSTRAINT UQ_Feed_AccountNumber_Replaces UNIQUE (AccountNumber, Replaces);

CREATE TABLE channels.FeedWithdrawal
(
    FeedId int NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NOT NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_FeedWithdrawal PRIMARY KEY (FeedId),
    CONSTRAINT FK_FeedWithdrawal_Feed FOREIGN KEY (AccountNumber, FeedId)
        REFERENCES channels.Feed (AccountNumber, FeedId),
    CONSTRAINT UQ_FeedWithdrawal_AccountNumber_FeedId UNIQUE (AccountNumber, FeedId),
    CONSTRAINT UQ_FeedWithdrawal_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_FeedWithdrawal_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(Reason) > 0 AND DATALENGTH(WithdrawnBy) > 0)
);

ALTER TABLE channels.CorporateCustomerAccount DROP CONSTRAINT PK_CorporateCustomerAccount;

ALTER TABLE channels.CorporateCustomerAccount ADD
    GivingId int IDENTITY(1,1) NOT NULL,
    Follows int NULL,
    CONSTRAINT PK_CorporateCustomerAccount PRIMARY KEY (GivingId),
    CONSTRAINT UQ_CorporateCustomerAccount_FeedId_GivingId UNIQUE (FeedId, GivingId),
    CONSTRAINT UQ_CorporateCustomerAccount_FeedId_Follows UNIQUE (FeedId, Follows);

CREATE TABLE channels.AccountWithdrawal
(
    GivingId int NOT NULL,
    FeedId int NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reason nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NOT NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_AccountWithdrawal PRIMARY KEY (GivingId),
    CONSTRAINT FK_AccountWithdrawal_CorporateCustomerAccount FOREIGN KEY (FeedId, GivingId)
        REFERENCES channels.CorporateCustomerAccount (FeedId, GivingId),
    CONSTRAINT UQ_AccountWithdrawal_FeedId_GivingId UNIQUE (FeedId, GivingId),
    CONSTRAINT UQ_AccountWithdrawal_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_AccountWithdrawal_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(Reason) > 0 AND DATALENGTH(WithdrawnBy) > 0)
);

CREATE TABLE channels.AcceptedBusinessDate
(
    BusinessDate date NOT NULL,
    AcceptedAt datetimeoffset NOT NULL,
    ConfirmedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_AcceptedBusinessDate PRIMARY KEY (BusinessDate),
    CONSTRAINT CK_AcceptedBusinessDate_ConfirmedBy CHECK (ConfirmedBy IS NULL OR DATALENGTH(ConfirmedBy) > 0)
);

CREATE TABLE channels.BusinessDateJump
(
    JumpId int IDENTITY(1,1) NOT NULL,
    FromDate date NOT NULL,
    ToDate date NOT NULL,
    SeenAt datetimeoffset NOT NULL,
    EndedAt datetimeoffset NULL,
    CONSTRAINT PK_BusinessDateJump PRIMARY KEY (JumpId),
    CONSTRAINT CK_BusinessDateJump_Dates CHECK (ToDate > FromDate)
);
