-- owner: Core.Products
-- The new core's products, and the rate sets that say what each pays from a business date on (PE1).
-- Nothing here is ever updated or deleted.

CREATE TABLE core.Product
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Name nvarchar(140) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    HasSubledger bit NOT NULL,
    PaysInterest bit NOT NULL,
    DayCount nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    OpenedOn date NOT NULL,
    OpenedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OpenedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Product PRIMARY KEY (ProductCode),
    CONSTRAINT UQ_Product_ProductCode_Currency_GlAccountNumber UNIQUE (ProductCode, Currency, GlAccountNumber),
    CONSTRAINT UQ_Product_ProductCode_Currency_PaysInterest UNIQUE (ProductCode, Currency, PaysInterest),
    CONSTRAINT FK_Product_GlAccount FOREIGN KEY (GlAccountNumber, Currency, HasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_HasSubledger CHECK (HasSubledger = 1),
    CONSTRAINT CK_Product_DayCount CHECK (
        (PaysInterest = 1 AND DayCount IS NOT NULL AND DATALENGTH(DayCount) > 0)
        OR (PaysInterest = 0 AND DayCount IS NULL)),
    CONSTRAINT CK_Product_Texts CHECK (DATALENGTH(ProductCode) > 0 AND DATALENGTH(Name) > 0 AND DATALENGTH(OpenedBy) > 0)
);

CREATE TABLE core.RateSet
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RateSetNumber int NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaysInterest bit NOT NULL,
    HoldsFrom date NOT NULL,
    SetOn date NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_RateSet PRIMARY KEY (ProductCode, RateSetNumber),
    CONSTRAINT UQ_RateSet_ProductCode_RateSetNumber_Currency UNIQUE (ProductCode, RateSetNumber, Currency),
    CONSTRAINT FK_RateSet_Product FOREIGN KEY (ProductCode, Currency, PaysInterest)
        REFERENCES core.Product (ProductCode, Currency, PaysInterest),
    CONSTRAINT CK_RateSet_PaysInterest CHECK (PaysInterest = 1),
    CONSTRAINT CK_RateSet_RateSetNumber CHECK (RateSetNumber >= 1),
    CONSTRAINT CK_RateSet_HoldsFrom CHECK (
        (RateSetNumber = 1 AND HoldsFrom = SetOn AND RequestId IS NULL)
        OR (RateSetNumber > 1 AND HoldsFrom > SetOn AND RequestId IS NOT NULL AND DATALENGTH(RequestId) > 0)),
    CONSTRAINT CK_RateSet_SetBy CHECK (DATALENGTH(SetBy) > 0)
);

CREATE UNIQUE INDEX IX_RateSet_RequestId
    ON core.RateSet (RequestId)
    WHERE RequestId IS NOT NULL;

CREATE INDEX IX_RateSet_ProductCode_HoldsFrom ON core.RateSet (ProductCode, HoldsFrom, RateSetNumber);

CREATE TABLE core.RateTier
(
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RateSetNumber int NOT NULL,
    Place int NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    FromAmount decimal(19,4) NOT NULL,
    AnnualRate decimal(7,4) NOT NULL,
    CONSTRAINT PK_RateTier PRIMARY KEY (ProductCode, RateSetNumber, Place),
    CONSTRAINT UQ_RateTier_ProductCode_RateSetNumber_FromAmount UNIQUE (ProductCode, RateSetNumber, FromAmount),
    CONSTRAINT FK_RateTier_RateSet FOREIGN KEY (ProductCode, RateSetNumber, Currency)
        REFERENCES core.RateSet (ProductCode, RateSetNumber, Currency),
    CONSTRAINT CK_RateTier_Place CHECK (Place >= 1 AND Place <= 10),
    CONSTRAINT CK_RateTier_FromAmount CHECK ((Place = 1 AND FromAmount = 0) OR (Place > 1 AND FromAmount > 0)),
    CONSTRAINT CK_RateTier_AnnualRate CHECK (AnnualRate >= 0 AND AnnualRate <= 100)
);

DENY UPDATE, DELETE ON core.Product TO core_module;
DENY UPDATE, DELETE ON core.RateSet TO core_module;
DENY UPDATE, DELETE ON core.RateTier TO core_module;
