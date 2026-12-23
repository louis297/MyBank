-- owner: Payments
-- What a backend refuses: the reason on a return debit and on a clearing booking, the clearing booking that ends
-- refused, and what a backend last said of a booking that it has not made (CH10).

ALTER TABLE payments.ReturnDebit ADD
    RefusalReason nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_ReturnDebit_RefusalReason CHECK (
        RefusalReason IS NULL
        OR (State = N'refused' AND RefusalReason IN (
            N'insufficientFunds', N'accountClosed', N'accountBlocked', N'unknownAccount', N'currencyDiffers')));

ALTER TABLE payments.ClearingBooking DROP CONSTRAINT CK_ClearingBooking_State;

ALTER TABLE payments.ClearingBooking ADD
    RefusalReason nvarchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_ClearingBooking_State CHECK (
        (State = N'waiting' AND WindowNumber IS NULL AND RefusalReason IS NULL)
        OR (State IN (N'settling', N'booked') AND WindowNumber IS NOT NULL AND RefusalReason IS NULL)
        OR (State = N'refused' AND WindowNumber IS NOT NULL AND RefusalReason IS NOT NULL AND RefusalReason IN (
            N'accountClosed', N'accountBlocked', N'unknownAccount', N'currencyDiffers')));

CREATE TABLE payments.BookingWait
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Times int NOT NULL,
    LastAt datetimeoffset NOT NULL,
    LastReason nvarchar(800) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_BookingWait PRIMARY KEY (BookingReference),
    CONSTRAINT FK_BookingWait_Booking FOREIGN KEY (BookingReference)
        REFERENCES payments.Booking (BookingReference),
    CONSTRAINT CK_BookingWait_Times CHECK (Times >= 1),
    CONSTRAINT CK_BookingWait_LastReason CHECK (DATALENGTH(LastReason) > 0)
);

DENY DELETE ON payments.BookingWait TO payments_module;
