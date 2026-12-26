-- owner: Core.Interest
-- The tax that is withheld from interest (PE4): the tax data of each customer, from the business date from which each
-- record holds, and the withholding of each interest payment.
-- Neither is ever updated or deleted.

CREATE TABLE core.CustomerTaxData
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    TaxDataNumber int NOT NULL,
    HoldsFrom date NOT NULL,
    TaxNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    ChosenRate decimal(5,2) NULL,
    Exempt bit NOT NULL,
    SetOn date NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CustomerTaxData PRIMARY KEY (CustomerNumber, TaxDataNumber),
    CONSTRAINT UQ_CustomerTaxData_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_CustomerTaxData_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT CK_CustomerTaxData_TaxDataNumber CHECK (TaxDataNumber >= 1),
    CONSTRAINT CK_CustomerTaxData_HoldsFrom CHECK (HoldsFrom >= SetOn),
    CONSTRAINT CK_CustomerTaxData_ChosenRate CHECK (ChosenRate IS NULL OR (ChosenRate >= 0 AND ChosenRate <= 100)),
    CONSTRAINT CK_CustomerTaxData_Texts CHECK (
        (TaxNumber IS NULL OR DATALENGTH(TaxNumber) > 0) AND DATALENGTH(SetBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE TABLE core.Withholding
(
    InterestPaymentId bigint NOT NULL,
    AccountId bigint NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    TaxDataNumber int NULL,
    Treatment nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Rate decimal(5,2) NULL,
    Amount decimal(19,4) NOT NULL,
    PostingId bigint NULL,
    CONSTRAINT PK_Withholding PRIMARY KEY (InterestPaymentId),
    CONSTRAINT FK_Withholding_InterestPayment FOREIGN KEY (InterestPaymentId) REFERENCES core.InterestPayment (InterestPaymentId),
    CONSTRAINT FK_Withholding_Account FOREIGN KEY (AccountId, Currency) REFERENCES core.Account (AccountId, Currency),
    CONSTRAINT FK_Withholding_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT FK_Withholding_CustomerTaxData FOREIGN KEY (CustomerNumber, TaxDataNumber)
        REFERENCES core.CustomerTaxData (CustomerNumber, TaxDataNumber),
    CONSTRAINT FK_Withholding_Posting FOREIGN KEY (PostingId) REFERENCES core.Posting (PostingId),
    CONSTRAINT CK_Withholding_Treatment CHECK (Treatment IN (N'chosenRate', N'defaultRate', N'noTaxNumber', N'exempt')),
    CONSTRAINT CK_Withholding_Rate CHECK (
        (Treatment = N'exempt' AND Rate IS NULL AND Amount = 0)
        OR (Treatment <> N'exempt' AND Rate IS NOT NULL AND Rate >= 0 AND Rate <= 100)),
    CONSTRAINT CK_Withholding_TaxData CHECK (Treatment NOT IN (N'chosenRate', N'exempt') OR TaxDataNumber IS NOT NULL),
    CONSTRAINT CK_Withholding_Amount CHECK (
        (Amount = 0 AND PostingId IS NULL) OR (Amount > 0 AND PostingId IS NOT NULL))
);

CREATE UNIQUE INDEX IX_Withholding_PostingId ON core.Withholding (PostingId) WHERE PostingId IS NOT NULL;

DENY UPDATE, DELETE ON core.CustomerTaxData TO core_module;
DENY UPDATE, DELETE ON core.Withholding TO core_module;
