-- owner: Payments
-- The return of an inward payment: return instructions, recalls, and the debits that send an inward
-- payment back (CH6).

ALTER TABLE payments.PaymentInstruction ALTER COLUMN Amount decimal(19,4) NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN Currency char(3) COLLATE Latin1_General_100_BIN2 NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN PayeeName nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL;
ALTER TABLE payments.PaymentInstruction ALTER COLUMN PayeeAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NULL;

ALTER TABLE payments.PaymentInstruction ADD
    ReturnOf nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    ReturnOfBooking nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_PaymentInstruction_Kind CHECK (
        (ReturnOf IS NULL AND ReturnOfBooking IS NULL AND Amount IS NOT NULL AND Currency IS NOT NULL
            AND PayeeName IS NOT NULL AND PayeeAccount IS NOT NULL)
        OR (ReturnOf IS NOT NULL AND DATALENGTH(ReturnOf) > 0
            AND (ReturnOfBooking IS NULL OR DATALENGTH(ReturnOfBooking) > 0)
            AND Amount IS NULL AND Currency IS NULL
            AND PayeeName IS NULL AND PayeeAccount IS NULL AND Reference IS NULL));

CREATE TABLE payments.Recall
(
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Recall PRIMARY KEY (InwardPaymentId),
    CONSTRAINT FK_Recall_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT UQ_Recall_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Recall_Texts CHECK (DATALENGTH(RequestId) > 0)
);

CREATE TABLE payments.ReturnDebit
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_ReturnDebit PRIMARY KEY (BookingReference),
    CONSTRAINT FK_ReturnDebit_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT FK_ReturnDebit_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT CK_ReturnDebit_State CHECK (State IN (N'asking', N'booked', N'refused'))
);

CREATE UNIQUE INDEX IX_ReturnDebit_InwardPaymentId
    ON payments.ReturnDebit (InwardPaymentId)
    WHERE State IN (N'asking', N'booked');

CREATE INDEX IX_ReturnDebit_State ON payments.ReturnDebit (State, Since);

DENY UPDATE, DELETE ON payments.Recall TO payments_module;
DENY DELETE ON payments.ReturnDebit TO payments_module;
