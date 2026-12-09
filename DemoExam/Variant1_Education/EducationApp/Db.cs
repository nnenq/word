// Работа с базой данных SQL Server: подключение, запросы, запуск скрипта создания базы.
using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;

namespace EducationApp
{
    static class Db
    {
        public const string DatabaseName = "Education";

        // Имя сервера SQL Server. Задаётся в окне подключения при запуске (запоминается в server.txt).
        public static string Server = @".\SQLEXPRESS";

        // Для проверки на другом компьютере можно задать готовую строку подключения (тогда Server не используется).
        public static string CustomConnectionString = null;

        public static string ConnectionString(string database)
        {
            if (CustomConnectionString != null)
                return new SqlConnectionStringBuilder(CustomConnectionString) { InitialCatalog = database }.ConnectionString;
            return "Data Source=" + Server + ";Initial Catalog=" + database + ";Integrated Security=True;Connect Timeout=5";
        }

        /// <summary>Параметр запроса. Пустая строка превращается в NULL.</summary>
        public static SqlParameter P(string name, object value)
        {
            string s = value as string;
            if (value == null || (s != null && s.Trim().Length == 0))
                return new SqlParameter(name, DBNull.Value);
            return new SqlParameter(name, s != null ? s.Trim() : value);
        }

        /// <summary>SELECT-запрос, результат — таблица.</summary>
        public static DataTable Query(string sql, params SqlParameter[] parameters)
        {
            using (var con = new SqlConnection(ConnectionString(DatabaseName)))
            using (var cmd = new SqlCommand(sql, con))
            {
                cmd.Parameters.AddRange(parameters);
                var table = new DataTable();
                new SqlDataAdapter(cmd).Fill(table);
                return table;
            }
        }

        /// <summary>INSERT / UPDATE / DELETE. Возвращает число изменённых строк.</summary>
        public static int Exec(string sql, params SqlParameter[] parameters)
        {
            using (var con = new SqlConnection(ConnectionString(DatabaseName)))
            using (var cmd = new SqlCommand(sql, con))
            {
                cmd.Parameters.AddRange(parameters);
                con.Open();
                return cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Запрос, который возвращает одно значение (например, COUNT или новый Id).</summary>
        public static object Scalar(string sql, params SqlParameter[] parameters)
        {
            using (var con = new SqlConnection(ConnectionString(DatabaseName)))
            using (var cmd = new SqlCommand(sql, con))
            {
                cmd.Parameters.AddRange(parameters);
                con.Open();
                object v = cmd.ExecuteScalar();
                return v == DBNull.Value ? null : v;
            }
        }

        /// <summary>Проверка, что сервер доступен. Возвращает текст ошибки или null.</summary>
        public static string CheckServer()
        {
            try
            {
                using (var con = new SqlConnection(ConnectionString("master")))
                    con.Open();
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static bool DatabaseExists()
        {
            using (var con = new SqlConnection(ConnectionString("master")))
            using (var cmd = new SqlCommand("SELECT DB_ID(@n)", con))
            {
                cmd.Parameters.AddWithValue("@n", DatabaseName);
                con.Open();
                return cmd.ExecuteScalar() != DBNull.Value;
            }
        }

        /// <summary>Выполняет SQL-скрипт (блоки разделены строками GO). Старая база удаляется и создаётся заново.</summary>
        public static void RunScript(string path)
        {
            SqlConnection.ClearAllPools(); // закрываем свои соединения со старой базой
            string script = File.ReadAllText(path);
            string[] batches = Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            using (var con = new SqlConnection(ConnectionString("master")))
            {
                con.Open();
                foreach (string batch in batches)
                {
                    if (batch.Trim().Length == 0) continue;
                    using (var cmd = new SqlCommand(batch, con))
                    {
                        cmd.CommandTimeout = 120;
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            SqlConnection.ClearAllPools();
        }

        /// <summary>Понятный текст ошибки SQL Server.</summary>
        public static string ErrorText(Exception ex)
        {
            var sql = ex as SqlException;
            if (sql == null) return ex.Message;
            switch (sql.Number)
            {
                case 2627:
                case 2601:
                    return "Такая запись уже есть (повторяется уникальное значение: номер, email, телефон или код).";
                case 547:
                    return "Данные не прошли проверку базы данных (связь с другой таблицей или ограничение значения).\n\n" + sql.Message;
                case 50000:
                    return sql.Message; // ошибка из RAISERROR / THROW
                default:
                    return sql.Message;
            }
        }
    }
}
