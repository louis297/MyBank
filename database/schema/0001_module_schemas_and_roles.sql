-- owner: database
-- The module schemas, a role for each, and the role that may read the schema journal
-- (ADR 0002 points 11 and 16).

CREATE SCHEMA core AUTHORIZATION dbo;
GO
CREATE SCHEMA channels AUTHORIZATION dbo;
GO
CREATE SCHEMA payments AUTHORIZATION dbo;
GO

CREATE ROLE core_module AUTHORIZATION dbo;
CREATE ROLE channels_module AUTHORIZATION dbo;
CREATE ROLE payments_module AUTHORIZATION dbo;
CREATE ROLE schema_journal_reader AUTHORIZATION dbo;

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::core TO core_module;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::channels TO channels_module;
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::payments TO payments_module;

GRANT SELECT ON dbo.SchemaJournal TO schema_journal_reader;
