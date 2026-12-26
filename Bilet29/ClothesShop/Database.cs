using System;
using System.Data.SqlClient;

namespace ClothesShop
{
    // Модуль базы данных: SQL Server LocalDB (устанавливается вместе с Visual Studio)
    public static class Database
    {
        public static string Server = @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;";
        public const string Name = "ClothesShop";

        private static string Connection { get { return Server + "Database=" + Name + ";"; } }

        public static void Create()
        {
            Execute(Server + "Database=master;", "IF DB_ID('" + Name + "') IS NULL CREATE DATABASE " + Name);
            Execute(Connection, @"
IF OBJECT_ID('IncomingDocuments') IS NULL
CREATE TABLE IncomingDocuments (
    Id        INT IDENTITY PRIMARY KEY,
    DocDate   DATETIME      NOT NULL DEFAULT GETDATE(),
    Total     DECIMAL(12,2) NOT NULL
)");
            Execute(Connection, @"
IF OBJECT_ID('IncomingLines') IS NULL
CREATE TABLE IncomingLines (
    Id         INT IDENTITY PRIMARY KEY,
    DocumentId INT           NOT NULL REFERENCES IncomingDocuments(Id),
    Product    NVARCHAR(100) NOT NULL,
    Quantity   INT           NOT NULL CHECK (Quantity > 0),
    Price      DECIMAL(12,2) NOT NULL CHECK (Price > 0),
    LineSum    AS (Quantity * Price) PERSISTED
)");
        }

        // Накладная и ее строки сохраняются одной транзакцией
        public static int Save(IncomingDocument document)
        {
            if (document.Lines.Count == 0) throw new ArgumentException("В накладной нет товаров");
            using (var connection = new SqlConnection(Connection))
            {
                connection.Open();
                using (var transaction = connection.BeginTransaction())
                {
                    var head = new SqlCommand("INSERT INTO IncomingDocuments (Total) OUTPUT INSERTED.Id VALUES (@total)", connection, transaction);
                    head.Parameters.AddWithValue("@total", document.Total);
                    int id = (int)head.ExecuteScalar();

                    foreach (var line in document.Lines)
                    {
                        var command = new SqlCommand("INSERT INTO IncomingLines (DocumentId, Product, Quantity, Price) VALUES (@doc, @product, @quantity, @price)", connection, transaction);
                        command.Parameters.AddWithValue("@doc", id);
                        command.Parameters.AddWithValue("@product", line.Product);
                        command.Parameters.AddWithValue("@quantity", line.Quantity);
                        command.Parameters.AddWithValue("@price", line.Price);
                        command.ExecuteNonQuery();
                    }
                    transaction.Commit();
                    return id;
                }
            }
        }

        private static void Execute(string connectionString, string sql)
        {
            using (var connection = new SqlConnection(connectionString))
            {
                connection.Open();
                new SqlCommand(sql, connection).ExecuteNonQuery();
            }
        }
    }
}
