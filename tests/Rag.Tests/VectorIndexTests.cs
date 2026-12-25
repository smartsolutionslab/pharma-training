using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Rag.Tests;

/// <summary>
/// A module's index in the AppHost's database: records indexed with a stand-in embeddings model come back from a
/// search nearest first. No test calls a real model.
/// </summary>
public sealed class VectorIndexTests(ApplicationDatabase database) : IAsyncLifetime
{
    /// <summary>The application name of the connections of the racing replacements, to find them waiting.</summary>
    private const string RacingReplacements = "rag-tests-racing-replacements";

    private readonly FakeEmbeddingGenerator generator = new(VectorTables.Dimensions);

    private Npgsql.NpgsqlDataSource? dataSource;

    private Npgsql.NpgsqlDataSource DataSource => dataSource ?? throw new InvalidOperationException("The data source has not been created.");

    public async ValueTask InitializeAsync()
    {
        await VectorTables.CreateAsync(
            database.ConnectionString,
            [SampleNotesDbContext.Schema, SampleDraftsDbContext.Schema, SampleShelfDbContext.Schema, SampleLibraryDbContext.Schema, SampleCoursesDbContext.Schema],
            TestContext.Current.CancellationToken);
        dataSource = VectorTables.DataSource(database.ConnectionString);
    }

    [Fact]
    public async Task A_search_returns_the_nearest_records_first_with_their_text()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var notes = new ModuleVectorIndex<SampleNotesDbContext>(() => DataSource, generator);
        await notes.IndexAsync("note-3", "team lunch on friday", cancellationToken);
        await notes.IndexAsync("invoice-1", "unpaid invoice for office chairs", cancellationToken);
        await notes.IndexAsync("invoice-2", "paid invoice for office desks", cancellationToken);

        var passages = await notes.SearchAsync("unpaid invoice for chairs", 3, cancellationToken);

