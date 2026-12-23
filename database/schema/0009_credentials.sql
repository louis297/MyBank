-- owner: Channels
-- The credentials of corporate customers: an id, the hash of a secret, and who issued and withdrew each (CH7).

CREATE TABLE channels.Credential
(
    CredentialId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CorporateCustomerId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    Slot tinyint NOT NULL,
    SecretHash binary(32) NOT NULL,
    RequestId nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    IssuedAt datetimeoffset NOT NULL,
    IssuedBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NOT NULL,
    WithdrawnAt datetimeoffset NULL,
    WithdrawnBy nvarchar(35) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_Credential PRIMARY KEY (CredentialId),
    CONSTRAINT FK_Credential_CorporateCustomer FOREIGN KEY (CorporateCustomerId)
        REFERENCES channels.CorporateCustomer (CorporateCustomerId),
    CONSTRAINT UQ_Credential_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_Credential_Slot CHECK (Slot IN (1, 2)),
    CONSTRAINT CK_Credential_Texts CHECK (
        DATALENGTH(CredentialId) > 0 AND DATALENGTH(RequestId) > 0 AND DATALENGTH(IssuedBy) > 0),
    CONSTRAINT CK_Credential_Withdrawn CHECK (
        (WithdrawnAt IS NULL AND WithdrawnBy IS NULL)
        OR (WithdrawnAt IS NOT NULL AND WithdrawnBy IS NOT NULL AND DATALENGTH(WithdrawnBy) > 0))
);

CREATE UNIQUE INDEX IX_Credential_Live
    ON channels.Credential (CorporateCustomerId, Slot)
    WHERE WithdrawnAt IS NULL;

CREATE INDEX IX_Credential_CorporateCustomerId ON channels.Credential (CorporateCustomerId, IssuedAt);

DENY DELETE ON channels.Credential TO channels_module;
