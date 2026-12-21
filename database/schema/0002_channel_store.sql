-- owner: Channels
-- The channel store: feeds, statement entries and the results of the backend balance checks (CH2).

CREATE TABLE channels.Feed
(
    FeedId int IDENTITY(1,1) NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    StartedAt datetimeoffset NOT NULL,
    StartedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    IntakePosition nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
    LastSequenceNumber bigint NOT NULL,
    LastStatementBalance decimal(19,4) NOT NULL,
    ServingLimit bigint NOT NULL,
    StoppedSince datetimeoffset NULL,
    StopReason nvarchar(30) COLLATE Latin1_General_100_BIN2 NULL,
    StopItemBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    StopItemId nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_Feed PRIMARY KEY (FeedId),
    CONSTRAINT UQ_Feed_AccountNumber UNIQUE (AccountNumber),
    CONSTRAINT CK_Feed_LastSequenceNumber CHECK (LastSequenceNumber >= 0),
    CONSTRAINT CK_Feed_ServingLimit CHECK (ServingLimit >= 0 AND ServingLimit <= LastSequenceNumber),
    CONSTRAINT CK_Feed_Stop CHECK (
        (StoppedSince IS NULL AND StopReason IS NULL AND StopItemBackend IS NULL AND StopItemId IS NULL)
        OR (StoppedSince IS NOT NULL AND StopReason IS NOT NULL))
);

CREATE TABLE channels.StatementEntry
(
    FeedId int NOT NULL,
    SequenceNumber bigint NOT NULL,
    EntryId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    MadeFrom nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Direction nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    StatementBalance decimal(19,4) NOT NULL,
    BookingDate date NOT NULL,
    ValueDate date NOT NULL,
    Kind nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SourceBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SourceId nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReturnOf nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    AppendedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_StatementEntry PRIMARY KEY (FeedId, SequenceNumber),
    CONSTRAINT FK_StatementEntry_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT UQ_StatementEntry_EntryId UNIQUE (EntryId),
    CONSTRAINT UQ_StatementEntry_FeedId_EntryId UNIQUE (FeedId, EntryId),
    CONSTRAINT UQ_StatementEntry_Source UNIQUE (FeedId, SourceBackend, SourceId),
    CONSTRAINT FK_StatementEntry_ReturnOf FOREIGN KEY (FeedId, ReturnOf)
        REFERENCES channels.StatementEntry (FeedId, EntryId),
    CONSTRAINT CK_StatementEntry_SequenceNumber CHECK (SequenceNumber >= 1),
    CONSTRAINT CK_StatementEntry_Amount CHECK (Amount > 0),
    CONSTRAINT CK_StatementEntry_MadeFrom CHECK (MadeFrom IN (N'movement', N'undoing')),
    CONSTRAINT CK_StatementEntry_Direction CHECK (Direction IN (N'credit', N'debit')),
    CONSTRAINT CK_StatementEntry_Kind CHECK (Kind IN (N'ordinary', N'interest', N'tax')),
    CONSTRAINT CK_StatementEntry_ReturnOf CHECK (
        (ReturnOf IS NULL OR ReturnOf <> EntryId)
        AND (MadeFrom <> N'undoing' OR ReturnOf IS NOT NULL))
);

CREATE TABLE channels.BackendBalanceCheck
(
    CheckId bigint IDENTITY(1,1) NOT NULL,
    FeedId int NOT NULL,
    SequenceNumber bigint NOT NULL,
    StatementBalance decimal(19,4) NOT NULL,
    BackendBalance decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CheckedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BackendBalanceCheck PRIMARY KEY (CheckId),
    CONSTRAINT FK_BackendBalanceCheck_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT CK_BackendBalanceCheck_SequenceNumber CHECK (SequenceNumber >= 0)
);

CREATE INDEX IX_BackendBalanceCheck_FeedId ON channels.BackendBalanceCheck (FeedId, CheckId);

DENY UPDATE, DELETE ON channels.StatementEntry TO channels_module;
DENY UPDATE, DELETE ON channels.BackendBalanceCheck TO channels_module;
DENY DELETE ON channels.Feed TO channels_module;
