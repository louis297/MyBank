-- owner: Core.Eod
-- The record of the runs of EOD (PE3): that a step began for a business date, and that it ended, with what it counted.
-- Each is written once.

CREATE TABLE core.EodStepBegun
(
    EodStepId bigint IDENTITY(1,1) NOT NULL,
    BusinessDate date NOT NULL,
    Step nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    DateState nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    BegunAt datetimeoffset NOT NULL,
    CONSTRAINT PK_EodStepBegun PRIMARY KEY (EodStepId),
    CONSTRAINT UQ_EodStepBegun_BusinessDate_Step UNIQUE (BusinessDate, Step),
    CONSTRAINT CK_EodStepBegun_Step CHECK (DATALENGTH(Step) > 0),
    CONSTRAINT CK_EodStepBegun_DateState CHECK (DateState = N'closing'),
    CONSTRAINT FK_EodStepBegun_BusinessDateChange FOREIGN KEY (BusinessDate, DateState)
        REFERENCES core.BusinessDateChange (BusinessDate, State)
);

CREATE TABLE core.EodStepEnded
(
    EodStepId bigint NOT NULL,
    Counted bigint NOT NULL,
    EndedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_EodStepEnded PRIMARY KEY (EodStepId),
    CONSTRAINT CK_EodStepEnded_Counted CHECK (Counted >= 0),
    CONSTRAINT FK_EodStepEnded_EodStepBegun FOREIGN KEY (EodStepId) REFERENCES core.EodStepBegun (EodStepId)
);

DENY UPDATE, DELETE ON core.EodStepBegun TO core_module;
DENY UPDATE, DELETE ON core.EodStepEnded TO core_module;
