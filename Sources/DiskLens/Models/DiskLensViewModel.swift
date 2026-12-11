import AppKit
import Combine
import Foundation
import SwiftUI

struct SunburstSlice: Identifiable {
    let id: UUID
    let node: DiskNode
    let depth: Int          // 1...maxDepth
    let startAngle: Double  // radians, 0 at 12 o'clock, clockwise
    let endAngle: Double
    let hue: Double
    let color: Color
    let ancestorIDs: Set<UUID>

    var angularSpan: Double {
        endAngle - startAngle
    }
}

@MainActor
final class DiskLensViewModel: ObservableObject {
    enum ScreenState {
        case home
        case scanning(targetURL: URL)
        case results
    }

    static let maxSunburstDepth = 5
    private static let minVisibleAngle: Double = 0.012 // ~0.7 degrees

    @Published var state: ScreenState = .home
    @Published var volumes: [VolumeInfo] = []
    @Published var scanProgress = ScanProgress()
    @Published var scanRoot: DiskNode?
    @Published var currentRoot: DiskNode?
    @Published var lastScanDate: Date?
    @Published var slices: [SunburstSlice] = []
    @Published var hoveredNode: DiskNode?
    @Published var isHoveringCenter: Bool = false
    @Published var searchText: String = ""
    @Published var hoveredCardID: String?
    @Published var excludeCloudStorage: Bool = true
    @Published var errorMessage: String?

    private var scanTask: Task<Void, Never>?
    private let scanner = DiskScanner()

    init() {
        refreshVolumes()
        loadCachedScanOnStartup()
    }

    private func loadCachedScanOnStartup() {
        Task { [weak self] in
            let loaded = await Task.detached(priority: .utility) {
                ScanCache.load()
            }.value

            guard let self, let loaded else { return }
            // Do not overwrite if user already started or completed a scan
            guard self.scanRoot == nil else { return }
            self.scanRoot = loaded.root
            self.currentRoot = loaded.root
            self.lastScanDate = loaded.scannedAt
            self.scanProgress.skippedItems = loaded.skippedItems
        }
    }

    func refreshVolumes() {
        volumes = VolumeInfo.mountedVolumes()
    }

    func pickFolderAndScan() {
        let panel = NSOpenPanel()
        panel.title = "Taranacak Klasörü Seçin"
        panel.message = "Disk kullanımını analiz etmek istediğiniz klasörü veya diski seçin."
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = false
        panel.showsHiddenFiles = true

        if panel.runModal() == .OK, let url = panel.url {
            startScan(at: url)
        }
    }

    func startScan(at url: URL) {
        cancelScan()
        errorMessage = nil
        scanProgress = ScanProgress(currentPath: url.path)
        state = .scanning(targetURL: url)

        let scanner = self.scanner
        let excludeCloud = self.excludeCloudStorage
        scanTask = Task { [weak self] in
            guard let strongSelf = self else { return }
            do {
                let root = try await scanner.scan(
                    rootURL: url,
                    excludeCloudStorage: excludeCloud
                ) { [weak strongSelf] progress in
                    Task { @MainActor [weak strongSelf] in
                        strongSelf?.scanProgress = progress
                    }
                }
                guard !Task.isCancelled else { return }
                let now = Date()
                strongSelf.scanRoot = root
                strongSelf.lastScanDate = now
                strongSelf.setCurrentRoot(root)
                strongSelf.state = .results

                let skipped = strongSelf.scanProgress.skippedItems
                Task.detached(priority: .utility) {
                    ScanCache.save(root: root, scannedAt: now, skippedItems: skipped)
                }
            } catch is CancellationError {
                strongSelf.state = .home
            } catch {
                strongSelf.errorMessage = "Tarama sırasında hata oluştu: \(error.localizedDescription)"
                strongSelf.state = .home
            }
        }
    }

    func cancelScan() {
        scanTask?.cancel()
        scanTask = nil
        if case .scanning = state {
            state = .home
        }
    }

    /// Returns to the Home screen WITHOUT discarding the last scan results.
    func goHome() {
        cancelScan()
        hoveredNode = nil
        isHoveringCenter = false
        refreshVolumes()
        state = .home
    }

