# Crypto Kakadu KeePass Plugin

Плагин KeePass 2 для импорта и экспорта файлов резервных копий Crypto Kakadu
в формате `.kkd`.

Плагин предназначен для KeePass 2 на .NET Framework 4.8 и создаёт файлы,
совместимые с оригинальным форматом резервных копий Crypto Kakadu Manager.

## Возможности

- Экспорт ветки групп KeePass в файл Crypto Kakadu `.kkd`.
- Экспорт всей базы KeePass, если в дереве выбран корень базы.
- Импорт файла Crypto Kakadu `.kkd` в KeePass.
- Загрузка ветки KeePass напрямую в устройство Crypto Kakadu.
- Чтение базы напрямую из устройства Crypto Kakadu в KeePass.
- Автоматическое определение COM-порта устройства.
- Импортированные данные помещаются в новую папку KeePass с именем вида:

```text
KKD import 2026-06-22 03-30-00
```

- Существующие группы и записи KeePass при импорте не перезаписываются.

## Установка

1. Закройте KeePass.
2. Скопируйте файл:

```text
CryptoKakaduKeePassPlugin.dll
```

в папку плагинов KeePass, обычно:

```text
C:\Program Files (x86)\KeePass Password Safe 2\Plugins
```

или, для portable-версии KeePass:

```text
<папка KeePass>\Plugins
```

3. Запустите KeePass.
4. Откройте `Сервис -> Плагины` и убедитесь, что в списке есть
   `CryptoKakaduKeePassPlugin`.
5. Команды плагина доступны в меню:

```text
Сервис -> Crypto Kakadu
```

## Экспорт в KKD

1. Откройте базу KeePass.
2. Выберите группу в дереве слева.
3. Выполните команду:

```text
Сервис -> Crypto Kakadu -> Export KKD
```

4. Введите пароль/PIN для создаваемого `.kkd` файла.
5. Выберите место сохранения файла.

Область экспорта:

- Если выбран корень базы KeePass, экспортируется вся база.
- Если выбрана обычная группа, экспортируется только эта ветка.
- Выбранная группа становится верхней экспортируемой папкой под синтетической
  корневой папкой Crypto Kakadu.

## Импорт из KKD

1. Откройте базу KeePass, в которую нужно импортировать данные.
2. Выполните команду:

```text
Сервис -> Crypto Kakadu -> Import KKD
```

3. Выберите `.kkd` файл.
4. Введите пароль/PIN, которым был зашифрован этот файл.
5. Плагин создаст новую папку в корне KeePass и импортирует туда все группы и
   записи.

Импорт не объединяет данные по именам и не перезаписывает существующие записи.

## Экспорт в устройство

1. Подключите устройство Crypto Kakadu по USB.
2. Откройте базу KeePass.
3. Выберите ветку KeePass для загрузки. Если выбрать корень KeePass, будет
   загружена вся база.
4. Выполните команду:

```text
Сервис -> Crypto Kakadu -> Export to Device
```

5. Введите новый 4-символьный sync PIN устройства.
6. Подтвердите предупреждение о перезаписи.

Плагин определяет COM-порт автоматически: отправляет на порты команду `cWAY` и
ищет ответ `PhiPass`.

Внимание: загрузка в устройство перезаписывает базу, которая сейчас хранится на
устройстве.

Строки устройства используют фиксированные поля CP1251 с ограничением 48 байт.
Записи с пустым полем login не загружаются напрямую в устройство, потому что
такую строку формат устройства может принять за группу.

## Импорт из устройства

1. Подключите устройство Crypto Kakadu по USB.
2. Откройте базу KeePass, в которую нужно импортировать данные.
3. Выполните команду:

```text
Сервис -> Crypto Kakadu -> Import from Device
```

4. Введите текущий 4-символьный sync PIN устройства.
5. Плагин автоматически найдёт COM-порт, прочитает строки устройства и
   импортирует данные в новую папку KeePass с именем `KKD import ...`.

Существующие группы и записи KeePass не перезаписываются.

## Совместимость KKD

Формат `.kkd`, используемый плагином, соответствует оригинальному Java-приложению
Crypto Kakadu Manager:

- AES-256
- режим ECB
- padding PKCS#5/PKCS#7
- ключ = `SHA-256(UTF-8(PIN))`
- сырой AES ciphertext без заголовка, IV и соли

Расшифрованный JSON использует структуру Crypto Kakadu:

```json
{"records":[],"groups":[{"id":1,"pid":0,"name":"Корневая папка"}]}
```

В каждую экспортируемую запись обязательно добавляются поля символов:

```json
"loginSymbol":"NONE","passwordSymbol":"NONE","urlSymbol":"NONE"
```

Эти поля нужны для надёжного открытия файла в оригинальном Crypto Kakadu
Manager.

## Сборка из исходников

Минимальный проект с исходниками находится в папке:

```text
Source\
```

Сборка Release:

```powershell
dotnet build Source\CryptoKakaduKeePassPlugin.csproj -c Release
```

Проект ожидает, что KeePass 2 установлен по пути:

```text
C:\Program Files (x86)\KeePass Password Safe 2\KeePass.exe
```

Если KeePass установлен в другое место, измените hint path ссылки `KeePass` в
файле `Source\CryptoKakaduKeePassPlugin.csproj`.

## Файлы

```text
CryptoKakaduKeePassPlugin.dll        Готовая DLL плагина
Source\CryptoKakaduPlugin.cs         Исходный код плагина
Source\CryptoKakaduKeePassPlugin.csproj
Source\Properties\AssemblyInfo.cs
```

## Автор

Anton Kovalev

Версия: 1.0.0.0


## Лицензия

Программу можно использовать, копировать и модифицировать только в некоммерческих целях при обязательном указании авторства.

