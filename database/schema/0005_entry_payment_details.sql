-- owner: Channels
-- What a statement entry carries of the payment behind it (CH4).

ALTER TABLE channels.StatementEntry ADD
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    EndToEndId nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyName nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    CounterpartyAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL;
