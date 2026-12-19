using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

Console.OutputEncoding = new UTF8Encoding(false);
bool local = false, color = !Console.IsOutputRedirected;
string? user = null;
if (args is ["--help"] or ["-h"])
{
    Help();
    return 0;
}
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--local" when !local: local = true; break;
        case "--no-color": color = false; break;
        case "--user" when user is null && i + 1 < args.Length: user = args[++i]; break;
        default: Help(); return 2;
    }
}
if (!Scope.IsValid(user))
{
    Output("Помилка: потрібен --user USERNAME (1–64 знаки: A-Z, a-z, 0-9, _ або -).", 31);
    return 2;
}
var author = user!;
var secret = Environment.GetEnvironmentVariable("AZURE_STORAGE_CONNECTION_STRING");
if (string.IsNullOrWhiteSpace(secret))
{
    Output("Помилка: установіть AZURE_STORAGE_CONNECTION_STRING. Значення не виводиться.", 31);
    return 2;
}
BlobContainerClient container;
try
{
    var options = new BlobClientOptions();
    options.Diagnostics.IsLoggingEnabled = false;
    options.Diagnostics.IsLoggingContentEnabled = false;
    options.Diagnostics.IsDistributedTracingEnabled = false;
    options.Retry.MaxRetries = 0; // Do not retry an ambiguous create/delete automatically.
    options.Retry.NetworkTimeout = TimeSpan.FromSeconds(12);
    var service = new BlobServiceClient(secret, options);
    if (!Scope.EndpointAllowed(service.Uri, local))
    {
        Output(local ? "Режим --local приймає лише loopback HTTP." :
            "Хмарний режим приймає лише HTTPS endpoint *.blob.core.windows.net.", 31);
        return 2;
    }
    container = service.GetBlobContainerClient("shared-dropzone");
}
catch (Exception)
{
    Output("Не вдалося налаштувати підключення. Перевірте змінну середовища.", 31);
    return 2;
}

using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
var ct = stop.Token;
var name = Scope.BlobName(author);
var filter = Scope.AuthorFilter(author);
var blob = container.GetBlobClient(name);
ETag? createdETag = null;
var result = 0;
var stage = "підготовка";
Output("AZURE BLOB STORAGE LAB  /  IT STEP", 36);
Output(local ? "Режим: Azurite (локальний емулятор; не Azure)" : "Режим: Azure Blob Storage", 33);
Console.WriteLine($"Контейнер: shared-dropzone | Студент: {author}");
Console.WriteLine($"Ціль: {name}");
Console.WriteLine();

