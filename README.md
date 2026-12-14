# Ledge

A drag-and-drop shelf for macOS and Windows. Drag a file to the left edge of the screen and
a glass card slides out: drop anything onto it, then drag it out wherever you
need it later. Like Yoink, only homemade and free.

[По-русски ↓](#по-русски)

## Features

- **Appears when the cursor touches the screen edge** — with a plain mouse move
  or while dragging. Nothing else stays on screen.
- **Put it anywhere.** Drag the bar at the top and the shelf snaps to the
  nearest screen edge (left, right, top or bottom), keeping the same offset.
  Wherever you put it is where it's summoned from. If your hand goes to the old
  spot out of habit, just a sliver of the shelf peeks out from the right edge
  and wiggles — "I'm over here". Move towards it and it unfolds.
- **Takes everything**: files and folders from Finder, images from websites,
  text, links. Non-files are saved to the shelf's own folder: image → `.png`,
  link → `.webloc`, text → `.txt`.
- **Real file previews** via QuickLook. Click a file for a quick preview next to
  the shelf, like Space in Finder. Click again to close it.
- **Dragging out**: drag a row to take one file; drag the "Shelf" title to take
  everything at once. Double-click opens a file.
- **Keep After Dragging Out** — a menu toggle, on by default. An item stays on
  the shelf even after you drag it out, so you can drop the same image in
  several places in a row. Turn it off and the shelf works like a shelf again:
  take it and it's gone. One exception: if the receiving app moved the file
  instead of copying it, the row is removed anyway — the original is gone and
  there would be nothing to show.
- **Screenshots and screen recordings** (⌘⇧3 / ⌘⇧4 / ⌘⇧5) land straight on the
  shelf instead of the desktop. The floating thumbnail in the corner is turned
  off so a capture shows up instantly rather than after a few seconds. On
  macOS 27, keyboard screenshots ignore the folder setting and still land on
  the desktop — the shelf picks them up from there by the "screenshot" tag
  macOS puts on them. Other files on the desktop, old screenshots and things
  you dragged from the shelf to the desktop yourself are left alone.
- **Clipboard**: everything you copy lands on the shelf too — text, images,
  SVG, files, links, video. Copied SVG code is saved as `.svg`, not as text.
  Content from password managers is ignored.
- Native macOS 26 look: Liquid Glass, light and dark themes, system accent
  color.

## Extended Mode

A toggle in the menu bar menu. The shelf stays a shelf — a narrow card at the
edge for dragging files to. Extended Mode gives it a second form: a wide
**strip of cards** along the same edge, with clipboard history, search and
stacks. Open it with ⌘⇧V, the expand button in the shelf header, or the menu
item.

- **Cards instead of rows.** An image shows the image, text shows its first
  lines, a link shows its address. The bottom of a card shows its size
  (`442 chars`, `2400 × 2400`, `1.2 MB`) and when it arrived. The header shows
  which app it came from, with that app's icon.
- **Stacks.** A named pile of items with its own color. The color shows as a
  **spine** on the left edge of the card — items stand on the shelf spine out.
  Drop a card onto a stack's spine and it goes in; you can drop a file straight
  from Finder too. History never pushes an item out of a stack: it stays until
  you remove it.
- **Search** by name, content, kind and source app — just start typing.
  Filter by kind (text, images, links, files) is in the "…" menu.
- **Paste where you were working.** ↩ puts the item on the clipboard and
  presses ⌘V for you in the app that was in front. macOS will ask for
  Accessibility access for this — without it the item just goes to the
  clipboard.
- **Longer history.** In normal mode the clipboard keeps 25 entries, in
  Extended Mode 200. Things you brought in by hand or put into stacks don't
  count.

The strip goes wherever the shelf is docked. At the left and right edges it's a
two-row column that grows with its content; at the top and bottom it's a
full-width strip.

### Shortcuts

| Key | Action |
|---|---|
| ⌘⇧V | open and close the strip |
| ← → ↑ ↓ | move between cards |
| ⇧ + arrows, ⌘-click | select several |
| ↩ | paste where you were working |
| ⇧↩ | paste as plain text |
| ⌘1 … ⌘9 | paste card by number (numbers appear while you hold ⌘) |
| ⌘C | copy |
| Space | open preview |
| ⌘O | open file or link |
| ⌘E | mark up image |
| ⌫ | remove from shelf |
| ⌘F | search |
| ⌘← ⌘→ | between stacks |
| ⌘⇧N | new stack |
| Esc | close |

The cheat sheet lives in the "…" menu → "Shortcuts".

## Image markup

Hover over an image on the shelf and a pencil appears — it opens the markup
window:

- **arrow**, **box**, **pen** — point at what matters;
- **blur** — big squares instead of the content. Not a real blur: the pixels
  are gone for good and can't be recovered;
- five colors and three line widths. Width is relative to the image size, so a
  line doesn't come out hair-thin on a large screenshot.

Keys: `1`–`4` — tools, `⌘Z` — undo, `⌘C` — copy the marked-up image, `⌘S` —
save over the file, `Esc` — close.

Strokes are stored in the image's own coordinates, so nothing shifts with the
window's zoom when you save. The shelf doesn't pick up what you copy from the
markup window — otherwise a copy of the image you just marked up would appear
on it right away.

## Install

| System | Download |
|---|---|
| **macOS 15 or later** | [**Ledge.zip**](https://github.com/avychuzhanin/ledge/releases/latest/download/Ledge.zip) |
| **Windows 10 and 11** | [**Ledge.exe**](https://github.com/avychuzhanin/ledge/releases/latest/download/Ledge.exe) |

The latest build is always in
[Releases](https://github.com/avychuzhanin/ledge/releases/latest).

### macOS

Download `Ledge.zip`, unzip it and drag `Ledge.app` to Applications.

The build isn't signed with an Apple certificate, so on first launch macOS will
say it can't verify the developer. Open System Settings → Privacy & Security
and click "Open Anyway". Or with one command:

```
xattr -dr com.apple.quarantine /Applications/Ledge.app
```

### Windows

Download `Ledge.exe` and double-click it. There's nothing to install, and .NET
isn't needed. If a blue "Windows protected your PC" window appears, click
**More info** → **Run anyway**: the build isn't signed with a paid certificate,
so this happens once. The shelf icon appears in the tray by the clock. Move the
cursor to the left edge of the screen and the shelf slides out; **Ctrl+Alt+V**
opens the clipboard history strip.

The Windows version is a separate C# / WPF app with the same behaviour. Its
interface is in Russian for now. Details, building and the differences from the
Mac version are in [`Windows/README.md`](Windows/README.md).

## Updates

Every push to `main` is built by GitHub (`.github/workflows/release.yml`) and
published as release `build-N`, where N is the number of commits. Every six
hours the shelf checks whether there's a build newer than its own. If there is,
a green dot lights up next to the menu bar icon and "Update to Latest Version"
appears at the top of the menu. The shelf never installs anything on its own —
only via that button. To check by hand, use "Check for Updates…" at the bottom
of the menu.

Builds from GitHub are ad-hoc signed, so after every update macOS asks for
permissions again (Screen Recording, Accessibility).

The same `build-N` release also has `Ledge.exe`. The Windows version doesn't
check for updates: download the new `Ledge.exe` and run it, and the new copy
closes the old one.

## Language

The interface is in English by default. Russian is in the menu bar menu:
Language → Русский. The shelf restarts in the new language.

## Building

You need macOS 15 or later and the developer tools. Full Xcode isn't required —
the Command Line Tools are enough:

```
xcode-select --install
```

Then:

```
./build.sh
```

You'll get `Ledge.app` next to it. Drag it to Applications and launch it.
`UNIVERSAL=1 ./build.sh` builds for both Apple Silicon and Intel (needs full
Xcode). The app lives in the menu bar (the shelf icon); there's no Dock icon.

With the macOS 27 SDK, SwiftUI's `@State` became a macro, and its plugin only
ships with full Xcode. So the code uses `@PlainState` instead of `@State` (the
same state wrapper, without the macro): this way the project builds both with
and without Xcode.

Without a persistent signing identity (`OpenWeight Dev` in `build.sh`) the app
is ad-hoc signed, and macOS asks for permissions again after every rebuild.

### Troubleshooting

The shelf writes what it's doing to the system log:

```
log stream --predicate 'subsystem == "dev.openweight.ledge"'
```

## Menu bar menu

| Item | Action |
|---|---|
| Show Shelf | Open/close by hand |
| Open Strip (⌘⇧V) | Extended Mode: history, search, stacks |
| Reset Shelf Position | Back to the left edge, centered |
| Clear | Remove everything from the shelf |
| Extended Mode | Enables the strip, ⌘⇧V and the expand button on the shelf |
| Screenshots Go to Shelf | Turn screenshot capture on/off |
| Clipboard Goes to Shelf | Turn clipboard capture on/off |
| Keep After Dragging Out | Keep items on the shelf after dragging them out |
| Screenshots Folder | Open the folder screenshots go to |
| Storage Folder | Open the app's data folder |
| Open at Login | Launch at login |
| Language | English / Русский |
| Check for Updates… | Look for a newer build on GitHub |
| Quit Ledge | Quit |

## Where things live

- Shelf list and attachments: `~/Library/Application Support/Ledge/`
- Screenshots: `~/Library/Application Support/Ledge/Снимки/`
- Stacks: `~/Library/Application Support/Ledge/boards.json`

The shelf **doesn't copy** files from Finder — it keeps a reference to the
original. Remove it from the shelf and the original stays put. Only files the
shelf created itself (text, images from the clipboard, links) get deleted.

Clipboard history is limited to 25 entries (200 in Extended Mode) — old ones
drop off on their own so they don't push out what you brought in by hand. Files
from Finder and items in stacks aren't affected.

### Getting screenshots back on the desktop

Turn off "Screenshots Go to Shelf" in the menu. Or by hand:

```
defaults delete com.apple.screencapture location && defaults write com.apple.screencapture show-thumbnail -bool true && killall SystemUIServer
```

## Permissions

The first time you drag files from Documents, Desktop or Downloads, macOS asks
for access to that folder — it's needed for previews. The shelf doesn't send
anything anywhere and works fully offline.

If screenshot capture is on, macOS asks for Desktop access right on first
launch: that's where the shelf picks up the screenshots macOS 27 saves outside
its folder. Say no and ⌘⇧3 / ⌘⇧4 screenshots will stay on the desktop.

---

## По-русски

Полка для перетаскивания на macOS и Windows. Тащишь файл к левому краю экрана — выезжает
стеклянная карточка, кидаешь туда что угодно, потом вытаскиваешь в нужное место.
Аналог Yoink, только свой и бесплатный.

### Что умеет

- **Появляется по касанию грани экрана** курсором — хоть просто мышкой, хоть
  во время перетаскивания. Больше ничего на экране не висит.
- **Переставляется куда угодно**: тянешь за полоску сверху, полка липнет к
  ближайшей грани экрана (левой, правой, верхней, нижней) с тем же отступом.
  Куда положил — оттуда и вызывается. Если рука по привычке пошла в старое
  место, из-за нужной грани высунется только краешек полки и качнётся —
  «я тут». Пойдёшь к нему — развернётся целиком.
- **Принимает всё**: файлы и папки из Finder, картинки с сайтов, текст, ссылки.
  Не-файлы сохраняются в свою папку: картинка → `.png`, ссылка → `.webloc`,
  текст → `.txt`.
- **Настоящие превью** файлов через QuickLook. Клик по файлу — быстрое превью
  рядом с полкой, как пробел в Finder. Повторный клик закрывает.
- **Вытаскивание**: тяни строку — уедет один файл; тяни заголовок «Полка» —
  уедут все разом. Двойной клик открывает файл.
- **Оставлять после перетаскивания** — переключатель в меню, включён по
  умолчанию. Вещь остаётся на полке, даже когда её утащили наружу: одну и ту же
  картинку можно разложить в несколько мест подряд. Выключишь — полка снова
  работает как полка: взял и унёс. Исключение одно: если принимающая программа
  забрала файл переездом, а не копией, строка убирается в любом случае —
  оригинал уехал, и показывать было бы нечего.
- **Скриншоты и записи экрана** (⌘⇧3 / ⌘⇧4 / ⌘⇧5) падают сразу на полку,
  а не на рабочий стол. Плавающая превьюшка в углу выключается, чтобы снимок
  появлялся мгновенно, а не через несколько секунд. В macOS 27 снимки по
  клавишам не слушаются настройки папки и всё равно ложатся на рабочий стол —
  полка забирает их оттуда сама, по метке «снимок экрана», которую ставит
  macOS. Прочие файлы на столе, старые снимки и то, что ты сам вытащил с полки
  на стол, она не трогает.
- **Буфер обмена**: всё скопированное тоже попадает на полку — текст, картинки,
  SVG, файлы, ссылки, видео. Скопированный SVG-код сохраняется как `.svg`,
  а не как текст. Содержимое из менеджеров паролей игнорируется.
- Оформление — родное для macOS 26: Liquid Glass, светлая и тёмная тема,
  системный акцентный цвет.

### Расширенный режим

Переключатель в меню строки меню. Полка остаётся полкой — узкой карточкой у
грани, куда таскают файлы. Расширенный режим добавляет ей вторую ипостась:
широкую **ленту карточек** вдоль той же грани, с историей буфера, поиском и
стопками. Вызывается ⌘⇧V, кнопкой разворота в шапке полки или пунктом меню.

- **Карточки вместо строк.** У картинки — сама картинка, у текста — его первые
  строки, у ссылки — адрес. Внизу карточки мера вещи (`442 знака`,
  `2400 × 2400`, `1,2 МБ`) и когда она появилась. В шапке — из какой программы
  приехало, со значком этой программы.
- **Стопки.** Именованная кучка вещей со своим цветом. Цвет виден **корешком**
  на левом краю карточки — вещи стоят на полке корешками наружу. Брось карточку
  на корешок стопки — она туда ляжет; можно бросить и файл прямо из Finder.
  Из стопки вещь не выдавливается историей: лежит, пока сам не уберёшь.
- **Поиск** по имени, содержимому, виду и программе-источнику — просто начни
  печатать. Фильтр по виду (текст, картинки, ссылки, файлы) — в меню «…».
- **Вставка туда, где работал.** ↩ кладёт вещь в буфер и жмёт ⌘V за тебя в той
  программе, что была впереди. Для этого macOS попросит доступ к
  «Универсальному доступу» — без него вещь просто ляжет в буфер.
- **История длиннее.** В обычном режиме буфер хранится 25 записями, в
  расширенном — 200. Принесённое руками и разложенное по стопкам не в счёт.

Куда прижата полка — там и лента. У левой и правой грани это колонка в два ряда,
которая растёт по содержимому; у верхней и нижней — лента во всю ширину.

#### Клавиши

| Клавиша | Что делает |
|---|---|
| ⌘⇧V | открыть и закрыть ленту |
| ← → ↑ ↓ | ходить по карточкам |
| ⇧ + стрелки, ⌘-клик | взять несколько |
| ↩ | вставить туда, где работал |
| ⇧↩ | вставить простым текстом |
| ⌘1 … ⌘9 | вставить карточку по номеру (номера проступают, пока держишь ⌘) |
| ⌘C | скопировать |
| Пробел | раскрыть превью |
| ⌘O | открыть файл или ссылку |
| ⌘E | разметить картинку |
| ⌫ | убрать с полки |
| ⌘F | искать |
| ⌘← ⌘→ | между стопками |
| ⌘⇧N | новая стопка |
| Esc | закрыть |

Шпаргалка живёт в меню «…» → «Клавиши».

### Разметка картинок

У картинки на полке при наведении появляется карандаш — открывается окно
разметки:

- **стрелка**, **рамка**, **карандаш** — показать, о чём речь;
- **замазка** — крупные квадраты вместо содержимого. Не размытие: пиксели
  теряются насовсем, восстановить нельзя;
- пять цветов и три толщины. Толщина считается от размера картинки, чтобы на
  большом скриншоте линия не выходила волосяной.

Клавиши: `1`–`4` — инструменты, `⌘Z` — отменить, `⌘C` — скопировать
размеченное, `⌘S` — записать поверх файла, `Esc` — закрыть.

Штрихи хранятся в координатах самой картинки, поэтому при сохранении ничего
не едет от масштаба окна. Скопированное полка обратно не подбирает — иначе
на ней сразу появлялась бы копия только что размеченного.

### Установка

| Система | Скачать |
|---|---|
| **macOS 15 и новее** | [**Ledge.zip**](https://github.com/avychuzhanin/ledge/releases/latest/download/Ledge.zip) |
| **Windows 10 и 11** | [**Ledge.exe**](https://github.com/avychuzhanin/ledge/releases/latest/download/Ledge.exe) |

Свежая сборка всегда лежит в
[Releases](https://github.com/avychuzhanin/ledge/releases/latest).

#### macOS

Скачай `Ledge.zip`, распакуй и перетащи `Ledge.app` в «Программы».

Сборка не подписана сертификатом Apple, поэтому при первом запуске macOS
скажет, что не может проверить разработчика. Открой «Системные настройки →
Конфиденциальность и безопасность» и нажми «Всё равно открыть». Или одной
командой:

```
xattr -dr com.apple.quarantine /Applications/Ledge.app
```

#### Windows

Скачай `Ledge.exe` и запусти двойным щелчком. Ставить ничего не нужно, .NET
тоже. Если появится синее окно «Система Windows защитила ваш компьютер» —
нажми **Подробнее** → **Выполнить в любом случае** (так бывает со всеми
программами без платной подписи, один раз). Значок полки появится в трее у
часов. Подведи курсор к левому краю экрана — выедет полка; **Ctrl+Alt+V** —
лента с историей буфера.

Windows-версия — отдельная программа на C# / WPF с тем же поведением.
Подробно, сборка и отличия от macOS — в [`Windows/README.md`](Windows/README.md).

### Обновления

Каждый пуш в `main` GitHub сам собирает (`.github/workflows/release.yml`) и
выкладывает релизом `build-N`, где N — число коммитов. Полка раз в шесть часов
смотрит, нет ли сборки новее своей. Если есть — рядом со значком в строке меню
загорается зелёная точка, а наверху меню появляется «Обновить до актуальной
версии». Сама полка ничего не ставит: только по этой кнопке. Вручную —
«Проверить обновления…» внизу меню.

Сборка с GitHub подписана «на скорую руку», поэтому после каждого обновления
macOS заново спросит разрешения (запись экрана, универсальный доступ).

В том же релизе `build-N` лежит и `Ledge.exe`. Windows-версия обновления сама
не проверяет: скачай новый `Ledge.exe` и запусти — новая копия сама закроет
старую.

### Язык

Интерфейс по умолчанию английский. Русский — в меню строки меню:
Language → Русский. Полка перезапустится уже на новом языке.

### Сборка

Нужна macOS 15 или новее и инструменты разработчика. Полный Xcode не нужен,
хватает Command Line Tools:

```
xcode-select --install
```

Потом:

```
./build.sh
```

Получится `Ledge.app` рядом. Перетащи его в «Программы» и запусти.
`UNIVERSAL=1 ./build.sh` — сборка и для Apple Silicon, и для Intel (нужен полный Xcode).
Приложение живёт в строке меню (значок полки), иконки в доке нет.

С SDK macOS 27 `@State` в SwiftUI стал макросом, а его плагин есть только в
полном Xcode. Поэтому в коде вместо `@State` — `@PlainState` (та же обёртка
состояния, без макроса): так проект собирается и с Xcode, и без него.

Без постоянной подписи (`OpenWeight Dev` в `build.sh`) приложение подписывается
на скорую руку, и после каждой пересборки macOS заново спрашивает разрешения.

#### Если что-то не так

Полка пишет в системный лог, что с ней происходит:

```
log stream --predicate 'subsystem == "dev.openweight.ledge"'
```

### Меню в строке меню

| Пункт | Что делает |
|---|---|
| Показать полку | Открыть/закрыть вручную |
| Открыть ленту (⌘⇧V) | Расширенный режим: история, поиск, стопки |
| Вернуть полку на место | Обратно к левой грани по центру |
| Очистить | Убрать всё с полки |
| Расширенный режим | Включает ленту, ⌘⇧V и кнопку разворота на полке |
| Скриншоты — сразу на полку | Вкл/выкл перехват снимков экрана |
| Буфер обмена — на полку | Вкл/выкл перехват копирования |
| Оставлять после перетаскивания | Не убирать вещь с полки, когда её вытащили |
| Папка снимков | Открыть, куда падают скриншоты |
| Папка хранилища | Открыть служебную папку |
| Запускать при входе | Автозапуск |
| Язык | English / Русский |
| Проверить обновления… | Поискать сборку новее на GitHub |
| Выйти из Ledge | Выход |

### Где что лежит

- Список полки и вложения: `~/Library/Application Support/Ledge/`
- Скриншоты: `~/Library/Application Support/Ledge/Снимки/`

Файлы из Finder полка **не копирует** — держит ссылку на оригинал. Убрал с полки
— оригинал на месте. Удаляются только те файлы, которые полка создала сама
(текст, картинки из буфера, ссылки).

История буфера ограничена 25 записями (в расширенном режиме — 200) — старые
уезжают сами, чтобы не выдавливать то, что притащили руками. Файлы из Finder и
вещи из стопок это не трогает.

Стопки: `~/Library/Application Support/Ledge/boards.json`

#### Вернуть скриншоты на рабочий стол

Выключить пункт «Скриншоты — сразу на полку» в меню. Или руками:

```
defaults delete com.apple.screencapture location && defaults write com.apple.screencapture show-thumbnail -bool true && killall SystemUIServer
```

### Разрешения

При первом перетаскивании файлов из «Документов», «Рабочего стола» или
«Загрузок» macOS спросит доступ к папке — это нужно для превью. Полка ничего
никуда не отправляет и работает целиком офлайн.

Доступ к «Рабочему столу» macOS спросит сразу при первом запуске, если включён
перехват скриншотов: оттуда полка забирает снимки, которые macOS 27 кладёт мимо
её папки. Не дашь — снимки по ⌘⇧3 / ⌘⇧4 останутся на рабочем столе.
