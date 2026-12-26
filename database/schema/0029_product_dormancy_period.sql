-- owner: Core.Products
-- The dormancy period of a product (PE5): the number of business dates after which an account under it that no
-- customer has used becomes dormant. A product may set none, and one that was opened before the rule has none.

ALTER TABLE core.Product ADD
    DormancyPeriodDays int NULL,
    CONSTRAINT CK_Product_DormancyPeriodDays CHECK (
        DormancyPeriodDays IS NULL OR (DormancyPeriodDays >= 1 AND DormancyPeriodDays <= 9999));
