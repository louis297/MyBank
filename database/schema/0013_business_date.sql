-- owner: Core.Ledger
-- The new core's business date: the first business date with the calendar mode, the history of the
-- business date, and the requests to close a business date (CL1).

CREATE TABLE core.FirstBusinessDate
(
    OneRow tinyint NOT NULL,
    BusinessDate date NOT NULL,
    CalendarMode nvarchar(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    SetAt datetimeoffset NOT NULL,
    CONSTRAINT PK_FirstBusinessDate PRIMARY KEY (OneRow),
    CONSTRAINT CK_FirstBusinessDate_OneRow CHECK (OneRow = 1),
    CONSTRAINT CK_FirstBusinessDate_CalendarMode CHECK (CalendarMode IN (N'realCalendar', N'fastForward')),
    CONSTRAINT CK_FirstBusinessDate_SetBy CHECK (DATALENGTH(SetBy) > 0)
);

CREATE TABLE core.BusinessDateChange
(
    BusinessDate date NOT NULL,
    State nvarchar(7) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ChangedAt datetimeoffset NOT NULL,
    CONSTRAINT PK_BusinessDateChange PRIMARY KEY (BusinessDate, State),
    CONSTRAINT CK_BusinessDateChange_State CHECK (State IN (N'open', N'closing', N'closed'))
);

CREATE TABLE core.BusinessDateCloseRequest
(
    BusinessDate date NOT NULL,
    RequestedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestedAt datetimeoffset NOT NULL,
    State nvarchar(9) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RefusalReason nvarchar(6) COLLATE Latin1_General_100_BIN2 NULL,
    EndedAt datetimeoffset NULL,
    CONSTRAINT PK_BusinessDateCloseRequest PRIMARY KEY (BusinessDate),
    CONSTRAINT CK_BusinessDateCloseRequest_RequestedBy CHECK (DATALENGTH(RequestedBy) > 0),
    CONSTRAINT CK_BusinessDateCloseRequest_State CHECK (
        (State = N'requested' AND RefusalReason IS NULL AND EndedAt IS NULL)
        OR (State = N'done' AND RefusalReason IS NULL AND EndedAt IS NOT NULL)
        OR (State = N'refused' AND RefusalReason IS NOT NULL AND RefusalReason = N'notDue' AND EndedAt IS NOT NULL))
);

DENY UPDATE, DELETE ON core.FirstBusinessDate TO core_module;
DENY UPDATE, DELETE ON core.BusinessDateChange TO core_module;
DENY DELETE ON core.BusinessDateCloseRequest TO core_module;
