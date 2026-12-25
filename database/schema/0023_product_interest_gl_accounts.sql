-- owner: Core.Products
-- The two GL accounts that the interest of a product is booked to (PE2): interest expense and interest payable.
-- A product that pays no interest has neither, and neither has one that was opened before there was interest.

ALTER TABLE core.Product ADD
    InterestExpenseGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    InterestPayableGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    InterestHasSubledger bit NULL,
    CONSTRAINT FK_Product_InterestExpenseGlAccount FOREIGN KEY (InterestExpenseGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT FK_Product_InterestPayableGlAccount FOREIGN KEY (InterestPayableGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_InterestGlAccounts CHECK (
        (InterestExpenseGlAccountNumber IS NULL AND InterestPayableGlAccountNumber IS NULL AND InterestHasSubledger IS NULL)
        OR (PaysInterest = 1 AND InterestExpenseGlAccountNumber IS NOT NULL AND InterestPayableGlAccountNumber IS NOT NULL
            AND InterestHasSubledger IS NOT NULL AND InterestHasSubledger = 0
            AND InterestExpenseGlAccountNumber <> InterestPayableGlAccountNumber));
