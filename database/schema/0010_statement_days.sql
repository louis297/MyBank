-- owner: Channels
-- Statement days: the business dates that have ended for each feed, and the business date that the backend gave at a check (CH8).

CREATE TABLE channels.StatementDay
(
    FeedId int NOT NULL,
    StatementDate date NOT NULL,
    StatementId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AfterSequenceNumber bigint NOT NULL,
    LastSequenceNumber bigint NOT NULL,
    OpeningBalance decimal(19,4) NOT NULL,
    ClosingBalance decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_StatementDay PRIMARY KEY (FeedId, StatementDate),
    CONSTRAINT FK_StatementDay_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT UQ_StatementDay_StatementId UNIQUE (StatementId),
    CONSTRAINT CK_StatementDay_StatementId CHECK (DATALENGTH(StatementId) > 0),
    CONSTRAINT CK_StatementDay_SequenceNumbers CHECK (
        AfterSequenceNumber >= 0 AND LastSequenceNumber >= AfterSequenceNumber)
);

ALTER TABLE channels.Feed ADD NextStatementDate date NULL;

ALTER TABLE channels.BackendBalanceCheck ADD BusinessDate date NULL;

DENY UPDATE, DELETE ON channels.StatementDay TO channels_module;
