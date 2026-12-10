import Foundation
import SwiftUI

/// Represents a file or folder in the scanned directory tree.
final class DiskNode: Identifiable, Hashable, @unchecked Sendable {
    let id = UUID()
    let url: URL
    let name: String
    let isDirectory: Bool
    var size: Int64
    var itemCount: Int
    var children: [DiskNode]
    weak var parent: DiskNode?

    init(
        url: URL,
        name: String? = nil,
        isDirectory: Bool,
        size: Int64 = 0,
        itemCount: Int = 1,
        children: [DiskNode] = [],
        parent: DiskNode? = nil
    ) {
        self.url = url
        self.name = name ?? (url.lastPathComponent.isEmpty ? url.path : url.lastPathComponent)
        self.isDirectory = isDirectory
        self.size = size
        self.itemCount = itemCount
        self.children = children
        self.parent = parent
    }

    static func == (lhs: DiskNode, rhs: DiskNode) -> Bool {
        lhs.id == rhs.id
    }

    func hash(into hasher: inout Hasher) {
        hasher.combine(id)
    }

    /// Returns the path of nodes from the scan root down to this node.
    var breadcrumbPath: [DiskNode] {
        var path: [DiskNode] = []
        var current: DiskNode? = self
        while let node = current {
            path.append(node)
            current = node.parent
        }
        return path.reversed()
    }

    /// Formats a byte count into a human-readable string (e.g., "12,4 GB").
    static func formatBytes(_ bytes: Int64) -> String {
        let formatter = ByteCountFormatter()
        formatter.allowedUnits = [.useBytes, .useKB, .useMB, .useGB, .useTB]
        formatter.countStyle = .file
        formatter.includesUnit = true
        formatter.isAdaptive = true
        return formatter.string(fromByteCount: bytes)
    }
}

/// Information about a mounted macOS disk volume.
struct VolumeInfo: Identifiable, Hashable {
    let id = UUID()
    let url: URL
    let name: String
    let totalCapacity: Int64
    let availableCapacity: Int64

    var usedCapacity: Int64 {
        max(0, totalCapacity - availableCapacity)
    }

    var usedFraction: Double {
        guard totalCapacity > 0 else { return 0 }
        return min(1.0, max(0.0, Double(usedCapacity) / Double(totalCapacity)))
    }

    static func mountedVolumes() -> [VolumeInfo] {
        let keys: [URLResourceKey] = [
            .volumeNameKey,
            .volumeTotalCapacityKey,
            .volumeAvailableCapacityForImportantUsageKey,
            .volumeAvailableCapacityKey,
            .volumeIsLocalKey,
            .volumeIsInternalKey
        ]

        guard let urls = FileManager.default.mountedVolumeURLs(
            includingResourceValuesForKeys: keys,
            options: [.skipHiddenVolumes]
        ) else {
            return []
        }

        var volumes: [VolumeInfo] = []
        for url in urls {
            guard let values = try? url.resourceValues(forKeys: Set(keys)) else { continue }
            let total = Int64(values.volumeTotalCapacity ?? 0)
            guard total > 0 else { continue }

            let available: Int64
            if let important = values.volumeAvailableCapacityForImportantUsage, important > 0 {
                available = important
            } else {
                available = Int64(values.volumeAvailableCapacity ?? 0)
            }

            let name = values.volumeName ?? url.lastPathComponent
            volumes.append(VolumeInfo(
                url: url,
                name: name.isEmpty ? "Macintosh HD" : name,
                totalCapacity: total,
                availableCapacity: available
            ))
        }
        return volumes
    }
}

/// Live progress state emitted during a disk scan.
struct ScanProgress: Sendable {
    var scannedFiles: Int = 0
    var scannedFolders: Int = 0
    var totalBytes: Int64 = 0
    var currentPath: String = ""
    var skippedItems: Int = 0
}
