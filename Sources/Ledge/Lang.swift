import AppKit

/// Язык интерфейса. По умолчанию английский, русский включается из меню
/// в строке меню. Смена языка перезапускает полку: так все окна и меню
/// гарантированно собираются заново на новом языке.
enum Lang: String, CaseIterable {
    case en, ru

    static let key = "lang"

    static var current: Lang {
        Lang(rawValue: UserDefaults.standard.string(forKey: key) ?? "") ?? .en
    }

    static func set(_ lang: Lang) {
        UserDefaults.standard.set(lang.rawValue, forKey: key)
    }

    var title: String {
        switch self {
        case .en: return "English"
        case .ru: return "Русский"
        }
    }

    var locale: Locale { Locale(identifier: self == .ru ? "ru_RU" : "en_US") }
}

/// Строка на текущем языке: `L("Clear", "Очистить")`.
func L(_ en: String, _ ru: String) -> String {
    Lang.current == .ru ? ru : en
}

/// Число со словом в нужной форме на текущем языке:
/// `plural(3, en: ("char", "chars"), ru: ("знак", "знака", "знаков"))` → «3 chars».
func plural(_ n: Int, en: (String, String), ru: (String, String, String)) -> String {
    switch Lang.current {
    case .en: return "\(n) \(n == 1 ? en.0 : en.1)"
    case .ru: return "\(n) \(Plural.ru(n, ru.0, ru.1, ru.2))"
    }
}

enum Relaunch {
    /// Запускает свежий экземпляр из `bundle` и закрывает этот.
    /// Новый при старте сам гасит старые (`dropOtherInstances`).
    static func now(_ bundle: URL = Bundle.main.bundleURL) {
        let config = NSWorkspace.OpenConfiguration()
        config.createsNewApplicationInstance = true
        config.activates = false
        NSWorkspace.shared.openApplication(at: bundle, configuration: config) { _, error in
            DispatchQueue.main.async {
                if error != nil { NSSound.beep(); return }
                NSApp.terminate(nil)
            }
        }
    }
}
