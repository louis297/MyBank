-- owner: Channels
-- Why a payment came back, on the entry of the credit that sent it back (CH5).

ALTER TABLE channels.StatementEntry ADD
    ReturnReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT CK_StatementEntry_ReturnReason CHECK (
        ReturnReason IS NULL
        OR (DATALENGTH(ReturnReason) > 0 AND ReturnOf IS NOT NULL
            AND BookingReference IS NOT NULL AND MadeFrom = N'movement'));
