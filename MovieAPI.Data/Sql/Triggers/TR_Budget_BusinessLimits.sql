CREATE OR ALTER TRIGGER dbo.TR_Budget_BusinessLimits
ON dbo.Budget AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(Amount) RETURN;

    -- One minimum covers the entire batch of inserted or updated amounts.
    DECLARE @lowest decimal(18,4) = (SELECT MIN(Amount) FROM inserted);
    IF @lowest IS NOT NULL
        EXEC dbo.ValidateBudgetLimits @LowestAmount = @lowest;
END;
