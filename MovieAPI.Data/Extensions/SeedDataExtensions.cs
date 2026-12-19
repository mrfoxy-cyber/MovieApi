using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MovieAPI.Core.Models;
using MovieAPI.Contracts.Repositories;

namespace MovieAPI.Data.Extensions;

public static class SeedDataExtensions
{
    public static async Task SeedDataAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<MovieContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        // Reuse existing rows, including rows added during this run. Never reset the database.
        context.Genre.Load();
        context.Set<Languages>().Load();
        context.Set<Currencies>().Load();
        context.Set<Person>().Load();
        context.Actor.Include(actor => actor.Person).Load();
        context.MovieMetadata.Load();

        foreach (var name in new[]
        {
            "Action", "Adventure", "Animation", "Comedy", "Documentary", "Drama",
            "Fantasy", "Horror", "Mystery", "Romance", "Science fiction", "Thriller"
        })
            GetGenre(name);

        var drama = GetGenre("Drama");
        var scienceFiction = GetGenre("Science fiction");
        var mystery = GetGenre("Mystery");
        var documentary = GetGenre("Documentary");
        var english = GetLanguage("English");
        var swedish = GetLanguage("Swedish");
        var french = GetLanguage("French");
        var sek = GetCurrency("SEK");
        var usd = GetCurrency("USD");
        var eur = GetCurrency("EUR");

        var alex = GetPerson("Alex", "Rivera");
        var bella = GetPerson("Bella", "Chen", new DateTime(1985, 8, 20));
        var carl = GetPerson("Carl", "Berg", new DateTime(1990, 12, 10));
        var dina = GetPerson("Dina", "Hassan", new DateTime(1995, 3, 25));
        var elias = GetPerson("Elias", "Lund", new DateTime(2000, 7, 30));
        var freya = GetPerson("Freya", "Holm", new DateTime(2005, 11, 5));
        var gabe = GetPerson("Gabe", "Martin", new DateTime(1990, 1, 1));
        var hana = GetPerson("Hana", "Ito", new DateTime(1985, 6, 15));
        var isaac = GetPerson("Isaac", "Lewis", new DateTime(1995, 9, 10));
        var jade = GetPerson("Jade", "Park", new DateTime(2000, 4, 20));

        var alexActor = GetActor(alex);
        var bellaActor = GetActor(bella);
        var carlActor = GetActor(carl);
        var dinaActor = GetActor(dina);
        var eliasActor = GetActor(elias);
        var freyaActor = GetActor(freya);
        var gabeActor = GetActor(gabe);
        var hanaActor = GetActor(hana);
        var isaacActor = GetActor(isaac);
        var jadeActor = GetActor(jade);

