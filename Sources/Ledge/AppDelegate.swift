import AppKit
import Combine
import ServiceManagement

final class AppDelegate: NSObject, NSApplicationDelegate {
    private let store = ShelfStore()
    private var shelf: ShelfController!
    private let watcher = DragWatcher()
    private let edge = EdgeWatcher()
    private var countSub: AnyCancellable?
    private var statusItem: NSStatusItem!
    private var shots: ShotCatcher!
    private var clips: ClipWatcher!
    private var wide: WideController!
    private let hotKey = HotKey()
    private let updater = Updater()

    func applicationDidFinishLaunching(_ note: Notification) {
        dropOtherInstances()
        Keep.register()
        Wide.register()
        store.dropMissing()
        shelf = ShelfController(store: store)

        wide = WideController(store: store)
        wide.onMarkup = { [weak self] item in self?.shelf.markup(item) }
        wide.onOpen = { [weak self] in self?.shelf.hide() }
        shelf.onExpand = { [weak self] in self?.wide.toggle() }
        hotKey.onFire = { [weak self] in self?.wide.toggle() }
        applyHotKey()

        watcher.onBegin = { [weak self] in self?.shelf.dragSessionBegan() }
        watcher.onEnd = { [weak self] in self?.shelf.dragSessionEnded() }
        watcher.start()

        edge.onMove = { [weak self] p in self?.shelf.pointerMoved(p) }
        edge.start()

        shots = ShotCatcher(store: store)
        shots.onCatch = { [weak self] in self?.shelf.flash() }
        shots.apply()

        clips = ClipWatcher(store: store)
        clips.apply()

        buildStatusItem()
        countSub = store.$items.receive(on: RunLoop.main).sink { [weak self] _ in
            self?.refreshStatusTitle()
        }
        updater.onChange = { [weak self] in self?.refreshStatusTitle() }
        updater.start()
        if ProcessInfo.processInfo.environment["LEDGE_DEBUG"] == "1" { shelf.debugPin() }
        if ProcessInfo.processInfo.environment["LEDGE_WIDE"] == "1" {
            UserDefaults.standard.set(true, forKey: Wide.key)
            applyHotKey()
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { self.wide.show() }
        }
        if let path = ProcessInfo.processInfo.environment["LEDGE_MARKUP"] {
            let item = ShelfItem(url: URL(fileURLWithPath: path), owned: false)
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { self.shelf.debugMarkup(item) }
        }
    }

    /// Две полки сразу — это две истории буфера. Оставляем свежую.
    private func dropOtherInstances() {
        let me = ProcessInfo.processInfo.processIdentifier
        guard let id = Bundle.main.bundleIdentifier else { return }
        for app in NSRunningApplication.runningApplications(withBundleIdentifier: id)
        where app.processIdentifier != me {
            app.forceTerminate()
        }
    }

    // MARK: меню-бар

    private func buildStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.image = Mark.statusImage()
        statusItem.button?.toolTip = L("Ledge — a drag-and-drop shelf", "Ledge — полка для перетаскивания")

