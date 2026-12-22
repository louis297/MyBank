-- owner: Channels
-- Corporate customers, the accounts each may use, and the time of a feed's last check that agreed (CH3).

CREATE TABLE channels.CorporateCustomer
(
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    MadeAt datetimeoffset NOT NULL,
    MadeBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CorporateCustomer PRIMARY KEY (CorporateCustomerId),
    CONSTRAINT CK_CorporateCustomer_CorporateCustomerId CHECK (
        CorporateCustomerId <> N'' AND CorporateCustomerId NOT LIKE N'%[^a-z0-9-]%')
);

CREATE TABLE channels.CorporateCustomerAccount
(
    FeedId int NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    GivenAt datetimeoffset NOT NULL,
    GivenBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_CorporateCustomerAccount PRIMARY KEY (FeedId),
    CONSTRAINT FK_CorporateCustomerAccount_Feed FOREIGN KEY (FeedId) REFERENCES channels.Feed (FeedId),
    CONSTRAINT FK_CorporateCustomerAccount_CorporateCustomer FOREIGN KEY (CorporateCustomerId)
        REFERENCES channels.CorporateCustomer (CorporateCustomerId)
);

ALTER TABLE channels.Feed ADD LastAgreedCheckAt datetimeoffset NULL;

DENY UPDATE, DELETE ON channels.CorporateCustomer TO channels_module;
DENY UPDATE, DELETE ON channels.CorporateCustomerAccount TO channels_module;
