-- owner: Channels
-- The change of backend (CO2): which backend each feed is in, and for each feed the record of every carry-over from one
-- backend to another. A feed that has an entry is in the backend that its first entry names: until this script a bank had one
-- backend for as long as its database lasted. A feed with no entry gets its backend from its next run of intake.

ALTER TABLE channels.Feed ADD
    Backend nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_Feed_Backend CHECK (Backend IS NULL OR DATALENGTH(Backend) > 0);

CREATE TABLE channels.FeedCarryOver
(
    FeedId int NOT NULL,
    FromBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ToBackend nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AtSequenceNumber bigint NOT NULL,
    StatementBalance decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PositionLeft nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
    PositionGiven nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
    BusinessDate date NOT NULL,
    CarriedOverAt datetimeoffset NOT NULL,
    CarriedOverBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_FeedCarryOver PRIMARY KEY (FeedId, ToBackend),
    CONSTRAINT UQ_FeedCarryOver_FeedId_FromBackend UNIQUE (FeedId, FromBackend),
    CONSTRAINT FK_FeedCarryOver_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT CK_FeedCarryOver_Backends CHECK (
        DATALENGTH(FromBackend) > 0 AND DATALENGTH(ToBackend) > 0 AND FromBackend <> ToBackend),
    CONSTRAINT CK_FeedCarryOver_AtSequenceNumber CHECK (AtSequenceNumber >= 0),
    CONSTRAINT CK_FeedCarryOver_CarriedOverBy CHECK (DATALENGTH(CarriedOverBy) > 0)
);
GO

UPDATE channels.Feed
SET Backend = (
    SELECT entry.SourceBackend FROM channels.StatementEntry AS entry
    WHERE entry.FeedId = channels.Feed.FeedId AND entry.SequenceNumber = 1);

DENY UPDATE, DELETE ON channels.FeedCarryOver TO channels_module;
