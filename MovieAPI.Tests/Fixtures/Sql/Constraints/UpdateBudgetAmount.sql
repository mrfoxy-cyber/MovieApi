UPDATE dbo.Budget
SET Amount = @Amount
WHERE Id = @BudgetId;
