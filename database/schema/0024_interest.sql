-- owner: Core.Interest
-- The interest of the new core's accounts (PE2): the accrual of each account for each business date, the accrued interest
-- that is kept for each account, and the interest payments.
-- An accrual and an interest payment are never updated or deleted. A row of accrued interest is moved, and is never deleted.

CREATE TABLE core.Accrual
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    Balance decimal(19,4) NOT NULL,
    RateSetNumber int NOT NULL,
    CONSTRAINT PK_Accrual PRIMARY KEY (AccountId, BusinessDate),
    CONSTRAINT FK_Accrual_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_Accrual_Amount CHECK (Amount >= 0),
    CONSTRAINT CK_Accrual_RateSetNumber CHECK (RateSetNumber >= 1)
);

CREATE INDEX IX_Accrual_BusinessDate ON core.Accrual (BusinessDate);

CREATE TABLE core.AccruedInterest
(
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    AccruedThrough date NOT NULL,
    CONSTRAINT PK_AccruedInterest PRIMARY KEY (AccountId),
    CONSTRAINT FK_AccruedInterest_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency)
);

CREATE TABLE core.InterestPayment
(
    InterestPaymentId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccruedInterest decimal(23,8) NOT NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NOT NULL,
    OffCycle bit NOT NULL,
    PaidBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaidAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InterestPayment PRIMARY KEY (InterestPaymentId),
    CONSTRAINT UQ_InterestPayment_AccountId_BusinessDate UNIQUE (AccountId, BusinessDate),
    CONSTRAINT UQ_InterestPayment_PostingId UNIQUE (PostingId),
    CONSTRAINT FK_InterestPayment_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_InterestPayment_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_InterestPayment_Amounts CHECK (Amount > 0 AND AccruedInterest > 0),
    CONSTRAINT CK_InterestPayment_PaidBy CHECK (DATALENGTH(PaidBy) > 0)
);

CREATE INDEX IX_InterestPayment_BusinessDate ON core.InterestPayment (BusinessDate);

DENY UPDATE, DELETE ON core.Accrual TO core_module;
DENY DELETE ON core.AccruedInterest TO core_module;
DENY UPDATE, DELETE ON core.InterestPayment TO core_module;
