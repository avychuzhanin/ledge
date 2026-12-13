import AppKit
import os

private let log = Logger(subsystem: "dev.openweight.ledge", category: "update")

/// Обновления с GitHub. Каждый пуш в main собирается в релиз `build-N`
/// с `Ledge.zip` внутри (см. `.github/workflows/release.yml`). Полка сама
/// ничего не ставит: увидела сборку новее своей — зажигает зелёную точку
/// в строке меню, а ставит человек кнопкой в меню.
final class Updater {
    static let repo = "avychuzhanin/ledge"
    private static let every: TimeInterval = 6 * 60 * 60

    struct Release {
        let build: Int
        let zip: URL
        let page: URL
    }

    enum Failure: Error { case noApp, wrongApp, cantWrite }

    private(set) var latest: Release?
    private(set) var installing = false
    var onChange: (() -> Void)?
    private var timer: Timer?

    /// Номер сборки — число коммитов в main на момент сборки.
    static var currentBuild: Int {
        Int(Bundle.main.infoDictionary?["CFBundleVersion"] as? String ?? "") ?? 0
    }

    var available: Bool {
        guard let latest else { return false }
        return latest.build > Self.currentBuild
    }

    func start() {
        // LEDGE_UPDATE_NOW=1 — сразу поставить найденную сборку (для проверки).
        let now = ProcessInfo.processInfo.environment["LEDGE_UPDATE_NOW"] == "1"
        check { [weak self] _ in
            guard now, let self, self.available else { return }
            self.install { log.error("update failed: \(String(describing: $0), privacy: .public)") }
        }
        timer = Timer.scheduledTimer(withTimeInterval: Self.every, repeats: true) { [weak self] _ in
            self?.check()
        }
    }

    /// Спрашивает GitHub про последний релиз. `done(nil)` — не удалось узнать.
    func check(done: ((Release?) -> Void)? = nil) {
        // LEDGE_UPDATE_FEED — подменить адрес для проверки обновления без GitHub.
        let feed = ProcessInfo.processInfo.environment["LEDGE_UPDATE_FEED"]
            ?? "https://api.github.com/repos/\(Self.repo)/releases/latest"
        var req = URLRequest(url: URL(string: feed)!)
        req.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        req.setValue("Ledge", forHTTPHeaderField: "User-Agent")
        req.cachePolicy = .reloadIgnoringLocalCacheData
        URLSession.shared.dataTask(with: req) { [weak self] data, _, error in
            let release = data.flatMap(Self.parse)
            if release == nil { log.notice("check failed: \(error?.localizedDescription ?? "bad answer", privacy: .public)") }
            DispatchQueue.main.async {
                guard let self else { return }
                if let release { self.latest = release }
                self.onChange?()
                done?(release)
            }
        }.resume()
    }

    private static func parse(_ data: Data) -> Release? {
        guard let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tag = json["tag_name"] as? String, tag.hasPrefix("build-"),
              let build = Int(tag.dropFirst("build-".count)),
              let page = (json["html_url"] as? String).flatMap(URL.init(string:)),
              let assets = json["assets"] as? [[String: Any]],
              let zip = assets.first(where: { $0["name"] as? String == "Ledge.zip" })?["browser_download_url"]
                .flatMap({ $0 as? String }).flatMap(URL.init(string:))
        else { return nil }
        return Release(build: build, zip: zip, page: page)
    }

    /// Скачивает свежую сборку, кладёт её на место текущей и перезапускает полку.
    func install(done: @escaping (Error) -> Void) {
        guard let release = latest, !installing else { return }
        installing = true
        onChange?()
        URLSession.shared.downloadTask(with: release.zip) { [weak self] file, _, error in
            var failure: Error? = error
            var fresh: URL?
            if let file {
                do { fresh = try Self.unpack(file, build: release.build) } catch { failure = error }
            }
            DispatchQueue.main.async {
                guard let self else { return }
                if let fresh {
                    do {
                        try Self.swap(in: fresh)
                        log.notice("updated to build \(release.build)")
                        Relaunch.now()
                        return
                    } catch { failure = error }
                }
                self.installing = false
                self.onChange?()
                done(failure ?? Failure.noApp)
            }
        }.resume()
    }

    /// Распаковывает архив рядом с текущей программой (тот же диск — значит,
    /// подмена будет мгновенной) и проверяет, что внутри именно Ledge нужной сборки.
    private static func unpack(_ zip: URL, build: Int) throws -> URL {
        let fm = FileManager.default
        let dir = try fm.url(for: .itemReplacementDirectory, in: .userDomainMask,
                             appropriateFor: Bundle.main.bundleURL, create: true)
        let ditto = Process()
        ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        ditto.arguments = ["-x", "-k", zip.path, dir.path]
        try ditto.run()
        ditto.waitUntilExit()
        let app = dir.appendingPathComponent("Ledge.app")
        guard ditto.terminationStatus == 0, let bundle = Bundle(url: app) else { throw Failure.noApp }
        guard bundle.bundleIdentifier == Bundle.main.bundleIdentifier,
              (bundle.infoDictionary?["CFBundleVersion"] as? String) == String(build)
        else { throw Failure.wrongApp }
        return app
    }

    private static func swap(in fresh: URL) throws {
        let target = Bundle.main.bundleURL
        guard FileManager.default.isWritableFile(atPath: target.deletingLastPathComponent().path)
        else { throw Failure.cantWrite }
        _ = try FileManager.default.replaceItemAt(target, withItemAt: fresh)
    }
}
