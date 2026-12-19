// From the repository root: dotnet run --file tools/MiniBlazor.cs
// Try 1, c, 2, c, q. Each line starting with + or - is a screen change.

var titanic = new Movie("Titanic");
var arrival = new Movie("Arrival");
var state = new State(SelectedMovie: null);

// 1. Start the page. No click has happened yet.
var current = Render();
Display(null, current);

// 2. Our tiny framework owns this loop. It knows nothing about movies.
while (true)
{
    Console.Write(current.Dialog is null ? "Choose 1, 2 or q: " : "Close with c or quit with q: ");
    var key = Console.ReadLine()?.Trim().ToLowerInvariant();
    if (key is null or "q") break;

    var button = FindButton(current, key);
    if (button is null) continue;

    button.OnClick();                // Run the function saved during the last render.
    var next = Render();             // Read the state after the callback.
    Display(current, next);          // Compare what was visible with what should be visible.
    current = next;                  // Keep the new view for the next click.
}

// 3. The parent page decides what each event means.
void SelectMovie(Movie movie) => state = state with { SelectedMovie = movie };
void CloseMovie() => state = state with { SelectedMovie = null };

View Render()
{
    var first = MovieCard("1", titanic, SelectMovie);
    var second = MovieCard("2", arrival, SelectMovie);

    Dialog? dialog = null;
    if (state.SelectedMovie is Movie selected)
        dialog = new Dialog(selected.Title, new Button("c", "Close", CloseMovie));

    return new View([first, second], dialog);
}

// 4. A child receives data and a callback. It saves the callback for later.
static Button MovieCard(string key, Movie movie, Action<Movie> onOpen)
{
    return new Button(key, movie.Title, () => onOpen(movie));
}

// 5. The console stands in for the browser. A modal blocks the cards behind it.
static Button? FindButton(View view, string key)
{
    if (view.Dialog is Dialog dialog)
        return key == dialog.Close.Key ? dialog.Close : null;

    return view.Cards.FirstOrDefault(card => card.Key == key);
}

// Only the dialog can change in this example. The two cards are fixed.
static void Display(View? before, View after)
{
    if (before is null)
        foreach (var card in after.Cards)
            Console.WriteLine($"+ [{card.Key}] {card.Label}");

    if (before?.Dialog?.Title == after.Dialog?.Title) return;

    if (before?.Dialog is Dialog oldDialog)
        Console.WriteLine($"- Dialog: {oldDialog.Title}");

    if (after.Dialog is Dialog newDialog)
        Console.WriteLine($"+ Dialog: {newDialog.Title}  [{newDialog.Close.Key}] {newDialog.Close.Label}");
}

record Movie(string Title);
record State(Movie? SelectedMovie);
record View(Button[] Cards, Dialog? Dialog);
record Dialog(string Title, Button Close);
record Button(string Key, string Label, Action OnClick);
