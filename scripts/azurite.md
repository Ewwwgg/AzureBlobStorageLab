# Локальна перевірка з Azurite

Потрібні Node.js 24 з npm та .NET 8 SDK. Робота відбувається в локальному емуляторі, без підписки Azure та ключів викладача. Запускайте обидва термінали з кореня репозиторію.

## Термінал 1: емулятор

У PowerShell або Bash:

```sh
mkdir .azurite
npx --yes --package=azurite@3.38.0 azurite-blob --blobHost 127.0.0.1 --blobPort 10000 --disableTelemetry --location .azurite
```

Якщо папка вже є, пропустіть `mkdir`. Дочекайтеся `successfully listens on http://127.0.0.1:10000`. Залиште цей термінал відкритим.

## Термінал 2: застосунок

PowerShell:

```powershell
$env:AZURE_STORAGE_CONNECTION_STRING = 'UseDevelopmentStorage=true'
dotnet run --project src/AzureBlobStorageLab -- --local --user Ewwwgg
Remove-Item Env:AZURE_STORAGE_CONNECTION_STRING
```

Bash:

```bash
AZURE_STORAGE_CONNECTION_STRING='UseDevelopmentStorage=true' \
  dotnet run --project src/AzureBlobStorageLab -- --local --user Ewwwgg
```

Підставте свій ідентифікатор замість `Ewwwgg`. Для зупинки емулятора натисніть Ctrl+C в першому терміналі. У цьому режимі застосунок може створити навчальний контейнер у `.azurite`; каталог даних уже виключено з Git.

**Перевірено в Azurite 3.38.0:** завантаження з тегами, окремий запит Get Blob Tags, пошук за тегами на рівні контейнера й облікового запису. В емуляторі індекс повернув щойно змінений тег одразу; це не означає, що хмарний індекс оновиться миттєво. Пошук може повертати лише теги, що відповідають виразу; для повного набору тегів використовується Get Blob Tags.

[Azurite на npm](https://www.npmjs.com/package/azurite) · [Журнал змін Azurite](https://github.com/Azure/Azurite/blob/main/ChangeLog.md)