        let menu = NSMenu()
        let update = item("", #selector(installUpdate), "")
        update.image = Self.dot(.systemGreen)
        update.isHidden = true
        menu.addItem(update)
        let updateGap = NSMenuItem.separator()
        updateGap.identifier = Self.updateGap
        updateGap.isHidden = true
        menu.addItem(updateGap)
        menu.addItem(item(L("Show Shelf", "Показать полку"), #selector(togglePanel), "l"))
        let lane = item(L("Open Strip (⌘⇧V)", "Открыть ленту (⌘⇧V)"), #selector(toggleWidePanel), "")
        lane.toolTip = L("Full clipboard history as cards, search and stacks",
                         "Вся история буфера карточками, поиск и стопки")
        menu.addItem(lane)
        menu.addItem(item(L("Clear", "Очистить"), #selector(clearShelf), "k"))
        menu.addItem(item(L("Reset Shelf Position", "Вернуть полку на место"), #selector(resetPlace), ""))
        menu.addItem(.separator())
        let wideItem = item(L("Extended Mode", "Расширенный режим"), #selector(toggleWide), "")
        wideItem.state = Wide.isOn ? .on : .off
        wideItem.toolTip = L("The shelf expands into a strip of cards with ⌘⇧V: "
                             + "clipboard history, search, stacks and keyboard paste",
                             "Полка разворачивается в ленту карточек по ⌘⇧V: "
                             + "история буфера, поиск, стопки и вставка с клавиш")
        menu.addItem(wideItem)
        let catchShots = item(L("Screenshots Go to Shelf", "Скриншоты — сразу на полку"), #selector(toggleShots), "")
        catchShots.state = shots.isOn ? .on : .off
        menu.addItem(catchShots)
        let catchClips = item(L("Clipboard Goes to Shelf", "Буфер обмена — на полку"), #selector(toggleClips), "")
        catchClips.state = clips.isOn ? .on : .off
        menu.addItem(catchClips)
        let keep = item(L("Keep After Dragging Out", "Оставлять после перетаскивания"), #selector(toggleKeep), "")
        keep.state = Keep.isOn ? .on : .off
        keep.toolTip = L("Items stay on the shelf even after you drag them out",
                         "Вещь остаётся на полке, даже когда её утащили наружу")
        menu.addItem(keep)
        menu.addItem(item(L("Screenshots Folder", "Папка снимков"), #selector(openShots), ""))
        menu.addItem(item(L("Storage Folder", "Папка хранилища"), #selector(openStorage), ""))
        let launch = item(L("Open at Login", "Запускать при входе"), #selector(toggleLaunch), "")
        launch.state = (SMAppService.mainApp.status == .enabled) ? .on : .off
        menu.addItem(launch)
        let langs = NSMenu()
        for lang in Lang.allCases {
            let i = item(lang.title, #selector(pickLang(_:)), "")
            i.representedObject = lang.rawValue
            i.state = lang == Lang.current ? .on : .off
            langs.addItem(i)
        }
        let langItem = NSMenuItem(title: L("Language", "Язык"), action: nil, keyEquivalent: "")
        langItem.submenu = langs
        menu.addItem(langItem)
        menu.addItem(.separator())
        let check = item(L("Check for Updates…", "Проверить обновления…"), #selector(checkUpdates), "")
        check.toolTip = L("Current build: \(Updater.currentBuild)", "Текущая сборка: \(Updater.currentBuild)")
        menu.addItem(check)
        menu.addItem(item(L("Quit Ledge", "Выйти из Ledge"), #selector(quit), "q"))
        menu.delegate = self
        statusItem.menu = menu
    }

    private func item(_ title: String, _ sel: Selector, _ key: String) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: sel, keyEquivalent: key)
        i.target = self
        return i
    }

    private static let updateGap = NSUserInterfaceItemIdentifier("updateGap")

    /// Число вещей на полке и зелёная точка, если вышла сборка новее.
    private func refreshStatusTitle() {
        guard let button = statusItem?.button else { return }
        let font = NSFont.menuBarFont(ofSize: 0)
        let title = NSMutableAttributedString()
        if !store.items.isEmpty {
            title.append(NSAttributedString(string: " \(store.items.count)", attributes: [.font: font]))
        }
        if updater.available {
            title.append(NSAttributedString(string: " ●", attributes: [
                .font: NSFont.systemFont(ofSize: 9),
                .foregroundColor: NSColor.systemGreen,
                .baselineOffset: 2
            ]))
        }
        button.attributedTitle = title
    }

    private static func dot(_ color: NSColor) -> NSImage {
        let img = NSImage(size: NSSize(width: 10, height: 10), flipped: false) { rect in
            color.setFill()
            NSBezierPath(ovalIn: rect.insetBy(dx: 1, dy: 1)).fill()
            return true
        }
        return img
    }

    // MARK: обновления и язык

    @objc private func installUpdate() {
        updater.install { [weak self] error in self?.updateFailed(error) }
    }

    private func updateFailed(_ error: Error) {
        let alert = NSAlert()
        alert.messageText = L("Couldn’t update Ledge", "Не получилось обновить Ledge")
        if case Updater.Failure.cantWrite = error {
            alert.informativeText = L("No permission to replace the app in its folder. "
                                      + "Download the new version from GitHub and replace it by hand.",
                                      "Нет прав заменить программу в её папке. "
                                      + "Скачай новую версию с GitHub и замени вручную.")
        } else {
            alert.informativeText = error.localizedDescription
        }
        alert.addButton(withTitle: L("Open GitHub", "Открыть GitHub"))
        alert.addButton(withTitle: L("Cancel", "Отмена"))
        NSApp.activate(ignoringOtherApps: true)
        if alert.runModal() == .alertFirstButtonReturn, let page = updater.latest?.page {
            NSWorkspace.shared.open(page)
        }
    }

    @objc private func checkUpdates() {
        updater.check { [weak self] release in
            guard let self else { return }
            if self.updater.available { self.statusItem.button?.performClick(nil); return }
            let alert = NSAlert()
            if release == nil {
                alert.messageText = L("Couldn’t reach GitHub", "Не получилось связаться с GitHub")
                alert.informativeText = L("Check your internet connection and try again.",
                                          "Проверь интернет и попробуй ещё раз.")
            } else {
                alert.messageText = L("Ledge is up to date", "Обновлений нет")
                alert.informativeText = L("You have the latest build (\(Updater.currentBuild)).",
                                          "Стоит последняя сборка (\(Updater.currentBuild)).")
            }
            NSApp.activate(ignoringOtherApps: true)
            alert.runModal()
        }
    }

    @objc private func pickLang(_ sender: NSMenuItem) {
        guard let raw = sender.representedObject as? String, let lang = Lang(rawValue: raw),
              lang != Lang.current else { return }
        Lang.set(lang)
        Relaunch.now()
    }

    @objc private func togglePanel() { shelf.toggle() }
    @objc private func toggleWidePanel() { wide.toggle() }

    /// Расширенный режим: включён — работает ⌘⇧V и кнопка разворота на полке.
    @objc private func toggleWide() {
        Wide.toggle()
        applyHotKey()
        if !Wide.isOn { wide.hide() }
    }

    private func applyHotKey() {
        Wide.isOn ? hotKey.register() : hotKey.unregister()
    }
    @objc private func clearShelf() { store.removeAll() }
    @objc private func resetPlace() { shelf.resetPlacement() }
    @objc private func openStorage() { NSWorkspace.shared.open(ShelfStore.root) }
    @objc private func openShots() { NSWorkspace.shared.open(ShotCatcher.folder) }
    @objc private func toggleShots() { shots.toggle() }
    @objc private func toggleClips() { clips.toggle() }
    @objc private func toggleKeep() { Keep.toggle() }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func toggleLaunch(_ sender: NSMenuItem) {
        do {
            if SMAppService.mainApp.status == .enabled {
                try SMAppService.mainApp.unregister()
            } else {
                try SMAppService.mainApp.register()
            }
        } catch {
            NSSound.beep()
        }
    }
}

extension AppDelegate: NSMenuDelegate {
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.items.first(where: { $0.action == #selector(toggleLaunch) })?
            .state = (SMAppService.mainApp.status == .enabled) ? .on : .off
        menu.items.first(where: { $0.action == #selector(clearShelf) })?
            .isEnabled = !store.items.isEmpty
        menu.items.first(where: { $0.action == #selector(toggleShots) })?
            .state = shots.isOn ? .on : .off
        menu.items.first(where: { $0.action == #selector(toggleClips) })?
            .state = clips.isOn ? .on : .off
        menu.items.first(where: { $0.action == #selector(toggleKeep) })?
            .state = Keep.isOn ? .on : .off
        menu.items.first(where: { $0.action == #selector(toggleWide) })?
            .state = Wide.isOn ? .on : .off
        menu.items.first(where: { $0.action == #selector(toggleWidePanel) })?
            .isEnabled = Wide.isOn
        if let update = menu.items.first(where: { $0.action == #selector(installUpdate) }) {
            update.isHidden = !updater.available
            update.isEnabled = !updater.installing
            update.title = updater.installing
                ? L("Updating…", "Обновляю…")
                : L("Update to Latest Version (build \(updater.latest?.build ?? 0))",
                    "Обновить до актуальной версии (сборка \(updater.latest?.build ?? 0))")
        }
        menu.items.first(where: { $0.identifier == Self.updateGap })?.isHidden = !updater.available
    }
}
