import AppKit
import SwiftUI

/// Full-width sorted percentage-bar list visualization conforming to `DiskVisualization`.
struct BarListView: DiskVisualization {
    let rootNode: DiskNode
    @Binding var hoveredNode: DiskNode?
    @Binding var searchText: String
    let actions: DiskVisualizationActions

    private var filteredItems: [(index: Int, node: DiskNode)] {
        let all = Array(rootNode.children.enumerated()).map { (index: $0.offset, node: $0.element) }
        let trimmed = searchText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return all }
        return all.filter { $0.node.name.localizedCaseInsensitiveContains(trimmed) }
    }

    var body: some View {
        VStack(spacing: 0) {
            // Search & Summary Header
            HStack(spacing: 12) {
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                    TextField("Bu klasörde ara...", text: $searchText)
                        .textFieldStyle(.plain)
                        .font(.callout)
                    if !searchText.isEmpty {
                        Button {
                            searchText = ""
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .foregroundStyle(.secondary)
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .frame(maxWidth: 320)
                .background(.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 8))

                Spacer()

                Text("\(filteredItems.count) öğe  •  Toplam \(DiskNode.formatBytes(rootNode.size))")
                    .font(.system(size: 12, weight: .medium, design: .rounded))
                    .foregroundStyle(.secondary)
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 12)

            Divider().opacity(0.35)

            // Column headers
            HStack(spacing: 12) {
                Text("Ad")
                    .frame(maxWidth: .infinity, alignment: .leading)
                Text("Oran")
                    .frame(width: 210, alignment: .leading)
                Text("Öğe")
                    .frame(width: 72, alignment: .trailing)
                Text("Boyut")
                    .frame(width: 90, alignment: .trailing)
                Spacer().frame(width: 56)
            }
            .font(.system(size: 11, weight: .semibold))
            .foregroundStyle(.tertiary)
            .padding(.horizontal, 24)
            .padding(.vertical, 7)

            Divider().opacity(0.25)

            if filteredItems.isEmpty {
                VStack(spacing: 8) {
                    Image(systemName: "tray")
                        .font(.title2)
                        .foregroundStyle(.tertiary)
                    Text(searchText.isEmpty ? "Bu klasör boş" : "Eşleşen öğe bulunamadı")
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    LazyVStack(spacing: 3) {
                        ForEach(filteredItems, id: \.node.id) { item in
                            BarListRow(
                                node: item.node,
                                color: SunburstPalette.topLevelColor(
                                    for: item.index,
                                    isDirectory: item.node.isDirectory
                                ),
                                fraction: rootNode.size > 0
                                    ? Double(item.node.size) / Double(rootNode.size)
                                    : 0,
                                isHovered: hoveredNode?.id == item.node.id,
                                actions: actions
                            )
                            .onHover { hovering in
                                if hovering {
                                    hoveredNode = item.node
                                } else if hoveredNode?.id == item.node.id {
                                    hoveredNode = nil
                                }
                            }
                        }
                    }
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                }
            }
        }
    }
}

private struct BarListRow: View {
    let node: DiskNode
    let color: Color
    let fraction: Double
    let isHovered: Bool
    let actions: DiskVisualizationActions

    var body: some View {
        HStack(spacing: 12) {
            // Color dot + icon + name
            HStack(spacing: 10) {
                Circle()
                    .fill(color)
                    .frame(width: 10, height: 10)

                Image(systemName: node.isDirectory ? "folder.fill" : "doc.fill")
                    .font(.system(size: 14))
                    .foregroundStyle(node.isDirectory ? color : .secondary)
                    .frame(width: 18)

                Text(node.name)
                    .font(.system(size: 13, weight: isHovered ? .semibold : .regular))
                    .lineLimit(1)
                    .truncationMode(.middle)
            }
            .frame(maxWidth: .infinity, alignment: .leading)

            // Proportional percentage bar + %
            HStack(spacing: 8) {
                GeometryReader { geo in
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(.white.opacity(0.08))
                        Capsule()
                            .fill(color.opacity(0.90))
                            .frame(width: max(3, geo.size.width * min(1, max(0, fraction))))
                    }
                }
                .frame(height: 8)

                Text(formattedPercent)
                    .font(.system(size: 11.5, weight: .medium, design: .rounded))
                    .foregroundStyle(.secondary)
                    .frame(width: 42, alignment: .trailing)
            }
            .frame(width: 210)

            // Item count
            Text(node.isDirectory ? "\(node.itemCount)" : "—")
                .font(.system(size: 11.5, design: .rounded))
                .foregroundStyle(.tertiary)
                .frame(width: 72, alignment: .trailing)

            // Size
            Text(DiskNode.formatBytes(node.size))
                .font(.system(size: 13, weight: .semibold, design: .rounded))
                .frame(width: 90, alignment: .trailing)

            // Quick hover actions (Finder + Trash)
            HStack(spacing: 6) {
                if isHovered {
                    Button {
                        actions.onRevealInFinder(node)
                    } label: {
                        Image(systemName: "arrow.up.forward.square")
                            .font(.system(size: 12.5))
                            .foregroundStyle(.secondary)
                    }
                    .buttonStyle(.plain)
                    .help("Finder'da Göster")

                    Button {
                        actions.onTrashItem(node)
                    } label: {
                        Image(systemName: "trash")
                            .font(.system(size: 12.5))
                            .foregroundStyle(.red.opacity(0.85))
                    }
                    .buttonStyle(.plain)
                    .help("Çöp Kutusuna Taşı (Sil)")
                } else if node.isDirectory && !node.children.isEmpty {
                    Image(systemName: "chevron.right")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundStyle(.tertiary)
                }
            }
            .frame(width: 56, alignment: .trailing)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(
            RoundedRectangle(cornerRadius: 8)
                .fill(isHovered ? Color.white.opacity(0.09) : Color.white.opacity(0.02))
        )
        .contentShape(Rectangle())
        .onTapGesture {
            if node.isDirectory && !node.children.isEmpty {
                actions.onDrillDown(node)
            }
        }
        .contextMenu {
            if node.isDirectory && !node.children.isEmpty {
                Button("Klasörün İçine Gir") { actions.onDrillDown(node) }
            }
            Button("Finder'da Göster") { actions.onRevealInFinder(node) }
            Button("Yolu Kopyala") { actions.onCopyPath(node) }
            Button("Başka Klasöre Taşı...") { actions.onMoveItem(node) }
            Divider()
            Button("Çöp Kutusuna Taşı (Sil)", role: .destructive) { actions.onTrashItem(node) }
        }
    }

    private var formattedPercent: String {
        let pct = fraction * 100.0
        if pct >= 10 { return String(format: "%.0f%%", pct) }
        if pct >= 0.1 { return String(format: "%.1f%%", pct) }
        return "<0.1%"
    }
}
