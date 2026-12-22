-- owner: Payments
-- Simulated clearing: settlement windows, inward payments, outward payments that come back,
-- and the bookings that wait for a window (CH5).

CREATE TABLE payments.SettlementWindow
(
    WindowNumber int IDENTITY(1,1) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CutOffAt datetimeoffset NULL,
    SettledAt datetimeoffset NULL,
    CONSTRAINT PK_SettlementWindow PRIMARY KEY (WindowNumber),
    CONSTRAINT UQ_SettlementWindow_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_SettlementWindow_State CHECK (
        (State = N'requested' AND CutOffAt IS NULL AND SettledAt IS NULL)
        OR (State = N'settling' AND CutOffAt IS NOT NULL AND SettledAt IS NULL)
        OR (State = N'settled' AND CutOffAt IS NOT NULL AND SettledAt IS NOT NULL))
);

CREATE TABLE payments.InwardPayment
(
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayerName nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayerAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    InjectedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InjectedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_InwardPayment PRIMARY KEY (InwardPaymentId),
    CONSTRAINT UQ_InwardPayment_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_InwardPayment_Amount CHECK (Amount > 0),
    CONSTRAINT CK_InwardPayment_Texts CHECK (
        DATALENGTH(RequestId) > 0 AND DATALENGTH(PayerName) > 0 AND DATALENGTH(PayerAccount) > 0
        AND (Reference IS NULL OR DATALENGTH(Reference) > 0))
);

CREATE TABLE payments.OutwardReturn
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ReturnReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_OutwardReturn PRIMARY KEY (PaymentId),
    CONSTRAINT FK_OutwardReturn_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT UQ_OutwardReturn_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_OutwardReturn_Texts CHECK (DATALENGTH(RequestId) > 0 AND DATALENGTH(ReturnReason) > 0)
);

ALTER TABLE payments.Booking DROP CONSTRAINT UQ_Booking_PaymentId_Direction;

ALTER TABLE payments.Booking ALTER COLUMN PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL;

ALTER TABLE payments.Booking ADD
    InwardPaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT FK_Booking_InwardPayment FOREIGN KEY (InwardPaymentId)
        REFERENCES payments.InwardPayment (InwardPaymentId),
    CONSTRAINT CK_Booking_Payment CHECK (
        (PaymentId IS NOT NULL AND InwardPaymentId IS NULL)
        OR (PaymentId IS NULL AND InwardPaymentId IS NOT NULL));

GO

CREATE UNIQUE INDEX IX_Booking_PaymentId_Direction
    ON payments.Booking (PaymentId, Direction)
    WHERE PaymentId IS NOT NULL;

CREATE UNIQUE INDEX IX_Booking_InwardPaymentId_Direction
    ON payments.Booking (InwardPaymentId, Direction)
    WHERE InwardPaymentId IS NOT NULL;

CREATE TABLE payments.ClearingBooking
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WindowNumber int NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_ClearingBooking PRIMARY KEY (BookingReference),
    CONSTRAINT FK_ClearingBooking_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT FK_ClearingBooking_SettlementWindow FOREIGN KEY (WindowNumber)
        REFERENCES payments.SettlementWindow (WindowNumber),
    CONSTRAINT CK_ClearingBooking_State CHECK (
        (State = N'waiting' AND WindowNumber IS NULL)
        OR (State IN (N'settling', N'booked') AND WindowNumber IS NOT NULL))
);

CREATE INDEX IX_ClearingBooking_State ON payments.ClearingBooking (State, WindowNumber);

ALTER TABLE payments.PaymentState DROP CONSTRAINT CK_PaymentState_State;

ALTER TABLE payments.PaymentState ADD
    WindowNumber int NULL,
    CONSTRAINT FK_PaymentState_SettlementWindow FOREIGN KEY (WindowNumber)
        REFERENCES payments.SettlementWindow (WindowNumber),
    CONSTRAINT CK_PaymentState_State CHECK (
        (State IN (N'received', N'accepted', N'rejected') AND WindowNumber IS NULL)
        OR (State IN (N'sent', N'returned') AND WindowNumber IS NOT NULL));

DENY UPDATE, DELETE ON payments.InwardPayment TO payments_module;
DENY UPDATE, DELETE ON payments.OutwardReturn TO payments_module;
DENY DELETE ON payments.SettlementWindow TO payments_module;
DENY DELETE ON payments.ClearingBooking TO payments_module;
