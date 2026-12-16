CREATE OR ALTER TRIGGER dbo.TR_BusinessRuleSettings
ON dbo.BusinessRuleSettings AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. The settings row must still exist.
    EXEC dbo.ValidateSettingsExistence;

    -- 2. Check existing budgets when the minimum is set.
    IF UPDATE(MinMovieBudget)
        EXEC dbo.ValidateBudgetLimits;
END;
