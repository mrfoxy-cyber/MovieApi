SELECT COUNT(*) AS [Value]
FROM dbo.Review
WHERE MovieId = @MovieId
