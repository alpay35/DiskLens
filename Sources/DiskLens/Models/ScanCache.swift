import Foundation

/// Compact disk cache for persisting the last completed scan across app restarts.
enum ScanCache {
    struct CachedNode: Codable {
        let p: String         // full path
        let n: String         // display name
        let d: Bool           // isDirectory
        let s: Int64          // size
        let c: Int            // itemCount
        let k: [CachedNode]?  // children (omitted for files / empty dirs)
    }

    struct CachedScan: Codable {
        let version: Int
        let scannedAt: Date
        let skippedItems: Int
        let root: CachedNode
    }

    struct LoadedScan: Sendable {
        let root: DiskNode
        let scannedAt: Date
        let skippedItems: Int
    }

    private static var cacheFileURL: URL? {
        guard let appSupport = FileManager.default.urls(
            for: .applicationSupportDirectory,
            in: .userDomainMask
        ).first else {
            return nil
        }
        let dir = appSupport.appendingPathComponent("DiskLens", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir.appendingPathComponent("last_scan.lzfse")
    }

    static func save(root: DiskNode, scannedAt: Date, skippedItems: Int) {
        guard let url = cacheFileURL else { return }
        let payload = CachedScan(
            version: 1,
            scannedAt: scannedAt,
            skippedItems: skippedItems,
            root: encodeNode(root)
        )
        do {
            let encoder = JSONEncoder()
            encoder.dateEncodingStrategy = .iso8601
            let raw = try encoder.encode(payload)
            let compressed = try (raw as NSData).compressed(using: .lzfse)
            try compressed.write(to: url, options: .atomic)
        } catch {
            // Non-fatal: cache write failure should not interrupt the user
        }
    }

    static func load() -> LoadedScan? {
        guard let url = cacheFileURL,
              FileManager.default.fileExists(atPath: url.path) else {
            return nil
        }
        do {
            let compressed = try Data(contentsOf: url) as NSData
            let raw = try compressed.decompressed(using: .lzfse) as Data
            let decoder = JSONDecoder()
            decoder.dateDecodingStrategy = .iso8601
            let payload = try decoder.decode(CachedScan.self, from: raw)
            let root = decodeNode(payload.root, parent: nil)
            return LoadedScan(
                root: root,
                scannedAt: payload.scannedAt,
                skippedItems: payload.skippedItems
            )
        } catch {
            return nil
        }
    }

    static func clear() {
        guard let url = cacheFileURL else { return }
        try? FileManager.default.removeItem(at: url)
    }

    private static func encodeNode(_ node: DiskNode) -> CachedNode {
        let kids: [CachedNode]? = node.children.isEmpty ? nil : node.children.map { encodeNode($0) }
        return CachedNode(
            p: node.url.path,
            n: node.name,
            d: node.isDirectory,
            s: node.size,
            c: node.itemCount,
            k: kids
        )
    }

    private static func decodeNode(_ cached: CachedNode, parent: DiskNode?) -> DiskNode {
        let node = DiskNode(
            url: URL(fileURLWithPath: cached.p),
            name: cached.n,
            isDirectory: cached.d,
            size: cached.s,
            itemCount: cached.c,
            parent: parent
        )
        if let kids = cached.k, !kids.isEmpty {
            node.children = kids.map { decodeNode($0, parent: node) }
        }
        return node
    }
}
