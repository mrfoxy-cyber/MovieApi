CREATE OR ALTER PROCEDURE dbo.ValidateSettingsExistence
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1)
        THROW 51000, 'Business rule settings are required.', 1;
END;