try
{
    var files = Directory.CreateTempSubdirectory("azure-blob-lab-");
    var note = Path.Combine(files.FullName, "note.txt");
    var downloaded = Path.Combine(files.FullName, "downloaded", "note.txt");
    Directory.CreateDirectory(Path.GetDirectoryName(downloaded)!);
    var expected = Encoding.UTF8.GetBytes($"IT STEP / Azure Blob Storage Lab\nСтудент: {author}\nНавчальний файл note.txt.\n");
    await File.WriteAllBytesAsync(note, expected, ct);
    Output("[01] Створено локальний note.txt (UTF-8).", 32);

    stage = "відкриття контейнера";
    if (local)
        await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

    stage = "завантаження";
    var uploaded = await blob.UploadAsync(BinaryData.FromBytes(await File.ReadAllBytesAsync(note, ct)),
        new BlobUploadOptions
        {
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            Tags = new Dictionary<string, string> { ["Author"] = author },
            HttpHeaders = new BlobHttpHeaders { ContentType = "text/plain; charset=utf-8" }
        }, ct);
    var etag = uploaded.Value.ETag;
    if (etag == default || etag == ETag.All)
        throw new LabFailure("Сервіс не повернув конкретний ETag; видалення зупинено.");
    createdETag = etag;
    Output($"[02] Завантажено без перезапису (HTTP {uploaded.GetRawResponse().Status}).", 32);

    stage = "читання тегів";
    var tagResponse = await blob.GetTagsAsync(cancellationToken: ct);
    if (!tagResponse.Value.Tags.TryGetValue("Author", out var tagAuthor) || tagAuthor != author)
        throw new LabFailure("Тег Author не збігається. Результат перевірки не зараховано.");
    Output($"[03] Тег підтверджено через Get Blob Tags: Author = {author}.", 32);

    stage = "пошук за тегом";
    Console.WriteLine($"     FindBlobsByTagsAsync: {filter}");
    try
    {
        var found = await FindOwnAsync(container, name, filter, ct);
        if (found)
            Output("[04] Індекс знайшов точний шлях власного файлу.", 32);
        else
        {
            Output("[04] Пошук виконано, але індекс не повернув точний шлях.", 33);
            Output("     Не зараховано. Завантажимо лише вже відомий власний шлях.", 33);
            result = 4;
        }
    }
    catch (RequestFailedException ex) when (local && (ex.Status == 501 || ex.ErrorCode == "APINotImplemented"))
    {
        Output("[04] Цей Azurite не підтримує пошук за тегом. Пошук не перевірено.", 33);
        result = 4;
    }

    stage = "скачування";
    var fetched = await blob.DownloadContentAsync(new BlobDownloadOptions
    {
        Conditions = new BlobRequestConditions { IfMatch = etag }
    }, ct);
    var actual = fetched.Value.Content.ToArray();
    await File.WriteAllBytesAsync(downloaded, actual, ct);
    if (!actual.AsSpan().SequenceEqual(expected))
        throw new LabFailure("Скачаний файл не збігається з оригіналом.");
    Output($"[05] Скачано й перевірено побайтово ({actual.Length} байтів):", 32);
    foreach (var line in Encoding.UTF8.GetString(actual).TrimEnd('\n').Split('\n'))
        Console.WriteLine($"     │ {line}");
}
catch (LabFailure ex)
{
    Output($"Помилка ({stage}): {ex.Message}", 31);
    result = 1;
}
catch (RequestFailedException ex) when (stage == "завантаження" && ex.Status is 409 or 412)
{
    Output("Конфлікт: blob уже існує або захищений. Нічого не перезаписано; видалення пропущено.", 33);
    result = 3;
}
catch (RequestFailedException ex)
{
    Output($"Операція не виконана ({stage}): HTTP {ex.Status}. Перевірте доступ і дозволи.", 31);
    result = 1;
}
catch (OperationCanceledException)
{
    Output($"Операцію скасовано ({stage}).", 33);
    result = 1;
}
catch (Exception)
{
    Output($"Не вдалося завершити етап «{stage}». Деталі підключення приховано.", 31);
    result = 1;
}
finally
{
    if (createdETag is { } owned)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        try
        {
            var deletion = await blob.DeleteAsync(DeleteSnapshotsOption.None,
                new BlobRequestConditions { IfMatch = owned }, cleanup.Token);
            Output($"[06] Видалено тільки blob цього запуску (If-Match, HTTP {deletion.Status}).", 32);
            if ((await blob.ExistsAsync(cleanup.Token)).Value)
                throw new LabFailure("За цим шляхом є blob. Повторного видалення не буде.");
            Output("[07] Перевірка ExistsAsync: false (активний blob відсутній).", 32);
        }
        catch (RequestFailedException ex) when (ex.Status is 409 or 412)
        {
            Output("Видалення зупинено: blob змінений або захищений. Обхід не виконується.", 33);
            result = 1;
        }
        catch (LabFailure ex)
        {
            Output(ex.Message, 31);
            result = 1;
        }
        catch (Exception)
        {
            Output("Не вдалося підтвердити видалення. Інші об'єкти не чіпали.", 31);
            result = 1;
        }
    }
}
Console.WriteLine();
Output(result == 0 ? "ПІДСУМОК: усі 7 кроків пройдено." :
    result == 4 ? "ПІДСУМОК: частково, пошук за тегом не підтверджено." :
    "ПІДСУМОК: сценарій не завершено.", result == 0 ? 36 : 33);
return result;

void Output(string text, int code) => Console.WriteLine(color ? $"\u001b[{code}m{text}\u001b[0m" : text);
static void Help() => Console.WriteLine("Використання: AzureBlobStorageLab --user USERNAME [--local] [--no-color]");

static async Task<bool> FindOwnAsync(BlobContainerClient container, string name, string filter, CancellationToken ct)
{
    // The Azure index can lag behind the upload. A match never supplies the write/delete target.
    for (var attempt = 0; attempt < 6; attempt++)
    {
        await foreach (var match in container.FindBlobsByTagsAsync(filter, ct))
            if (string.Equals(match.BlobName, name, StringComparison.Ordinal))
                return true;
        if (attempt < 5) await Task.Delay(TimeSpan.FromSeconds(2), ct);
    }
    return false;
}

sealed class LabFailure(string message) : Exception(message);
