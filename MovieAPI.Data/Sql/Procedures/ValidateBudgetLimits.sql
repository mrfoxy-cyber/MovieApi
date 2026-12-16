-- BR-008 start
-- Budget writes supply the smallest changed amount. A settings change checks all budgets.
CREATE OR ALTER PROCEDURE dbo.ValidateBudgetLimits
    @LowestAmount decimal(18,4) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @minimum decimal(18,4);
    SELECT @minimum = MinMovieBudget
    FROM dbo.BusinessRuleSettings WITH (HOLDLOCK) WHERE Id = 1;
    IF @minimum IS NULL
        THROW 51000, 'Business rule settings are required.', 1;

    IF @LowestAmount IS NULL
        SELECT @LowestAmount = MIN(Amount) FROM dbo.Budget WITH (HOLDLOCK);

    IF @LowestAmount < @minimum
        THROW 51008, 'BR-008: Budget below the configured minimum.', 1;
END;
-- BR-008 finish
