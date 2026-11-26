# Exile Strip

**RU** | [EN](#english)

Тёмная панель в стиле Path of Exile под оконной игрой: часы, секундомер и трекер валюты [WealthyExile](https://wealthyexile.com).

- Сама вписывает окно PoE в экран: вся ширина, высота экрана минус полоса. Убирает заголовок окна. Учитывает масштаб Windows (DPI).
- Закрывает всё пространство под игрой, включая панель задач.
- Слева: часы, секундомер (Старт/Пауза, Сброс), «Обновить график», «Закрыть» и переключатель языка **RU/EN**.
- Справа: встроенная страница WealthyExile `/stash` в тёмно-золотой теме. «Обновить график» нажимает на сайте кнопку синхронизации стеша (Sync stash), а не перезагружает страницу.

## Требования

- Windows 10 или 11
- Microsoft Edge (стоит в Windows 10/11 по умолчанию)
- Path of Exile в режиме **Windowed** (Options → Graphics → Mode). Размер окна выставлять не нужно, полоса подгонит его сама.

## Установка

**Вариант 1.** Скачайте репозиторий (**Code → Download ZIP**), распакуйте и дважды кликните `install.cmd`.

**Вариант 2.** Одна команда в PowerShell (скачает всё с GitHub):

```powershell
irm https://raw.githubusercontent.com/GordeyGS/exile-strip/main/install.ps1 -OutFile $env:TEMP\exile-strip-install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File $env:TEMP\exile-strip-install.ps1
```

Установщик спросит язык, поставит программу в `%LOCALAPPDATA%\Programs\ExileStrip`, сделает ярлыки **Exile Strip** на рабочем столе и в меню «Пуск» и предложит запустить.

При первом запуске войдите в WealthyExile через аккаунт PoE в правой части полосы. Это нужно один раз: вход хранится в отдельном профиле Edge.

**Удаление:** `uninstall.cmd` в папке программы.

Закрыть полосу: кнопка **Закрыть** или **Esc**. Панель задач открывается клавишей **Win**.

## Как это устроено

- `exile-strip.vbs` запускает `exile-strip.ps1` без окна консоли.
- `exile-strip.ps1` — окно WinForms. Каждые 2 секунды находит окно игры по процессу `PathOfExile*`, вписывает его над полосой и встаёт под него. Если игра в режиме Fullscreen и размер не меняется, полоса подскажет включить Windowed.
- WealthyExile открывается в отдельном Edge (`--app`, свой профиль в `%LOCALAPPDATA%\ExileStrip\edge`) и встраивается внутрь полосы.
- Кнопки на странице полоса нажимает через порт отладки Edge `9333`, он доступен только с этого компьютера. Через него же на страницу ставится тёмная тема.
- Настройки (язык): `%LOCALAPPDATA%\ExileStrip\settings.json`. Лог: `%LOCALAPPDATA%\ExileStrip\strip.log`.

---

## English

A dark Path of Exile–style strip under the windowed game: clock, stopwatch and the [WealthyExile](https://wealthyexile.com) currency tracker.

- Fits the PoE window to the screen by itself (full width, screen height minus the strip) and removes its title bar. DPI-aware.
- Covers the whole area under the game, including the taskbar.
- Left: clock, stopwatch (Start/Pause, Reset), "Refresh chart", "Close" and an **RU/EN** language switch.
- Right: the embedded WealthyExile `/stash` page in a dark gold theme. "Refresh chart" clicks the site's **Sync stash** button instead of reloading the page.

### Requirements

- Windows 10 or 11
- Microsoft Edge (preinstalled on Windows 10/11)
- Path of Exile in **Windowed** mode (Options → Graphics → Mode). No need to set the window size: the strip fits it.

### Install

**Option 1.** Download the repo (**Code → Download ZIP**), unzip, double-click `install.cmd`.

**Option 2.** One PowerShell command (downloads from GitHub):

```powershell
irm https://raw.githubusercontent.com/GordeyGS/exile-strip/main/install.ps1 -OutFile $env:TEMP\exile-strip-install.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File $env:TEMP\exile-strip-install.ps1
```

The installer asks for the language, installs to `%LOCALAPPDATA%\Programs\ExileStrip`, creates **Exile Strip** shortcuts on the Desktop and in the Start menu, and offers to launch it.

On first launch, sign in to WealthyExile with your PoE account in the right part of the strip. This is needed only once: the login is kept in a separate Edge profile.

**Uninstall:** `uninstall.cmd` in the program folder.

Close the strip with the **Close** button or **Esc**. The **Win** key opens the taskbar.

---

Неофициальный инструмент, не связан с Grinding Gear Games и WealthyExile и не одобрен ими. Файлы игры не трогает: только двигает её окно и рисует своё рядом.

Unofficial tool, not affiliated with or endorsed by Grinding Gear Games or WealthyExile. It does not touch game files: it only moves the game window and draws its own next to it.
