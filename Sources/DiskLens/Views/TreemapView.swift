import AppKit
import SwiftUI

struct TreemapTile: Identifiable {
    let id: UUID
    let node: DiskNode
    let rect: CGRect
    let color: Color
    let fraction: Double
}

/// Squarified Treemap visualization conforming to `DiskVisualization`.
/// Uses the exact same `DiskNode` tree, color palette, hover sync, and right-click actions.
struct TreemapView: DiskVisualization {
    let rootNode: DiskNode
    @Binding var hoveredNode: DiskNode?
    let actions: DiskVisualizationActions

    var body: some View {
        VStack(spacing: 10) {
            // Subtle hover tooltip bar above treemap
            hoverInfoBar

            GeometryReader { geo in
                let bounds = CGRect(origin: .zero, size: geo.size)
                let tiles = computeTiles(in: bounds)

                ZStack(alignment: .topLeading) {
                    if tiles.isEmpty {
                        VStack(spacing: 8) {
                            Image(systemName: "square.grid.2x2")
                                .font(.title)
                                .foregroundStyle(.tertiary)
                            Text("Görüntülenecek veri yok")
                                .foregroundStyle(.secondary)
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                    } else {
                        Canvas { context, _ in
                            let hoveredID = hoveredNode?.id
                            for tile in tiles {
                                let insetRect = tile.rect.insetBy(dx: 1.5, dy: 1.5)
                                guard insetRect.width > 1, insetRect.height > 1 else { continue }
                                let isHovered = (tile.node.id == hoveredID)
                                let corner: CGFloat = min(8, min(insetRect.width, insetRect.height) * 0.18)
                                let rounded = Path(roundedRect: insetRect, cornerRadius: corner)

                                let opacity: Double
                                if hoveredID == nil {
                                    opacity = 0.88
                                } else if isHovered {
                                    opacity = 1.0
                                } else {
                                    opacity = 0.42
                                }

                                context.fill(rounded, with: .color(tile.color.opacity(opacity)))
                                context.stroke(
                                    rounded,
                                    with: .color(isHovered ? .white.opacity(0.95) : .black.opacity(0.28)),
                                    lineWidth: isHovered ? 2.0 : 0.8
                                )

                                // Draw tile label when tile is large enough
                                if insetRect.width >= 56 && insetRect.height >= 34 {
                                    let pad: CGFloat = 7
                                    let textWidth = insetRect.width - pad * 2
                                    let iconPrefix = tile.node.isDirectory ? "📁 " : ""
                                    let nameText = Text(iconPrefix + tile.node.name)
                                        .font(.system(size: min(13, max(10, insetRect.height * 0.16)), weight: .semibold))
                                        .foregroundColor(.white)
                                    let resolvedName = context.resolve(nameText)
                                    context.draw(
                                        resolvedName,
                                        in: CGRect(
                                            x: insetRect.minX + pad,
                                            y: insetRect.minY + pad,
                                            width: textWidth,
                                            height: 18
                                        )
                                    )

                                    if insetRect.height >= 50 {
                                        let sizeStr = DiskNode.formatBytes(tile.node.size)
                                        let pctStr = tile.fraction * 100 >= 1
                                            ? String(format: " (%.0f%%)", tile.fraction * 100)
                                            : ""
                                        let subText = Text(sizeStr + pctStr)
                                            .font(.system(size: 10.5, weight: .medium, design: .rounded))
                                            .foregroundColor(.white.opacity(0.85))
                                        let resolvedSub = context.resolve(subText)
                                        context.draw(
                                            resolvedSub,
                                            in: CGRect(
                                                x: insetRect.minX + pad,
                                                y: insetRect.minY + pad + 18,
                                                width: textWidth,
                                                height: 16
                                            )
                                        )
                                    }
                                }
                            }
                        }
                        .contentShape(Rectangle())
                        .onContinuousHover { phase in
                            switch phase {
                            case .active(let pt):
                                hoveredNode = tiles.first(where: { $0.rect.contains(pt) })?.node
                            case .ended:
                                hoveredNode = nil
                            }
                        }
                        .onTapGesture(coordinateSpace: .local) { pt in
                            if let tile = tiles.first(where: { $0.rect.contains(pt) }),
                               tile.node.isDirectory,
                               !tile.node.children.isEmpty {
                                actions.onDrillDown(tile.node)
                            }
                        }
                        .overlay(
                            RightClickCatcher { pt, nsView, event in
                                if let tile = tiles.first(where: { $0.rect.contains(pt) }) {
                                    hoveredNode = tile.node
                                    NativeNodeMenu.show(for: tile.node, event: event, in: nsView, actions: actions)
                                }
                            }
                        )
                    }
                }
            }
        }
    }

    private var hoverInfoBar: some View {
        let display = hoveredNode ?? rootNode
        let pctText: String = {
            guard rootNode.size > 0 else { return "" }
            let p = Double(display.size) / Double(rootNode.size) * 100.0
            if hoveredNode == nil { return "100%" }
            return p >= 10 ? String(format: "%.0f%%", p) : p >= 0.1 ? String(format: "%.1f%%", p) : "<0.1%"
        }()

        return HStack(spacing: 10) {
            Image(systemName: display.isDirectory ? "folder.fill" : "doc.fill")
                .foregroundStyle(display.isDirectory ? Color.accentColor : .secondary)
            Text(display.name)
                .font(.system(size: 13, weight: .semibold))
                .lineLimit(1)
                .truncationMode(.middle)
            Text(DiskNode.formatBytes(display.size))
                .font(.system(size: 12.5, weight: .bold, design: .rounded))
                .foregroundStyle(Color.accentColor)
            if !pctText.isEmpty {
                Text(pctText)
                    .font(.system(size: 11, weight: .semibold, design: .rounded))
                    .padding(.horizontal, 7)
                    .padding(.vertical, 2)
                    .background(.white.opacity(0.08), in: Capsule())
            }
            Spacer()
            Text("Sol tık: Klasöre gir  •  Sağ tık: İşlem menüsü / Sil")
                .font(.caption2)
                .foregroundStyle(.tertiary)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 7)
        .background(.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 8))
    }

