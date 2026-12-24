-- owner: Core.Accounts
-- Proof runs (CL6): each making of the two proofs of the books, the trial balance and the comparison of the subledger
-- with the GL, written once with what it found.

CREATE TABLE core.ProofRun
(
    ProofRunId bigint IDENTITY(1,1) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RunOn date NOT NULL,
    Books nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    UnbalancedCurrencies int NOT NULL,
    DifferingGlAccounts int NOT NULL,
    DifferingAccounts int NOT NULL,
    RunBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_ProofRun PRIMARY KEY (ProofRunId),
    CONSTRAINT UQ_ProofRun_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_ProofRun_Books CHECK (Books IN (N'agree', N'differ')),
    CONSTRAINT CK_ProofRun_Counts CHECK (UnbalancedCurrencies >= 0 AND DifferingGlAccounts >= 0 AND DifferingAccounts >= 0),
    CONSTRAINT CK_ProofRun_BooksAndCounts CHECK (
        (Books = N'agree' AND UnbalancedCurrencies = 0 AND DifferingGlAccounts = 0 AND DifferingAccounts = 0)
        OR (Books = N'differ' AND (UnbalancedCurrencies > 0 OR DifferingGlAccounts > 0 OR DifferingAccounts > 0))),
    CONSTRAINT CK_ProofRun_Texts CHECK (DATALENGTH(RequestId) > 0 AND DATALENGTH(RunBy) > 0)
);

DENY UPDATE, DELETE ON core.ProofRun TO core_module;
