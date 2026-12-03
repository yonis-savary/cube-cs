using Cube.Data.Sql;

namespace Cube.Tests.Data;

public static class TestSchema
{
    public static void Reset(Database database)
    {
        foreach (var statement in Statements(database.Driver))
            database.Exec(statement);
    }

    static string[] Statements(string driver) => driver switch
    {
        DatabaseDrivers.Sqlite =>
        [
            "DROP TABLE IF EXISTS product",
            "DROP TABLE IF EXISTS agency",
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
            "DROP TABLE IF EXISTS product",
            "DROP TABLE IF EXISTS agency",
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
            "DROP TABLE IF EXISTS product",
            "DROP TABLE IF EXISTS agency",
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
