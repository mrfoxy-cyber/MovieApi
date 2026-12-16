-- BR-003 start
-- The unit of work supplies one calculated limit per movie.
-- EXEC dbo.RefreshActiveReviews @Limits = N'[{"MovieId":12,"ActiveLimit":10},{"MovieId":42,"ActiveLimit":5}]';
CREATE OR ALTER PROCEDURE dbo.RefreshActiveReviews
    @Limits nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Movies TABLE (MovieId int PRIMARY KEY, ActiveLimit int NOT NULL CHECK (ActiveLimit > 0));
    INSERT @Movies (MovieId, ActiveLimit)
    SELECT MovieId, ActiveLimit FROM OPENJSON(@Limits)
        WITH (MovieId int 'strict $.MovieId', ActiveLimit int 'strict $.ActiveLimit');

    DECLARE @now datetimeoffset = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
    DECLARE @Changes TABLE (Id int PRIMARY KEY, MovieId int, ArchivedAtUtc datetimeoffset);

    -- Rank retained reviews together. Undated reviews come last, with ID breaking ties.
    ;WITH Ranked AS (
        SELECT r.Id, m.ActiveLimit,
               ROW_NUMBER() OVER (
                   PARTITION BY r.MovieId ORDER BY r.CreatedAtUtc DESC, r.Id DESC
               ) AS Position
        FROM @Movies m
        JOIN dbo.Review r WITH (UPDLOCK, HOLDLOCK) ON r.MovieId = m.MovieId
    )
    UPDATE r SET ArchivedAtUtc = CASE WHEN x.Position > x.ActiveLimit THEN @now END
    OUTPUT inserted.Id, inserted.MovieId, inserted.ArchivedAtUtc INTO @Changes
    FROM dbo.Review r JOIN Ranked x ON x.Id = r.Id
    WHERE (x.Position > x.ActiveLimit AND r.ArchivedAtUtc IS NULL)
       OR (x.Position <= x.ActiveLimit AND r.ArchivedAtUtc IS NOT NULL);

    SELECT Id, MovieId, ArchivedAtUtc FROM @Changes;
END;
-- BR-003 finish
