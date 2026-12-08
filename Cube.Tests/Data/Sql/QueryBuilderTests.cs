using Cube.Data.Sql;
using Cube.Data.Sql.Builders;
using Cube.Tests.Data.Models;

namespace Cube.Tests.Data.Sql;

public sealed class QueryBuilderTests
{
    static readonly SqliteBuilder Sqlite = new();
    static readonly MySqlBuilder MySql = new();
    static readonly PostgresBuilder Postgres = new();

    [Fact]
    public void RendersASelectWithBoundValues()
    {
        var statement = Sqlite.Build(Query.Select("product")
            .SelectField("name")
            .Where("price", 10, ">")
            .Order("name", "ASC")
            .WithLimit(5, 10));

        Assert.Equal("""
            SELECT `product`.name
            FROM `product`
            WHERE `product`.price > @p0
            ORDER BY `product`.name ASC
            LIMIT 5 OFFSET 10
            """, statement.Sql);
        Assert.Equal([10], statement.Parameters);
    }

    [Fact]
    public void SelectsEveryColumnWhenNoFieldIsGiven()
    {
        Assert.Equal("SELECT *\nFROM \"agency\"", Postgres.Build(Query.Select("agency")).Sql);
    }

    [Fact]
    public void TurnsAListIntoAnInCondition()
    {
        var statement = Sqlite.Build(Query.Select("product").Where("id", new[] { 1, 2, 3 }));

        Assert.EndsWith("WHERE `product`.id IN (@p0, @p1, @p2)", statement.Sql);
        Assert.Equal([1, 2, 3], statement.Parameters);
    }

    [Fact]
    public void AnEmptyListMatchesNothingOrEverything()
    {
        Assert.EndsWith("WHERE 1=0", Sqlite.Build(Query.Select("product").Where("id", Array.Empty<int>())).Sql);
        Assert.EndsWith("WHERE 1=1", Sqlite.Build(Query.Select("product").WhereNotIn("id", Array.Empty<int>())).Sql);
    }

    [Fact]
    public void ComparesToNullWithIs()
    {
        var statement = MySql.Build(Query.Select("product").Where("agency_id", null).Where("price", null, "<>"));

        Assert.EndsWith("WHERE `product`.agency_id IS NULL AND `product`.price IS NOT NULL", statement.Sql);
        Assert.Empty(statement.Parameters);
    }

    [Fact]
    public void DeclaresTheEscapeCharacterOfALike()
    {
        var statement = Postgres.Build(Query.Select("product").Where("name", $"%{Query.EscapeLike("50%_off")}%", "like"));

        Assert.EndsWith("WHERE \"product\".name LIKE @p0 ESCAPE @p1", statement.Sql);
        Assert.Equal(["%50\\%\\_off%", "\\"], statement.Parameters);
    }

    [Fact]
    public void GroupsConditionsAndChainsThemWithOr()
    {
        var statement = Sqlite.Build(Query.Select("product")
            .Where("in_stock", true)
            .WhereGroup(group => group.Where("price", 5, "<").Or().Where("name", "Sale")));

        Assert.EndsWith("WHERE `product`.in_stock = @p0 AND (`product`.price < @p1 OR `product`.name = @p2)", statement.Sql);
    }

    [Fact]
    public void InsertsSeveralRows()
    {
        var statement = Postgres.Build(Query.Insert("agency").InsertField("name", "city").Values(["Lyon HQ", "Lyon"], ["Nantes", null]));

        Assert.Equal("INSERT INTO \"agency\" (\"name\", \"city\")\nVALUES (@p0, @p1), (@p2, @p3)", statement.Sql);
        Assert.Equal(["Lyon HQ", "Lyon", "Nantes", null], statement.Parameters);
    }

    [Fact]
    public void RefusesARowOfTheWrongWidth()
    {
        Assert.Throws<ArgumentException>(() => Query.Insert("agency").InsertField("name", "city").Values(["Lyon HQ"]));
    }

    [Fact]
    public void UpdatesWithTheTablePrefixOnMySqlOnly()
    {
        var query = Query.Update("product").Set("name", "Desk").Where("id", 4);

        Assert.Equal("UPDATE `product`\nSET name = @p0\nWHERE `product`.id = @p1", Sqlite.Build(query).Sql);
        Assert.Equal("UPDATE `product`\nSET `product`.name = @p0\nWHERE `product`.id = @p1", MySql.Build(query).Sql);
    }

    [Fact]
    public void DeletesALimitedNumberOfRowsThroughTheRowIdentifier()
    {
        var query = Query.Delete("product").Where("agency_id", 2).WithLimit(1);

        Assert.Equal("DELETE FROM `product` WHERE rowid IN (SELECT rowid FROM `product`\nWHERE `product`.agency_id = @p0\nLIMIT 1)", Sqlite.Build(query).Sql);
        Assert.Equal("DELETE FROM \"product\" WHERE ctid IN (SELECT ctid FROM \"product\"\nWHERE \"product\".agency_id = @p0\nLIMIT 1)", Postgres.Build(query).Sql);
        Assert.Equal("DELETE FROM `product`\nWHERE `product`.agency_id = @p0\nLIMIT 1", MySql.Build(query).Sql);
    }

    [Fact]
    public void AnOffsetAloneUsesTheUnboundedLimitOfEachEngine()
    {
        var query = Query.Select("product").WithLimit(offset: 5);

        Assert.EndsWith("LIMIT -1 OFFSET 5", Sqlite.Build(query).Sql);
        Assert.EndsWith("LIMIT ALL OFFSET 5", Postgres.Build(query).Sql);
        Assert.EndsWith("LIMIT 18446744073709551615 OFFSET 5", MySql.Build(query).Sql);
    }

