import SwiftUI

/// В SDK macOS 27 `@State` стал макросом, а его плагин (SwiftUIMacros) есть
/// только в полном Xcode — в Command Line Tools его нет, и сборка падает.
/// Этот псевдоним ведёт к прежней обёртке свойства `State`, так что
/// `@PlainState` собирается и без Xcode и работает как обычный `@State`.
typealias PlainState<Value> = SwiftUICore.State<Value>
