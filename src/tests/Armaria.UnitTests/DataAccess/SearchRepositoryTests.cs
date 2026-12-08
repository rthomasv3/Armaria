using System.Collections.Generic;
using System.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;
using Xunit;
using static Armaria.UnitTests.DataAccess.BookBrowseTests;

namespace Armaria.UnitTests.DataAccess;

// Search's reads: books and names unfiltered, links by name id, and the visibility filter
// (the book list's own), both ways it runs.
public sealed class SearchRepositoryTests
{
    [Fact]
    public void ReadsBooksNamesAndLinks()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        long book = Add(db, library, "The Final Empire", authors: new[] { "Brandon Sanderson" }, series: new[] { ("Mistborn", 1.0) });
        Add(db, library, "Dune", authors: new[] { "Frank Herbert" });
        SearchRepository search = new SearchRepository(db.ConnectionManager);

        List<SearchableBookData> books = search.ReadBooks();
        SearchNamesData names = search.ReadNames();
        long sanderson = names.People.Single(p => p.Value.Name == "Brandon Sanderson").Key;
        long mistborn = names.Series.Single().Key;

        Assert.Equal(new[] { "Dune", "The Final Empire" }, books.Select(b => b.Title).OrderBy(t => t));
        Assert.Equal(ImportRepositoryTests.Query(db, $"SELECT sort_title FROM book WHERE id = {book}"), books.Single(b => b.Id == book).SortTitle);
        Assert.Equal(new[] { new SearchLinkData(book, sanderson) }, search.ReadLinks(SearchLinkKind.Author, new List<long> { sanderson }));
        Assert.Equal(new[] { new SearchLinkData(book, mistborn) }, search.ReadLinks(SearchLinkKind.Series, new List<long> { mistborn }));
        Assert.Equal(new[] { new SearchLinkData(book, sanderson) }, search.ReadAuthorsOf(new List<long> { book }));
        Assert.Empty(search.ReadLinks(SearchLinkKind.Author, new List<long>()));
    }

    [Fact]
    public void VisibleBooks_LeavesOutOtherUsersPrivateBooks_AndMissingFiles()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        long other = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "other", PasswordHash = "h", Role = UserRole.User });
        long me = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        long shared = Add(db, library, "Shared");
        long theirs = Add(db, library, "Their Secret", privateTo: other);
        long mine = Add(db, library, "My Secret", privateTo: me);
        long gone = Add(db, library, "Gone");
        Execute(db, $@"UPDATE stored_file SET missing_since = 1 WHERE id IN (SELECT f.stored_file_id FROM file f
            JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {gone})");
        SearchRepository search = new SearchRepository(db.ConnectionManager);

        HashSet<long> listed = search.VisibleBooks(new List<long> { shared, theirs, mine, gone }, me);

        Assert.Equal(new[] { shared, mine }.OrderBy(id => id), listed.OrderBy(id => id));
    }

    [Fact]
    public void VisibleBooks_ForMoreBooksThanItLists_ReadsThemAll_AndKeepsOnlyThoseAsked()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        long other = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "other", PasswordHash = "h", Role = UserRole.User });
        long me = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        long shared = Add(db, library, "Shared");
        long theirs = Add(db, library, "Their Secret", privateTo: other);
        Add(db, library, "Not Asked");
        // Past the listing limit: ids that don't exist pad it out.
        List<long> asked = Enumerable.Range(100_000, 2500).Select(i => (long)i).ToList();
        asked.Add(shared);
        asked.Add(theirs);

        HashSet<long> visible = new SearchRepository(db.ConnectionManager).VisibleBooks(asked, me);

        Assert.Equal(new[] { shared }, visible);
    }

    [Fact]
    public void AuthorLinks_AreTheAuthorRoleOnly()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        long library = ImportRepositoryTests.AddLibrary(db);
        long book = Add(db, library, "Translated", authors: new[] { "Writer" });
        Execute(db, $@"INSERT INTO person (name, sort_name, created_at) VALUES ('Translator', 'Translator', 0);
            INSERT INTO book_contributor (book_id, person_id, role, ordinal) SELECT {book}, id, 'trl', 1 FROM person WHERE name = 'Translator'");
        SearchRepository search = new SearchRepository(db.ConnectionManager);
        long translator = search.ReadNames().People.Single(p => p.Value.Name == "Translator").Key;

        Assert.Empty(search.ReadLinks(SearchLinkKind.Author, new List<long> { translator }));
        Assert.Single(search.ReadAuthorsOf(new List<long> { book }));
    }
}
