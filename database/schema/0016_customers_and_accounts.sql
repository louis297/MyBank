-- owner: Core.Accounts
-- The new core's customers and accounts, and the count of the serials that their numbers are made from (CL2).
-- A customer and an account are never updated or deleted.

CREATE TABLE core.NumberSeries
(
    Series nvarchar(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Taken int NOT NULL,
    CONSTRAINT PK_NumberSeries PRIMARY KEY (Series),
    CONSTRAINT CK_NumberSeries_Series CHECK (Series IN (N'customer', N'account')),
    CONSTRAINT CK_NumberSeries_Taken CHECK (Taken >= 0)
);

INSERT INTO core.NumberSeries (Series, Taken) VALUES (N'customer', 0), (N'account', 0);

CREATE TABLE core.Customer
(
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerKind nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(280) NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Customer PRIMARY KEY (CustomerNumber),
    CONSTRAINT UQ_Customer_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Customer_CustomerKind CHECK (CustomerKind IN (N'person', N'organisation')),
    CONSTRAINT CK_Customer_Texts CHECK (
        DATALENGTH(CustomerNumber) > 0 AND DATALENGTH(Name) > 0 AND DATALENGTH(OpenedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE TABLE core.Account
(
    AccountId bigint IDENTITY(1,1) NOT NULL,
    AccountNumber nvarchar(34) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CustomerNumber nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_Account PRIMARY KEY (AccountId),
    CONSTRAINT UQ_Account_AccountNumber UNIQUE (AccountNumber),
    CONSTRAINT UQ_Account_RequestId UNIQUE (RequestId),
    CONSTRAINT FK_Account_Customer FOREIGN KEY (CustomerNumber) REFERENCES core.Customer (CustomerNumber),
    CONSTRAINT FK_Account_GlAccount FOREIGN KEY (GlAccountNumber, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Account_HasSubledger CHECK (HasSubledger = 1),
    CONSTRAINT CK_Account_Texts CHECK (
        DATALENGTH(AccountNumber) > 0 AND DATALENGTH(OpenedBy) > 0 AND DATALENGTH(RequestId) > 0)
);

CREATE INDEX IX_Account_CustomerNumber ON core.Account (CustomerNumber, AccountId);

DENY UPDATE, DELETE ON core.Customer TO core_module;
DENY UPDATE, DELETE ON core.Account TO core_module;
DENY INSERT, DELETE ON core.NumberSeries TO core_module;
