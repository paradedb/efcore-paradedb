using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using ParadeDB.EntityFrameworkCore.Extensions;
using ParadeDB.EntityFrameworkCore.Tests.Persistence;
using Shouldly;

namespace ParadeDB.EntityFrameworkCore.Tests;

public sealed class QueryTests : TestBase
{
    private static void AssertSql(IQueryable query, string expected) =>
        NormalizeSql(query.ToQueryString()).ShouldBe(NormalizeSql(expected));

    private static string NormalizeSql(string sql) =>
        Regex.Replace(
            Regex.Replace(sql.ReplaceLineEndings("\n"), @"@__(\w+?)_\d+", "@$1"),
            "(?m)(^-- .+\n)\n(?=SELECT)",
            "$1"
        );

    [Test]
    public async Task NumericTermSet()
    {
        await using var context = DbFixture.CreateContext();
        int[] ratings = [2, 4];
        var actual = await context
            .MockItems.Where(item => EF.Functions.TermSet(item.Rating, ratings))
            .Select(item => item.Id)
            .OrderBy(id => id)
            .ToListAsync();
        var expected = await context
            .MockItems.Where(item => ratings.Contains(item.Rating))
            .Select(item => item.Id)
            .OrderBy(id => id)
            .ToListAsync();
        actual.ShouldBe(expected);
    }

