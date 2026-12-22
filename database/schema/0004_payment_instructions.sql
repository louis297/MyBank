-- owner: Payments
-- Payment instructions: what was received, the bookings asked for, the answers, and the state (CH4).

CREATE TABLE payments.PaymentInstruction
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    InstructionId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AccountNumber nvarchar(19) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Amount decimal(19,4) NOT NULL,
    Currency char(3) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayeeName nvarchar(280) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PayeeAccount nvarchar(68) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Reference nvarchar(280) COLLATE Latin1_General_100_BIN2 NULL,
    ReceivedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_PaymentInstruction PRIMARY KEY (PaymentId),
    CONSTRAINT UQ_PaymentInstruction_Instruction UNIQUE (CorporateCustomerId, InstructionId),
    CONSTRAINT CK_PaymentInstruction_Amount CHECK (Amount > 0),
    CONSTRAINT CK_PaymentInstruction_Texts CHECK (
        DATALENGTH(InstructionId) > 0 AND DATALENGTH(PayeeName) > 0 AND DATALENGTH(PayeeAccount) > 0
        AND (Reference IS NULL OR DATALENGTH(Reference) > 0))
);

CREATE TABLE payments.Booking
(
    BookingReference nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Direction nvarchar(6) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RecordedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_Booking PRIMARY KEY (BookingReference),
    CONSTRAINT FK_Booking_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT UQ_Booking_PaymentId_Direction UNIQUE (PaymentId, Direction),
    CONSTRAINT CK_Booking_Direction CHECK (Direction IN (N'credit', N'debit'))
);

CREATE TABLE payments.PaymentAnswer
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Answer nvarchar(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RejectionReason nvarchar(4) COLLATE Latin1_General_100_BIN2 NULL,
    AnsweredAt datetimeoffset NOT NULL,
    AnsweredBy nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_PaymentAnswer PRIMARY KEY (PaymentId),
    CONSTRAINT FK_PaymentAnswer_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT CK_PaymentAnswer_Answer CHECK (Answer IN (N'accepted', N'rejected')),
    CONSTRAINT CK_PaymentAnswer_RejectionReason CHECK (
        (Answer = N'accepted' AND RejectionReason IS NULL)
        OR (Answer = N'rejected' AND RejectionReason IS NOT NULL AND RejectionReason <> N'')),
    CONSTRAINT CK_PaymentAnswer_AnsweredBy CHECK (AnsweredBy IN (N'request', N'completion'))
);

CREATE TABLE payments.PaymentState
(
    PaymentId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    State nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Since datetimeoffset NOT NULL,
    CONSTRAINT PK_PaymentState PRIMARY KEY (PaymentId),
    CONSTRAINT FK_PaymentState_PaymentInstruction FOREIGN KEY (PaymentId)
        REFERENCES payments.PaymentInstruction (PaymentId),
    CONSTRAINT CK_PaymentState_State CHECK (State IN (N'received', N'accepted', N'rejected'))
);

CREATE INDEX IX_PaymentState_State ON payments.PaymentState (State, Since);

DENY UPDATE, DELETE ON payments.PaymentInstruction TO payments_module;
DENY UPDATE, DELETE ON payments.Booking TO payments_module;
DENY UPDATE, DELETE ON payments.PaymentAnswer TO payments_module;
DENY DELETE ON payments.PaymentState TO payments_module;
