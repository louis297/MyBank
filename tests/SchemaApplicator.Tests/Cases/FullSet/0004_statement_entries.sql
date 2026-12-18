-- owner: Channels
-- A table that its module's role may not update or delete.

CREATE TABLE channels.StatementEntry
(
    Id bigint NOT NULL,
    Text nvarchar(200) NOT NULL,
    CONSTRAINT PK_StatementEntry PRIMARY KEY (Id)
);

DENY UPDATE, DELETE ON channels.StatementEntry TO channels_module;
