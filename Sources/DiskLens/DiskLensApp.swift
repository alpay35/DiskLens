import AppKit
import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate {
    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
struct DiskLensApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) var appDelegate
    private let viewModel = DiskLensViewModel()

    var body: some Scene {
        WindowGroup("DiskLens") {
            ContentView(viewModel: viewModel)
        }
        .windowStyle(.titleBar)
        .defaultSize(width: 1160, height: 760)
        .commands {
            CommandMenu("Görünüm") {
                Button("Pasta (Sunburst)") {
                    viewModel.viewMode = .sunburst
                }
                .keyboardShortcut("1", modifiers: .command)

                Button("Kutu (Treemap)") {
                    viewModel.viewMode = .treemap
                }
                .keyboardShortcut("2", modifiers: .command)

                Button("Çubuk Liste") {
                    viewModel.viewMode = .barList
                }
                .keyboardShortcut("3", modifiers: .command)

                Divider()

                Button("Yan Paneli Göster / Gizle") {
                    viewModel.isSidebarVisible.toggle()
                }
                .keyboardShortcut("s", modifiers: [.command, .option])
            }
        }
    }
}
