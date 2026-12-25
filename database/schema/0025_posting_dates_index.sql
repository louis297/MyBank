-- owner: Core.Ledger
-- The index by which the postings of a booking date are found by their value dates (PE6): the back-dated postings of a business date.

CREATE INDEX IX_Posting_BookingDate_ValueDate ON core.Posting (BookingDate, ValueDate);