    /// Reopens the last scan in the interactive explorer right where the user left off.
    func resumeLastScan() {
        guard let target = currentRoot ?? scanRoot else { return }
        if slices.isEmpty || currentRoot?.id != target.id {
            setCurrentRoot(target)
        }
        state = .results
    }

    /// Explicitly removes the saved last scan from memory and disk cache.
    func clearLastScan() {
        scanRoot = nil
        currentRoot = nil
        lastScanDate = nil
        slices = []
        hoveredNode = nil
        isHoveringCenter = false
        searchText = ""
        Task.detached(priority: .utility) {
            ScanCache.clear()
        }
    }

    func rescanCurrent() {
        guard let target = scanRoot?.url else { return }
        startScan(at: target)
    }

    func setCurrentRoot(_ node: DiskNode) {
        hoveredNode = nil
        isHoveringCenter = false
        searchText = ""
        currentRoot = node
        slices = Self.buildSlices(for: node)
    }

    func drillInto(_ node: DiskNode) {
        guard node.isDirectory, !node.children.isEmpty else { return }
        setCurrentRoot(node)
    }

    func stepUp() {
        guard let parent = currentRoot?.parent else { return }
        setCurrentRoot(parent)
    }

    func revealInFinder(_ node: DiskNode) {
        NSWorkspace.shared.activateFileViewerSelecting([node.url])
    }

    // MARK: - Sunburst Slice Geometry Builder

    private static func buildSlices(for rootNode: DiskNode) -> [SunburstSlice] {
        var result: [SunburstSlice] = []
        guard rootNode.size > 0 else { return result }

        let total = Double(rootNode.size)
        var currentAngle: Double = 0

        for (index, child) in rootNode.children.enumerated() {
            guard child.size > 0 else { continue }
            let span = (Double(child.size) / total) * (2.0 * .pi)
            let start = currentAngle
            let end = currentAngle + span
            currentAngle = end

            if span < minVisibleAngle {
                continue
            }

            let hue = SunburstPalette.topLevelHue(for: index)
            let color = SunburstPalette.color(
                hue: hue,
                depth: 1,
                siblingIndex: 0,
                isDirectory: child.isDirectory
            )

            result.append(SunburstSlice(
                id: child.id,
                node: child,
                depth: 1,
                startAngle: start,
                endAngle: end,
                hue: hue,
                color: color,
                ancestorIDs: [rootNode.id]
            ))

            if child.isDirectory && !child.children.isEmpty {
                appendChildren(
                    of: child,
                    depth: 2,
                    startAngle: start,
                    endAngle: end,
                    parentHue: hue,
                    ancestors: [rootNode.id, child.id],
                    into: &result
                )
            }
        }

        return result
    }

    private static func appendChildren(
        of parent: DiskNode,
        depth: Int,
        startAngle: Double,
        endAngle: Double,
        parentHue: Double,
        ancestors: Set<UUID>,
        into result: inout [SunburstSlice]
    ) {
        guard depth <= maxSunburstDepth, parent.size > 0 else { return }

        let parentSpan = endAngle - startAngle
        let total = Double(parent.size)
        var cursor = startAngle

        for (idx, child) in parent.children.enumerated() {
            guard child.size > 0 else { continue }
            let span = (Double(child.size) / total) * parentSpan
            let childStart = cursor
            let childEnd = cursor + span
            cursor = childEnd

            if span < minVisibleAngle {
                continue
            }

            let color = SunburstPalette.color(
                hue: parentHue,
                depth: depth,
                siblingIndex: idx,
                isDirectory: child.isDirectory
            )

            result.append(SunburstSlice(
                id: child.id,
                node: child,
                depth: depth,
                startAngle: childStart,
                endAngle: childEnd,
                hue: parentHue,
                color: color,
                ancestorIDs: ancestors
            ))

            if depth < maxSunburstDepth && child.isDirectory && !child.children.isEmpty {
                var nextAncestors = ancestors
                nextAncestors.insert(child.id)
                appendChildren(
                    of: child,
                    depth: depth + 1,
                    startAngle: childStart,
                    endAngle: childEnd,
                    parentHue: parentHue,
                    ancestors: nextAncestors,
                    into: &result
                )
            }
        }
    }
}