        passages.Select(passage => passage.Key).ShouldBe(["invoice-1", "invoice-2", "note-3"]);
        passages[0].Text.ShouldBe("unpaid invoice for office chairs");
        passages.Select(passage => passage.Distance).ShouldBeInOrder();
        (await notes.SearchAsync(
            "unpaid invoice for chairs",
            1,
            cancellationToken)).Select(passage => passage.Key).ShouldBe(["invoice-1"]);
    }

    [Fact]
    public async Task Indexing_a_key_again_replaces_its_record_and_removing_it_leaves_none()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var drafts = new ModuleVectorIndex<SampleDraftsDbContext>(() => DataSource, generator);
        await drafts.IndexAsync("draft-1", "first draft about chairs", cancellationToken);

        await drafts.IndexAsync("draft-1", "second draft about desks", cancellationToken);

        var replaced = await drafts.SearchAsync("desks", 5, cancellationToken);
        replaced.Select(passage => (passage.Key, passage.Text)).ShouldBe([("draft-1", "second draft about desks")]);

        await drafts.RemoveAsync("draft-1", cancellationToken);

        (await drafts.SearchAsync("desks", 5, cancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_search_the_hnsw_index_answers_returns_as_many_records_as_asked_beyond_its_default_breadth_of_40()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var indexOnly = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString) { Options = "-c enable_seqscan=off" };
        await using var indexed = VectorTables.DataSource(indexOnly.ConnectionString);
        var shelf = new ModuleVectorIndex<SampleShelfDbContext>(() => indexed, generator);
        // Each record shares a word with the next. Records that shared only "book" would all lie at the same distance
        // from one another; HNSW keeps a neighbour of a record only when it lies nearer to the record than to the
        // neighbours already kept, so it would link each record to one other and, at random, leave some unreachable:
        // the search would come back short whatever its breadth.
        for (var number = 0; number < 60; number++)
        {
            await shelf.IndexAsync($"book-{number}", $"book {number} {number + 1}", cancellationToken);
        }

        var passages = await shelf.SearchAsync("book", 50, cancellationToken);

        passages.Count.ShouldBe(50);
        passages.Select(passage => passage.Distance).ShouldBeInOrder();
    }

    [Fact]
    public async Task A_search_the_hnsw_index_answers_short_ranks_every_record_exactly_and_returns_as_many_as_asked()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var indexOnly = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString) { Options = "-c enable_seqscan=off" };
        await using var indexed = VectorTables.DataSource(indexOnly.ConnectionString);
        var library = new ModuleVectorIndex<SampleLibraryDbContext>(() => indexed, generator);
        await library.IndexAsync("novel", "a book of stories", cancellationToken);
        await library.IndexAsync("atlas", "a book of maps", cancellationToken);
        await library.IndexAsync("lunch", "team lunch on friday", cancellationToken);

        // Two records the HNSW index cannot reach, so it answers short. Records at equal distances from one another leave
        // some unreachable at random; a vector of no length is the certain case, as pgvector's cosine index leaves it out.
        await using (var unreachable = indexed.CreateCommand($"INSERT INTO {VectorTables.Table(SampleLibraryDbContext.Schema)} (key, content, embedding) SELECT 'blank-' || number, 'blank', $1 FROM generate_series(1, 2) number"))
        {
            var noLength = new float[VectorTables.Dimensions];
            var embedding = new Npgsql.NpgsqlParameter { Value = new Pgvector.Vector(noLength) };
            unreachable.Parameters.Add(embedding);
            await unreachable.ExecuteNonQueryAsync(cancellationToken);
        }

        var passages = await library.SearchAsync("book", 5, cancellationToken);

        passages.Select(passage => passage.Key).ShouldBe(["atlas", "novel", "lunch", "blank-1", "blank-2"]);
    }

    [Fact]
    public async Task Replacing_the_records_under_a_prefix_leaves_the_records_of_other_prefixes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, generator);
        await courses.IndexAsync("others/b/1", "a passage about storage", cancellationToken);

        IReadOnlyList<IndexedText> records =
        [
            new IndexedText("others/a/1", "a passage about labels"),
            new IndexedText("others/a/2", "a passage about doses"),
        ];
        await courses.ReplaceAsync("others/a/", records, cancellationToken);

        (await RecordsUnderAsync("others/", cancellationToken)).ShouldBe(
        [
            ("others/a/1", "a passage about labels"),
            ("others/a/2", "a passage about doses"),
            ("others/b/1", "a passage about storage"),
        ]);
    }

    [Fact]
    public async Task Replacing_the_records_under_a_prefix_again_leaves_only_the_new_records()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, generator);
        IReadOnlyList<IndexedText> records =
        [
            new IndexedText("again/1", "the first passage"),
            new IndexedText("again/2", "the second passage"),
        ];
        await courses.ReplaceAsync("again/", records, cancellationToken);

        IReadOnlyList<IndexedText> indexedTexts =
        [
            new IndexedText("again/2", "the second passage rewritten"),
            new IndexedText("again/3", "the third passage"),
        ];
        await courses.ReplaceAsync("again/", indexedTexts, cancellationToken);

        (await RecordsUnderAsync("again/", cancellationToken)).ShouldBe(
        [
            ("again/2", "the second passage rewritten"),
            ("again/3", "the third passage"),
        ]);
        (await courses.SearchAsync("first passage", 5, cancellationToken))
            .Select(passage => passage.Key)
            .ShouldNotContain("again/1");
    }

    [Fact]
    public async Task Replacing_the_records_under_a_prefix_with_none_removes_them()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, generator);
        IReadOnlyList<IndexedText> records =
        [
            new IndexedText("emptied/1", "a passage to remove"),
            new IndexedText("emptied/2", "another passage to remove"),
        ];
        await courses.ReplaceAsync("emptied/", records, cancellationToken);

        await courses.ReplaceAsync("emptied/", [], cancellationToken);

        (await RecordsUnderAsync("emptied/", cancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Replacing_with_a_key_outside_the_prefix_throws_before_the_model_is_asked_anything()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var model = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, model);

        await Should.ThrowAsync<GuardException>(() => courses.ReplaceAsync(
            "inside/",
            [
                new IndexedText("inside/1", "a passage inside"),
                new IndexedText("outside/1", "a passage outside"),
            ],
            cancellationToken));

        model.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Replacing_when_the_model_returns_another_number_of_embeddings_than_texts_fails_by_name_and_changes_nothing(
        int difference)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var prefix = $"miscounted/{difference}/";
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, generator);
        IReadOnlyList<IndexedText> records = [new IndexedText($"{prefix}kept", "a passage that stays")];
        await courses.ReplaceAsync(prefix, records, cancellationToken);
        var model = Substitute.For<IEmbeddingGenerator<string, Embedding<float>>>();
        model.GenerateAsync(
            Arg.Any<IEnumerable<string>>(),
            Arg.Any<EmbeddingGenerationOptions?>(),
            Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var texts = call.Arg<IEnumerable<string>>().ToList();
                var embeddings = await generator.GenerateAsync(texts, cancellationToken: cancellationToken);
                GeneratedEmbeddings<Embedding<float>> miscounted = [.. embeddings.Concat(embeddings).Take(texts.Count + difference)];
                return miscounted;
            });
        var miscounting = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, model);

        var failure = await Should.ThrowAsync<InvalidOperationException>(() => miscounting.ReplaceAsync(
            prefix,
            [
                new IndexedText($"{prefix}1", "a secret passage about labels"),
                new IndexedText($"{prefix}2", "a secret passage about doses"),
            ],
            cancellationToken));

        failure.Message.ShouldContain("asked for 2 embeddings");
        failure.Message.ShouldContain($"returned {2 + difference}");
        failure.Message.ShouldNotContain("secret");
        (await RecordsUnderAsync(prefix, cancellationToken)).ShouldBe([($"{prefix}kept", "a passage that stays")]);
    }

    [Fact]
    public async Task Replacing_under_a_prefix_holding_an_underscore_or_a_percent_sign_matches_them_literally()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => DataSource, generator);
        await courses.IndexAsync("literal/under_/1", "a passage under an underscore", cancellationToken);
        await courses.IndexAsync("literal/underX/1", "a passage under a letter", cancellationToken);
        await courses.IndexAsync("literal/percent%/1", "a passage under a percent sign", cancellationToken);
        await courses.IndexAsync("literal/percentile/1", "a passage under a word", cancellationToken);

        await courses.ReplaceAsync("literal/under_/", [], cancellationToken);
        await courses.ReplaceAsync("literal/percent%/", [], cancellationToken);

        (await RecordsUnderAsync("literal/", cancellationToken)).ShouldBe(
        [
            ("literal/percentile/1", "a passage under a word"),
            ("literal/underX/1", "a passage under a letter"),
        ]);
    }

    [Fact]
    public async Task Two_replacements_of_one_prefix_at_once_leave_the_records_of_one_of_them_never_both()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var racing = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString) { ApplicationName = RacingReplacements };
        await using var racingSource = VectorTables.DataSource(racing.ConnectionString);
        var courses = new ModuleVectorIndex<SampleCoursesDbContext>(() => racingSource, generator);
        IReadOnlyList<IndexedText> first =
        [
            new IndexedText("race/a/1", "the first replacement's first passage"),
            new IndexedText("race/a/2", "the first replacement's second passage"),
        ];
        IReadOnlyList<IndexedText> second =
        [
            new IndexedText("race/b/1", "the second replacement's first passage"),
            new IndexedText("race/b/2", "the second replacement's second passage"),
        ];
        await courses.IndexAsync("race/old/1", "a passage both replacements remove", cancellationToken);

        // Not timing luck: a transaction of the test's own holds the first key of each replacement, uncommitted, so each
        // replacement's first insert waits on it. Once both replacements wait (each has done what it does before its first
        // insert), the test's transaction rolls back and both go on to commit.
        await using var holder = await DataSource.OpenConnectionAsync(cancellationToken);
        await using var hold = await holder.BeginTransactionAsync(cancellationToken);
        await using (var held = new Npgsql.NpgsqlCommand(
            $"INSERT INTO {VectorTables.Table(SampleCoursesDbContext.Schema)} (key, content, embedding) VALUES ('race/a/1', 'held', $1), ('race/b/1', 'held', $1)",
            holder,
            hold))
        {
            var npgsqlParameter = new Npgsql.NpgsqlParameter { Value = new Pgvector.Vector(new float[VectorTables.Dimensions]) };
            held.Parameters.Add(npgsqlParameter);
            await held.ExecuteNonQueryAsync(cancellationToken);
        }

        var replacingFirst = SettleAsync(courses.ReplaceAsync("race/", first, cancellationToken));
        var replacingSecond = SettleAsync(courses.ReplaceAsync("race/", second, cancellationToken));
        await WaitForWaitingReplacementsAsync(2, cancellationToken);
        await hold.RollbackAsync(cancellationToken);
        var completed = await Task.WhenAll(replacingFirst, replacingSecond);

        completed.ShouldContain(true);
        var records = await RecordsUnderAsync("race/", cancellationToken);
        var stored = string.Join(", ", records.Select(record => record.Key));
        List<string> outcomes = [];
        if (completed[0])
        {
            outcomes.Add(string.Join(", ", first.Select(record => record.Key)));
        }

        if (completed[1])
        {
            outcomes.Add(string.Join(", ", second.Select(record => record.Key)));
        }

        stored.ShouldBeOneOf([.. outcomes]);
    }

    public async ValueTask DisposeAsync()
    {
        generator.Dispose();
        if (dataSource is not null)
        {
            await dataSource.DisposeAsync();
        }
    }

    /// <summary>The keys and texts stored under the prefix in the replacing tests' table, by key.</summary>
    private async Task<IReadOnlyList<(string Key, string Text)>> RecordsUnderAsync(
        string prefix,
        CancellationToken cancellationToken)
    {
        await using var command = DataSource.CreateCommand(
            $"SELECT key, content FROM {VectorTables.Table(SampleCoursesDbContext.Schema)} WHERE starts_with(key, $1) ORDER BY key COLLATE \"C\"");
        command.Parameters.Add(new Npgsql.NpgsqlParameter { Value = prefix });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<(string Key, string Text)> records = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            records.Add((reader.GetString(0), reader.GetString(1)));
        }

        return records;
    }

    /// <summary>
    /// Whether the replacement completed; a replacement the database refused (a serialization failure, say) did not, and
    /// the records it would have stored are then no outcome the index may show.
    /// </summary>
    private static async Task<bool> SettleAsync(Task replacement)
    {
        try
        {
            await replacement;
            return true;
        }
        catch (Npgsql.NpgsqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Waits until as many of the racing replacements' connections wait on a lock, or ten seconds have passed: a
    /// replacement that waits in no database lock is let go after that, and the records then tell.
    /// </summary>
    private async Task WaitForWaitingReplacementsAsync(
        int count,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        using var poll = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        try
        {
            while (await poll.WaitForNextTickAsync(deadline.Token))
            {
                await using var waiting = DataSource.CreateCommand(
                    "SELECT count(*) FROM pg_stat_activity WHERE application_name = $1 AND wait_event_type = 'Lock'");
                waiting.Parameters.Add(new Npgsql.NpgsqlParameter { Value = RacingReplacements });
                if ((long)(await waiting.ExecuteScalarAsync(deadline.Token) ?? 0L) >= count) return;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Ten seconds without both waiting: go on, and let the records say what happened.
        }
    }
}
