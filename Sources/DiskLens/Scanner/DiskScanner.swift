import Foundation

/// High-performance concurrent disk scanner tailored for macOS (APFS & FileProvider-aware).
final class DiskScanner: @unchecked Sendable {
    private static let resourceKeys: Set<URLResourceKey> = [
        .isDirectoryKey,
        .isSymbolicLinkKey,
        .isRegularFileKey,
        .isUbiquitousItemKey,
        .volumeIdentifierKey,
        .totalFileAllocatedSizeKey,
        .fileAllocatedSizeKey,
        .fileSizeKey
    ]

    /// Paths to skip when scanning from root `/` to avoid virtual filesystems
    /// and APFS firmlink double-counting.
    private static let excludedRootPaths: Set<String> = [
        "/dev",
        "/Volumes",
        "/System/Volumes/Data",
        "/System/Volumes/VM",
        "/System/Volumes/Preboot",
        "/System/Volumes/Update",
        "/System/Volumes/xarts",
        "/System/Volumes/iSCPreboot",
        "/System/Volumes/Hardware",
        "/private/var/vm"
    ]

    /// Path suffixes for macOS cloud storage / FileProvider roots.
    private static let cloudPathSuffixes: [String] = [
        "/Library/CloudStorage",
        "/Library/Mobile Documents",
        "/Library/Application Support/CloudDocs"
    ]

    private final class ProgressTracker: @unchecked Sendable {
        private let lock = NSLock()
        private var progress = ScanProgress()
        private var lastEmitTime: CFAbsoluteTime = 0
        private let onProgress: @Sendable (ScanProgress) -> Void

        init(onProgress: @escaping @Sendable (ScanProgress) -> Void) {
            self.onProgress = onProgress
        }

        func recordFile(bytes: Int64) {
            lock.lock()
            progress.scannedFiles += 1
            progress.totalBytes += bytes
            let now = CFAbsoluteTimeGetCurrent()
            let shouldEmit = (now - lastEmitTime) >= 0.08
            var snapshot: ScanProgress?
            if shouldEmit {
                lastEmitTime = now
                snapshot = progress
            }
            lock.unlock()

            if let snapshot {
                onProgress(snapshot)
            }
        }

        func recordFolder(path: String) {
            lock.lock()
            progress.scannedFolders += 1
            progress.currentPath = path
            let now = CFAbsoluteTimeGetCurrent()
            let shouldEmit = (now - lastEmitTime) >= 0.08
            var snapshot: ScanProgress?
            if shouldEmit {
                lastEmitTime = now
                snapshot = progress
            }
            lock.unlock()

            if let snapshot {
                onProgress(snapshot)
            }
        }

        func recordSkipped() {
            lock.lock()
            progress.skippedItems += 1
            lock.unlock()
        }

        func emitFinal() {
            lock.lock()
            let snapshot = progress
            lock.unlock()
            onProgress(snapshot)
        }
    }

    /// Scans the directory at `rootURL` concurrently and returns the root `DiskNode`.
    func scan(
        rootURL: URL,
        excludeCloudStorage: Bool = true,
        onProgress: @escaping @Sendable (ScanProgress) -> Void
    ) async throws -> DiskNode {
        let standardizedRoot = rootURL.standardizedFileURL
        let isScanningSystemRoot = (standardizedRoot.path == "/")
        let rootVolumeID = try? standardizedRoot.resourceValues(forKeys: [.volumeIdentifierKey]).volumeIdentifier as? NSObject
        // Only exclude cloud storage folders if the user did not explicitly pick a folder inside them
        let rootInsideCloud = Self.cloudPathSuffixes.contains(where: { standardizedRoot.path.contains($0) })
        let shouldExcludeCloud = excludeCloudStorage && !rootInsideCloud

        let tracker = ProgressTracker(onProgress: onProgress)

        let rootName = isScanningSystemRoot
            ? (VolumeInfo.mountedVolumes().first(where: { $0.url.path == "/" })?.name ?? "Macintosh HD")
            : standardizedRoot.lastPathComponent

        let rootNode = DiskNode(
            url: standardizedRoot,
            name: rootName,
            isDirectory: true,
            size: 0,
            itemCount: 0
        )

        let topEntries = listEntries(at: standardizedRoot, tracker: tracker)
        var topLevelFiles: [DiskNode] = []
        var topLevelDirs: [URL] = []

        for entryURL in topEntries {
            try Task.checkCancellation()

            if isScanningSystemRoot && Self.excludedRootPaths.contains(entryURL.path) {
                continue
            }

            if shouldExcludeCloud && Self.isCloudRootPath(entryURL.path) {
                tracker.recordSkipped()
                continue
            }

            guard let values = try? entryURL.resourceValues(forKeys: Self.resourceKeys) else {
                tracker.recordSkipped()
                continue
            }

            if values.isSymbolicLink == true {
                continue
            }

            if let rootVol = rootVolumeID,
               let entryVol = values.volumeIdentifier as? NSObject,
               !entryVol.isEqual(rootVol) {
                continue
            }

            if values.isDirectory == true {
                topLevelDirs.append(entryURL)
            } else {
                let bytes = allocatedSize(from: values)
                tracker.recordFile(bytes: bytes)
                let fileNode = DiskNode(
                    url: entryURL,
                    isDirectory: false,
                    size: bytes,
                    itemCount: 1,
                    parent: rootNode
                )
                topLevelFiles.append(fileNode)
            }
        }

        // Fan out top-level directories across a bounded task group for multi-core speed.
        let scannedDirs: [DiskNode] = try await withThrowingTaskGroup(of: DiskNode.self) { group in
            let maxConcurrent = max(4, ProcessInfo.processInfo.activeProcessorCount)
            var iterator = topLevelDirs.makeIterator()
            var results: [DiskNode] = []
            results.reserveCapacity(topLevelDirs.count)

            for _ in 0..<maxConcurrent {
                guard let nextDir = iterator.next() else { break }
                group.addTask {
                    try self.scanDirectorySync(
                        url: nextDir,
                        isSystemRootScan: isScanningSystemRoot,
                        rootVolumeID: rootVolumeID,
                        excludeCloud: shouldExcludeCloud,
                        tracker: tracker
                    )
                }
            }

            while let dirNode = try await group.next() {
                results.append(dirNode)
                if let nextDir = iterator.next() {
                    group.addTask {
                        try self.scanDirectorySync(
                            url: nextDir,
                            isSystemRootScan: isScanningSystemRoot,
                            rootVolumeID: rootVolumeID,
                            excludeCloud: shouldExcludeCloud,
                            tracker: tracker
                        )
                    }
                }
            }
            return results
        }

        var allChildren = topLevelFiles + scannedDirs
        allChildren.sort { $0.size > $1.size }

        var totalSize: Int64 = 0
        var totalItems = 0
        for child in allChildren {
            child.parent = rootNode
            totalSize += child.size
            totalItems += child.itemCount
        }

        rootNode.children = allChildren
        rootNode.size = totalSize
        rootNode.itemCount = totalItems

        tracker.emitFinal()
        return rootNode
    }