Коммерческое использование, продажа, платное распространение или включение в коммерческие продукты и сервисы запрещены без явного письменного разрешения автора.

Указание авторства должно включать:

```text
Copyright (C) CheshirCa 2026
https://t.me/cheshircanest
```



---

# Crypto Kakadu KeePass Plugin

KeePass 2 plugin for importing and exporting Crypto Kakadu `.kkd` backup files.

The plugin is intended for KeePass 2 on .NET Framework 4.8 and creates files
compatible with the original Crypto Kakadu Manager backup format.

## Features

- Export a KeePass group branch to a Crypto Kakadu `.kkd` file.
- Export the whole KeePass database when the KeePass root group is selected.
- Import a Crypto Kakadu `.kkd` file into KeePass.
- Upload a KeePass group branch directly to a Crypto Kakadu device.
- Read a Crypto Kakadu device directly into KeePass.
- Detect the device COM port automatically.
- Imported data is placed into a new KeePass folder named like:

```text
KKD import 2026-06-22 03-30-00
```

- Existing KeePass groups and entries are not overwritten during import.

## Installation

1. Close KeePass.
2. Copy this file:

```text
CryptoKakaduKeePassPlugin.dll
```

to the KeePass plugins directory, usually:

```text
C:\Program Files (x86)\KeePass Password Safe 2\Plugins
```

or, for a portable KeePass installation:

```text
<KeePass folder>\Plugins
```

3. Start KeePass.
4. Open `Tools -> Plugins` and check that `CryptoKakaduKeePassPlugin` is listed.
5. The plugin commands are available in:

```text
Tools -> Crypto Kakadu
```

## Exporting to KKD

1. Open the KeePass database.
2. Select a group in the left tree.
3. Run:

```text
Tools -> Crypto Kakadu -> Export KKD
```

4. Enter the password/PIN for the exported `.kkd` file.
5. Choose where to save the file.

Export scope:

- If the KeePass root group is selected, the whole database is exported.
- If a normal group is selected, only that group branch is exported.
- The selected group becomes the top exported folder under the synthetic Crypto
  Kakadu root folder.

## Importing from KKD

1. Open the KeePass database where the data should be imported.
2. Run:

```text
Tools -> Crypto Kakadu -> Import KKD
```

3. Select a `.kkd` file.
4. Enter the password/PIN used to encrypt that file.
5. The plugin creates a new folder in the KeePass root and imports all groups
   and entries there.

The import does not merge by name and does not overwrite existing entries.

## Exporting to Device

1. Connect the Crypto Kakadu device by USB.
2. Open the KeePass database.
3. Select the KeePass group branch to upload. Select the KeePass root group to
   upload the whole database.
4. Run:

```text
Tools -> Crypto Kakadu -> Export to Device
```

5. Enter the new 4-character device sync PIN.
6. Confirm the overwrite warning.

The plugin detects the COM port automatically by probing COM ports with the
`cWAY` command and looking for the `PhiPass` response.

Warning: uploading to the device overwrites the database stored on the device.

Device rows use CP1251 fixed fields with a 48-byte limit. Records with an empty
login field are rejected during device upload because the device row format can
otherwise be misread as a group row.

## Importing from Device

1. Connect the Crypto Kakadu device by USB.
2. Open the KeePass database where the data should be imported.
3. Run:

```text
Tools -> Crypto Kakadu -> Import from Device
```

4. Enter the current 4-character device sync PIN.
5. The plugin detects the COM port automatically, reads all device rows, and
   imports them into a new KeePass folder named `KKD import ...`.

Existing KeePass groups and entries are not overwritten.

## KKD Compatibility Notes

The `.kkd` format used by this plugin matches the original Java Crypto Kakadu
Manager format:

- AES-256
- ECB mode
- PKCS#5/PKCS#7 padding
- key = `SHA-256(UTF-8(PIN))`
- raw AES ciphertext, no header, no IV, no salt

The decrypted JSON uses the Crypto Kakadu structure:

```json
{"records":[],"groups":[{"id":1,"pid":0,"name":"Корневая папка"}]}
```

Every exported record includes the mandatory symbol fields:

```json
"loginSymbol":"NONE","passwordSymbol":"NONE","urlSymbol":"NONE"
```

These fields are required for reliable loading in the original Crypto Kakadu
Manager.

## Building from Source

The minimal source project is in:

```text
Source\
```

Build Release:

```powershell
dotnet build Source\CryptoKakaduKeePassPlugin.csproj -c Release
```

The project expects KeePass 2 to be installed at:

```text
C:\Program Files (x86)\KeePass Password Safe 2\KeePass.exe
```

If KeePass is installed elsewhere, edit the `KeePass` reference hint path in
`Source\CryptoKakaduKeePassPlugin.csproj`.

## Files

```text
CryptoKakaduKeePassPlugin.dll        Ready-to-use plugin DLL
Source\CryptoKakaduPlugin.cs         Plugin source code
Source\CryptoKakaduKeePassPlugin.csproj
Source\Properties\AssemblyInfo.cs
```

## Author

Anton Kovalev

Version: 1.0.0.0


## License

### Non-Commercial License

Copyright (C) CheshirCa 2026

https://t.me/cheshircanest

This software may be used, copied, modified, and distributed only for non-commercial purposes, provided that proper attribution is preserved.

The following activities are prohibited without explicit written permission from the author:

* commercial use of the software;
* selling the software or modified versions;
* including the software in commercial products or services;
* paid distribution of source code or binaries.

Any redistribution or modification must preserve the following attribution:

```text
Copyright (C) CheshirCa 2026
https://t.me/cheshircanest
```

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. THE AUTHOR SHALL NOT BE LIABLE FOR ANY DAMAGES ARISING FROM THE USE OF THIS SOFTWARE.
