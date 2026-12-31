-- owner: Core.Ledger
-- The record of a batch (MG5; ADR 0010 points 42 and 43): that a load began to bring a package into the core, as at which day and
-- with which package, and that it ended. Each row is written once, and none is ever updated or deleted.

CREATE TABLE core.BatchBegun
(
    BatchNumber int NOT NULL,
    Package nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AsAt date NOT NULL,
    BegunOn AS DATEADD(day, 1, AsAt) PERSISTED NOT NULL,
    BegunBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BegunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BatchBegun PRIMARY KEY (BatchNumber),
    CONSTRAINT UQ_BatchBegun_BatchNumber_BegunOn UNIQUE (BatchNumber, BegunOn),
    CONSTRAINT CK_BatchBegun_BatchNumber CHECK (BatchNumber >= 1 AND BatchNumber <= 999999),
    CONSTRAINT CK_BatchBegun_Package CHECK (DATALENGTH(Package) = 128 AND Package NOT LIKE N'%[^0-9a-f]%'),
    CONSTRAINT CK_BatchBegun_BegunBy CHECK (DATALENGTH(BegunBy) > 0)
);

CREATE TABLE core.BatchEnded
(
    BatchNumber int NOT NULL,
    EndedOn date NOT NULL,
    EndedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BatchEnded PRIMARY KEY (BatchNumber),
    CONSTRAINT FK_BatchEnded_BatchBegun FOREIGN KEY (BatchNumber, EndedOn) REFERENCES core.BatchBegun (BatchNumber, BegunOn),
    CONSTRAINT CK_BatchEnded_EndedBy CHECK (DATALENGTH(EndedBy) > 0)
);

DENY UPDATE, DELETE ON core.BatchBegun TO core_module;
DENY UPDATE, DELETE ON core.BatchEnded TO core_module;
