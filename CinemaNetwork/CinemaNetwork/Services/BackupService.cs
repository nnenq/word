using System.IO.Compression;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace CinemaNetwork.Services;

/// <summary>
/// Резервное копирование и восстановление.
/// SQLite: архив ZIP с копией базы и загруженными картинками (постеры, фото кинотеатров).
/// SQL Server: файл .bak средствами сервера (BACKUP DATABASE / RESTORE DATABASE) + архив с картинками.
/// </summary>
public class BackupService
{
    readonly AppDb db;
    public string Folder { get; }
    public string Uploads { get; }
    public bool IsSqlite => db.Database.IsSqlite();

    public BackupService(AppDb db, IConfiguration config, IWebHostEnvironment env)
    {
        this.db = db;
        Folder = Path.GetFullPath(Path.Combine(env.ContentRootPath, config["Storage:Backups"] ?? "App_Data/backups"));
        Uploads = Path.Combine(env.WebRootPath, "uploads");
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(Uploads);
    }

    public IEnumerable<FileInfo> List() =>
        new DirectoryInfo(Folder).GetFiles("backup-*.*").OrderByDescending(f => f.CreationTimeUtc).ThenByDescending(f => f.Name);

    public string? Find(string name)
    {
        // Только имя файла из папки копий — без путей вида ..\
        if (name != Path.GetFileName(name) || !name.StartsWith("backup-") || !(name.EndsWith(".zip") || name.EndsWith(".bak"))) return null;
        var path = Path.Combine(Folder, name);
        return File.Exists(path) ? path : null;
    }

    public async Task<FileInfo> CreateAsync()
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(Folder, $"backup-{stamp}.zip");
        var tmp = Path.Combine(Folder, $"tmp-{Guid.NewGuid():N}.db");
        try
        {
            if (!IsSqlite)
            {
                // SQL Server сам пишет файл копии; папка должна быть доступна службе SQL Server
                var bak = Path.Combine(Folder, $"backup-{stamp}.bak");
                var name = db.Database.GetDbConnection().Database;
#pragma warning disable EF1002 // имя базы и путь формируются программой, а не пользователем
                await db.Database.ExecuteSqlRawAsync($"BACKUP DATABASE [{name}] TO DISK = N'{bak.Replace("'", "''")}' WITH INIT");
#pragma warning restore EF1002
            }
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            if (IsSqlite)
            {
                // Согласованный снимок базы «на лету», даже если сайт работает
                var source = (SqliteConnection)db.Database.GetDbConnection();
                await source.OpenAsync();
                using (var target = new SqliteConnection($"Data Source={tmp};Pooling=False"))
                {
                    target.Open();
                    source.BackupDatabase(target);
                }
                await source.CloseAsync();
                zip.CreateEntryFromFile(tmp, "cinema.db");
            }
            foreach (var f in Directory.GetFiles(Uploads))
                zip.CreateEntryFromFile(f, "uploads/" + Path.GetFileName(f));
            using var info = new StreamWriter(zip.CreateEntry("backup-info.txt").Open());
            info.Write($"Сеть кинотеатров — резервная копия\nСоздана: {DateTime.Now:dd.MM.yyyy HH:mm:ss}\n" +
                       $"База данных: {(IsSqlite ? "SQLite, файл cinema.db" : "SQL Server, файл backup-" + stamp + ".bak рядом с архивом")}\n");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        return new FileInfo(path);
    }

    /// <summary>Восстановление базы из архива (SQLite). Перед этим автоматически создаётся копия текущего состояния.</summary>
    public async Task<string?> RestoreAsync(string path)
    {
        if (!IsSqlite)
            return "Для SQL Server база восстанавливается в SSMS командой RESTORE DATABASE из файла .bak (см. README).";
        if (!path.EndsWith(".zip")) return "Выберите архив .zip.";
        using (var check = ZipFile.OpenRead(path))
            if (check.GetEntry("cinema.db") == null) return "В архиве нет файла базы данных cinema.db.";
        await CreateAsync();
        var dbPath = ((SqliteConnection)db.Database.GetDbConnection()).DataSource;
        await db.Database.CloseConnectionAsync();
        SqliteConnection.ClearAllPools();
        using var zip = ZipFile.OpenRead(path);
        var tmp = dbPath + ".restore";
        zip.GetEntry("cinema.db")!.ExtractToFile(tmp, true);
        using (var from = new SqliteConnection($"Data Source={tmp};Pooling=False"))
        using (var to = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
        {
            from.Open(); to.Open();
            from.BackupDatabase(to);
        }
        File.Delete(tmp);
        SqliteConnection.ClearAllPools();
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("uploads/") && e.Name.Length > 0))
            e.ExtractToFile(Path.Combine(Uploads, e.Name), true);
        return null;
    }
}

/// <summary>Сохранение загруженных картинок (постеры фильмов, фото кинотеатров) с проверкой типа и размера.</summary>
public class UploadService
{
    public const long MaxBytes = 5 * 1024 * 1024;
    static readonly string[] Allowed = { ".jpg", ".jpeg", ".png", ".webp" };
    readonly string folder;
    public UploadService(IWebHostEnvironment env)
    {
        folder = Path.Combine(env.WebRootPath, "uploads");
        Directory.CreateDirectory(folder);
    }

    /// <summary>Сохраняет файл и возвращает путь для сайта (/uploads/...) или текст ошибки.</summary>
    public async Task<(string? Url, string? Error)> SaveImageAsync(IFormFile? file, string prefix)
    {
        if (file == null || file.Length == 0) return (null, null);
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Allowed.Contains(ext)) return (null, "Можно загрузить только картинку JPG, PNG или WEBP.");
        if (file.Length > MaxBytes) return (null, "Картинка больше 5 МБ.");
        var name = $"{prefix}-{Guid.NewGuid():N}{ext}";
        await using var fs = File.Create(Path.Combine(folder, name));
        await file.CopyToAsync(fs);
        return ($"/uploads/{name}", null);
    }
}