    [Fact]
    public void MySqlMaterializesASubqueryThatReadsTheWrittenTable()
    {
        var cheapest = Query.Select("product").SelectExpression("MIN(id)");
        var query = Query.Delete("product").Where("id", cheapest, "IN");

        Assert.EndsWith("WHERE `product`.id IN (SELECT * FROM (SELECT MIN(id)\nFROM `product`) AS `cube_written_table`)", MySql.Build(query).Sql);
        Assert.EndsWith("WHERE `product`.id IN (SELECT MIN(id)\nFROM `product`)", Sqlite.Build(query).Sql);
    }

    [Fact]
    public void SharesTheParametersOfASubquery()
    {
        var statement = Postgres.Build(Query.Select("agency")
            .Where("city", "Lyon")
            .WhereIn("id", Query.Select("product").SelectField("agency_id").Where("price", 100, ">")));

        Assert.Contains("\"product\".price > @p1", statement.Sql);
        Assert.Equal(["Lyon", 100], statement.Parameters);
    }

    [Fact]
    public void CountsByWrappingTheQuery()
    {
        Assert.Equal("SELECT COUNT(*) AS __count FROM (SELECT *\nFROM `product`) AS __base", Sqlite.BuildCount(Query.Select("product")).Sql);
    }

    [Fact]
    public void JoinsAHasOneRelationAndSelectsItsFields()
    {
        var sql = Sqlite.Build(Product.Select("agency")).Sql;

        Assert.Contains("LEFT JOIN `agency` AS `product&agency` ON `product`.agency_id = `product&agency`.id", sql);
        Assert.Contains("`product&agency`.name AS `product&agency.name`", sql);
    }

    [Fact]
    public void RefusesAnUnknownRelation()
    {
        var exception = Assert.Throws<ArgumentException>(() => Product.Select("supplier"));
        Assert.Contains("agency", exception.Message);
    }

    [Theory]
    [InlineData("name; DROP TABLE product")]
    [InlineData("product.name")]
    [InlineData("1name")]
    public void RefusesAnInvalidColumn(string column)
    {
        Assert.Throws<ArgumentException>(() => Query.Select("product").Where(column, 1));
    }

    [Fact]
    public void RefusesAnInvalidOperatorJoinOrDirection()
    {
        Assert.Throws<ArgumentException>(() => Query.Select("product").Where("id", 1, "= 1 OR 1 ="));
        Assert.Throws<ArgumentException>(() => Query.Select("product").Join("NATURAL", "agency"));
        Assert.Throws<ArgumentException>(() => Query.Select("product").Order("id", "RANDOM"));
    }

    [Fact]
    public void InterpolatesPlaceholdersAsParameters()
    {
        var statement = Sqlite.Interpolate("SELECT * FROM product WHERE name = {} AND agency_id IN {} AND note = 'it''s {fine}'", ["Desk", new[] { 1, 2 }]);

        Assert.Equal("SELECT * FROM product WHERE name = @p0 AND agency_id IN (@p1, @p2) AND note = 'it''s {fine}'", statement.Sql);
        Assert.Equal(["Desk", 1, 2], statement.Parameters);
    }

    [Fact]
    public void RefusesAPlaceholderInsideQuotes()
    {
        var exception = Assert.Throws<ArgumentException>(() => Sqlite.Interpolate("SELECT * FROM product WHERE name = '{}'", ["Desk"]));
        Assert.Contains("outside the quotes", exception.Message);
    }

    [Fact]
    public void RefusesAPlaceholderCountThatDiffersFromTheValues()
    {
        Assert.Throws<ArgumentException>(() => Sqlite.Interpolate("SELECT {}, {}", [1]));
        Assert.Throws<ArgumentException>(() => Sqlite.Interpolate("SELECT {}", [1, 2]));
    }

    [Fact]
    public void LeavesSqlWithoutContextUntouched()
    {
        var statement = Sqlite.Interpolate("UPDATE product SET metadata = '{}'", []);

        Assert.Equal("UPDATE product SET metadata = '{}'", statement.Sql);
        Assert.Empty(statement.Parameters);
    }

    [Fact]
    public void BindsTheValuesOfARawCondition()
    {
        var statement = Sqlite.Build(Query.Select("product")
            .Where("name", "Desk")
            .WhereRaw("price * {} <= {}", 1.2m, "1 OR 1=1"));

        Assert.EndsWith("WHERE `product`.name = @p0 AND price * @p1 <= @p2", statement.Sql);
        Assert.Equal(["Desk", 1.2m, "1 OR 1=1"], statement.Parameters);
    }

    [Fact]
    public void LeavesARawConditionWithoutValuesUntouched()
    {
        Assert.EndsWith("WHERE metadata <> '{}'", Sqlite.Build(Query.Select("product").WhereRaw("metadata <> '{}'")).Sql);
    }

    [Fact]
    public async Task RefusesToReadChunksOfNoRow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Query.Select("product").Chunk(0, _ => { }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Query.Select("product").ChunkAsync(-1, _ => Task.CompletedTask, cancellation: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void QuotesIdentifiersByDoublingTheDelimiter()
    {
        Assert.Equal("`odd``name`", MySql.Quote("odd`name"));
        Assert.Equal("\"odd\"\"name\"", Postgres.Quote("odd\"name"));
    }
}
