-- owner: Core.Ledger
-- A table with a primary key, a unique constraint, a check, a default and an index,
-- and columns of the types date, datetimeoffset and decimal.

CREATE TABLE core.LedgerEntry
(
    Id bigint NOT NULL,
    Reference nvarchar(40) NOT NULL,
    BusinessDate date NOT NULL,
    RecordedAt datetimeoffset NOT NULL,
    Amount decimal(19, 4) NOT NULL,
    State nvarchar(10) NOT NULL CONSTRAINT DF_LedgerEntry_State DEFAULT N'Open',
    CONSTRAINT PK_LedgerEntry PRIMARY KEY (Id),
    CONSTRAINT UQ_LedgerEntry_Reference UNIQUE (Reference),
    CONSTRAINT CK_LedgerEntry_Amount CHECK (Amount <> 0)
);

CREATE INDEX IX_LedgerEntry_BusinessDate ON core.LedgerEntry (BusinessDate);
