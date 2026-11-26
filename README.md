# Exile Strip

**RU** | [EN](#english)

Тёмная панель в стиле Path of Exile под оконной игрой: часы, секундомер и трекер валюты [WealthyExile](https://wealthyexile.com).

## Установка

1. Скачайте **ExileStrip.exe** со страницы [Releases](https://github.com/GordeyGS/exile-strip/releases/latest).
2. Запустите его. Программа сама установится в `%LOCALAPPDATA%\Programs\ExileStrip`, сделает ярлыки на рабочем столе и в «Пуске» и сядет в трей.
3. Запустите Path of Exile в режиме **Windowed** (Options → Graphics → Mode). Полоса появится сама и подгонит окно игры.

При первом запуске войдите в WealthyExile через аккаунт PoE в правой части полосы. Это нужно один раз.

Ничего дополнительно ставить не нужно: хватает Windows 10 или 11 и встроенного Microsoft Edge.

## Что умеет

- Сама вписывает окно PoE в экран: вся ширина, высота экрана минус полоса. Игре остаётся не меньше 800 px по высоте, чтобы картинка была чёткой. Учитывает масштаб Windows (DPI), работает и на 4K.
- Закрывает всё под игрой, включая панель задач. Полоса появляется, когда запущена игра, и прячется, когда её закрыли.
- Слева: часы, секундомер (Старт/Пауза, Сброс), «Обновить график», «Скрыть» и ⚙ настройки.
- Справа: страница WealthyExile `/stash` в тёмно-золотой теме. «Обновить график» нажимает на сайте кнопку синхронизации стеша, а не перезагружает страницу.
- **YouTube-плеер** на странице трекера: вставьте ссылку на видео или плейлист, она запомнится (✎ — сменить). Встаёт справа от иконок в карточке Breakdown, если там хватает места, иначе в левую колонку.
- **Музыкальный плеер** под правой кнопкой «Go premium»: показывает, что играет в Windows (Spotify, Яндекс Музыка, YouTube в браузере, сам YouTube-плеер), с обложкой. Кнопки ⏮ ⏯ ⏭, перемотка кликом по полосе. Нужна Windows 10 версии 1809 или новее.

## Настройки

Значок в трее (левый клик) или ⚙ на полосе.

- **Горячие клавиши.** По умолчанию: `Ctrl+Alt+S` показать/скрыть полосу, `Ctrl+Alt+W` секундомер старт/пауза, `Ctrl+Alt+R` сброс, `Ctrl+Alt+U` обновить график. Нажмите на поле и затем сочетание; Backspace очищает.
- **Основные.** Язык (русский/английский), запуск вместе с Windows, показывать полосу только с игрой, ярлык на рабочем столе, YouTube-плеер и музыкальный плеер.
- **О программе.** Версия, ссылки и удаление.

**Обновления.** Программа сама проверяет GitHub при запуске и раз в 6 часов. Когда выходит новая версия, появляется уведомление: нажмите на него, и Exile Strip скачает и поставит обновление сам. Проверить вручную: Настройки → О программе → «Проверить обновления» или меню значка в трее.

**Удаление:** Настройки → О программе → «Удалить Exile Strip», или «Параметры Windows → Приложения».

## Сборка из исходников

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Собирает `dist\ExileStrip.exe` компилятором C#, который есть в любой Windows 10/11 (.NET Framework 4.8). Исходники в `src\`.

## Как это устроено

- WinForms-приложение в трее. Каждые 2 секунды ищет процесс `PathOfExile*`, вписывает его окно над полосой и встаёт под него.
- WealthyExile открывается в отдельном Edge (`--app`, свой профиль в `%LOCALAPPDATA%\ExileStrip\edge`) и встраивается внутрь полосы.
- Кнопки на странице полоса нажимает через порт отладки Edge `9333`, доступный только с этого компьютера. Через него же ставится тёмная тема.
- Настройки: `%LOCALAPPDATA%\ExileStrip\settings.json`. Лог: `%LOCALAPPDATA%\ExileStrip\strip.log`.

---

## English

A dark Path of Exile–style strip under the windowed game: clock, stopwatch and the [WealthyExile](https://wealthyexile.com) currency tracker.

### Install

1. Download **ExileStrip.exe** from [Releases](https://github.com/GordeyGS/exile-strip/releases/latest).
2. Run it. It installs itself to `%LOCALAPPDATA%\Programs\ExileStrip`, creates Desktop and Start menu shortcuts and sits in the tray.
3. Start Path of Exile in **Windowed** mode (Options → Graphics → Mode). The strip appears by itself and fits the game window.

On first launch, sign in to WealthyExile with your PoE account in the right part of the strip. Needed only once.

Nothing else to install: Windows 10 or 11 with the built-in Microsoft Edge is enough.

### Features

- Fits the PoE window to the screen (full width, screen height minus the strip), keeping the game at least 800 px tall so the image stays sharp. DPI-aware, works on 4K.
- Covers everything under the game, including the taskbar. Shows up when the game runs and hides when it closes.
- Left: clock, stopwatch (Start/Pause, Reset), "Refresh chart", "Hide" and ⚙ settings.
- Right: the WealthyExile `/stash` page in a dark gold theme. "Refresh chart" clicks the site's stash sync button instead of reloading the page.
- **YouTube player** on the tracker page: paste a video or playlist link, it is remembered (✎ to change). Sits right of the icons in the Breakdown card when there is room, otherwise in the left column.
- **Music player** under the right "Go premium" button: shows whatever plays in Windows (Spotify, browsers, the YouTube player itself) with cover art, ⏮ ⏯ ⏭ buttons and click-to-seek. Needs Windows 10 1809 or newer.

### Settings

Tray icon (left click) or ⚙ on the strip.

- **Hotkeys.** Defaults: `Ctrl+Alt+S` show/hide strip, `Ctrl+Alt+W` stopwatch start/pause, `Ctrl+Alt+R` reset, `Ctrl+Alt+U` refresh chart. Click a field, then press the keys; Backspace clears.
- **General.** Language (Russian/English), start with Windows, show the strip only with the game, desktop shortcut, YouTube and music players.
- **About.** Version, links and uninstall.

**Updates.** The app checks GitHub on start and every 6 hours. When a new version is out, a notification appears: click it and Exile Strip downloads and installs the update by itself. To check by hand: Settings → About → "Check for updates", or the tray icon menu.

**Uninstall:** Settings → About → "Uninstall Exile Strip", or Windows Settings → Apps.

### Build from source

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Builds `dist\ExileStrip.exe` with the C# compiler that ships with every Windows 10/11 (.NET Framework 4.8). Sources are in `src\`.

---

Неофициальный инструмент, не связан с Grinding Gear Games и WealthyExile и не одобрен ими. Файлы игры не трогает: только двигает её окно и рисует своё рядом.

Unofficial tool, not affiliated with or endorsed by Grinding Gear Games or WealthyExile. It does not touch game files: it only moves the game window and draws its own next to it.