    [Test]
    public async Task MatchAll()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.MatchAll(p.Description, "these"));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& 'these'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_InSubquery()
    {
        await using var context = DbFixture.CreateContext();

        var matchingIds = context
            .MockItems.Where(p => EF.Functions.MatchAll(p.Description, "shoes"))
            .Select(p => p.Id);
        var query = context.MockItems.Where(p => matchingIds.Contains(p.Id));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" IN (
                SELECT m0."Id"
                FROM "MockItems" AS m0
                WHERE m0."Description" &&& 'shoes'
            )
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithDbFunction()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, p.Category.ToLower())
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& lower(m."Category")
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithInlineArray()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, new[] { "these", "shoes" })
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& ARRAY['these','shoes']::text[]
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithArrayVariable()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p => EF.Functions.MatchAll(p.Description, terms));

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& @terms
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithFuzzy()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Fuzzy("these", 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& 'these'::pdb.fuzzy(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithInlineArrayAndFuzzy()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Fuzzy(new[] { "these", "shoes" }, 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& ARRAY['these','shoes']::text[]::pdb.fuzzy(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithArrayVariableAndFuzzy()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Fuzzy(terms, 2))
        );

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& @terms::pdb.fuzzy(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithBoost()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Boost("these", 2.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& 'these'::pdb.boost(2.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithInlineArrayAndBoost()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Boost(new[] { "these", "shoes" }, 2.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& ARRAY['these','shoes']::text[]::pdb.boost(2.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithArrayVariableAndBoost()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Boost(terms, 2.3f))
        );

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& @terms::pdb.boost(2.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithConst()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Const("these", 20.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& 'these'::pdb.const(20.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithInlineArrayAndConst()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Const(new[] { "these", "shoes" }, 20.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& ARRAY['these','shoes']::text[]::pdb.const(20.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithArrayVariableAndConst()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Const(terms, 20.3f))
        );

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& @terms::pdb.const(20.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAll_WithFuzzyAndBoost()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(p.Description, Pdb.Boost(Pdb.Fuzzy("these", 2), 2.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& 'these'::pdb.fuzzy(2)::pdb.boost(2.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    private static readonly (
        Tokenizer Tokenizer,
        string ExpectedSqlSnippet
    )[] TokenizerVariations =
    [
        (
            Tokenizer.Unicode(new() { ["remove_emojis"] = true }),
            "::pdb.unicode_words('remove_emojis=true')"
        ),
        (
            Tokenizer.Simple(new() { ["stemmer"] = "english", ["alias"] = "simple_description" }),
            "::pdb.simple('stemmer=english','alias=simple_description')"
        ),
        (Tokenizer.Icu(), "::pdb.icu"),
        (Tokenizer.ChineseCompatible([]), "::pdb.chinese_compatible"),
        (Tokenizer.Jieba(), "::pdb.jieba"),
        (
            Tokenizer.Lindera(LinderaLanguage.Chinese, new() { ["keep_whitespace"] = true }),
            "::pdb.lindera('chinese','keep_whitespace=true')"
        ),
        (Tokenizer.Literal(), "::pdb.literal"),
        (
            Tokenizer.LiteralNormalized(new() { ["trim"] = true }),
            "::pdb.literal_normalized('trim=true')"
        ),
        (
            Tokenizer.Ngram(3, 3, new() { ["positions"] = true, ["prefix_only"] = true }),
            "::pdb.ngram(3,3,'positions=true','prefix_only=true')"
        ),
        (
            Tokenizer.EdgeNgram(2, 5, new() { ["token_chars"] = "letter,digit,punctuation" }),
            "::pdb.edge_ngram(2,5,'token_chars=letter,digit,punctuation')"
        ),
        (Tokenizer.RegexPattern("[a-z]+", []), "::pdb.regex_pattern('[a-z]+')"),
        (Tokenizer.SourceCode(), "::pdb.source_code"),
        (Tokenizer.Whitespace(), "::pdb.whitespace"),
        (
            Tokenizer.Whitespace(new() { ["alias"] = "'escape me'" }),
            "::pdb.whitespace('alias=''escape me''')"
        ),
    ];

    [Test]
    public async Task MatchAll_WithTokenizerVariations()
    {
        await using var context = DbFixture.CreateContext();

        foreach (var tokenizerVariation in TokenizerVariations)
        {
            var query = context
                .MockItems.Where(p =>
                    EF.Functions.MatchAll(
                        p.Description,
                        EF.Functions.Tokenize("running shoes", tokenizerVariation.Tokenizer)
                    )
                )
                .Select(p => new { p.Id, p.Description });

            var sql = $$"""
                SELECT m."Id", m."Description"
                FROM "MockItems" AS m
                WHERE m."Description" &&& 'running shoes'{{tokenizerVariation.ExpectedSqlSnippet}}
                """;

            AssertSql(query, sql);
            await query.ToListAsync();
        }
    }

    [Test]
    public void ToString_EscapesOptionKeysAndStringValues()
    {
        var tokenizer = Tokenizer.Whitespace(new() { ["ali'as"] = "'escape me'", ["trim"] = true });

        tokenizer.ToString().ShouldBe("pdb.whitespace('ali''as=''escape me''','trim=true')");
    }

    [Test]
    public void ToString_EscapesRegexPattern()
    {
        var tokenizer = Tokenizer.RegexPattern("isn't", []);

        tokenizer.ToString().ShouldBe("pdb.regex_pattern('isn''t')");
    }

    [Test]
    public void ToString_ThrowsArgumentExceptionForUnsupportedOptionValue()
    {
        var tokenizer = Tokenizer.Whitespace(new() { ["bad"] = 1m });

        var exception = Should.Throw<ArgumentException>(() => tokenizer.ToString());

        exception.ParamName.ShouldBe("options");
        exception.Message.ShouldContain(
            "Tokenizer option 'bad' has unsupported value type 'Decimal'"
        );
    }

    [Test]
    public async Task DisMax()
    {
        await using var context = DbFixture.CreateContext();
        var query = context.MockItems.Where(p =>
            Pdb.DisMax(
                EF.Functions.MatchAny(p.Description, "shoes")
                    || EF.Functions.MatchAny(p.Category, "footwear"),
                0.2f
            )
        );
        query.ToQueryString().ShouldContain(" AS pdb.dismax(0.2)");
        await query.ToListAsync();
    }

    [Test]
    public void JsonDynamic()
    {
        Tokenizer
            .JsonDynamic("match_key(it's)=literal", "fallback_tokenizer=simple")
            .ToString()
            .ShouldBe("pdb.json_dynamic('match_key(it''s)=literal','fallback_tokenizer=simple')");
    }

    [Test]
    public async Task MatchAny()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.MatchAny(p.Description, "these"));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| 'these'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAny_WithInlineArray()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(p.Description, new[] { "these", "shoes" })
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| ARRAY['these','shoes']::text[]
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAny_WithArrayVariable()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p => EF.Functions.MatchAny(p.Description, terms));

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| @terms
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MatchAny_WithConst()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(p.Description, Pdb.Const("these", 20.3f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| 'these'::pdb.const(20.3)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.Phrase(p.Description, "with"));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### 'with'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithInlineArray()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Phrase(p.Description, new[] { "these", "shoes" })
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### ARRAY['these','shoes']::text[]
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithArrayVariable()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p => EF.Functions.Phrase(p.Description, terms));

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### @terms
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithBoost()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Phrase(p.Description, Pdb.Boost("with", 2.5f))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### 'with'::pdb.boost(2.5)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithSlop()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Phrase(p.Description, Pdb.Slop("with", 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### 'with'::pdb.slop(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithInlineArrayAndSlop()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Phrase(p.Description, Pdb.Slop(new[] { "these", "shoes" }, 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### ARRAY['these','shoes']::text[]::pdb.slop(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Phrase_WithArrayVariableAndSlop()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["these", "shoes"];

        var query = context.MockItems.Where(p =>
            EF.Functions.Phrase(p.Description, Pdb.Slop(terms, 2))
        );

        var sql = """
            -- @terms={ 'these', 'shoes' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### @terms::pdb.slop(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(p.Description, Pdb.Proximity("sleek").Within(1, "shoes"))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ (('sleek' ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_Exclusion()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.ProximityNot(Pdb.Proximity("shoes"), Pdb.Proximity("running"), 0, null)
            )
        );

        query.ToQueryString().ShouldContain("pdb.prox_not(");
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_Ordered()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.Proximity("sleek").Within(1, "shoes", ordered: true)
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ (('sleek' ##> 1) ##> 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithVariableArguments()
    {
        await using var context = DbFixture.CreateContext();

        string left = "sleek";
        string right = "shoes";
        int distance = 1;

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(p.Description, Pdb.Proximity(left).Within(distance, right))
        );

        var sql = """
            -- @left='sleek'
            -- @distance='1'
            -- @right='shoes'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((@left ## @distance) ## @right)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithRegex()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(p.Description, Pdb.ProximityRegex("sl.*").Within(1, "shoes"))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_regex('sl.*') ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithRegexVariablePattern()
    {
        await using var context = DbFixture.CreateContext();

        string pattern = "sl.*";

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(p.Description, Pdb.ProximityRegex(pattern).Within(1, "shoes"))
        );

        var sql = """
            -- @pattern='sl.*'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_regex(@pattern) ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithRegexAndMaxExpansions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.ProximityRegex("sl.*", 100).Within(1, "shoes")
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_regex('sl.*', 100) ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithArrayOfTokens()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.ProximityArray("sleek", "white").Within(1, "shoes")
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_array('sleek', 'white') ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithArrayOfVariableTokens()
    {
        await using var context = DbFixture.CreateContext();

        string t1 = "sleek";
        string t2 = "white";

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(p.Description, Pdb.ProximityArray(t1, t2).Within(1, "shoes"))
        );

        var sql = """
            -- @t1='sleek'
            -- @t2='white'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_array(@t1, @t2) ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_WithArrayOfMixedOperands()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.ProximityArray(Pdb.ProximityRegex("sl.*"), Pdb.ProximityArray("white"))
                    .Within(1, "shoes")
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ ((pdb.prox_array(pdb.prox_regex('sl.*'), pdb.prox_array('white')) ## 1) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Proximity_Chained()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Proximity(
                p.Description,
                Pdb.Proximity("sleek").Within(1, "running").Within(2, "shoes")
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ (((('sleek' ## 1) ## 'running') ## 2) ## 'shoes')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Score()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => new
            {
                p.Id,
                p.Category,
                Score = EF.Functions.Score(p.Description),
            });

        var sql = """
            SELECT m."Id", m."Category", pdb.score(m."Description") AS "Score"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task ExplainScore()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "shoes"))
            .Select(p => new { p.Id, Explanation = EF.Functions.ExplainScore(p.Id) });

        var sql = """
            SELECT m."Id", pdb.explain_score(m."Id") AS "Explanation"
            FROM "MockItems" AS m
            WHERE m."Description" === 'shoes'
            """;

        AssertSql(query, sql);

        var rows = await query.ToListAsync();
        rows.ShouldNotBeEmpty();
        rows[0].Explanation.ShouldContain("\"value\"");
    }

    [Test]
    public async Task ScoreOrderBy()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => new
            {
                p.Id,
                p.Category,
                Score = EF.Functions.Score(p.Id),
            })
            .OrderByDescending(x => x.Score);

        var sql = """
            SELECT m."Id", m."Category", pdb.score(m."Id") AS "Score"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            ORDER BY pdb.score(m."Id") DESC
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task All()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.All(p.Id));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.all()
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Exists()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.Exists(p.Id));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.exists()
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RangeTerm()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.RangeTerm(p.WeightRange, 1));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."WeightRange" @@@ pdb.range_term(1)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RangeTerm_WithRelation()
    {
        await using var context = DbFixture.CreateContext();

        var range = new NpgsqlRange<int>(10, false, 12, true);

        var query = context.MockItems.Where(p =>
            EF.Functions.RangeTerm(p.WeightRange, range, RangeTermRelation.Intersects)
        );

        var sql = """
            -- @range='(10,12]' (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."WeightRange" @@@ pdb.range_term(@range, 'Intersects')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Snippet()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => EF.Functions.Snippet(p.Description));

        var sql = """
            SELECT pdb.snippet(m."Description")
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Snippet_WithNullOptions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => EF.Functions.Snippet(p.Description, null));

        var sql = """
            SELECT pdb.snippet(m."Description")
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    [Arguments(null, null, 50, "max_num_chars => 50")]
    [Arguments("<a>", "</a>", null, "start_tag => '<a>', end_tag => '</a>'")]
    [Arguments("<a>", "</a>", 50, "start_tag => '<a>', end_tag => '</a>', max_num_chars => 50")]
    [Arguments(null, "</mark>", null, "end_tag => '</mark>'")]
    public async Task Snippet_WithOptions(string? start, string? end, int? max, string expected)
    {
        await using var context = DbFixture.CreateContext();
        var options = new SnippetOptions
        {
            StartTag = start,
            EndTag = end,
            MaxNumChars = max,
        };
        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "shoes"))
            .Select(p => EF.Functions.Snippet(p.Description, options));

        AssertSql(
            query,
            $"""
            SELECT pdb.snippet(m."Description", {expected})
            FROM "MockItems" AS m
            WHERE m."Description" === 'shoes'
            """
        );
        var snippets = await query.ToListAsync();
        snippets.ShouldNotBeEmpty();
        snippets.ShouldContain(s => s != null && s.Contains(end ?? "</b>"));
    }

    [Test]
    public async Task Snippet_ReturnsNull_WhenNoMatch()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.MatchAny(p.Category, "electronics"))
            .Select(p => new { p.Id, Description = EF.Functions.Snippet(p.Description) });

        var sql = """
            SELECT m."Id", pdb.snippet(m."Description") AS "Description"
            FROM "MockItems" AS m
            WHERE m."Category" ||| 'electronics'
            """;

        AssertSql(query, sql);
        var results = await query.ToListAsync();

        results.ShouldNotBeEmpty();
        results.ShouldAllBe(r => r.Description == null);
    }

    [Test]
    public async Task Snippets()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => EF.Functions.Snippets(p.Description));

        var sql = """
            SELECT pdb.snippets(m."Description")
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Snippets_WithOptions()
    {
        await using var context = DbFixture.CreateContext();
        var options = new SnippetsOptions
        {
            StartTag = "<a>",
            EndTag = "</a>",
            MaxNumChars = 15,
            Limit = 1,
            Offset = 1,
            SortBy = "position",
        };

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => EF.Functions.Snippets(p.Description, options));

        var sql = """
            SELECT pdb.snippets(m."Description", start_tag => '<a>', end_tag => '</a>', max_num_chars => 15, "limit" => 1, "offset" => 1, sort_by => 'position')
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task SnippetPositions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Term(p.Description, "rich"))
            .Select(p => EF.Functions.SnippetPositions(p.Description));

        var sql = """
            SELECT pdb.snippet_positions(m."Description")
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Term()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.Term(p.Description, "rich"));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Term_WithInlineArray()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, new[] { "rich", "cream" })
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === ARRAY['rich','cream']::text[]
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Term_WithArrayVariable()
    {
        await using var context = DbFixture.CreateContext();

        string[] terms = ["rich", "cream"];

        var query = context.MockItems.Where(p => EF.Functions.Term(p.Description, terms));

        var sql = """
            -- @terms={ 'rich', 'cream' } (DbType = Object)
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === @terms
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Term_WithFuzzy()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, Pdb.Fuzzy("rich", 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'::pdb.fuzzy(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task FuzzyWithAllParameters()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, Pdb.Fuzzy("rich", 2))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'::pdb.fuzzy(2)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();

        query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, Pdb.Fuzzy("rich", 2, true))
        );

        sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'::pdb.fuzzy(2, t)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();

        query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, Pdb.Fuzzy("rich", 2, false, true))
        );

        sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'::pdb.fuzzy(2, f, t)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();

        query = context.MockItems.Where(p =>
            EF.Functions.Term(p.Description, Pdb.Fuzzy("rich", 2, true, true))
        );

        sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" === 'rich'::pdb.fuzzy(2, t, t)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Alias_WithInlineAlias()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.MatchAny(
                    EF.Functions.Alias(p.Description, "description_simple"),
                    "sleek"
                )
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description"::pdb.alias('description_simple') ||| 'sleek'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Alias_WithVariableAlias()
    {
        await using var context = DbFixture.CreateContext();

        string aliasName = "description_simple";

        var query = context
            .MockItems.Where(p =>
                EF.Functions.MatchAny(EF.Functions.Alias(p.Description, aliasName), "sleek")
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description"::pdb.alias('description_simple') ||| 'sleek'
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisId_WithInlineId()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p => EF.Functions.MoreLikeThisId(p.Id, 5));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this(5)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisId_WithVariableId()
    {
        await using var context = DbFixture.CreateContext();

        int id = 5;

        var query = context.MockItems.Where(p => EF.Functions.MoreLikeThisId(p.Id, id));

        var sql = """
            -- @id='5'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this(@id)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisDocument_WithInlineDocument()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MoreLikeThisDocument(p.Id, """{"Description":"running shoes"}""")
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this('{"Description":"running shoes"}')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisDocument_WithVariableDocument()
    {
        await using var context = DbFixture.CreateContext();

        string document = """{"Description":"running shoes"}""";

        var query = context.MockItems.Where(p => EF.Functions.MoreLikeThisDocument(p.Id, document));

        var sql = """
            -- @document='{"Description":"running shoes"}'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this(@document)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisId_WithInlineParameters()
    {
        await using var context = DbFixture.CreateContext();

        var options = new MoreLikeThisOptions
        {
            Fields = new[] { "Description", "Category" },
            MinTermFrequency = 2,
            MinDocFrequency = 3,
            MaxDocFrequency = 100,
            MaxQueryTerms = 12,
            MinWordLength = 3,
            MaxWordLength = 20,
            Stopwords = new[] { "the", "and" },
        };

        var query = context.MockItems.Where(p => EF.Functions.MoreLikeThisId(p.Id, 5, options));

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this(5, ARRAY['Description','Category']::text[], min_term_frequency => 2, min_doc_frequency => 3, max_doc_frequency => 100, max_query_terms => 12, min_word_length => 3, max_word_length => 20, stopwords => ARRAY['the','and']::text[])
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task MoreLikeThisId_WithVariableParameters()
    {
        await using var context = DbFixture.CreateContext();

        int id = 5;
        var fields = new[] { "Description", "Category" };
        var stopwords = new[] { "the", "and" };
        int minTermFrequency = 2;
        int minDocFrequency = 3;
        int maxDocFrequency = 100;
        int maxQueryTerms = 12;
        int minWordLength = 3;
        int maxWordLength = 20;
        var options = new MoreLikeThisOptions
        {
            Fields = fields,
            MinTermFrequency = minTermFrequency,
            MinDocFrequency = minDocFrequency,
            MaxDocFrequency = maxDocFrequency,
            MaxQueryTerms = maxQueryTerms,
            MinWordLength = minWordLength,
            MaxWordLength = maxWordLength,
            Stopwords = stopwords,
        };

        var query = context.MockItems.Where(p => EF.Functions.MoreLikeThisId(p.Id, id, options));

        var sql = """
            -- @id='5'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.more_like_this(@id, ARRAY['Description','Category']::text[], min_term_frequency => 2, min_doc_frequency => 3, max_doc_frequency => 100, max_query_terms => 12, min_word_length => 3, max_word_length => 20, stopwords => ARRAY['the','and']::text[])
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Aggregate_ValueCount()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Select(p =>
            EF.Functions.Agg(new { value_count = new { field = "Rating" } }, "transaction")
        );

        var sql = """
            SELECT pdb.agg('{"value_count":{"field":"Rating"}}', 'transaction')
            FROM "MockItems" AS m
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Aggregate_ValueCountOver()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Select(p =>
                EF.Functions.AggOver(new { value_count = new { field = "Rating" } }, "threshold")
            )
            .Take(10);

        var sql = """
            -- @p='10'
            SELECT pdb.agg('{"value_count":{"field":"Rating"}}', 'threshold') OVER ()
            FROM "MockItems" AS m
            LIMIT @p
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Aggregate_CombineAcrossGroups(bool visibility)
    {
        await using var context = DbFixture.CreateContext();

        var groups = context.MockItems.Where(p => EF.Functions.All(p.Id)).GroupBy(p => p.InStock);
        var query = visibility
            ? groups.Select(g => new
            {
                InStock = g.Key,
                GroupRows = g.Count(),
                Total = EF.Functions.CombineAggOver(
                    new { value_count = new { field = "Id" } },
                    "transaction"
                ),
            })
            : groups.Select(g => new
            {
                InStock = g.Key,
                GroupRows = g.Count(),
                Total = EF.Functions.CombineAggOver(new { value_count = new { field = "Id" } }),
            });

        var mode = visibility ? "'transaction'" : "TRUE";
        AssertSql(
            query,
            $$$"""
            SELECT m."InStock", count(*)::int AS "GroupRows", pdb.combine_agg(pdb.agg('{"value_count":{"field":"Id"}}', {{{mode}}})) OVER () AS "Total"
            FROM "MockItems" AS m
            WHERE m."Id" @@@ pdb.all()
            GROUP BY m."InStock"
            """
        );

        var rows = await query.ToListAsync();
        rows.Count.ShouldBe(2);
        var total = rows.Sum(row => row.GroupRows);
        foreach (var row in rows)
        {
            row.Total!.Value.GetProperty("value").GetDouble().ShouldBe(total);
        }
    }

    [Test]
    public async Task Aggregate_ValueCountFilter()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Select(p =>
            EF.Functions.AggFilter(new { value_count = new { field = "Rating" } }, p.Rating >= 4)
        );

        var sql = """
            SELECT pdb.agg('{"value_count":{"field":"Rating"}}', TRUE) FILTER (WHERE m."Rating" >= 4)
            FROM "MockItems" AS m
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Aggregate_DistinctFilters()
    {
        await using var context = DbFixture.CreateContext();

        var rows = await context
            .MockItems.Select(p => new
            {
                Electronics = EF.Functions.AggFilter(
                    new { filter = "*" },
                    EF.Functions.Term(p.Category, "electronics")
                ),
                Footwear = EF.Functions.AggFilter(
                    new { filter = "*" },
                    EF.Functions.Term(p.Category, "footwear")
                ),
            })
            .ToListAsync();

        var row = rows.Single();
        row.Electronics!.Value.GetProperty("value").GetDouble().ShouldBe(5);
        row.Footwear!.Value.GetProperty("value").GetDouble().ShouldBe(6);
    }

    [Test]
    public void Aggregate_DistinctFiltersOver()
    {
        using var context = DbFixture.CreateContext();

        var query = context.MockItems.Select(p => new
        {
            High = EF.Functions.AggFilterOver(new { filter = "*" }, p.Rating >= 4),
            Low = EF.Functions.AggFilterOver(new { filter = "*" }, p.Rating < 4),
        });

        var sql = """
            SELECT pdb.agg('{"filter":"*"}', TRUE) FILTER (WHERE m."Rating" >= 4) OVER () AS "High", pdb.agg('{"filter":"*"}', TRUE) FILTER (WHERE m."Rating" < 4) OVER () AS "Low"
            FROM "MockItems" AS m
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void Aggregate_ValueCountFilterOver()
    {
        using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Select(p =>
                EF.Functions.AggFilterOver(
                    new { value_count = new { field = "Rating" } },
                    p.Rating >= 4
                )
            )
            .Take(10);

        var sql = """
            -- @p='10'
            SELECT pdb.agg('{"value_count":{"field":"Rating"}}', TRUE) FILTER (WHERE m."Rating" >= 4) OVER ()
            FROM "MockItems" AS m
            LIMIT @p
            """;

        AssertSql(query, sql);
    }

    [Test]
    public async Task Aggregate_MultipleMetrics()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Select(p => new
        {
            Average = EF.Functions.Agg(new { avg = new { field = "Rating" } }),
            Sum = EF.Functions.Agg(new { sum = new { field = "Rating" } }),
        });

        var sql = """
            SELECT pdb.agg('{"avg":{"field":"Rating"}}', TRUE) AS "Average", pdb.agg('{"sum":{"field":"Rating"}}', TRUE) AS "Sum"
            FROM "MockItems" AS m
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Aggregate_Range()
    {
        await using var context = DbFixture.CreateContext();

        var query = context.MockItems.Select(p =>
            EF.Functions.Agg(
                new
                {
                    range = new
                    {
                        field = "Rating",
                        ranges = new object[] { new { to = 3.0 }, new { @from = 3.0, to = 6.0 } },
                    },
                }
            )
        );

        var sql = """
            SELECT pdb.agg('{"range":{"field":"Rating","ranges":[{"to":3},{"from":3,"to":6}]}}', TRUE)
            FROM "MockItems" AS m
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Parse()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.Parse(p.Description, "Description:(sleek shoes) AND Rating:>3")
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.parse('Description:(sleek shoes) AND Rating:>3')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Parse_Lenient()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Parse(p.Description, "sleek shoes", lenient: true))
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.parse('sleek shoes', lenient => TRUE)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Parse_ConjunctionMode()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.Parse(p.Description, "Description:(sleek shoes)", null, true)
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.parse('Description:(sleek shoes)', conjunction_mode => TRUE)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task Parse_WithVariableParameters()
    {
        await using var context = DbFixture.CreateContext();

        string pattern = "Description:(sleek shoes)";
        bool lenient = true;
        bool conjunctionMode = true;

        var query = context
            .MockItems.Where(p =>
                EF.Functions.Parse(p.Description, pattern, lenient, conjunctionMode)
            )
            .Select(p => p.Description);

        var sql = """
            -- @pattern='Description:(sleek shoes)'
            -- @lenient='True' (Nullable = true)
            -- @conjunctionMode='True' (Nullable = true)
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.parse(@pattern, lenient => @lenient, conjunction_mode => @conjunctionMode)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexQuery()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => EF.Functions.Regex(p.Description, "ru.*"))
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex('ru.*')
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexQueryWithBoost()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => Pdb.Boost(EF.Functions.Regex(p.Description, "ru.*"), 5))
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex('ru.*')::pdb.boost(5)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexQueryWithConst()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p => Pdb.Const(EF.Functions.Regex(p.Description, "ru.*"), 5))
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex('ru.*')::pdb.const(5)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexPhrase()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.RegexPhrase(p.Description, new[] { "ru.*", "shoes" })
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex_phrase(ARRAY['ru.*','shoes']::text[])
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexPhraseSlopAndMaxExpansions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.RegexPhrase(p.Description, new[] { "ru.*", "shoes" }, 2, 100)
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex_phrase(ARRAY['ru.*','shoes']::text[], slop => 2, max_expansions => 100)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task RegexPhraseMaxExpansions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.RegexPhrase(p.Description, new[] { "ru.*", "shoes" }, null, 100)
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.regex_phrase(ARRAY['ru.*','shoes']::text[], max_expansions => 100)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task PhrasePrefix()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.PhrasePrefix(p.Description, new[] { "running", "shoes" })
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.phrase_prefix(ARRAY['running','shoes']::text[])
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    [Test]
    public async Task PhrasePrefixMaxExpansions()
    {
        await using var context = DbFixture.CreateContext();

        var query = context
            .MockItems.Where(p =>
                EF.Functions.PhrasePrefix(p.Description, new[] { "running", "shoes" }, 100)
            )
            .Select(p => p.Description);

        var sql = """
            SELECT m."Description"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ pdb.phrase_prefix(ARRAY['running','shoes']::text[], 100)
            """;

        AssertSql(query, sql);
        await query.ToListAsync();
    }

    private static async Task<(int Id, float[] Embedding)> SeedItemAsync(
        TestDbContext context,
        string description
    )
    {
        var seed = await context
            .MockItems.Where(m => m.Description == description)
            .Select(m => new { m.Id, m.Embedding })
            .SingleAsync();

        return (seed.Id, seed.Embedding!);
    }

    private static async Task<List<int>> ExpectedTopKAsync(
        TestDbContext context,
        float[] queryVector,
        Func<float[], float[], double> distance,
        int k
    )
    {
        var items = await context.MockItems.Select(m => new { m.Id, m.Embedding }).ToListAsync();

        return items
            .OrderBy(x => distance(x.Embedding!, queryVector))
            .Take(k)
            .Select(x => x.Id)
            .ToList();
    }

    private static double L2Distance(float[] a, float[] b) =>
        Math.Sqrt(a.Zip(b, (x, y) => (double)(x - y) * (x - y)).Sum());

    private static double CosineDistance(float[] a, float[] b)
    {
        var dot = a.Zip(b, (x, y) => (double)x * y).Sum();
        var normA = Math.Sqrt(a.Sum(x => (double)x * x));
        var normB = Math.Sqrt(b.Sum(x => (double)x * x));

        return 1 - dot / (normA * normB);
    }

    private static double InnerProduct(float[] a, float[] b) =>
        -a.Zip(b, (x, y) => (double)x * y).Sum();

    private static string VectorParam(float[] vector) =>
        "{ "
        + string.Join(
            ", ",
            vector.Take(5).Select(v => $"'{v.ToString(CultureInfo.InvariantCulture)}'")
        )
        + (vector.Length > 5 ? ", ..." : "")
        + " }";

    [Test]
    public async Task Vector_RoundTrip()
    {
        await using var context = DbFixture.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var maxId = await context.MockItems.MaxAsync(m => m.Id);
        float[] embedding = [1, 0, 0, 0, 0.5f, 0, 0, -1];

        context.MockItems.AddRange(
            new MockItem
            {
                Id = maxId + 1,
                Description = "Embedded item",
                Rating = 3,
                Embedding = embedding,
            },
            new MockItem
            {
                Id = maxId + 2,
                Description = "Unembedded item",
                Rating = 3,
                Embedding = null,
            }
        );
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var items = await context
            .MockItems.Where(m => m.Id > maxId)
            .OrderBy(m => m.Id)
            .ToListAsync();

        items.Count.ShouldBe(2);
        items[0].Embedding.ShouldBe(embedding);
        items[1].Embedding.ShouldBeNull();

        var distances = await context
            .MockItems.Where(m => m.Id > maxId)
            .OrderBy(m => m.Id)
            .Select(m => new
            {
                L2 = EF.Functions.L2Distance(m.Embedding, embedding),
                Cosine = EF.Functions.CosineDistance(m.Embedding, embedding),
                Inner = EF.Functions.InnerProduct(m.Embedding, embedding),
            })
            .ToListAsync();

        distances[0].L2.ShouldBe(0);
        distances[0].Cosine.ShouldBe(0);
        distances[0].Inner.ShouldBe(-2.25);
        distances[1].L2.ShouldBeNull();
        distances[1].Cosine.ShouldBeNull();
        distances[1].Inner.ShouldBeNull();
    }

    [Test]
    public async Task L2Distance_TopK()
    {
        await using var context = DbFixture.CreateContext();

        var (seedId, queryVector) = await SeedItemAsync(context, "Ergonomic metal keyboard");

        var query = context
            .MockItems.OrderBy(m => EF.Functions.L2Distance(m.Embedding, queryVector))
            .Select(m => m.Id)
            .Take(3);

        var sql = $"""
            -- @queryVector={VectorParam(queryVector)} (DbType = Object)
            -- @p='3'
            SELECT m."Id"
            FROM "MockItems" AS m
            ORDER BY m."Embedding" <-> @queryVector
            LIMIT @p
            """;

        AssertSql(query, sql);

        var results = await query.ToListAsync();
        results.ShouldBe(await ExpectedTopKAsync(context, queryVector, L2Distance, 3));
        results[0].ShouldBe(seedId);
    }

    [Test]
    public async Task CosineDistance_TopK()
    {
        await using var context = DbFixture.CreateContext();

        var (seedId, queryVector) = await SeedItemAsync(context, "Sleek running shoes");

        var query = context
            .MockItems.OrderBy(m => EF.Functions.CosineDistance(m.Embedding, queryVector))
            .Select(m => m.Id)
            .Take(3);

        var sql = $"""
            -- @queryVector={VectorParam(queryVector)} (DbType = Object)
            -- @p='3'
            SELECT m."Id"
            FROM "MockItems" AS m
            ORDER BY m."Embedding" <=> @queryVector
            LIMIT @p
            """;

        AssertSql(query, sql);

        var results = await query.ToListAsync();
        results.ShouldBe(await ExpectedTopKAsync(context, queryVector, CosineDistance, 3));
        results[0].ShouldBe(seedId);
    }

    [Test]
    public async Task InnerProduct_TopK()
    {
        await using var context = DbFixture.CreateContext();

        var (_, queryVector) = await SeedItemAsync(context, "Innovative wireless earbuds");

        var query = context
            .MockItems.OrderBy(m => EF.Functions.InnerProduct(m.Embedding, queryVector))
            .Select(m => m.Id)
            .Take(3);

        var sql = $"""
            -- @queryVector={VectorParam(queryVector)} (DbType = Object)
            -- @p='3'
            SELECT m."Id"
            FROM "MockItems" AS m
            ORDER BY m."Embedding" <#> @queryVector
            LIMIT @p
            """;

        AssertSql(query, sql);

        (await query.ToListAsync()).ShouldBe(
            await ExpectedTopKAsync(context, queryVector, InnerProduct, 3)
        );
    }

    [Test]
    public async Task VectorSearch_WithoutSearchPredicate()
    {
        await using var context = DbFixture.CreateContext();

        float[] queryVector = [1, 0, 0, 0, 0, 0, 0, 0];

        var query = context
            .MockItems.OrderBy(m => EF.Functions.CosineDistance(m.Embedding, queryVector))
            .Select(m => m.Id)
            .Take(2);

        var sql = """
            -- @queryVector={ '1', '0', '0', '0', '0', ... } (DbType = Object)
            -- @p='2'
            SELECT m."Id"
            FROM "MockItems" AS m
            ORDER BY m."Embedding" <=> @queryVector
            LIMIT @p
            """;

        AssertSql(query, sql);
    }

    [Test]
    public async Task VectorSearch_WithParadeDbIndex()
    {
        await using var context = DbFixture.CreateContext();

        var (seedId, queryVector) = await SeedItemAsync(context, "Sleek running shoes");

        var results = await context
            .MockItems.OrderBy(m => EF.Functions.CosineDistance(m.Embedding, queryVector))
            .Select(m => m.Id)
            .Take(3)
            .ToListAsync();

        results.ShouldBe(await ExpectedTopKAsync(context, queryVector, CosineDistance, 3));
        results[0].ShouldBe(seedId);
    }

    [Test]
    public async Task SnippetPositionPagination()
    {
        await using var context = DbFixture.CreateContext();
        var positions = new SnippetPositionsOptions { Limit = 1, Offset = 1 };
        var query = context
            .MockItems.Where(item => EF.Functions.MatchAny(item.Description, "shoes"))
            .Select(item => EF.Functions.SnippetPositions(item.Description, positions));
        var rows = await query.ToListAsync();
        rows.Count.ShouldBeGreaterThan(0);
        var sql = query.ToQueryString();
        sql.ShouldContain("\"limit\" => 1");
        sql.ShouldContain("\"offset\" => 1");
    }

    [Test]
    public void Expand()
    {
        using var context = DbFixture.CreateContext();

        var rules = context.ShopSynonyms.Select(s => s.Rule);
        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(p.Description, Pdb.Expand("sofa", rules))
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| (
                SELECT pdb.expand('sofa', s."Rule")
                FROM "ShopSynonyms" AS s
                LIMIT 1)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void Expand_WithFuzzyAndBoost()
    {
        using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAll(
                p.Description,
                Pdb.Boost(
                    Pdb.Fuzzy(Pdb.Expand("sofa", context.ShopSynonyms.Select(s => s.Rule)), 1),
                    2
                )
            )
        );

        var sql = """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" &&& (
                SELECT pdb.expand('sofa', s."Rule")
                FROM "ShopSynonyms" AS s
                LIMIT 1)::pdb.fuzzy(1)::pdb.boost(2)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void Expand_WithSetFilter()
    {
        using var context = DbFixture.CreateContext();

        string text = "sofa";
        string setName = "shop";

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(
                p.Description,
                Pdb.Expand(
                    text,
                    context
                        .Synonyms.Where(s => s.SetName == EF.Constant(setName))
                        .Select(s => s.Rule)
                )
            )
        );

        var sql = """
            -- @text='sofa'
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ||| (
                SELECT pdb.expand(@text, s."Rule")
                FROM "Synonyms" AS s
                WHERE s."SetName" = 'shop'
                LIMIT 1)
            """;

        AssertSql(query, sql);
    }

    [Test]
    public void Expand_WithPhraseAndParse()
    {
        using var context = DbFixture.CreateContext();

        var phrase = context.MockItems.Where(p =>
            EF.Functions.Phrase(
                p.Description,
                Pdb.Expand("leather sofa", context.ShopSynonyms.Select(s => s.Rule))
            )
        );
        var parse = context.MockItems.Where(p =>
            EF.Functions.Parse(
                p.Description,
                Pdb.Fuzzy(
                    Pdb.Expand("lether AND sofa", context.ShopSynonyms.Select(s => s.Rule)),
                    1
                )
            )
        );

        AssertSql(
            phrase,
            """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" ### (
                SELECT pdb.expand('leather sofa', s."Rule")
                FROM "ShopSynonyms" AS s
                LIMIT 1)
            """
        );
        AssertSql(
            parse,
            """
            SELECT m."Id", m."Category", m."CreatedAt", m."Description", m."Embedding", m."InStock", m."LastUpdatedDate", m."LatestAvailableTime", m."Metadata", m."Rating", m."WeightRange"
            FROM "MockItems" AS m
            WHERE m."Description" @@@ (
                SELECT pdb.expand('lether AND sofa', s."Rule")
                FROM "ShopSynonyms" AS s
                LIMIT 1)::pdb.fuzzy(1)
            """
        );
    }

    [Test]
    public void Expand_WithParseOptions_Throws()
    {
        using var context = DbFixture.CreateContext();

        var query = context.MockItems.Where(p =>
            EF.Functions.Parse(
                p.Description,
                Pdb.Expand("sofa", context.ShopSynonyms.Select(s => s.Rule)),
                true
            )
        );

        var exception = Should.Throw<InvalidOperationException>(() => query.ToQueryString());
        exception.Message.ShouldBe("Parse options do not apply to an expansion.");
    }

    [Test]
    public async Task Expand_ReadsSynonymIndex()
    {
        await using var context = DbFixture.CreateContext();

        await context.Database.ExecuteSqlRawAsync(
            """
            DROP TABLE IF EXISTS "ShopSynonyms";
            CREATE TABLE "ShopSynonyms" ("Rule" pdb.synonym_rule NOT NULL)
            """
        );
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "ShopSynonyms" VALUES ('couch, sofa, divan')
            """
        );
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX shop_synonyms_idx ON "ShopSynonyms" USING paradedb ("Rule")
            """
        );

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(
                p.Description,
                Pdb.Expand("couch", context.ShopSynonyms.Select(s => s.Rule))
            )
        );

        var items = await query.ToListAsync();
        items.ShouldHaveSingleItem().Description.ShouldBe("Classic leather sofa");
        (await query.ExplainAsync()).ShouldContain("Synonyms: shop_synonyms_idx");

        var expansions = await context
            .Database.SynonymExpansion("shop_synonyms_idx", "red sofa")
            .OrderBy(result => result.Position)
            .ToListAsync();
        expansions.Count.ShouldBe(2);
        expansions[0].Position.ShouldBe(0);
        expansions[0].Token.ShouldBe("red");
        expansions[0].Alternatives.ShouldHaveSingleItem().ShouldBe("red");
        expansions[1].Position.ShouldBe(1);
        expansions[1].Token.ShouldBe("sofa");
        expansions[1].Alternatives.ShouldContain("couch");
    }

    [Test]
    public async Task Expand_WithSetFilter_ReadsPartialSynonymIndex()
    {
        await using var context = DbFixture.CreateContext();

        await context.Database.ExecuteSqlRawAsync(
            """
            DROP TABLE IF EXISTS "Synonyms";
            CREATE TABLE "Synonyms" ("SetName" text NOT NULL, "Rule" pdb.synonym_rule NOT NULL)
            """
        );
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Synonyms" VALUES ('shop', 'couch, sofa, divan'), ('sports', 'couch, shoes')
            """
        );
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX synonyms_shop_idx ON "Synonyms"
            USING paradedb ("Rule") WHERE "SetName" = 'shop'
            """
        );
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX synonyms_sports_idx ON "Synonyms"
            USING paradedb ("Rule") WHERE "SetName" = 'sports'
            """
        );

        var query = context.MockItems.Where(p =>
            EF.Functions.MatchAny(
                p.Description,
                Pdb.Expand(
                    "couch",
                    context.Synonyms.Where(s => s.SetName == "shop").Select(s => s.Rule)
                )
            )
        );

        var items = await query.ToListAsync();
        items.ShouldHaveSingleItem().Description.ShouldBe("Classic leather sofa");
        (await query.ExplainAsync()).ShouldContain("Synonyms: synonyms_shop_idx");
    }

    [Test]
    public async Task ExplainParameterizedQuery()
    {
        await using var context = DbFixture.CreateContext();
        var connection = context.Database.GetDbConnection();
        var state = connection.State;
        var term = "shoes";
        var query = context.MockItems.Where(item => EF.Functions.MatchAny(item.Description, term));
        var plan = await query.ExplainAsync();
        plan.ShouldContain("ParadeDB");
        plan.ShouldNotContain("cost=");
        connection.State.ShouldBe(state);

        await using var transaction = await context.Database.BeginTransactionAsync();
        (await query.ExplainAsync()).ShouldContain("ParadeDB");
        await transaction.RollbackAsync();
    }
}
