UPDATE dbo.MovieMetadata
SET Title = @Title, [Year] = [Year] + 1
WHERE Id = @MovieId;
