-- owner: Core.Products
-- The GL account that the tax withheld from the interest of a product is booked to (PE4): tax payable.
-- A product that pays no interest has none, and neither has one that was opened before tax was withheld.

ALTER TABLE core.Product ADD
    TaxPayableGlAccountNumber nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Product_TaxPayableGlAccount FOREIGN KEY (TaxPayableGlAccountNumber, Currency, InterestHasSubledger)
        REFERENCES core.GlAccount (GlAccountNumber, Currency, HasSubledger),
    CONSTRAINT CK_Product_TaxPayableGlAccount CHECK (
        TaxPayableGlAccountNumber IS NULL
        OR (InterestExpenseGlAccountNumber IS NOT NULL
            AND TaxPayableGlAccountNumber <> InterestExpenseGlAccountNumber
            AND TaxPayableGlAccountNumber <> InterestPayableGlAccountNumber));
