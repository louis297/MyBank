-- owner: Payments
-- A table with two rows of reference data.

CREATE TABLE payments.PaymentKind
(
    Code nvarchar(10) NOT NULL,
    Name nvarchar(50) NOT NULL,
    CONSTRAINT PK_PaymentKind PRIMARY KEY (Code)
);

INSERT INTO payments.PaymentKind (Code, Name) VALUES (N'INWARD', N'Inward'), (N'OUTWARD', N'Outward');
