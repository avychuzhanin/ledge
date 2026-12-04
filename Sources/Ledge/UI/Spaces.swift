import AppKit

/// Окна Ledge живут не «на всех столах», а на том, где ты сейчас.
///
/// Раньше у них стояло `.canJoinAllSpaces`. Но macOS, показав такое окно
/// поверх программы на весь экран (`.fullScreenAuxiliary`), привязывает его
/// к этому полноэкранному пространству: ушёл на обычный стол — полка осталась
/// там и выводилась только там. Поэтому теперь окно переезжает на текущий стол
/// каждый раз, когда его выводят, а при смене стола прячется.
enum Spaces {
    static let behavior: NSWindow.CollectionBehavior =
        [.moveToActiveSpace, .fullScreenAuxiliary, .ignoresCycle]
}

extension NSWindow {
    /// Вывести окно на тот стол, где пользователь сейчас.
    func orderFrontHere(makeKey: Bool = false) {
        // Видно, но на другом столе — убираем, чтобы вывести заново уже здесь.
        if isVisible && !isOnActiveSpace { orderOut(nil) }
        if makeKey { makeKeyAndOrderFront(nil) } else { orderFrontRegardless() }
    }
}