    private func scanDirectorySync(
        url: URL,
        isSystemRootScan: Bool,
        rootVolumeID: NSObject?,
        excludeCloud: Bool,
        tracker: ProgressTracker
    ) throws -> DiskNode {
        try Task.checkCancellation()

        if isSystemRootScan && Self.excludedRootPaths.contains(url.path) {
            return DiskNode(url: url, isDirectory: true, size: 0, itemCount: 0)
        }

        if excludeCloud && Self.isCloudRootPath(url.path) {
            tracker.recordSkipped()
            return DiskNode(url: url, isDirectory: true, size: 0, itemCount: 0)
        }

        tracker.recordFolder(path: url.path)

        let entries = listEntries(at: url, tracker: tracker)
        var children: [DiskNode] = []
        children.reserveCapacity(entries.count)

        var dirSize: Int64 = 0
        var dirItemCount = 0

        for entryURL in entries {
            try Task.checkCancellation()

            if isSystemRootScan && Self.excludedRootPaths.contains(entryURL.path) {
                continue
            }

            if excludeCloud && Self.isCloudRootPath(entryURL.path) {
                tracker.recordSkipped()
                continue
            }

            guard let values = try? entryURL.resourceValues(forKeys: Self.resourceKeys) else {
                tracker.recordSkipped()
                continue
            }

            if values.isSymbolicLink == true {
                continue
            }

            // Stay strictly on the selected volume (skips FUSE/network/external mounts)
            if let rootVol = rootVolumeID,
               let entryVol = values.volumeIdentifier as? NSObject,
               !entryVol.isEqual(rootVol) {
                continue
            }

            if values.isDirectory == true {
                let childDir = try scanDirectorySync(
                    url: entryURL,
                    isSystemRootScan: isSystemRootScan,
                    rootVolumeID: rootVolumeID,
                    excludeCloud: excludeCloud,
                    tracker: tracker
                )
                dirSize += childDir.size
                dirItemCount += childDir.itemCount
                children.append(childDir)
            } else {
                let bytes = allocatedSize(from: values)
                tracker.recordFile(bytes: bytes)
                dirSize += bytes
                dirItemCount += 1
                children.append(DiskNode(
                    url: entryURL,
                    isDirectory: false,
                    size: bytes,
                    itemCount: 1
                ))
            }
        }

        children.sort { $0.size > $1.size }
        let node = DiskNode(
            url: url,
            isDirectory: true,
            size: dirSize,
            itemCount: max(1, dirItemCount),
            children: children
        )
        for child in children {
            child.parent = node
        }
        return node
    }

    private static func isCloudRootPath(_ path: String) -> Bool {
        for suffix in cloudPathSuffixes {
            if path.hasSuffix(suffix) {
                return true
            }
        }
        return false
    }

    private func listEntries(at url: URL, tracker: ProgressTracker) -> [URL] {
        do {
            return try FileManager.default.contentsOfDirectory(
                at: url,
                includingPropertiesForKeys: Array(Self.resourceKeys),
                options: [.skipsSubdirectoryDescendants]
            )
        } catch {
            tracker.recordSkipped()
            return []
        }
    }

    /// Returns actual locally-allocated bytes on disk.
    /// Never falls back to logical `fileSize` when `totalFileAllocatedSize == 0`
    /// so dataless / cloud-only files are reported as 0 bytes locally.
    private func allocatedSize(from values: URLResourceValues) -> Int64 {
        if let totalAllocated = values.totalFileAllocatedSize {
            return Int64(max(0, totalAllocated))
        }
        if let fileAllocated = values.fileAllocatedSize {
            return Int64(max(0, fileAllocated))
        }
        if values.isUbiquitousItem == true {
            return 0
        }
        if let logical = values.fileSize {
            return Int64(max(0, logical))
        }
        return 0
    }
}
