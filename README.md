# Length

Утилита для Windows, которая регулирует яркость внешнего HDMI-монитора через значок на панели задач.

## Скачать

**[Скачать установщик для Windows](https://github.com/moneyken-contact/Length/releases/latest/download/Length-Setup.exe)**

Запустите `Length-Setup.exe` и нажмите «Установить». Права администратора не нужны. После установки Length можно открыть из меню «Пуск». Чтобы удалить приложение, найдите Length в разделе «Установленные приложения» в параметрах Windows.

Для обновления закройте Length через пункт «Выход» в меню значка в области уведомлений, затем запустите новый установщик.

Для запуска без установки скачайте и откройте [Length.exe](https://github.com/moneyken-contact/Length/releases/latest/download/Length.exe). Все версии доступны на странице [Releases](https://github.com/moneyken-contact/Length/releases).

Файлы выпуска не имеют цифровой подписи, поэтому Windows может показать предупреждение SmartScreen.

## Как пользоваться

- Подключите внешний монитор по HDMI и включите DDC/CI в меню самого монитора.
- Запустите Length и передвиньте ползунок. Чтобы снова открыть ползунок, нажмите значок Length в области уведомлений.
- Ниже 25% Length дополнительно затемняет изображение программно, когда монитор уже достиг минимальной аппаратной яркости.
- Если экраны дублируются, нажмите `Win + P` и выберите «Расширить».

Требуется Windows 10 версии 1809 или новее либо Windows 11 и внешний HDMI-монитор с поддержкой DDC/CI.

## Сборка

На 64-разрядной Windows команда `./Build.ps1` собирает `Length.exe` штатным компилятором .NET Framework.

Для сборки установщика нужен [Inno Setup 6](https://jrsoftware.org/inno-setup/downloads). Если `ISCC.exe` доступен в `PATH`, запустите `./Build-Release.ps1`. Иначе передайте путь к компилятору.

```powershell
./Build-Release.ps1 -InnoCompiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Готовые `Length-Setup.exe` и `Length.exe` появятся в папке `dist`.
