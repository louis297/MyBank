-- owner: Core.Accounts
-- The product that an account runs under, from its opening on and for good (PE1).
-- An account that was opened before there were products has none.

ALTER TABLE core.Account ADD
    ProductCode nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Account_Product FOREIGN KEY (ProductCode, Currency, GlAccountNumber)
        REFERENCES core.Product (ProductCode, Currency, GlAccountNumber);
