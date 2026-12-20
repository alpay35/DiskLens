import AppKit
import SwiftUI

/// Transparent AppKit overlay that intercepts right-clicks in local coordinates
/// without interfering with SwiftUI left-clicks or continuous hover tracking.
struct RightClickCatcher: NSViewRepresentable {
    let onRightClick: (CGPoint, NSView, NSEvent) -> Void

    func makeNSView(context: Context) -> RightClickNSView {
        let view = RightClickNSView()
        view.onRightClick = onRightClick
        return view
    }

    func updateNSView(_ nsView: RightClickNSView, context: Context) {
        nsView.onRightClick = onRightClick
    }

    final class RightClickNSView: NSView {
        var onRightClick: ((CGPoint, NSView, NSEvent) -> Void)?

        override var isFlipped: Bool { true }

        override func hitTest(_ point: NSPoint) -> NSView? {
            // Only intercept right-mouse-down events; let all left clicks and hovers pass through!
            if let event = NSApp.currentEvent,
               event.type == .rightMouseDown || (event.type == .leftMouseDown && event.modifierFlags.contains(.control)) {
                return super.hitTest(point)
            }
            return nil
        }

        override func rightMouseDown(with event: NSEvent) {
            let localPoint = convert(event.locationInWindow, from: nil)
            onRightClick?(localPoint, self, event)
        }

        override func mouseDown(with event: NSEvent) {
            if event.modifierFlags.contains(.control) {
                let localPoint = convert(event.locationInWindow, from: nil)
                onRightClick?(localPoint, self, event)
            } else {
                super.mouseDown(with: event)
            }
        }
    }
}

/// Builds and presents a native macOS context menu for any `DiskNode`.
@MainActor
enum NativeNodeMenu {
    private final class MenuActionTarget: NSObject {
        let handler: () -> Void
        init(_ handler: @escaping () -> Void) { self.handler = handler }
        @objc func invoke() { handler() }
    }

    // Keep targets alive for the duration of the popup menu
    private static var activeTargets: [MenuActionTarget] = []

    static func show(
        for node: DiskNode,
        event: NSEvent,
        in view: NSView,
        actions: DiskVisualizationActions
    ) {
        activeTargets.removeAll()
        let menu = NSMenu(title: node.name)

        // Header summary item
        let headerTitle = "\(node.name)  (\(DiskNode.formatBytes(node.size)))"
        let header = NSMenuItem(title: headerTitle, action: nil, keyEquivalent: "")
        header.isEnabled = false
        menu.addItem(header)
        menu.addItem(.separator())

        func addItem(
            title: String,
            symbol: String,
            tint: NSColor? = nil,
            action: @escaping () -> Void
        ) {
            let target = MenuActionTarget(action)
            activeTargets.append(target)
            let item = NSMenuItem(title: title, action: #selector(MenuActionTarget.invoke), keyEquivalent: "")
            item.target = target
            if let img = NSImage(systemSymbolName: symbol, accessibilityDescription: title) {
                if let tint {
                    let config = NSImage.SymbolConfiguration(paletteColors: [tint])
                    item.image = img.withSymbolConfiguration(config)
                } else {
                    item.image = img
                }
            }
            if let tint {
                item.attributedTitle = NSAttributedString(
                    string: title,
                    attributes: [.foregroundColor: tint]
                )
            }
            menu.addItem(item)
        }

        if node.isDirectory && !node.children.isEmpty {
            addItem(title: "Klasörün İçine Gir", symbol: "folder.fill") {
                actions.onDrillDown(node)
            }
        }

        addItem(title: "Finder'da Göster", symbol: "arrow.up.forward.square") {
            actions.onRevealInFinder(node)
        }

        addItem(title: "Yolu Kopyala", symbol: "doc.on.doc") {
            actions.onCopyPath(node)
        }

        addItem(title: "Başka Klasöre Taşı...", symbol: "folder.badge.gearshape") {
            actions.onMoveItem(node)
        }

        menu.addItem(.separator())

        addItem(title: "Çöp Kutusuna Taşı (Sil)", symbol: "trash.fill", tint: .systemRed) {
            actions.onTrashItem(node)
        }

        NSMenu.popUpContextMenu(menu, with: event, for: view)
    }
}
