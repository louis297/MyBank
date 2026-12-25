-- owner: Core.Interest
-- What a back-dated posting changes of interest (PE6): the interest adjustment of an account for the business date on which the
-- posting was booked, with one row for each day that it looked at, and the write-offs of accrued interest below zero.
-- None of them is ever updated or deleted.

CREATE TABLE core.InterestAdjustment
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(23,8) NOT NULL,
    FirstValueDate date NOT NULL,
    CONSTRAINT PK_InterestAdjustment PRIMARY KEY (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustment_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_InterestAdjustment_FirstValueDate CHECK (FirstValueDate < BusinessDate)
);

CREATE INDEX IX_InterestAdjustment_BusinessDate ON core.InterestAdjustment (BusinessDate);

CREATE TABLE core.InterestAdjustmentDay
(
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    AccrualDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BalanceBefore decimal(19,4) NOT NULL,
    BalanceAfter decimal(19,4) NOT NULL,
    RateSetNumber int NOT NULL,
    Amount decimal(23,8) NOT NULL,
    CONSTRAINT PK_InterestAdjustmentDay PRIMARY KEY (AccountId, BusinessDate, AccrualDate),
    CONSTRAINT FK_InterestAdjustmentDay_InterestAdjustment FOREIGN KEY (AccountId, BusinessDate)
        REFERENCES core.InterestAdjustment (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustmentDay_Accrual FOREIGN KEY (AccountId, AccrualDate) REFERENCES core.Accrual (AccountId, BusinessDate),
    CONSTRAINT FK_InterestAdjustmentDay_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT CK_InterestAdjustmentDay_AccrualDate CHECK (AccrualDate < BusinessDate),
    CONSTRAINT CK_InterestAdjustmentDay_RateSetNumber CHECK (RateSetNumber >= 1)
);

CREATE TABLE core.InterestWriteOff
(
    InterestWriteOffId bigint IDENTITY(1,1) NOT NULL,
    AccountId bigint NOT NULL,
    BusinessDate date NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccruedInterest decimal(23,8) NOT NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NOT NULL,
    Reason nvarchar(280) NOT NULL,
    WrittenOffBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WrittenOffAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InterestWriteOff PRIMARY KEY (InterestWriteOffId),
    CONSTRAINT UQ_InterestWriteOff_AccountId_BusinessDate UNIQUE (AccountId, BusinessDate),
    CONSTRAINT UQ_InterestWriteOff_PostingId UNIQUE (PostingId),
    CONSTRAINT FK_InterestWriteOff_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_InterestWriteOff_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_InterestWriteOff_Amounts CHECK (Amount > 0 AND AccruedInterest < 0),
    CONSTRAINT CK_InterestWriteOff_Texts CHECK (DATALENGTH(Reason) > 0 AND DATALENGTH(WrittenOffBy) > 0)
);

DENY UPDATE, DELETE ON core.InterestAdjustment TO core_module;
DENY UPDATE, DELETE ON core.InterestAdjustmentDay TO core_module;
DENY UPDATE, DELETE ON core.InterestWriteOff TO core_module;
