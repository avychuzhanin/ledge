import Foundation

/// macOS 27 пишет снимки по ⌘⇧3 / ⌘⇧4 мимо настройки `location`: они падают
/// на рабочий стол, даже когда система «смотрит» в папку полки. Снимки,
/// запущенные программами, настройку слушают. Поэтому следим ещё и за местом,
/// куда снимки падают мимо, и переносим оттуда в папку полки то, что система
/// сама пометила как снимок экрана. Дальше его подхватывает обычная слежка.
///
/// Чужое не трогаем: только свежие файлы (появились только что и только что
/// записаны) и только если в папке полки нет одноимённого — иначе это копия,
/// которую вытащили с полки на стол руками.
final class StrayShots {
    private let dir: URL
    private let target: URL
    private let extensions: Set<String>
    private var source: DispatchSourceFileSystemObject?
    private var known: Set<String> = []
    private var waiting: [String: Pending] = [:]
    private var timer: Timer?

    private struct Pending {
        var size: Int = -1
        var stillFor = 0
        let seen = Date()
    }

    init?(dir: URL, target: URL, extensions: Set<String>) {
        self.dir = dir
        self.target = target
        self.extensions = extensions
        let fd = open(dir.path, O_EVTONLY)
        guard fd >= 0 else { return nil }
        known = Set(listing())
        let src = DispatchSource.makeFileSystemObjectSource(
            fileDescriptor: fd, eventMask: [.write], queue: .main)
        src.setEventHandler { [weak self] in self?.scan() }
        src.setCancelHandler { close(fd) }
        src.resume()
        source = src
    }

    deinit { stop() }

    func stop() {
        source?.cancel(); source = nil
        timer?.invalidate(); timer = nil
        waiting.removeAll()
    }

    private func listing() -> [String] {
        let all = (try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? []
        return all.filter {
            !$0.hasPrefix(".") && extensions.contains(($0 as NSString).pathExtension.lowercased())
        }
    }

    private func scan() {
        let now = Set(listing())
        // Забываем исчезнувшие, чтобы новый одноимённый файл не прошёл мимо.
        known.formIntersection(now)
        for name in now where !known.contains(name) && waiting[name] == nil {
            waiting[name] = Pending()
        }
        guard !waiting.isEmpty, timer == nil else { return }
        timer = Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { [weak self] _ in
            self?.check()
        }
    }

    /// Ждём, пока файл перестанет расти и система поставит на него метку
    /// снимка экрана (она появляется последней, когда файл уже дописан).
    private func check() {
        for (name, state) in waiting {
            let url = dir.appendingPathComponent(name)
            let keys: Set<URLResourceKey> = [.fileSizeKey, .contentModificationDateKey]
            guard let v = try? url.resourceValues(forKeys: keys), let size = v.fileSize else {
                waiting[name] = nil
                continue
            }
            if size > 0, size == state.size, Self.isScreenCapture(url) {
                waiting[name] = nil
                known.insert(name)
                let fresh = (v.contentModificationDate ?? .distantPast)
                    >= state.seen.addingTimeInterval(-10)
                if fresh { move(url) }
                continue
            }
            var next = state
            next.stillFor = size == state.size ? state.stillFor + 1 : 0
            next.size = size
            // Пятнадцать секунд не растёт и без метки — обычный файл, не наш.
            if next.stillFor > 60 {
                waiting[name] = nil
                known.insert(name)
            } else {
                waiting[name] = next
            }
        }
        if waiting.isEmpty { timer?.invalidate(); timer = nil }
    }

    private func move(_ url: URL) {
        let fm = FileManager.default
        let dest = target.appendingPathComponent(url.lastPathComponent)
        // Такой уже лежит на полке — значит, это его копия, вытащенная наружу.
        guard !fm.fileExists(atPath: dest.path) else { return }
        try? fm.createDirectory(at: target, withIntermediateDirectories: true)
        try? fm.moveItem(at: url, to: dest)
    }

    /// Метку `kMDItemIsScreenCapture` ставит сама macOS — и на снимки, и на
    /// записи экрана. От имени файла и языка системы не зависит.
    static func isScreenCapture(_ url: URL) -> Bool {
        let attr = "com.apple.metadata:kMDItemIsScreenCapture"
        let len = getxattr(url.path, attr, nil, 0, 0, 0)
        guard len > 0 else { return false }
        var buf = [UInt8](repeating: 0, count: len)
        guard getxattr(url.path, attr, &buf, len, 0, 0) == len,
              let v = try? PropertyListSerialization.propertyList(from: Data(buf), format: nil)
        else { return false }
        return (v as? Bool) ?? (v as? NSNumber)?.boolValue ?? false
    }
}
