# Хмарний запуск із контейнером `shared-dropzone`

Хмарний сценарій призначений тільки для **вже створеного** викладачем або власником контейнера `shared-dropzone`. Не створюйте нового Azure-акаунта або контейнера для цього сценарію і не змінюйте політику доступу. Не завантажуйте сторонні або особисті файли. Використовуйте лише дозволений ідентифікатор і демонстраційні дані. Успішний запуск з Azurite не є перевіркою ресурсу викладача.

## Безпечне передавання налаштувань

Отримайте доступ від власника через дозволений приватний канал. Не публікуйте SAS, connection string, ключі акаунта або URL із `sig` навіть у скриншотах, issue, журналі, історії команд чи `.env` у Git. Не просіть повний ключ акаунта, якщо достатньо короткоживучого SAS для контейнера.

Програма читає `AZURE_STORAGE_CONNECTION_STRING`. Якщо власник надав SAS, а не готовий рядок, [формат Microsoft](https://learn.microsoft.com/azure/storage/common/storage-configure-connection-string) такий:

```text
BlobEndpoint=https://<account>.blob.core.windows.net;SharedAccessSignature=<token-without-leading-question-mark>
```

Це лише шаблон: endpoint має бути HTTPS-адресою **Blob-сервісу** акаунта, без `/shared-dropzone` у шляху. SAS залишається тим самим, що видано для контейнера; не редагуйте його дозволи, дату чи підпис. Не записуйте підставлене значення в репозиторій.

Запуск у PowerShell 5.1/7 з кореня проєкту (введене значення не друкується):

```powershell
$secret = Read-Host 'Azure Storage connection string' -AsSecureString
try {
    $env:AZURE_STORAGE_CONNECTION_STRING = [System.Net.NetworkCredential]::new('', $secret).Password
    dotnet run --project src/AzureBlobStorageLab -- --user Ewwwgg
}
finally {
    Remove-Item Env:AZURE_STORAGE_CONNECTION_STRING -ErrorAction SilentlyContinue
    Remove-Variable secret -ErrorAction SilentlyContinue
}
```

Використовуйте окремий тимчасовий процес PowerShell. Значення змінної середовища потрібне дочірньому процесу як звичайний рядок; не показуйте його й не вмикайте трасування команд. Для локальної демонстрації використовуйте окремий запуск `--local` з Azurite, а не викладацький рядок. Тільки локальний режим може створити навчальний контейнер в емуляторі.

## Які дозволи має надати власник

Рекомендація Microsoft: якщо це дозволено організацією, власник видає **user delegation SAS** (Microsoft Entra) на конкретний контейнер `shared-dropzone`, тільки HTTPS, на короткий термін. Service SAS також можливий, якщо для акаунта дозволено Shared Key. Не потрібно видавати account SAS або роль власника учневі.

| Дозвіл SAS | Для чого потрібен |
|---|---|
| `r` (Read) | Завантаження вмісту назад та читання властивостей конкретного blob. |
| `c` (Create) | Створення нового Block Blob; для `Put Blob` новий blob також дозволяє `w`. |
| `w` (Write) | Запис у blob; потрібен для перезапису й інших операцій запису, якщо вони дозволені сценарієм. Сам застосунок не повинен перезаписувати чужі blobs. |
| `d` (Delete) | Видалення **власного** створеного для вправи blob. Не потрібні видалення версій або permanent delete. |
| `t` (Tags) | Встановлення та читання індексних тегів blob. Звичайні `r` і `w` цього дозволу не заміняють. |
| `f` (Filter) | Пошук за індексними тегами в контейнері. `l` цього права не дає. |
| `l` (List), лише якщо потрібно | Додавайте тільки якщо окремо погоджено звичайний список blobs. Для пошуку через `FindBlobsByTags` не потрібен. |

Джерела: [Create a service SAS](https://learn.microsoft.com/rest/api/storageservices/create-service-sas), [Create a user delegation SAS](https://learn.microsoft.com/rest/api/storageservices/create-user-delegation-sas), [Put Blob](https://learn.microsoft.com/rest/api/storageservices/put-blob), [дозволи тегів і пошуку](https://learn.microsoft.com/azure/storage/blobs/storage-manage-find-blobs), [BlobContainerSasPermissions](https://learn.microsoft.com/dotnet/api/azure.storage.sas.blobcontainersaspermissions). Власник позначає дозволи в Azure Portal або формує SAS через офіційний інструмент: символи в таблиці пояснюють можливості, а не є інструкцією підробляти або дописувати токен.

Префікс і тег користувача в навчальній вправі не є межею Azure RBAC. SAS рівня контейнера з `w`/`d` може поширюватися на інші blobs у ньому. Не надсилайте такий SAS у загальний чат; не запускайте очищення «всього з префіксом» або видалення контейнера. Якщо власник не дозволив видалення, не підвищуйте дозволи самостійно.

## Пошук індексних тегів

Потрібен саме [`.NET BlobContainerClient.FindBlobsByTagsAsync`](https://learn.microsoft.com/dotnet/api/azure.storage.blobs.blobcontainerclient.findblobsbytagsasync) для контейнера, а не метод рівня `BlobServiceClient`. В [Azure REST](https://learn.microsoft.com/rest/api/storageservices/find-blobs-by-tags-container) це `GET /shared-dropzone?restype=container&comp=blobs&where=…` (API від 2021-04-10). Для service SAS чи user delegation SAS на контейнер потрібен `f`; додавання `@container` до акаунтного пошуку саме по собі не робить операцію контейнерною. Використовуйте акаунт без hierarchical namespace, якщо потрібен індексний пошук.

Ключ індексного тегу береться в подвійні лапки, а значення — в одинарні, наприклад `"Author" = 'Ewwwgg'` для ключа `Author`. Підставляйте лише валідувані ідентифікатори; ключі й значення чутливі до регістру та порівнюються як рядки. Не передавайте довільні вирази або секрети як значення тегів.

`Get Blob Tags` читає теги конкретного blob незалежно від вторинного індексу. `Find Blobs by Tags` використовує індекс з eventual consistency: відразу після запису тегів результат може бути порожнім, навіть якщо теги читаються напряму. Після короткої затримки повторіть пошук обмежену кількість разів. Не оголошуйте порожній результат доказом помилки запису або підставою для видалення. Емулятор і Azure можуть поводитися по-різному; вкажіть, де реально виконувалась перевірка.

## Вартість і діагностика

Azure може нараховувати оплату за зберігання, операції читання/запису, індексні теги, пошук та передачу даних. Ціна залежить від регіону й рівня: перевіряйте [Azure Blob Storage Pricing](https://azure.microsoft.com/pricing/details/storage/blobs/). Кожен повтор і кожна сторінка результатів можуть утворювати окремі транзакції; Microsoft описує облік пошукових транзакцій також залежно від кількості умов виразу. За потреби зупиніться після одного тестового blob і повідомте власникові результати, не запускаючи масові операції.

Якщо отримали **403**, звірте термін дії SAS, область контейнера, HTTPS, мережеві обмеження і дозвіл для конкретної операції. **404** для контейнера в хмарному режимі означає, що треба перевірити endpoint/назву з власником, а не створити контейнер самостійно. Скриншот повинен показувати тільки дію, безпечний результат або код помилки, без повного URL і секретів. Непроведений хмарний тест позначайте «не перевірено».
