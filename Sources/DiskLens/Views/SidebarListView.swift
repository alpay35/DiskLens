import SwiftUI

struct SidebarListView: View {
    let rootNode: DiskNode
    @Binding var hoveredNode: DiskNode?
    @Binding var searchText: String
    let onDrillDown: (DiskNode) -> Void
    let onRevealInFinder: (DiskNode) -> Void

    private var indexedChildren: [(index: Int, node: DiskNode)] {
        let all = Array(rootNode.children.enumerated()).map { (index: $0.offset, node: $0.element) }
        guard !searchText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return all
        }
        return all.filter { $0.node.name.localizedCaseInsensitiveContains(searchText) }
    }

    var body: some View {
        VStack(spacing: 0) {
            // Header
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text(rootNode.name)
                        .font(.headline)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Spacer()
                    Text(DiskNode.formatBytes(rootNode.size))
                        .font(.system(.subheadline, design: .rounded, weight: .bold))
                        .foregroundStyle(.secondary)
                }

                // Search filter
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                    TextField("Klasör veya dosya ara...", text: $searchText)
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
                .padding(.horizontal, 8)
                .padding(.vertical, 6)
                .background(.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
            }
            .padding(14)

            Divider()
                .opacity(0.4)

            // List of children
            if indexedChildren.isEmpty {
                VStack(spacing: 8) {
                    Image(systemName: "tray")
                        .font(.title2)
                        .foregroundStyle(.tertiary)
                    Text(searchText.isEmpty ? "Bu klasör boş" : "Eşleşen öğe bulunamadı")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                ScrollView {
                    LazyVStack(spacing: 2) {
                        ForEach(indexedChildren, id: \.node.id) { item in
                            SidebarRowView(
                                node: item.node,
                                color: SunburstPalette.topLevelColor(
                                    for: item.index,
                                    isDirectory: item.node.isDirectory
                                ),
                                fraction: rootNode.size > 0
                                    ? Double(item.node.size) / Double(rootNode.size)
                                    : 0,
                                isHovered: hoveredNode?.id == item.node.id,
                                onTap: {
                                    if item.node.isDirectory && !item.node.children.isEmpty {
                                        onDrillDown(item.node)
                                    }
                                },
                                onReveal: {
                                    onRevealInFinder(item.node)
                                }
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
                    .padding(8)
                }
            }
        }
        .background(.black.opacity(0.18))
    }
}

private struct SidebarRowView: View {
    let node: DiskNode
    let color: Color
    let fraction: Double
    let isHovered: Bool
    let onTap: () -> Void
    let onReveal: () -> Void

    var body: some View {
        HStack(spacing: 10) {
            Circle()
                .fill(color)
                .frame(width: 10, height: 10)

            Image(systemName: node.isDirectory ? "folder.fill" : "doc.fill")
                .font(.system(size: 13))
                .foregroundStyle(node.isDirectory ? color : .secondary)
                .frame(width: 16)

            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 4) {
                    Text(node.name)
                        .font(.system(size: 12.5, weight: isHovered ? .semibold : .regular))
                        .lineLimit(1)
                        .truncationMode(.middle)
                    Spacer(minLength: 4)
                    Text(DiskNode.formatBytes(node.size))
                        .font(.system(size: 12, weight: .semibold, design: .rounded))
                        .foregroundStyle(.primary)
                }

                HStack(spacing: 6) {
                    GeometryReader { barGeo in
                        ZStack(alignment: .leading) {
                            Capsule()
                                .fill(.white.opacity(0.08))
                            Capsule()
                                .fill(color.opacity(0.85))
                                .frame(width: max(2, barGeo.size.width * min(1, max(0, fraction))))
                        }
                    }
                    .frame(height: 4)

                    Text(formattedPercent)
                        .font(.system(size: 10, design: .rounded))
                        .foregroundStyle(.secondary)
                        .frame(width: 36, alignment: .trailing)
                }
            }

            if isHovered {
                Button(action: onReveal) {
                    Image(systemName: "arrow.up.forward.square")
                        .font(.system(size: 12))
                        .foregroundStyle(.secondary)
                }
                .buttonStyle(.plain)
                .help("Finder'da Göster")
            } else if node.isDirectory && !node.children.isEmpty {
                Image(systemName: "chevron.right")
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundStyle(.tertiary)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 7)
        .background(
            RoundedRectangle(cornerRadius: 8)
                .fill(isHovered ? Color.white.opacity(0.10) : Color.clear)
        )
        .contentShape(Rectangle())
        .onTapGesture {
            onTap()
        }
        .contextMenu {
            if node.isDirectory && !node.children.isEmpty {
                Button("Klasörün İçine Gir") {
                    onTap()
                }
            }
            Button("Finder'da Göster") {
                onReveal()
            }
            Button("Yolu Kopyala") {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(node.url.path, forType: .string)
            }
        }
    }

    private var formattedPercent: String {
        let pct = fraction * 100.0
        if pct >= 10 {
            return String(format: "%.0f%%", pct)
        } else if pct >= 0.1 {
            return String(format: "%.1f%%", pct)
        } else {
            return "<0.1%"
        }
    }
}
