-- owner: Channels
-- What a statement entry carries of the payment behind it (CH4).

ALTER TABLE channels.StatementEntry ADD
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    EndToEndId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyName nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_StatementEntry_Counterparty CHECK (
        (CounterpartyName IS NULL AND CounterpartyAccount IS NULL)
        OR (CounterpartyName IS NOT NULL AND CounterpartyAccount IS NOT NULL)),
    CONSTRAINT CK_StatementEntry_PaymentDetails CHECK (
        BookingReference IS NOT NULL
        OR (EndToEndId IS NULL AND CounterpartyName IS NULL AND Reference IS NULL));

GO

CREATE UNIQUE INDEX IX_StatementEntry_BookingReference
    ON channels.StatementEntry (BookingReference)
    WHERE BookingReference IS NOT NULL;