    // MARK: - Squarified Treemap Layout

    private func computeTiles(in bounds: CGRect) -> [TreemapTile] {
        guard bounds.width > 4, bounds.height > 4, rootNode.size > 0 else { return [] }
        let items = Array(rootNode.children.enumerated()).filter { $0.element.size > 0 }
        guard !items.isEmpty else { return [] }

        let totalBytes = Double(items.reduce(Int64(0)) { $0 + $1.element.size })
        guard totalBytes > 0 else { return [] }
        let totalArea = Double(bounds.width * bounds.height)

        var weighted: [(index: Int, node: DiskNode, area: Double)] = items.map { item in
            let frac = Double(item.element.size) / totalBytes
            return (item.offset, item.element, frac * totalArea)
        }
        // Cap tiny invisible slivers to keep rendering snappy
        if weighted.count > 250 {
            weighted = Array(weighted.prefix(250))
        }

        var output: [TreemapTile] = []
        output.reserveCapacity(weighted.count)

        var remainingRect = bounds
        var cursor = 0

        while cursor < weighted.count && remainingRect.width > 1 && remainingRect.height > 1 {
            let shortSide = Double(min(remainingRect.width, remainingRect.height))
            var row: [(index: Int, node: DiskNode, area: Double)] = [weighted[cursor]]
            cursor += 1
            var rowSum = row[0].area

            while cursor < weighted.count {
                let candidate = weighted[cursor]
                let currentWorst = worstAspectRatio(row: row, sum: rowSum, side: shortSide)
                var nextRow = row
                nextRow.append(candidate)
                let nextSum = rowSum + candidate.area
                let nextWorst = worstAspectRatio(row: nextRow, sum: nextSum, side: shortSide)

                if nextWorst <= currentWorst {
                    row = nextRow
                    rowSum = nextSum
                    cursor += 1
                } else {
                    break
                }
            }

            // Lay out `row` along the shorter side of `remainingRect`
            let horizontalStrip = remainingRect.width >= remainingRect.height
            let stripThickness = CGFloat(rowSum / max(1.0, shortSide))

            if horizontalStrip {
                var y = remainingRect.minY
                let w = min(stripThickness, remainingRect.width)
                for entry in row {
                    let h = CGFloat(entry.area / max(1.0, Double(w)))
                    let r = CGRect(x: remainingRect.minX, y: y, width: w, height: min(h, remainingRect.maxY - y))
                    y += h
                    output.append(makeTile(entry: entry, rect: r, totalBytes: totalBytes))
                }
                remainingRect = CGRect(
                    x: remainingRect.minX + w,
                    y: remainingRect.minY,
                    width: max(0, remainingRect.width - w),
                    height: remainingRect.height
                )
            } else {
                var x = remainingRect.minX
                let h = min(stripThickness, remainingRect.height)
                for entry in row {
                    let w = CGFloat(entry.area / max(1.0, Double(h)))
                    let r = CGRect(x: x, y: remainingRect.minY, width: min(w, remainingRect.maxX - x), height: h)
                    x += w
                    output.append(makeTile(entry: entry, rect: r, totalBytes: totalBytes))
                }
                remainingRect = CGRect(
                    x: remainingRect.minX,
                    y: remainingRect.minY + h,
                    width: remainingRect.width,
                    height: max(0, remainingRect.height - h)
                )
            }
        }

        return output
    }

    private func worstAspectRatio(
        row: [(index: Int, node: DiskNode, area: Double)],
        sum: Double,
        side: Double
    ) -> Double {
        guard !row.isEmpty, sum > 0, side > 0 else { return .infinity }
        let s2 = side * side
        let sum2 = sum * sum
        var worst: Double = 0
        for item in row {
            let a = max(0.0001, item.area)
            let r1 = (s2 * a) / sum2
            let r2 = sum2 / (s2 * a)
            worst = max(worst, max(r1, r2))
        }
        return worst
    }

    private func makeTile(
        entry: (index: Int, node: DiskNode, area: Double),
        rect: CGRect,
        totalBytes: Double
    ) -> TreemapTile {
        TreemapTile(
            id: entry.node.id,
            node: entry.node,
            rect: rect,
            color: SunburstPalette.topLevelColor(for: entry.index, isDirectory: entry.node.isDirectory),
            fraction: Double(entry.node.size) / totalBytes
        )
    }
}
