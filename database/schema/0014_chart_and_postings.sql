-- owner: Core.Ledger
-- The new core's books: the ledger currencies, the chart of accounts, and postings with their posting lines (CL3).
-- Nothing here is ever updated or deleted.

CREATE TABLE core.LedgerCurrency
(
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptOn date NOT NULL,
    KeptBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    KeptAt datetimeoffset NOT NULL,
    CONSTRAINT PK_LedgerCurrency PRIMARY KEY (Currency),
    CONSTRAINT CK_LedgerCurrency_KeptBy CHECK (DATALENGTH(KeptBy) > 0)
);

CREATE TABLE core.GlAccount
(
    GlAccountId int IDENTITY(1,1) NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(140) NOT NULL,
    GlAccountType nvarchar(9) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_GlAccount PRIMARY KEY (GlAccountId),
    CONSTRAINT UQ_GlAccount_GlAccountNumber UNIQUE (GlAccountNumber),
    CONSTRAINT UQ_GlAccount_GlAccountId_Currency_HasSubledger UNIQUE (GlAccountId, Currency, HasSubledger),
    CONSTRAINT FK_GlAccount_LedgerCurrency FOREIGN KEY (Currency) REFERENCES core.LedgerCurrency (Currency),
    CONSTRAINT CK_GlAccount_GlAccountNumber CHECK (DATALENGTH(GlAccountNumber) > 0),
    CONSTRAINT CK_GlAccount_Name CHECK (DATALENGTH(Name) > 0),
    CONSTRAINT CK_GlAccount_GlAccountType CHECK (GlAccountType IN (N'asset', N'liability', N'equity', N'income', N'expense')),
    CONSTRAINT CK_GlAccount_HasSubledger CHECK (HasSubledger = 0 OR GlAccountType = N'liability'),
    CONSTRAINT CK_GlAccount_OpenedBy CHECK (DATALENGTH(OpenedBy) > 0)
);

CREATE TABLE core.Posting
(
    PostingId bigint IDENTITY(1,1) NOT NULL,
    PostingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PostingKind nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BookingDate date NOT NULL,
    ValueDate date NOT NULL,
    RecordedAt datetimeoffset NOT NULL,
    AskedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Narrative nvarchar(280) NULL,
    ReversesPostingId bigint NULL,
    CONSTRAINT PK_Posting PRIMARY KEY (PostingId),
    CONSTRAINT UQ_Posting_PostingReference UNIQUE (PostingReference),
    CONSTRAINT FK_Posting_Posting FOREIGN KEY (ReversesPostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_Posting_PostingReference CHECK (DATALENGTH(PostingReference) > 0),
    CONSTRAINT CK_Posting_PostingKind CHECK (DATALENGTH(PostingKind) > 0),
    CONSTRAINT CK_Posting_ValueDate CHECK (ValueDate <= BookingDate),
    CONSTRAINT CK_Posting_AskedBy CHECK (DATALENGTH(AskedBy) > 0),
    CONSTRAINT CK_Posting_Narrative CHECK (Narrative IS NULL OR DATALENGTH(Narrative) > 0),
    CONSTRAINT CK_Posting_ReversesPostingId CHECK (ReversesPostingId IS NULL OR ReversesPostingId < PostingId)
);

CREATE UNIQUE INDEX IX_Posting_ReversesPostingId
    ON core.Posting (ReversesPostingId)
    WHERE ReversesPostingId IS NOT NULL;

CREATE TABLE core.PostingLine
(
    PostingId bigint NOT NULL,
    Place int NOT NULL,
    GlAccountId int NOT NULL,
    Side nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    AccountId bigint NULL,
    LineNumber bigint NULL,
    CONSTRAINT PK_PostingLine PRIMARY KEY (PostingId, Place),
    CONSTRAINT FK_PostingLine_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT FK_PostingLine_GlAccount FOREIGN KEY (GlAccountId, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountId, Currency, HasSubledger),
    CONSTRAINT CK_PostingLine_Place CHECK (Place >= 1),
    CONSTRAINT CK_PostingLine_Side CHECK (Side IN (N'debit', N'credit')),
    CONSTRAINT CK_PostingLine_Amount CHECK (Amount > 0),
    CONSTRAINT CK_PostingLine_AccountId CHECK (
        (HasSubledger = 0 AND AccountId IS NULL AND LineNumber IS NULL)
        OR (HasSubledger = 1 AND AccountId IS NOT NULL AND LineNumber IS NOT NULL AND AccountId >= 1 AND LineNumber >= 1))
);

CREATE INDEX IX_PostingLine_GlAccountId ON core.PostingLine (GlAccountId, PostingId) INCLUDE (Side, Amount);

CREATE UNIQUE INDEX IX_PostingLine_AccountId_LineNumber
    ON core.PostingLine (AccountId, LineNumber)
    WHERE AccountId IS NOT NULL;

DENY UPDATE, DELETE ON core.LedgerCurrency TO core_module;
DENY UPDATE, DELETE ON core.GlAccount TO core_module;
DENY UPDATE, DELETE ON core.Posting TO core_module;
DENY UPDATE, DELETE ON core.PostingLine TO core_module;
