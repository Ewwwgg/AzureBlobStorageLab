using System.Diagnostics;
using System.Text;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

Console.OutputEncoding = new UTF8Encoding(false);
try
{
    await RunChecks(args);
    return 0;
}
catch (Exception e) when (e is RequestFailedException or FormatException or ArgumentException)
{
    Console.Error.WriteLine("Перевірка Azurite не пройшла; параметри підключення приховано.");
    return 1;
}

static async Task RunChecks(string[] args)
{
    Check(args.Length == 1 && File.Exists(args[0]), "Передайте шлях до зібраного DLL застосунку.");
    var cs = Environment.GetEnvironmentVariable("AZURE_STORAGE_CONNECTION_STRING");
    Check(!string.IsNullOrWhiteSpace(cs), "Для тестів потрібна локальна змінна підключення.");
    var svc = new BlobServiceClient(cs);
    Check(Scope.EndpointAllowed(svc.Uri, local: true), "Тести дозволені лише в локальному Azurite.");
    var container = svc.GetBlobContainerClient("shared-dropzone");
    await container.CreateIfNotExistsAsync(PublicAccessType.None);

    Check(Scope.BlobName("Student-12_") == "archive/Student-12_/note.txt", "Побудова шляху");
    Check(Scope.AuthorFilter("Student-12_") == "\"Author\" = 'Student-12_'", "Формування SQL-фільтра");
    foreach (var invalid in new[] { "", "../other", "user/name", "x' OR '1'='1", "x\n", "Ж", new string('a', 65) })
        Check(!Scope.IsValid(invalid), "Перевірка некоректного ідентифікатора");
    Check(!Scope.EndpointAllowed(new Uri("https://contoso.blob.core.windows.net"), true), "Блокування Azure у --local");
    var badUser = await Launch("../other");
    Check(badUser.Code == 2 && !badUser.Text.Contains("Ціль:"), "Блокування чужого шляху до запитів");
    var noConfig = await Launch("NoConfig", clearEnv: true);
    Check(noConfig.Code == 2 && noConfig.Text.Contains("AZURE_STORAGE_CONNECTION_STRING"), "Відсутня конфігурація");
    Console.WriteLine("PASS  Формування фільтра; валідація шляху, режиму й конфігурації.");

    var run = Guid.NewGuid().ToString("N")[..10];
    var student = "Lab" + run;
    var foreign = container.GetBlobClient($"archive/A-neighbor-{run}/note.txt");
    var foreignContent = "Недоторканний сусідній blob";
    var foreignETag = await Create(foreign, foreignContent, student);
    var owned = container.GetBlobClient(Scope.BlobName(student));
    var success = await Launch(student);
    Check(success.Code == 0, "Сім кроків проти Azurite");
    Check(success.Text.Contains($"Author = {student}") && success.Text.Contains("[04] Індекс знайшов")
        && success.Text.Contains("перевірено побайтово") && success.Text.Contains("ExistsAsync: false"), "Кроки CLI");
    Check(!(await owned.ExistsAsync()).Value, "Власний blob видалено");
    Check((await foreign.GetPropertiesAsync()).Value.ETag == foreignETag &&
          (await foreign.DownloadContentAsync()).Value.Content.ToString() == foreignContent &&
          (await foreign.GetTagsAsync()).Value.Tags["Author"] == student, "Сусідній blob із тим самим Author не змінено");
    Console.WriteLine("PASS  Знайдено свій точний шлях; сусідній blob з тим самим Author збережено.");

    var collisionText = "Чужий вміст на вже зайнятому шляху";
    var collisionTag = "Original-" + run;
    var occupiedETag = await Create(owned, collisionText, collisionTag);
    var collision = await Launch(student);
    Check(collision.Code == 3 && collision.Text.Contains("видалення пропущено")
        && !collision.Text.Contains("[06]"), "Відмова на зайнятому шляху");
    Check((await owned.GetPropertiesAsync()).Value.ETag == occupiedETag &&
          (await owned.DownloadContentAsync()).Value.Content.ToString() == collisionText &&
          (await owned.GetTagsAsync()).Value.Tags["Author"] == collisionTag, "Існуючий blob і тег збережено");
    Console.WriteLine("PASS  Зайнятий шлях: вміст, ETag і тег залишилися незмінними.");

    // Fixture controlled by this test only; prove the service rejects stale conditional deletion.
    await owned.SetMetadataAsync(new Dictionary<string, string> { ["Changed"] = "true" });
    try
    {
        await owned.DeleteAsync(DeleteSnapshotsOption.None, new BlobRequestConditions { IfMatch = occupiedETag });
        throw new InvalidOperationException("Очікувався HTTP 412.");
    }
    catch (RequestFailedException ex) when (ex.Status == 412) { }
    Check((await owned.ExistsAsync()).Value, "Захист від видалення за старим ETag");
    Check((await container.ExistsAsync()).Value, "Контейнер залишився");
    Console.WriteLine("PASS  Неактуальний ETag: HTTP 412, blob збережено; контейнер існує.");

    // Remove the two test-created fixtures only; no container deletion.
    await foreign.DeleteAsync(DeleteSnapshotsOption.None, new BlobRequestConditions { IfMatch = foreignETag });
    var current = (await owned.GetPropertiesAsync()).Value.ETag;
    await owned.DeleteAsync(DeleteSnapshotsOption.None, new BlobRequestConditions { IfMatch = current });
    Console.WriteLine("Усі перевірки пройдено.");

    async Task<(int Code, string Text)> Launch(string user, bool clearEnv = false)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };
        foreach (var a in new[] { Path.GetFullPath(args[0]), "--local", "--no-color", "--user", user }) psi.ArgumentList.Add(a);
        if (clearEnv) psi.Environment.Remove("AZURE_STORAGE_CONNECTION_STRING");
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEndAsync();
        var errors = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, (await output) + (await errors));
    }
}

static async Task<ETag> Create(BlobClient blob, string content, string author)
    => (await blob.UploadAsync(BinaryData.FromString(content), new BlobUploadOptions
    {
        Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
        Tags = new Dictionary<string, string> { ["Author"] = author }
    })).Value.ETag;

static void Check(bool condition, string hint)
{
    if (!condition) throw new InvalidOperationException(hint);
}