        // Each film lists its own details, cast, and reviews. Duration is stored in seconds.
        MovieMetadata[] movies =
        [
            new MovieMetadata
            {
                Title = "Lost in Time",
                PosterPath = "posters/lost-in-time.png",
                Year = 2021,
                Duration = 6_000,
                Country = "USA",
                Genre = scienceFiction,
                Details = new MovieDetails
                {
                    Synopsis = "An archivist discovers a way to revisit lost moments.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = hana,
                        Rating = Rating.Excellent,
                        Comment = "The ending changed how I read the opening scene."
                    },
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "The scene with the broken recorder stayed with me."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Last Ferry",
                PosterPath = "posters/the-last-ferry.png",
                Year = 2022,
                Duration = 5_400,
                Country = "Sweden",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "Two strangers miss the last ferry out of town.",
                    Language = swedish,
                    Budget = new Budget { Amount = 750_000m, Currency = sek }
                },
                Actors = [bellaActor, carlActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "The conversation on the dock felt natural."
                    },
                    new Review
                    {
                        Reviewer = jade,
                        Rating = Rating.Good,
                        Comment = "I wanted to know more about why the two leads were leaving."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Signals at Dawn",
                PosterPath = "posters/signals-at-dawn.png",
                Year = 2023,
                Duration = 6_600,
                Country = "USA",
                Genre = scienceFiction,
                Details = new MovieDetails
                {
                    Synopsis = "Three engineers intercept a message from the future.",
                    Language = english,
                    Budget = new Budget { Amount = 1_200_000m, Currency = usd }
                },
                Actors = [dinaActor, eliasActor, freyaActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = isaac,
                        Rating = Rating.Good,
                        Comment = "The radio mystery hooked me, but the ending felt rushed."
                    },
                    new Review
                    {
                        Reviewer = hana,
                        Rating = Rating.Excellent,
                        Comment = "Recognizing their own voices in the signal gave me chills."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Empty Platform",
                PosterPath = "posters/the-empty-platform.png",
                Year = 2024,
                Duration = 6_240,
                Country = "France",
                Genre = mystery,
                Details = new MovieDetails
                {
                    Synopsis = "A missing passenger leaves a clue at a closed station.",
                    Language = french,
                    Budget = new Budget { Amount = 900_000m, Currency = eur }
                },
                Actors = [gabeActor, alexActor, bellaActor, dinaActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = jade,
                        Rating = Rating.Fair,
                        Comment = "The empty station was eerie, but I guessed the twist early."
                    },
                    new Review
                    {
                        Reviewer = isaac,
                        Rating = Rating.Poor,
                        Comment = "The final reveal left too many questions unanswered."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Winter Letters",
                PosterPath = "posters/winter-letters.png",
                Year = 2025,
                Duration = 6_900,
                Country = "Sweden",
                Genre = drama,
                Actors = [carlActor, eliasActor, freyaActor, gabeActor, alexActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Poor,
                        Comment = "I wanted to see the family feud unfold instead of reading about it in the letters."
                    },
                    new Review
                    {
                        Reviewer = jade,
                        Rating = Rating.Fair,
                        Comment = "The siblings' reunion worked for me, even though the story took a while to get there."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Glass Harbor",
                PosterPath = "posters/the-glass-harbor.png",
                Year = 2024,
                Duration = 7_800,
                Country = "Sweden",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "A harbor engineer uncovers the story behind a forgotten ship.",
                    Language = swedish,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, bellaActor, carlActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The discovery of the ship's log made the earlier harbor scenes fall into place."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Excellent,
                        Comment = "The engineer's decision to tell the families the truth made the ending work."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.Excellent,
                        Comment = "I loved how the old dock workers each remembered a different part of the voyage."
                    },
                    new Review
                    {
                        Reviewer = dina,
                        Rating = Rating.Excellent,
                        Comment = "The night search inside the flooded ship was tense without feeling exaggerated."
                    },
                    new Review
                    {
                        Reviewer = elias,
                        Rating = Rating.Excellent,
                        Comment = "The changing sound of the harbor made the abandoned ship feel part of the town."
                    },
                    new Review
                    {
                        Reviewer = freya,
                        Rating = Rating.Excellent,
                        Comment = "The reunion between the captain's daughter and the engineer was beautifully restrained."
                    },
                    new Review
                    {
                        Reviewer = gabe,
                        Rating = Rating.Excellent,
                        Comment = "The missing cargo records were a satisfying clue rather than a last-minute surprise."
                    },
                    new Review
                    {
                        Reviewer = hana,
                        Rating = Rating.Excellent,
                        Comment = "The final shot of the repaired harbor brought the whole story together."
                    },
                    new Review
                    {
                        Reviewer = isaac,
                        Rating = Rating.VeryGood,
                        Comment = "The ship investigation was compelling, although the council meetings slowed the middle."
                    },
                    new Review
                    {
                        Reviewer = jade,
                        Rating = Rating.VeryGood,
                        Comment = "The family interviews were the strongest scenes. I would have liked more time with the dock workers."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "A Quiet Promise",
                PosterPath = "posters/a-quiet-promise.png",
                Year = 2023,
                Duration = 7_200,
                Country = "Norway",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "Two friends reunite to keep a promise made twenty years earlier.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, dinaActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The friends' awkward first conversation felt more honest than a dramatic reunion."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Excellent,
                        Comment = "Seeing the old promise change meaning as they grew older made the ending moving."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.Excellent,
                        Comment = "The walk to their childhood cabin said so much without needing a speech."
                    },
                    new Review
                    {
                        Reviewer = dina,
                        Rating = Rating.Excellent,
                        Comment = "I liked that keeping the promise did not magically repair everything between them."
                    },
                    new Review
                    {
                        Reviewer = elias,
                        Rating = Rating.VeryGood,
                        Comment = "The friendship was convincing, but a few of the childhood flashbacks repeated the same point."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Blue Orchard",
                PosterPath = "posters/the-blue-orchard.png",
                Year = 2022,
                Duration = 7_500,
                Country = "France",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "A family returns to its orchard after a long separation.",
                    Language = french,
                    Budget = new Budget { Amount = 500_000m, Currency = eur }
                },
                Actors = [alexActor, bellaActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The argument during the first harvest dinner captured years of family tension."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.VeryGood,
                        Comment = "The orchard looked beautiful in every season, though the inheritance dispute ended too quickly."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Before the Snow",
                PosterPath = "posters/before-the-snow.png",
                Year = 2021,
                Duration = 7_200,
                Country = "Sweden",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "Neighbors work together before the first winter storm.",
                    Language = swedish,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, carlActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "The neighbors preparing the village together made the coming storm feel personal."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.VeryGood,
                        Comment = "I liked the small acts of kindness, especially the repaired generator."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.VeryGood,
                        Comment = "The power-cut scenes were convincing, although the final rescue felt a little convenient."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Paper Bridge",
                PosterPath = "posters/the-paper-bridge.png",
                Year = 2025,
                Duration = 6_600,
                Country = "Japan",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "A translator follows a trail of letters across the city.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, hanaActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "Discovering that one mistranslated phrase connected the letters was a lovely reveal."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Good,
                        Comment = "The city locations were memorable, but the search for the final letter felt stretched out."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "A Place to Return",
                PosterPath = "posters/a-place-to-return.png",
                Year = 2020,
                Duration = 8_100,
                Country = "UK",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "A musician returns home to rebuild an abandoned theater.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, eliasActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Good,
                        Comment = "The theater restoration scenes were enjoyable, but the musician's family conflict felt familiar."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Good,
                        Comment = "The opening-night concert was worth waiting for, although the fundraising subplot dragged."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Unseen Summer",
                PosterPath = "posters/unseen-summer.png",
                Year = 2025,
                Duration = 9_000,
                Country = "France",
                Genre = drama,
                Details = new MovieDetails
                {
                    Synopsis = "A photographer spends one last summer in her childhood village.",
                    Language = french,
                    Budget = new Budget { Amount = 500_000m, Currency = eur }
                },
                Actors = [bellaActor, freyaActor],
                Reviews = [] // Unrated: included in country/popularity reports, excluded from rating rankings.
            },
            new MovieMetadata
            {
                Title = "Orbit Nine",
                PosterPath = "posters/orbit-nine.png",
                Year = 2024,
                Duration = 8_400,
                Country = "USA",
                Genre = scienceFiction,
                Details = new MovieDetails
                {
                    Synopsis = "A rescue crew searches an orbital station that has gone silent.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = usd }
                },
                Actors = [alexActor, dinaActor, gabeActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The silent station was unsettling long before the crew found the damaged escape pods."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Excellent,
                        Comment = "The rescue team's limited oxygen gave every decision a clear consequence."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.Excellent,
                        Comment = "The final radio exchange was a satisfying payoff to the opening distress signal."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Echoes of Europa",
                PosterPath = "posters/echoes-of-europa.png",
                Year = 2023,
                Duration = 7_200,
                Country = "Sweden",
                Genre = scienceFiction,
                Details = new MovieDetails
                {
                    Synopsis = "An undersea signal connects a Swedish laboratory to a distant moon.",
                    Language = swedish,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, eliasActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "Linking the Baltic recordings to Europa was a clever way to introduce the mystery."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.VeryGood,
                        Comment = "The laboratory team felt believable, but I wanted a longer look beneath Europa's ice."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "The Silent Guest",
                PosterPath = "posters/the-silent-guest.png",
                Year = 2024,
                Duration = 8_100,
                Country = "UK",
                Genre = mystery,
                Details = new MovieDetails
                {
                    Synopsis = "A hotel guest disappears while every exit is under observation.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [alexActor, bellaActor, gabeActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The security-camera timeline gave me enough clues to try solving the disappearance."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.Excellent,
                        Comment = "The hotel staff's conflicting accounts stayed convincing right up to the reveal."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.VeryGood,
                        Comment = "The locked-hotel puzzle was strong, though the detective explained the final clue twice."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Wild Rivers",
                PosterPath = "posters/wild-rivers.png",
                Year = 2024,
                Duration = 5_400,
                Country = "Sweden",
                Genre = documentary,
                Details = new MovieDetails
                {
                    Synopsis = "Ten river guides document the changing waterways of northern Sweden.",
                    Language = swedish,
                    Budget = new Budget { Amount = 1_000_000m, Currency = sek }
                },
                Actors = [alexActor, bellaActor, carlActor, dinaActor, eliasActor, freyaActor, gabeActor, hanaActor, isaacActor, jadeActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Excellent,
                        Comment = "The guides' comparisons of old maps with today's riverbanks made the environmental changes clear."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.VeryGood,
                        Comment = "The river footage was stunning, but a few interviews covered the same concerns."
                    },
                    new Review
                    {
                        Reviewer = carl,
                        Rating = Rating.Excellent,
                        Comment = "Following the water from the mountain streams to the coast gave the film a strong structure."
                    },
                    new Review
                    {
                        Reviewer = dina,
                        Rating = Rating.VeryGood,
                        Comment = "The guide repairing a damaged spawning ground made the conservation work easy to understand."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Beyond the Ice",
                PosterPath = "posters/beyond-the-ice.png",
                Year = 2025,
                Duration = 6_600,
                Country = "Norway",
                Genre = documentary,
                Details = new MovieDetails
                {
                    Synopsis = "Researchers record a winter at a remote polar station.",
                    Language = english,
                    Budget = new Budget { Amount = 800_000m, Currency = sek }
                },
                Actors = [alexActor, carlActor, isaacActor, jadeActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.VeryGood,
                        Comment = "The daily routines at the polar station showed how much work sits behind each measurement."
                    },
                    new Review
                    {
                        Reviewer = bella,
                        Rating = Rating.VeryGood,
                        Comment = "The long winter darkness was captured well, though I wanted more explanation of the ice-core results."
                    }
                ]
            },
            new MovieMetadata
            {
                Title = "Borderless Dreams",
                PosterPath = "posters/borderless-dreams.png",
                Year = 2025,
                Duration = 15_000,
                Country = null,
                Genre = scienceFiction,
                Details = new MovieDetails
                {
                    Synopsis = "Travelers cross a world whose borders change every night.",
                    Language = english,
                    Budget = new Budget { Amount = 500_000m, Currency = sek }
                },
                Actors = [jadeActor],
                Reviews =
                [
                    new Review
                    {
                        Reviewer = alex,
                        Rating = Rating.Good,
                        Comment = "The moving borders were an imaginative idea, but the travelers' long detours made the story feel slow."
                    }
                ]
            }
        ];

        // Keep the definitions above separate from the code that avoids duplicate database rows.
        foreach (var movie in movies)
        {
            // An existing movie may have been edited, including intentionally cleared fields.
            if (!context.MovieMetadata.Local.Any(saved =>
                string.Equals(saved.Title, movie.Title, StringComparison.OrdinalIgnoreCase)))
                context.MovieMetadata.Add(movie);
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfwork>().SaveChangesAsync();
        await transaction.CommitAsync();

        Genre GetGenre(string name)
        {
            var existing = context.Genre.Local.FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
            var genre = new Genre { Name = name };
            context.Genre.Add(genre);
            return genre;
        }

        Languages GetLanguage(string name)
        {
            var existing = context.Set<Languages>().Local.FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
            var language = new Languages { Name = name };
            context.Add(language);
            return language;
        }

        Currencies GetCurrency(string name)
        {
            var existing = context.Set<Currencies>().Local.FirstOrDefault(item =>
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
            var currency = new Currencies { Name = name };
            context.Add(currency);
            return currency;
        }

        Person GetPerson(string name, string lastName, DateTime? birthDate = null)
        {
            var existing = context.Set<Person>().Local.FirstOrDefault(person =>
                string.Equals(person.Name, name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(person.LastName, lastName, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;
            var person = new Person { Name = name, LastName = lastName, BirthDate = birthDate };
            context.Add(person);
            return person;
        }

        Actor GetActor(Person person)
        {
            var existing = context.Actor.Local.FirstOrDefault(actor => actor.Person == person);
            if (existing is not null) return existing;
            var actor = new Actor { Person = person };
            context.Actor.Add(actor);
            return actor;
        }

    }
}
