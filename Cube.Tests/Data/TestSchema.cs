using Cube.Data.Sql;

namespace Cube.Tests.Data;

public static class TestSchema
{
    public static void Reset(Database database)
    {
        DropAllTables(database);
        foreach (var statement in Statements(database.Driver))
            database.Exec(statement);
    }

    // Foreign key checks are switched off per connection, hence the pinned one
    static void DropAllTables(Database database) => database.WithConnection(connection =>
    {
        var (listTables, disableChecks, enableChecks, cascade) = connection.Driver switch
        {
            DatabaseDrivers.Sqlite => ("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%'", "PRAGMA foreign_keys = OFF", "PRAGMA foreign_keys = ON", ""),
            DatabaseDrivers.MySql => ("SELECT TABLE_NAME AS name FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()", "SET FOREIGN_KEY_CHECKS = 0", "SET FOREIGN_KEY_CHECKS = 1", ""),
            _ => ("SELECT table_name AS name FROM information_schema.tables WHERE table_schema = current_schema()", "SELECT 1", "SELECT 1", " CASCADE"),
        };

        connection.Exec(disableChecks);
        foreach (var row in connection.Query(listTables))
            connection.Exec($"DROP TABLE IF EXISTS {connection.Builder.Quote(Convert.ToString(row["name"])!)}{cascade}");
        connection.Exec(enableChecks);
    });

    static string[] Statements(string driver) => driver switch
    {
        DatabaseDrivers.Sqlite =>
        [
            "CREATE TABLE agency (id INTEGER PRIMARY KEY AUTOINCREMENT, name VARCHAR(100) NOT NULL, city VARCHAR(100) NULL)",
            """
            CREATE TABLE product (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name VARCHAR(100) NOT NULL,
                price DECIMAL(10,2) NULL,
                in_stock BOOLEAN NOT NULL DEFAULT 1,
                release_date DATE NULL,
                created_at DATETIME NULL,
                metadata TEXT NULL,
                agency_id INTEGER NULL REFERENCES agency(id) ON DELETE SET NULL
            )
            """,
        ],
        DatabaseDrivers.MySql =>
        [
            "CREATE TABLE agency (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(100) NOT NULL, city VARCHAR(100) NULL)",
            """
            CREATE TABLE product (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(100) NOT NULL,
                price DECIMAL(10,2) NULL,
                in_stock TINYINT(1) NOT NULL DEFAULT 1,
                release_date DATE NULL,
                created_at DATETIME NULL,
                metadata JSON NULL,
                agency_id INT NULL,
                FOREIGN KEY (agency_id) REFERENCES agency(id) ON DELETE SET NULL
            )
            """,
        ],
        DatabaseDrivers.Postgres =>
        [
            "CREATE TABLE agency (id SERIAL PRIMARY KEY, name VARCHAR(100) NOT NULL, city VARCHAR(100) NULL)",
            """
            CREATE TABLE product (
                id SERIAL PRIMARY KEY,
                name VARCHAR(100) NOT NULL,
                price NUMERIC(10,2) NULL,
                in_stock BOOLEAN NOT NULL DEFAULT TRUE,
                release_date DATE NULL,
                created_at TIMESTAMP NULL,
                metadata JSONB NULL,
                agency_id INT NULL REFERENCES agency(id) ON DELETE SET NULL
            )
            """,
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(driver), driver, "No test schema for this driver"),
    };
}
